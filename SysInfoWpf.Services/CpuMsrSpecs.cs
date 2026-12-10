using System;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using System.Threading;

namespace SysInfoWpf.Services;

public static class CpuMsrSpecs
{
	private const uint MSR_TURBO_RATIO_LIMIT = 429u;

	private const uint MSR_RAPL_POWER_UNIT = 1542u;

	private const uint MSR_PKG_POWER_LIMIT = 1552u;

	private const uint MSR_PKG_POWER_SKU = 1556u;

	public static CpuMsrSpec Read(int pCore, int eCore, int bclkMhz = 100)
	{
		CpuMsrSpec r = new CpuMsrSpec();
		try
		{
			if (!Native.IsAdmin() || !TurboFallback.WaitForLhm(4000))
			{
				return r;
			}
			TurboFallback.ReadMsrFn read = TurboFallback.FindReadMsr();
			if (read == null)
			{
				return r;
			}
			if (bclkMhz < 90 || bclkMhz > 110)
			{
				bclkMhz = 100;
				r.BclkAssumed = true;
			}
			Thread thread = new Thread(() =>
			{
				try
				{
					r.PTurboMhz = TurboOn(read, pCore) * bclkMhz;
					if (eCore >= 0)
					{
						int num = TurboOn(read, eCore) * bclkMhz;
						if (num > 0 && num < r.PTurboMhz)
						{
							r.ETurboMhz = num;
						}
					}
					Pin(pCore);
					if (read(1542u, out var eax, out var edx))
					{
						double unitW = RaplDecode.PowerUnitW(eax);
						if (read(1556u, out var eax2, out edx))
						{
							r.TdpW = RaplDecode.Watts(eax2, unitW);
						}
						if (read(1552u, out var eax3, out var edx2))
						{
							(r.Pl1W, r.Pl2W) = RaplDecode.DecodePowerLimit(eax3, edx2, unitW);
						}
					}
				}
				catch (Exception ex2)
				{
					Diag.Silent("CpuMsrSpecs.Read", ex2);
				}
			});
			thread.IsBackground = true;
			thread.Name = "CpuMsrSpecReader";
			thread.Start();
			if (!thread.Join(4000))
			{
				return new CpuMsrSpec();
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("CpuMsrSpecs", ex);
		}
		return r;
	}

	public static int ReadAmdBaseMhz()
	{
		int mhz = 0;
		try
		{
			if (!Native.IsAdmin() || !TurboFallback.WaitForLhm(4000))
			{
				return 0;
			}
			TurboFallback.ReadMsrFn read = TurboFallback.FindAmdReadMsr();
			if (read == null)
			{
				return 0;
			}
			int fam = TurboFallback.AmdFamily(X86Base.CpuId(1, 0).Eax);
			Thread thread = new Thread(() =>
			{
				try
				{
					Pin(0);
					if (read(3221291108u, out var eax, out var edx))
					{
						mhz = RaplDecode.AmdPstateMhz(((ulong)edx << 32) | eax, fam);
					}
				}
				catch (Exception ex2)
				{
					Diag.Silent("CpuMsrSpecs.Amd", ex2);
				}
			});
			thread.IsBackground = true;
			thread.Name = "AmdPstateReader";
			thread.Start();
			if (!thread.Join(4000))
			{
				return 0;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("CpuMsrSpecs.Amd", ex);
		}
		return mhz;
	}

	private static int TurboOn(TurboFallback.ReadMsrFn read, int core)
	{
		Pin(core);
		if (!read(429u, out var eax, out var edx))
		{
			return 0;
		}
		return CpuSpecsDb.DecodeMaxTurboRatio(eax, edx);
	}

	private static void Pin(int core)
	{
		if (core < 0 || core > 63)
		{
			core = 0;
		}
		SetThreadAffinityMask(GetCurrentThread(), (nuint)(1L << core));
		Thread.Yield();
	}

	[DllImport("kernel32.dll")]
	private static extern nint GetCurrentThread();

	[DllImport("kernel32.dll")]
	private static extern nuint SetThreadAffinityMask(nint hThread, nuint mask);
}
