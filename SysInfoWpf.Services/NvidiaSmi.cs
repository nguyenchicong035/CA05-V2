using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;

namespace SysInfoWpf.Services;

public static class NvidiaSmi
{
	private const string Fields = "name,memory.total,driver_version,vbios_version,clocks.max.graphics,clocks.max.memory,pcie.link.gen.max,pcie.link.width.max,pci.bus_id";

	private static string FindExe()
	{
		foreach (string item in new List<string>
		{
			Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "nvidia-smi.exe"),
			Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation", "NVSMI", "nvidia-smi.exe")
		})
		{
			if (File.Exists(item))
			{
				return item;
			}
		}
		return null;
	}

	private static double Num(string s)
	{
		if (!double.TryParse((s ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return double.NaN;
		}
		return result;
	}

	private static string Txt(string s)
	{
		s = (s ?? "").Trim();
		if (s.Length != 0 && !s.StartsWith("[", StringComparison.Ordinal))
		{
			return s;
		}
		return null;
	}

	public static List<NvGpuInfo> Query()
	{
		List<NvGpuInfo> list = new List<NvGpuInfo>();
		string text = FindExe();
		if (text == null)
		{
			Diag.Log("GPU", "Info", "Không thấy nvidia-smi.exe (máy không có card NVIDIA hoặc chưa cài driver NVIDIA)");
			return list;
		}
		try
		{
			using Process process = Process.Start(new ProcessStartInfo(text, "--query-gpu=name,memory.total,driver_version,vbios_version,clocks.max.graphics,clocks.max.memory,pcie.link.gen.max,pcie.link.width.max,pci.bus_id --format=csv,noheader,nounits")
			{
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				CreateNoWindow = true
			});
			Task<string> task = process.StandardOutput.ReadToEndAsync();
			Task<string> task2 = process.StandardError.ReadToEndAsync();
			if (!process.WaitForExit(6000))
			{
				try
				{
					process.Kill();
				}
				catch (Exception ex)
				{
					Diag.Silent("NvidiaSmi.Catch", ex);
				}
				Diag.Log("GPU", "Warn", "nvidia-smi không phản hồi sau 6 giây");
				return list;
			}
			string result = task.Result;
			if (process.ExitCode != 0)
			{
				Diag.Log("GPU", "Warn", "nvidia-smi lỗi (mã " + process.ExitCode + "): " + task2.Result.Trim());
				return list;
			}
			string[] array = result.Split(new char[2] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
			for (int i = 0; i < array.Length; i++)
			{
				string[] array2 = array[i].Split(',');
				if (array2.Length >= 9)
				{
					list.Add(new NvGpuInfo
					{
						Name = Txt(array2[0]),
						VramMiB = Num(array2[1]),
						Driver = Txt(array2[2]),
						Vbios = Txt(array2[3]),
						MaxGraphicsMhz = Num(array2[4]),
						MaxMemoryMhz = Num(array2[5]),
						PcieGenMax = Txt(array2[6]),
						PcieWidthMax = Txt(array2[7]),
						PciBusId = Txt(array2[8])
					});
				}
			}
		}
		catch (Exception ex2)
		{
			Diag.Log("GPU", "Warn", "Chạy nvidia-smi lỗi: " + Diag.Reason(ex2), ex2);
		}
		return list;
	}

	public static List<NvGpuFan> QueryFan()
	{
		List<NvGpuFan> list = new List<NvGpuFan>();
		string text = FindExe();
		if (text == null)
		{
			return list;
		}
		try
		{
			using Process process = Process.Start(new ProcessStartInfo(text, "--query-gpu=name,fan.speed --format=csv,noheader,nounits")
			{
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				CreateNoWindow = true
			});
			Task<string> task = process.StandardOutput.ReadToEndAsync();
			process.StandardError.ReadToEndAsync();
			if (!process.WaitForExit(4000))
			{
				try
				{
					process.Kill();
				}
				catch (Exception ex)
				{
					Diag.Silent("NvidiaSmi.Catch", ex);
				}
				return list;
			}
			if (process.ExitCode != 0)
			{
				return list;
			}
			string[] array = task.Result.Split(new char[2] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
			for (int i = 0; i < array.Length; i++)
			{
				string[] array2 = array[i].Split(',');
				if (array2.Length >= 2)
				{
					double num = Num(array2[^1]);
					if (!double.IsNaN(num) && !(num < 0.0) && !(num > 100.0))
					{
						list.Add(new NvGpuFan
						{
							Name = (Txt(array2[0]) ?? "NVIDIA GPU"),
							Percent = num
						});
					}
				}
			}
		}
		catch (Exception ex2)
		{
			Diag.Log("GPU", "Warn", "Đọc quạt GPU qua nvidia-smi lỗi: " + Diag.Reason(ex2), ex2);
		}
		return list;
	}
}
