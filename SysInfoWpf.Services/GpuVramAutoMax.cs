using System;
using System.Collections.Generic;
using System.Threading;

namespace SysInfoWpf.Services;

public static class GpuVramAutoMax
{
	public interface IVramBlock : IDisposable
	{
		long LengthBytes { get; }
	}

	public enum AllocStop
	{
		None,
		Refused,
		Budget,
		MaxBlocks,
		Cancelled
	}

	public sealed class AllocResult
	{
		public readonly List<IVramBlock> Blocks = new List<IVramBlock>();

		public long Bytes;

		public AllocStop Stop;

		public int BackedOff;
	}

	public enum PatternKind
	{
		Hash,
		Checker,
		WalkingOnes
	}

	public enum PassOp
	{
		Write,
		VerifyInvert,
		Verify
	}

	public struct PassSpec
	{
		public PassOp Op;

		public PatternKind Kind;

		public uint Seed;

		public bool Invert;

		public int Traffic
		{
			get
			{
				if (Op != PassOp.VerifyInvert)
				{
					return 1;
				}
				return 2;
			}
		}
	}

	public enum Verdict
	{
		Pass,
		Review,
		Fail
	}

	public sealed class RunStats
	{
		public string AdapterName = "";

		public long TotalVramBytes;

		public long FreeBytesAtStart;

		public long AllocatedBytes;

		public int Blocks;

		public int RoundsDone;

		public long PassesDone;

		public long ErrorWords;

		public long BitErrors;

		public bool DeviceLost;

		public string DeviceError = "";

		public bool StoppedByUser;

		public double ReadGBs;

		public double WriteGBs;

		public double AvgGBs;

		public TimeSpan Elapsed;

		public string FirstFault = "";

		public string Error = "";

		public double Coverage
		{
			get
			{
				if (FreeBytesAtStart <= 0)
				{
					return 0.0;
				}
				return (double)AllocatedBytes / (double)FreeBytesAtStart;
			}
		}

		public long TestedBytes => AllocatedBytes * Math.Max(0, RoundsDone);
	}

	public const long GiB = 1073741824L;

	public const long MiB = 1048576L;

	public const long BlockBytes = 67108864L;

	public const long MaxBlockBytes = 2147483648L;

	public const int MaxBlocks = 4096;

	public const double CoverageThreshold = 0.95;

	public static readonly TimeSpan DefaultDuration = TimeSpan.FromMinutes(10L);

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static long ReserveBytes(long freeBytes)
	{
		if (freeBytes <= 0)
		{
			return 0L;
		}
		long val = freeBytes * 3 / 100;
		return Math.Max(134217728L, Math.Min(268435456L, val));
	}

	public static double RequiredCoverage(long freeBytes)
	{
		if (freeBytes <= 0)
		{
			return 0.95;
		}
		double val = (double)(freeBytes - ReserveBytes(freeBytes) - 67108864) / (double)freeBytes;
		return Math.Max(0.85, Math.Min(0.95, val));
	}

	public static AllocResult AllocateUntilRefused(Func<long, IVramBlock> alloc, Func<long> usedBytes, long limitBytes, long blockBytes, CancellationToken ct, Action<int, long> onBlock = null)
	{
		AllocResult r = new AllocResult();
		if (blockBytes <= 0 || blockBytes > 2147483648u)
		{
			blockBytes = 67108864L;
		}
		while (true)
		{
			if (ct.IsCancellationRequested)
			{
				r.Stop = AllocStop.Cancelled;
				break;
			}
			if (r.Blocks.Count >= 4096)
			{
				r.Stop = AllocStop.MaxBlocks;
				break;
			}
			if (Used() + blockBytes > limitBytes)
			{
				r.Stop = AllocStop.Budget;
				break;
			}
			IVramBlock vramBlock = null;
			try
			{
				vramBlock = alloc(blockBytes);
			}
			catch (Exception ex)
			{
				Diag.Silent("GpuVramAutoMax.Alloc", ex);
				vramBlock = null;
			}
			if (vramBlock == null)
			{
				r.Stop = AllocStop.Refused;
				PopLast(r);
				break;
			}
			r.Blocks.Add(vramBlock);
			r.Bytes += vramBlock.LengthBytes;
			if (Used() > limitBytes)
			{
				r.Stop = AllocStop.Budget;
				PopLast(r);
				break;
			}
			onBlock?.Invoke(r.Blocks.Count, r.Bytes);
		}
		return r;
		long Used()
		{
			long num = ((usedBytes != null) ? usedBytes() : (-1));
			if (num < 0)
			{
				return r.Bytes;
			}
			return num;
		}
	}

	private static void PopLast(AllocResult r)
	{
		if (r.Blocks.Count == 0)
		{
			return;
		}
		IVramBlock vramBlock = r.Blocks[r.Blocks.Count - 1];
		r.Blocks.RemoveAt(r.Blocks.Count - 1);
		r.Bytes -= vramBlock.LengthBytes;
		r.BackedOff++;
		try
		{
			vramBlock.Dispose();
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuVramAutoMax.Free", ex);
		}
	}

	public static uint Hash(uint x)
	{
		x ^= x >> 16;
		x *= 2146121005;
		x ^= x >> 15;
		x *= 2221713035u;
		x ^= x >> 16;
		return x;
	}

	public static uint BlockKey(uint blockIdx, uint seed)
	{
		return Hash((uint)((int)blockIdx * -1640531527) + seed);
	}

	public static uint Pattern(PatternKind kind, uint key, uint seed, uint word)
	{
		switch (kind)
		{
		case PatternKind.Checker:
			if (((word + seed) & 1) == 0)
			{
				return 1431655765u;
			}
			return 2863311530u;
		case PatternKind.WalkingOnes:
			return (uint)(1 << (int)((word + seed) & 0x1F));
		default:
			return Hash(word ^ key);
		}
	}

	public static PassSpec[] RoundPasses(int round)
	{
		PatternKind patternKind = (PatternKind)((round % 3 + 3) % 3);
		uint seed = (uint)(round * -1640531527 + 1);
		if (patternKind != PatternKind.Hash)
		{
			seed = (uint)round;
		}
		return new PassSpec[3]
		{
			new PassSpec
			{
				Op = PassOp.Write,
				Kind = patternKind,
				Seed = seed,
				Invert = false
			},
			new PassSpec
			{
				Op = PassOp.VerifyInvert,
				Kind = patternKind,
				Seed = seed,
				Invert = false
			},
			new PassSpec
			{
				Op = PassOp.Verify,
				Kind = patternKind,
				Seed = seed,
				Invert = true
			}
		};
	}

	public static string KindName(PatternKind k)
	{
		return k switch
		{
			PatternKind.Checker => L("bàn cờ", "checkerboard"), 
			PatternKind.WalkingOnes => L("bit chạy", "walking ones"), 
			_ => L("băm địa chỉ", "address hash"), 
		};
	}

	public static string OpName(PassOp op)
	{
		return op switch
		{
			PassOp.Write => L("ghi", "write"), 
			PassOp.VerifyInvert => L("đọc-so + đảo bit", "verify + invert"), 
			_ => L("đọc-so", "verify"), 
		};
	}

	public static Verdict Judge(RunStats s)
	{
		if (s == null)
		{
			return Verdict.Review;
		}
		if (s.ErrorWords > 0 || s.BitErrors > 0 || s.DeviceLost)
		{
			return Verdict.Fail;
		}
		if (!FullyCovered(s))
		{
			return Verdict.Review;
		}
		return Verdict.Pass;
	}

	public static bool FullyCovered(RunStats s)
	{
		if (s != null && s.AllocatedBytes > 0 && s.RoundsDone >= 1)
		{
			return s.Coverage >= RequiredCoverage(s.FreeBytesAtStart);
		}
		return false;
	}

	public static string StoppedEarlyNote(RunStats s)
	{
		if (s == null || !s.StoppedByUser || s.DeviceLost || s.ErrorWords > 0 || s.BitErrors > 0)
		{
			return "";
		}
		if (FullyCovered(s))
		{
			double value = Math.Max(0.0, s.Elapsed.TotalMinutes);
			return L($"Dừng sớm sau {s.RoundsDone} vòng, {value:0.#} phút — đã kiểm trọn toàn bộ dung lượng, 0 lỗi.", $"Stopped early after {s.RoundsDone} rounds, {value:0.#} min — full capacity tested, 0 errors.");
		}
		return L("Đã dừng tay — chưa kiểm hết dung lượng.", "Stopped manually — not all capacity was tested.");
	}

	public static List<string> Reasons(RunStats s)
	{
		List<string> list = new List<string>();
		if (s == null)
		{
			return list;
		}
		if (s.ErrorWords > 0 || s.BitErrors > 0)
		{
			list.Add(L($"Phát hiện {s.ErrorWords:N0} word sai ({s.BitErrors:N0} bit lỗi) — VRAM hỏng hoặc không ổn định.", $"Found {s.ErrorWords:N0} bad words ({s.BitErrors:N0} bit errors) — VRAM is faulty or unstable."));
		}
		if (s.FirstFault.Length > 0)
		{
			list.Add(L("Lỗi đầu tiên: " + s.FirstFault, "First error: " + s.FirstFault));
		}
		if (s.DeviceLost)
		{
			list.Add(L("Driver GPU bị reset / mất thiết bị (TDR)" + ((s.DeviceError.Length > 0) ? (": " + s.DeviceError) : "") + ".", "GPU driver reset / device removed (TDR)" + ((s.DeviceError.Length > 0) ? (": " + s.DeviceError) : "") + "."));
		}
		if (!s.DeviceLost && s.Error.Length > 0)
		{
			list.Add(s.Error);
		}
		if (s.AllocatedBytes <= 0)
		{
			list.Add(L("Không chiếm được VRAM nào.", "Could not allocate any VRAM."));
		}
		else if (s.Coverage < RequiredCoverage(s.FreeBytesAtStart))
		{
			list.Add(L($"Chỉ chiếm {s.Coverage * 100.0:0.0} % VRAM trống (cần ≥ {RequiredCoverage(s.FreeBytesAtStart) * 100.0:0} %).", $"Only {s.Coverage * 100.0:0.0} % of free VRAM was allocated (need ≥ {RequiredCoverage(s.FreeBytesAtStart) * 100.0:0} %)."));
		}
		if (s.AllocatedBytes > 0 && s.RoundsDone < 1 && !s.DeviceLost)
		{
			list.Add(L("Chưa chạy trọn 1 vòng (ghi + đọc-so + đảo bit).", "Did not finish one full round (write + verify + invert)."));
		}
		if (s.StoppedByUser)
		{
			string text = StoppedEarlyNote(s);
			list.Add((text.Length > 0) ? text : L("Đã dừng tay trước khi hết giờ.", "Stopped manually before the time was up."));
		}
		return list;
	}

	public static string VerdictText(Verdict v)
	{
		return v switch
		{
			Verdict.Pass => L("ĐẠT", "PASS"), 
			Verdict.Fail => L("KHÔNG ĐẠT", "FAIL"), 
			_ => L("CẦN XEM", "REVIEW"), 
		};
	}

	private static string Gb(long b)
	{
		return ((double)b / 1073741824.0).ToString("0.00") + " GB";
	}

	public static string Summary(RunStats s)
	{
		if (s == null)
		{
			return "";
		}
		Verdict v = Judge(s);
		return L($"{VerdictText(v)} — đã chiếm {Gb(s.AllocatedBytes)} / {Gb(s.FreeBytesAtStart)} VRAM trống ({s.Coverage * 100.0:0.0} %), {s.RoundsDone} vòng ({s.PassesDone} lượt), đã kiểm {Gb(s.TestedBytes)}, băng thông TB {s.AvgGBs:0} GB/s, {s.ErrorWords:N0} lỗi.", $"{VerdictText(v)} — allocated {Gb(s.AllocatedBytes)} / {Gb(s.FreeBytesAtStart)} free VRAM ({s.Coverage * 100.0:0.0} %), {s.RoundsDone} rounds ({s.PassesDone} passes), tested {Gb(s.TestedBytes)}, avg bandwidth {s.AvgGBs:0} GB/s, {s.ErrorWords:N0} errors.");
	}
}
