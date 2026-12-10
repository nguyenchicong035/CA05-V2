using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using Microsoft.Win32;

namespace SysInfoWpf.Services;

public static class GpuInfoService
{
	public sealed class GpuSensorSample
	{
		public double? TemperatureC;

		public double? LoadPercent;

		public double? PowerWatts;

		public string PowerSource = "";

		public bool PowerRejected;
	}

	public static List<GpuBurnInCore.GpuInfo> GetGpus()
	{
		List<GpuBurnInCore.GpuInfo> list = new List<GpuBurnInCore.GpuInfo>();
		List<GpuStress.AdapterDesc> dxgi;
		try
		{
			dxgi = GpuStress.ListAdapters();
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuInfoService.Dxgi", ex);
			dxgi = new List<GpuStress.AdapterDesc>();
		}
		HashSet<long> hashSet = new HashSet<long>();
		try
		{
			using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("SELECT Name, PNPDeviceID, AdapterRAM, DriverVersion FROM Win32_VideoController");
			using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
			foreach (ManagementObject item in managementObjectCollection)
			{
				try
				{
					string text = (item["Name"] as string) ?? "";
					if (string.IsNullOrWhiteSpace(text))
					{
						continue;
					}
					string text2 = (item["PNPDeviceID"] as string) ?? "";
					string driverVersion = (item["DriverVersion"] as string) ?? "";
					long num = -1L;
					string vramSource = "";
					bool? discreteHint = null;
					long adapterLuid = 0L;
					if (TryMatchDxgi(dxgi, text2, text, hashSet, out var match))
					{
						adapterLuid = match.Luid;
						hashSet.Add(match.Luid);
						discreteHint = match.DedicatedVideoMemory >= 1073741824;
						num = (discreteHint.Value ? match.DedicatedVideoMemory : (match.DedicatedVideoMemory + match.SharedSystemMemory));
						if (num > 0)
						{
							vramSource = "DXGI";
						}
					}
					if (num <= 0)
					{
						long num2 = RegistryVram(text2);
						if (num2 > 0)
						{
							num = num2;
							vramSource = "registry";
						}
					}
					if (num <= 0)
					{
						try
						{
							object obj = item["AdapterRAM"];
							if (obj != null)
							{
								ulong num3 = Convert.ToUInt64(obj);
								if (num3 != 0 && num3 < uint.MaxValue)
								{
									num = (long)num3;
									vramSource = "WMI AdapterRAM";
								}
							}
						}
						catch
						{
						}
					}
					GpuBurnInCore.GpuInfo gpuInfo = GpuBurnInCore.ClassifyGpu(text, GpuBurnInCore.ParsePciVendor(text2), num, driverVersion, text2, discreteHint);
					gpuInfo.AdapterLuid = adapterLuid;
					gpuInfo.VramSource = vramSource;
					list.Add(gpuInfo);
				}
				catch
				{
				}
				finally
				{
					item.Dispose();
				}
			}
		}
		catch
		{
		}
		return list;
	}

	private static uint PnpHex(string pnpUpper, string key, int digits)
	{
		int num = pnpUpper.IndexOf(key, StringComparison.Ordinal);
		if (num < 0 || num + key.Length + digits > pnpUpper.Length)
		{
			return 0u;
		}
		uint.TryParse(pnpUpper.Substring(num + key.Length, digits), NumberStyles.HexNumber, null, out var result);
		return result;
	}

	private static bool TryMatchDxgi(List<GpuStress.AdapterDesc> dxgi, string pnp, string name, HashSet<long> used, out GpuStress.AdapterDesc match)
	{
		match = default;
		if (dxgi == null || dxgi.Count == 0)
		{
			return false;
		}
		string pnpUpper = (pnp ?? "").ToUpperInvariant();
		uint ven = PnpHex(pnpUpper, "VEN_", 4);
		uint dev = PnpHex(pnpUpper, "DEV_", 4);
		uint sub = PnpHex(pnpUpper, "SUBSYS_", 8);
		List<GpuStress.AdapterDesc> list = dxgi.Where((GpuStress.AdapterDesc a) => !a.IsSoftware && !used.Contains(a.Luid) && ven != 0 && a.VendorId == ven && a.DeviceId == dev).ToList();
		if (list.Count == 0)
		{
			list = dxgi.Where((GpuStress.AdapterDesc a) => !a.IsSoftware && !used.Contains(a.Luid) && string.Equals((a.Name ?? "").Trim(), (name ?? "").Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
		}
		if (list.Count == 0)
		{
			return false;
		}
		List<GpuStress.AdapterDesc> list2 = list.Where((GpuStress.AdapterDesc a) => sub != 0 && a.SubSysId == sub).ToList();
		match = ((list2.Count > 0) ? list2[0] : list[0]);
		return true;
	}

	private static long RegistryVram(string pnp)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(pnp))
			{
				return -1L;
			}
			string text = pnp.ToUpperInvariant();
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}", writable: false);
			if (registryKey == null)
			{
				return -1L;
			}
			string[] subKeyNames = registryKey.GetSubKeyNames();
			foreach (string text2 in subKeyNames)
			{
				if (text2.Length != 4 || !char.IsDigit(text2[0]))
				{
					continue;
				}
				using RegistryKey registryKey2 = registryKey.OpenSubKey(text2, writable: false);
				string text3 = ((registryKey2?.GetValue("MatchingDeviceId") as string) ?? "").ToUpperInvariant();
				if (text3.Length == 0 || !text.StartsWith(text3, StringComparison.Ordinal))
				{
					continue;
				}
				object value = registryKey2.GetValue("HardwareInformation.qwMemorySize");
				if (value is long num && num > 0)
				{
					return num;
				}
				if (value is byte[] array && array.Length >= 8)
				{
					long num2 = BitConverter.ToInt64(array, 0);
					if (num2 > 0)
					{
						return num2;
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuInfoService.RegistryVram", ex);
		}
		return -1L;
	}

	public static GpuSensorSample GetGpuSample(string gpuName, GpuBurnInCore.GpuVendor vendor)
	{
		GpuSensorSample gpuSensorSample = new GpuSensorSample();
		try
		{
			List<SensorReading> list = (App.Sensors?.Latest ?? new SensorReading[0]).Where((SensorReading x) => x != null && (x.HardwareType ?? "").StartsWith("Gpu", StringComparison.OrdinalIgnoreCase)).ToList();
			List<SensorReading> list2 = list;
			bool flag = false;
			if (!string.IsNullOrWhiteSpace(gpuName))
			{
				List<SensorReading> list3 = list.Where((SensorReading x) => !string.IsNullOrEmpty(x.Hardware) && ((x.Hardware ?? "").IndexOf(gpuName, StringComparison.OrdinalIgnoreCase) >= 0 || gpuName.IndexOf(x.Hardware ?? "", StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
				if (list3.Count > 0)
				{
					list2 = list3;
					flag = true;
				}
			}
			if (!flag && vendor != GpuBurnInCore.GpuVendor.Unknown)
			{
				string hwType = vendor switch
				{
					GpuBurnInCore.GpuVendor.Amd => "GpuAmd", 
					GpuBurnInCore.GpuVendor.Nvidia => "GpuNvidia", 
					_ => "GpuIntel", 
				};
				list2 = list.Where((SensorReading x) => string.Equals(x.HardwareType, hwType, StringComparison.OrdinalIgnoreCase)).ToList();
			}
			gpuSensorSample.TemperatureC = Preferred(list2, SensorKind.Temperature, new string[1] { "GPU Core" }, new string[5] { "Hot", "Junction", "Memory", "Limit", "Max" });
			gpuSensorSample.LoadPercent = Preferred(list2, SensorKind.Load, new string[3] { "GPU Core", "D3D 3D", "GPU 3D" }, new string[5] { "Memory", "Bus", "Power", "Video", "Copy" });
			bool num = vendor == GpuBurnInCore.GpuVendor.Nvidia || list2.Any((SensorReading x) => x.HardwareType == "GpuNvidia");
			string text = ((!string.IsNullOrWhiteSpace(gpuName)) ? gpuName : (list2.Select((SensorReading x) => x.Hardware).FirstOrDefault() ?? ""));
			double num2 = (num ? NvmlTelemetryService.KnownPowerLimitWatts(text).GetValueOrDefault() : 0.0);
			if (num && NvmlTelemetryService.TryGetRecent(text, out var data) && data != null)
			{
				if (data.CurrentPowerWatts.HasValue)
				{
					if (SensorSanity.PlausibleGpuPower(data.CurrentPowerWatts.Value, data.PowerLimitWatts ?? num2, text))
					{
						gpuSensorSample.PowerWatts = data.CurrentPowerWatts.Value;
						gpuSensorSample.PowerSource = "NVML";
					}
					else
					{
						gpuSensorSample.PowerRejected = true;
					}
				}
				if (!gpuSensorSample.TemperatureC.HasValue && data.TemperatureC.HasValue && data.TemperatureC.Value > 0.0 && data.TemperatureC.Value < 150.0)
				{
					gpuSensorSample.TemperatureC = data.TemperatureC.Value;
				}
			}
			if (!gpuSensorSample.PowerWatts.HasValue)
			{
				double? powerWatts = Preferred(list2, SensorKind.Power, new string[4] { "GPU Power (NVML)", "GPU Package", "GPU Power", "GPU Core" }, new string[0]);
				if (powerWatts.HasValue)
				{
					if (SensorSanity.PlausibleGpuPower(powerWatts.Value, num2, text))
					{
						gpuSensorSample.PowerWatts = powerWatts;
						gpuSensorSample.PowerSource = "LHM";
					}
					else
					{
						gpuSensorSample.PowerRejected = true;
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuInfoService.GetGpuSample", ex);
		}
		return gpuSensorSample;
	}

	private static double? Preferred(List<SensorReading> readings, SensorKind kind, string[] preferNames, string[] excludeWords)
	{
		List<SensorReading> list = readings.Where((SensorReading r) => r.Kind == kind && SensorSanity.Plausible(kind, r.Value, r.Name ?? "")).ToList();
		foreach (string n in preferNames)
		{
			SensorReading sensorReading = list.FirstOrDefault((SensorReading r) => string.Equals(r.Name, n, StringComparison.OrdinalIgnoreCase));
			if (sensorReading != null)
			{
				return sensorReading.Value;
			}
		}
		double? result = null;
		foreach (SensorReading item in list)
		{
			string nm = item.Name ?? "";
			if (!excludeWords.Any((string w) => nm.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0) && (!result.HasValue || item.Value > result.Value))
			{
				result = item.Value;
			}
		}
		return result;
	}

	public static string GetDirectXVersion()
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\DirectX", writable: false);
			string text = registryKey?.GetValue("Version") as string;
			return string.IsNullOrWhiteSpace(text) ? "" : text;
		}
		catch
		{
			return "";
		}
	}

	public static bool IsVulkanRuntimeInstalled()
	{
		try
		{
			return File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "vulkan-1.dll"));
		}
		catch
		{
			return false;
		}
	}
}
