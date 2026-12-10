using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using System.Threading;

namespace SysInfoWpf.Services;

public static class CpuFreq
{
	[DllImport("kernel32.dll")]
	private static extern nint GetCurrentThread();

	[DllImport("kernel32.dll")]
	private static extern nuint SetThreadAffinityMask(nint hThread, nuint mask);

	public static CpuidFreq ReadLeaf16()
	{
		CpuidFreq res = null;
		Thread thread = new Thread(() =>
		{
			try
			{
				res = Read();
			}
			catch (Exception ex)
			{
				Diag.Log("CPU", "Warn", "Đọc CPUID 0x16 lỗi: " + Diag.Reason(ex), ex);
			}
		});
		thread.IsBackground = true;
		thread.Name = "CpuidReader";
		thread.Start();
		if (!thread.Join(3000))
		{
			return null;
		}
		return res;
	}

	private static int FindPerformanceLogical()
	{
		try
		{
			int[] coreEfficiencyClasses = Native.GetCoreEfficiencyClasses(0);
			if (coreEfficiencyClasses == null || coreEfficiencyClasses.Length == 0)
			{
				return 0;
			}
			int num = coreEfficiencyClasses[0];
			for (int i = 1; i < coreEfficiencyClasses.Length; i++)
			{
				if (coreEfficiencyClasses[i] > num)
				{
					num = coreEfficiencyClasses[i];
				}
			}
			for (int j = 0; j < coreEfficiencyClasses.Length; j++)
			{
				if (coreEfficiencyClasses[j] == num)
				{
					return (j < 64) ? j : 0;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Log("CPU", "Warn", "Chọn P-core để đo Turbo lỗi: " + Diag.Reason(ex), ex);
		}
		return 0;
	}

	public static CpuBaseByType ReadBaseByCoreType()
	{
		CpuBaseByType res = null;
		Thread thread = new Thread(() =>
		{
			try
			{
				res = ReadByType();
			}
			catch (Exception ex)
			{
				Diag.Log("CPU", "Warn", "Đo xung cơ bản theo loại nhân lỗi: " + Diag.Reason(ex), ex);
			}
		});
		thread.IsBackground = true;
		thread.Name = "CpuidBaseReader";
		thread.Start();
		if (!thread.Join(4000))
		{
			return null;
		}
		return res;
	}

	private static int ReadBaseOn(int core)
	{
		if (SetThreadAffinityMask(GetCurrentThread(), (nuint)(1L << core)) == UIntPtr.Zero)
		{
			return 0;
		}
		Thread.Yield();
		int num = X86Base.CpuId(22, 0).Eax & 0xFFFF;
		if (num < 300 || num > 6500)
		{
			return 0;
		}
		return num;
	}

	public static (int PCore, int ECore) CoreTypeThreads()
	{
		int[] array = null;
		try
		{
			array = Native.GetCoreEfficiencyClasses(0);
		}
		catch (Exception ex)
		{
			Diag.Silent("CpuFreq.Classes", ex);
		}
		List<int> list = ((array == null) ? new List<int>() : (from c in array.Distinct()
			orderby c descending
			select c).ToList());
		int num = 0;
		int num2 = -1;
		if (list.Count > 1)
		{
			int num3 = list[0];
			int num4 = ((list.Count >= 3) ? list[1] : list[list.Count - 1]);
			for (int num5 = 0; num5 < array.Length && num5 < 64; num5++)
			{
				if (array[num5] == num3 && num == 0)
				{
					num = num5;
				}
				if (array[num5] == num4 && num2 < 0)
				{
					num2 = num5;
				}
			}
		}
		return (PCore: num, ECore: num2);
	}

	private static CpuBaseByType ReadByType()
	{
		if (!X86Base.IsSupported)
		{
			return null;
		}
		(int, int, int, int) tuple = X86Base.CpuId(0, 0);
		if (tuple.Item2 != 1970169159 || (uint)tuple.Item1 < 22u)
		{
			return null;
		}
		(int PCore, int ECore) tuple2 = CoreTypeThreads();
		int item = tuple2.PCore;
		int item2 = tuple2.ECore;
		bool flag = item2 >= 0;
		int num = ReadBaseOn(item);
		int num2 = ((flag && item2 >= 0) ? ReadBaseOn(item2) : 0);
		if (num <= 0)
		{
			return null;
		}
		if (num2 >= num)
		{
			num2 = 0;
		}
		return new CpuBaseByType
		{
			PMhz = num,
			EMhz = num2,
			Hybrid = flag
		};
	}

	private static CpuidFreq Read()
	{
		if (!X86Base.IsSupported)
		{
			return null;
		}
		(int, int, int, int) tuple = X86Base.CpuId(0, 0);
		if (tuple.Item2 != 1970169159)
		{
			return null;
		}
		if ((uint)tuple.Item1 < 22u)
		{
			return null;
		}
		int num = FindPerformanceLogical();
		if (SetThreadAffinityMask(GetCurrentThread(), (nuint)(1L << num)) == UIntPtr.Zero)
		{
			Diag.Log("CPU", "Warn", $"Không gắn được Affinity vào luồng logic {num}, thử luồng 0");
			if (num != 0)
			{
				SetThreadAffinityMask(GetCurrentThread(), 1u);
			}
		}
		else if (num != 0)
		{
			Diag.Log("CPU", "Info", $"Đo Turbo trên luồng logic {num} (nhóm nhân hiệu năng cao nhất - P-core)");
		}
		Thread.Yield();
		(int, int, int, int) tuple2 = X86Base.CpuId(22, 0);
		CpuidFreq cpuidFreq = new CpuidFreq
		{
			BaseMhz = (tuple2.Item1 & 0xFFFF),
			MaxMhz = (tuple2.Item2 & 0xFFFF),
			BusMhz = (tuple2.Item3 & 0xFFFF)
		};
		if (cpuidFreq.BaseMhz != 0 || cpuidFreq.MaxMhz != 0)
		{
			return cpuidFreq;
		}
		return null;
	}
}
