using System;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using System.Threading;
using LibreHardwareMonitor.PawnIo;

namespace SysInfoWpf.Services;

internal static class TurboFallback
{
	internal delegate bool ReadMsrFn(uint index, out uint eax, out uint edx);

	private const uint MSR_TURBO_RATIO_LIMIT = 429u;

	private static readonly object _msrLock = new object();

	private static IntelMsr _intelMsr;

	private static AmdFamily17 _amd17;

	private static AmdFamily10 _amd10;

	private const int ProcessorInformation = 11;

	private const int EntrySize = 24;

	[DllImport("kernel32.dll")]
	private static extern nint GetCurrentThread();

	[DllImport("kernel32.dll")]
	private static extern nuint SetThreadAffinityMask(nint hThread, nuint mask);

	internal static ReadMsrFn FindReadMsr()
	{
		try
		{
			if (!X86Base.IsSupported || X86Base.CpuId(0, 0).Ebx != 1970169159)
			{
				return null;
			}
			lock (_msrLock)
			{
				if (_intelMsr == null)
				{
					_intelMsr = new IntelMsr();
				}
			}
			return _intelMsr.ReadMsr;
		}
		catch (Exception ex)
		{
			Diag.Log("CPU", "Warn", "Không mở được module PawnIO IntelMSR: " + Diag.Reason(ex), ex);
		}
		return null;
	}

	internal static ReadMsrFn FindAmdReadMsr()
	{
		try
		{
			if (!X86Base.IsSupported || X86Base.CpuId(0, 0).Ebx != 1752462657)
			{
				return null;
			}
			int num = AmdFamily(X86Base.CpuId(1, 0).Eax);
			lock (_msrLock)
			{
				if (num >= 23)
				{
					if (_amd17 == null)
					{
						_amd17 = new AmdFamily17();
					}
					return _amd17.ReadMsr;
				}
				if (num >= 16)
				{
					if (_amd10 == null)
					{
						_amd10 = new AmdFamily10();
					}
					return _amd10.ReadMsr;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Log("CPU", "Warn", "Không mở được module PawnIO AMD: " + Diag.Reason(ex), ex);
		}
		return null;
	}

	internal static int AmdFamily(int eax1)
	{
		int num = (eax1 >> 8) & 0xF;
		if (num != 15)
		{
			return num;
		}
		return num + ((eax1 >> 20) & 0xFF);
	}

	internal static bool WaitForLhm(int ms)
	{
		try
		{
			SensorService sensors = App.Sensors;
			long tickCount = Environment.TickCount64;
			while (!sensors.LhmOk && sensors.LhmState.StartsWith("Đang khởi tạo", StringComparison.Ordinal) && Environment.TickCount64 - tickCount < ms)
			{
				Thread.Sleep(150);
			}
			return sensors.LhmOk;
		}
		catch (Exception ex)
		{
			Diag.Silent("TurboFallback.Catch", ex);
			return false;
		}
	}

	public static bool TryReadMsrMaxTurboMhz(bool isIntel, int bclkMhz, out int mhz, out string note)
	{
		mhz = 0;
		note = "";
		if (!isIntel)
		{
			return false;
		}
		if (!Native.IsAdmin())
		{
			note = "cần chạy Administrator";
			return false;
		}
		if (!WaitForLhm(4000))
		{
			note = "không đọc được MSR ở chế độ Windows Native";
			return false;
		}
		ReadMsrFn read = FindReadMsr();
		if (read == null)
		{
			note = "bản LibreHardwareMonitor này không cho đọc MSR";
			return false;
		}
		if (bclkMhz < 90 || bclkMhz > 110)
		{
			bclkMhz = 100;
		}
		int ratio = 0;
		bool ok = false;
		Thread thread = new Thread(() =>
		{
			try
			{
				SetThreadAffinityMask(GetCurrentThread(), 1u);
				if (read(429u, out var eax, out var edx))
				{
					ratio = CpuSpecsDb.DecodeMaxTurboRatio(eax, edx);
					ok = ratio > 0;
				}
			}
			catch (Exception ex)
			{
				Diag.Log("CPU", "Warn", "Đọc MSR 0x1AD lỗi: " + Diag.Reason(ex), ex);
			}
		});
		thread.IsBackground = true;
		thread.Name = "MsrReader";
		thread.Start();
		if (!thread.Join(3000) || !ok)
		{
			if (note.Length == 0)
			{
				note = "MSR 0x1AD trả về không hợp lệ";
			}
			return false;
		}
		mhz = ratio * bclkMhz;
		return true;
	}

	[DllImport("powrprof.dll")]
	private static extern int CallNtPowerInformation(int informationLevel, nint inBuffer, uint inLen, nint outBuffer, uint outLen);

	public static int ReadNtPowerMaxMhz(int baseMhz)
	{
		nint num = IntPtr.Zero;
		try
		{
			int num2 = Math.Max(1, Environment.ProcessorCount);
			uint num3 = (uint)(num2 * 24);
			num = Marshal.AllocHGlobal((int)num3);
			for (int i = 0; i < num3; i++)
			{
				Marshal.WriteByte(num, i, 0);
			}
			if (CallNtPowerInformation(11, IntPtr.Zero, 0u, num, num3) != 0)
			{
				return 0;
			}
			int num4 = 0;
			for (int j = 0; j < num2; j++)
			{
				num4 = Math.Max(num4, Marshal.ReadInt32(num, j * 24 + 4));
			}
			return (num4 > baseMhz && num4 >= 400 && num4 <= 8000) ? num4 : 0;
		}
		catch (Exception ex)
		{
			Diag.Log("CPU", "Warn", "CallNtPowerInformation lỗi: " + Diag.Reason(ex), ex);
			return 0;
		}
		finally
		{
			if (num != IntPtr.Zero)
			{
				Marshal.FreeHGlobal(num);
			}
		}
	}
}
