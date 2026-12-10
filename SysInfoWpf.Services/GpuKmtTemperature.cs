using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SysInfoWpf.Services;

public static class GpuKmtTemperature
{
	private struct LUID
	{
		public uint LowPart;

		public int HighPart;
	}

	private struct D3DKMT_OPENADAPTERFROMLUID
	{
		public LUID AdapterLuid;

		public uint hAdapter;
	}

	private struct D3DKMT_QUERYADAPTERINFO
	{
		public uint hAdapter;

		public int Type;

		public nint pPrivateDriverData;

		public uint PrivateDriverDataSize;
	}

	private struct D3DKMT_CLOSEADAPTER
	{
		public uint hAdapter;
	}

	private const int KMTQAITYPE_ADAPTERPERFDATA = 62;

	private const int PerfDataSize = 64;

	private const int OffFanRpm = 48;

	private const int OffTemperature = 56;

	private const long RetryAfterMs = 20000L;

	private static readonly object Lock = new object();

	private static readonly Dictionary<long, long> NextTry = new Dictionary<long, long>();

	[DllImport("gdi32.dll", ExactSpelling = true)]
	private static extern int D3DKMTOpenAdapterFromLuid(ref D3DKMT_OPENADAPTERFROMLUID pData);

	[DllImport("gdi32.dll", ExactSpelling = true)]
	private static extern int D3DKMTQueryAdapterInfo(ref D3DKMT_QUERYADAPTERINFO pData);

	[DllImport("gdi32.dll", ExactSpelling = true)]
	private static extern int D3DKMTCloseAdapter(ref D3DKMT_CLOSEADAPTER pData);

	public static bool TryRead(long luid, out double celsius)
	{
		bool result = TryReadPerf(luid, out var celsius2, out var _);
		celsius = celsius2;
		return result;
	}

	public static bool TryReadPerf(long luid, out double celsius, out int fanRpm)
	{
		celsius = 0.0;
		fanRpm = 0;
		if (luid == 0L)
		{
			return false;
		}
		long num = Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency;
		lock (Lock)
		{
			if (NextTry.TryGetValue(luid, out var value) && num < value)
			{
				return false;
			}
		}
		bool flag = false;
		try
		{
			flag = QueryOnce(luid, out celsius, out fanRpm);
		}
		catch (DllNotFoundException ex)
		{
			Diag.Silent("GpuKmtTemperature.Catch", ex);
		}
		catch (EntryPointNotFoundException ex2)
		{
			Diag.Silent("GpuKmtTemperature.Catch", ex2);
		}
		catch (Exception ex3)
		{
			Diag.Silent("GpuKmtTemperature.TryReadPerf", ex3);
		}
		lock (Lock)
		{
			if (flag)
			{
				NextTry.Remove(luid);
			}
			else
			{
				NextTry[luid] = num + 20000;
			}
		}
		return flag;
	}

	private static bool QueryOnce(long luid, out double celsius, out int fanRpm)
	{
		celsius = 0.0;
		fanRpm = 0;
		D3DKMT_OPENADAPTERFROMLUID pData = new D3DKMT_OPENADAPTERFROMLUID
		{
			AdapterLuid = 
			{
				LowPart = (uint)(luid & 0xFFFFFFFFu),
				HighPart = (int)(luid >> 32)
			},
			hAdapter = 0u
		};
		if (D3DKMTOpenAdapterFromLuid(ref pData) != 0 || pData.hAdapter == 0)
		{
			return false;
		}
		nint num = Marshal.AllocHGlobal(64);
		try
		{
			for (int i = 0; i < 64; i += 4)
			{
				Marshal.WriteInt32(num, i, 0);
			}
			D3DKMT_QUERYADAPTERINFO pData2 = new D3DKMT_QUERYADAPTERINFO
			{
				hAdapter = pData.hAdapter,
				Type = 62,
				pPrivateDriverData = num,
				PrivateDriverDataSize = 64u
			};
			if (D3DKMTQueryAdapterInfo(ref pData2) != 0)
			{
				return false;
			}
			uint num2 = (uint)Marshal.ReadInt32(num, 56);
			uint num3 = (uint)Marshal.ReadInt32(num, 48);
			if (num3 != 0 && num3 < 20000)
			{
				fanRpm = (int)num3;
			}
			if (num2 == 0)
			{
				return false;
			}
			double num4 = (double)num2 / 10.0;
			if (num4 < 15.0 && num2 >= 15 && num2 <= 150)
			{
				num4 = num2;
			}
			if (num4 <= 0.0 || num4 > 150.0)
			{
				return false;
			}
			celsius = Math.Round(num4, 1);
			return true;
		}
		finally
		{
			Marshal.FreeHGlobal(num);
			D3DKMT_CLOSEADAPTER pData3 = new D3DKMT_CLOSEADAPTER
			{
				hAdapter = pData.hAdapter
			};
			D3DKMTCloseAdapter(ref pData3);
		}
	}
}
