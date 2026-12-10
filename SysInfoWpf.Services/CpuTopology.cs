using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace SysInfoWpf.Services;

public static class CpuTopology
{
	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private const int RelationAll = 65535;

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool GetLogicalProcessorInformationEx(int relationship, nint buffer, ref int returnedLength);

	public static byte[] ReadRaw()
	{
		try
		{
			if (!OperatingSystem.IsWindows())
			{
				return null;
			}
			int returnedLength = 0;
			GetLogicalProcessorInformationEx(65535, IntPtr.Zero, ref returnedLength);
			if (returnedLength <= 0)
			{
				return null;
			}
			nint num = Marshal.AllocHGlobal(returnedLength);
			try
			{
				if (!GetLogicalProcessorInformationEx(65535, num, ref returnedLength))
				{
					return null;
				}
				byte[] array = new byte[returnedLength];
				Marshal.Copy(num, array, 0, returnedLength);
				return array;
			}
			finally
			{
				Marshal.FreeHGlobal(num);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("CpuTopology.ReadRaw", ex);
			return null;
		}
	}

	public static void Parse(byte[] buf, List<CoreInfo> cores, List<CacheInstance> caches)
	{
		if (buf == null)
		{
			return;
		}
		int num2;
		for (int i = 0; i + 8 <= buf.Length; i += num2)
		{
			int num = BitConverter.ToInt32(buf, i);
			num2 = BitConverter.ToInt32(buf, i + 4);
			if (num2 > 0 && i + num2 <= buf.Length)
			{
				int num3 = i + 8;
				if (num == 0 && num2 >= 48)
				{
					cores.Add(new CoreInfo
					{
						Smt = ((buf[num3] & 1) != 0),
						EfficiencyClass = buf[num3 + 1],
						Mask = BitConverter.ToUInt64(buf, num3 + 24),
						Group = BitConverter.ToUInt16(buf, num3 + 32)
					});
				}
				else if (num == 2 && num2 >= 56)
				{
					caches.Add(new CacheInstance
					{
						Level = buf[num3],
						Associativity = buf[num3 + 1],
						LineSize = BitConverter.ToUInt16(buf, num3 + 2),
						SizeBytes = BitConverter.ToInt32(buf, num3 + 4),
						Type = BitConverter.ToInt32(buf, num3 + 8),
						Mask = BitConverter.ToUInt64(buf, num3 + 32),
						Group = BitConverter.ToUInt16(buf, num3 + 40)
					});
				}
				continue;
			}
			break;
		}
	}

	public static bool IsHybrid(IReadOnlyList<CoreInfo> cores)
	{
		if (cores != null)
		{
			return cores.Select((CoreInfo c) => c.EfficiencyClass).Distinct().Count() > 1;
		}
		return false;
	}

	private static int ClassOf(CacheInstance c, IReadOnlyList<CoreInfo> cores)
	{
		int num = -1;
		foreach (CoreInfo core in cores)
		{
			if (core.Group == c.Group && (core.Mask & c.Mask) != 0L)
			{
				num = Math.Max(num, core.EfficiencyClass);
			}
		}
		return num;
	}

	private static string Size(int bytes)
	{
		if (bytes < 1048576 || bytes % 1048576 != 0)
		{
			if (bytes < 1048576)
			{
				return (bytes >> 10).ToString(Inv) + " KB";
			}
			return ((double)bytes / 1048576.0).ToString("0.#", Inv) + " MB";
		}
		return (bytes >> 20).ToString(Inv) + " MB";
	}

	private static string Ways(int a)
	{
		if (a != 255)
		{
			return a + "-way";
		}
		return "fully assoc.";
	}

	private static int Popcount(ulong m)
	{
		int num = 0;
		while (m != 0L)
		{
			m &= m - 1;
			num++;
		}
		return num;
	}

	public static string Describe(IReadOnlyList<CacheInstance> caches, IReadOnlyList<CoreInfo> cores, int level, int type)
	{
		List<CacheInstance> list = caches.Where((CacheInstance c) => c.Level == level && c.Type == type).ToList();
		if (list.Count == 0)
		{
			return "";
		}
		bool hybrid = IsHybrid(cores);
		int num = ((cores.Count > 0) ? cores.Max((CoreInfo c) => c.EfficiencyClass) : 0);
		List<string> list2 = new List<string>();
		foreach (var item in from c in list
			group c by new
			{
				cls = (hybrid ? ClassOf(c, cores) : 0),
				SizeBytes = c.SizeBytes,
				Associativity = c.Associativity,
				share = Popcount(c.Mask)
			} into g
			orderby g.Key.cls descending, g.Key.SizeBytes descending
			select g)
		{
			string text;
			if (hybrid)
			{
				text = ((item.Key.cls == num) ? " (P-core)" : " (E-core)");
			}
			else
			{
				text = "";
			}
			string text2 = ((item.Key.share > 2) ? (", dùng chung " + item.Key.share + " luồng") : "");
			list2.Add(item.Count() + " × " + Size(item.Key.SizeBytes) + text + " · " + Ways(item.Key.Associativity) + text2);
		}
		long val = ((IEnumerable<CacheInstance>)list).Sum((Func<CacheInstance, long>)((CacheInstance c) => c.SizeBytes));
		int lineSize = list[0].LineSize;
		return string.Join("  +  ", list2) + "   =  " + Size((int)Math.Min(2147483647L, val)) + ((lineSize > 0) ? ("  ·  dòng " + lineSize + " byte") : "");
	}

	public static string DescribeCores(IReadOnlyList<CoreInfo> cores)
	{
		if (cores == null || cores.Count == 0)
		{
			return "";
		}
		if (!IsHybrid(cores))
		{
			return cores.Count + " nhân" + (cores.Any((CoreInfo c) => c.Smt) ? " (có SMT / Hyper-Threading)" : "");
		}
		int maxClass = cores.Max((CoreInfo c) => c.EfficiencyClass);
		List<CoreInfo> list = cores.Where((CoreInfo c) => c.EfficiencyClass == maxClass).ToList();
		List<CoreInfo> list2 = cores.Where((CoreInfo c) => c.EfficiencyClass != maxClass).ToList();
		return list.Count + " P-core" + (list.Any((CoreInfo c) => c.Smt) ? " (có Hyper-Threading)" : "") + "  +  " + list2.Count + " E-core" + (list2.Any((CoreInfo c) => c.Smt) ? " (có SMT)" : "");
	}

	public static string InstructionSets()
	{
		List<string> list = new List<string>();
		try
		{
			if (!X86Base.IsSupported)
			{
				if (ArmBase.IsSupported || AdvSimd.IsSupported)
				{
					if (ArmBase.IsSupported)
					{
						list.Add("ARMv8");
					}
					if (AdvSimd.IsSupported)
					{
						list.Add("NEON (AdvSIMD)");
					}
					if (System.Runtime.Intrinsics.Arm.Aes.IsSupported)
					{
						list.Add("AES");
					}
					if (Sha1.IsSupported)
					{
						list.Add("SHA1");
					}
					if (Sha256.IsSupported)
					{
						list.Add("SHA256");
					}
					if (Crc32.IsSupported)
					{
						list.Add("CRC32");
					}
					if (Dp.IsSupported)
					{
						list.Add("DotProd");
					}
					if (Rdm.IsSupported)
					{
						list.Add("RDM");
					}
				}
				return string.Join(", ", list);
			}
			(int Eax, int Ebx, int Ecx, int Edx) tuple = X86Base.CpuId(1, 0);
			int item = tuple.Ecx;
			int item2 = tuple.Edx;
			int item3 = X86Base.CpuId(0, 0).Eax;
			int v = 0;
			int v2 = 0;
			int v3 = 0;
			int v4 = 0;
			if (item3 >= 7)
			{
				(int Eax, int Ebx, int Ecx, int Edx) tuple2 = X86Base.CpuId(7, 0);
				v = tuple2.Ebx;
				v2 = tuple2.Ecx;
				v3 = tuple2.Edx;
				v4 = X86Base.CpuId(7, 1).Eax;
			}
			int item4 = X86Base.CpuId(int.MinValue, 0).Eax;
			int v5 = 0;
			int v6 = 0;
			if ((uint)item4 >= 2147483649u)
			{
				(int Eax, int Ebx, int Ecx, int Edx) tuple3 = X86Base.CpuId(-2147483647, 0);
				v5 = tuple3.Ecx;
				v6 = tuple3.Edx;
			}
			if (Bit(item2, 23))
			{
				list.Add("MMX");
			}
			if (Bit(item2, 25))
			{
				list.Add("SSE");
			}
			if (Bit(item2, 26))
			{
				list.Add("SSE2");
			}
			if (Bit(item, 0))
			{
				list.Add("SSE3");
			}
			if (Bit(item, 9))
			{
				list.Add("SSSE3");
			}
			if (Bit(item, 19))
			{
				list.Add("SSE4.1");
			}
			if (Bit(item, 20))
			{
				list.Add("SSE4.2");
			}
			if (Bit(v5, 6))
			{
				list.Add("SSE4A");
			}
			if (Bit(v6, 29))
			{
				list.Add("x86-64");
			}
			if (Bit(item, 5))
			{
				list.Add("VT-x");
			}
			if (Bit(v5, 2))
			{
				list.Add("AMD-V");
			}
			if (Bit(item, 25))
			{
				list.Add("AES");
			}
			if (Bit(item, 1))
			{
				list.Add("PCLMULQDQ");
			}
			if (Avx.IsSupported)
			{
				list.Add("AVX");
			}
			if (Avx2.IsSupported)
			{
				list.Add("AVX2");
			}
			if (Fma.IsSupported)
			{
				list.Add("FMA3");
			}
			if (Bit(v5, 16))
			{
				list.Add("FMA4");
			}
			if (Bit(item, 29))
			{
				list.Add("F16C");
			}
			if (Bit(v, 29))
			{
				list.Add("SHA");
			}
			if (Bit(v, 3))
			{
				list.Add("BMI1");
			}
			if (Bit(v, 8))
			{
				list.Add("BMI2");
			}
			if (Bit(v, 19))
			{
				list.Add("ADX");
			}
			if (Bit(item, 30))
			{
				list.Add("RDRAND");
			}
			if (Bit(v, 18))
			{
				list.Add("RDSEED");
			}
			if (Bit(v2, 9))
			{
				list.Add("VAES");
			}
			if (Bit(v2, 10))
			{
				list.Add("VPCLMULQDQ");
			}
			if (Bit(v4, 4))
			{
				list.Add("AVX-VNNI");
			}
			bool isSupported = Avx512F.IsSupported;
			if (Bit(v, 16))
			{
				if (isSupported)
				{
					List<string> list2 = new List<string> { "F" };
					if (Bit(v, 17))
					{
						list2.Add("DQ");
					}
					if (Bit(v, 28))
					{
						list2.Add("CD");
					}
					if (Bit(v, 30))
					{
						list2.Add("BW");
					}
					if (Bit(v, 31))
					{
						list2.Add("VL");
					}
					if (Bit(v2, 11))
					{
						list2.Add("VNNI");
					}
					if (Bit(v4, 5))
					{
						list2.Add("BF16");
					}
					if (Bit(v3, 23))
					{
						list2.Add("FP16");
					}
					list.Add("AVX-512 (" + string.Join(", ", list2) + ")");
				}
				else
				{
					list.Add("AVX-512 (CPU có, Windows / BIOS đang tắt)");
				}
			}
			if (Bit(v3, 24))
			{
				list.Add("AMX (TILE" + (Bit(v3, 25) ? ", INT8" : "") + (Bit(v3, 22) ? ", BF16" : "") + ")");
			}
			if (Bit(item, 31))
			{
				list.Add("[đang chạy trong máy ảo / Hyper-V]");
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("CpuTopology.ISA", ex);
		}
		return string.Join(", ", list);
		static bool Bit(int num, int b)
		{
			return (num & (1 << b)) != 0;
		}
	}

	public static string Signature()
	{
		try
		{
			if (!X86Base.IsSupported)
			{
				return "";
			}
			int item = X86Base.CpuId(1, 0).Eax;
			int num = item & 0xF;
			int num2 = (item >> 4) & 0xF;
			int num3 = (item >> 8) & 0xF;
			int num4 = (item >> 16) & 0xF;
			int num5 = (item >> 20) & 0xFF;
			int num6 = ((num3 == 15) ? (num3 + num5) : num3);
			int num7 = ((num3 == 6 || num3 == 15) ? ((num4 << 4) + num2) : num2);
			CultureInfo inv = Inv;
			InlineArray6<object> buffer = default;
			buffer[0] = num3;
			buffer[1] = num2;
			buffer[2] = num;
			buffer[3] = num6;
			buffer[4] = num7;
			buffer[5] = item;
			return string.Format((IFormatProvider?)inv, "Family {0:X} · Model {1:X} · Stepping {2:X}   (Ext. Family {3:X} · Ext. Model {4:X} · CPUID {5:X8})", (ReadOnlySpan<object?>)buffer);
		}
		catch (Exception)
		{
			return "";
		}
	}
}
