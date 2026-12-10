using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using System.Threading;

namespace SysInfoWpf.Services;

public static class RamTurboEngine
{
	public enum TestId
	{
		OwnAddress,
		MovingInvWalk8,
		MovingInvRandom,
		WalkingBits,
		RandomSeq,
		BlockMove,
		Checker,
		RandomAccess,
		Modulo20,
		BitFade
	}

	public sealed class Options
	{
		public long RequestedBytes;

		public int Threads;

		public int TimeBudgetSeconds;

		public int MinCycles = 1;

		public int MaxCycles;

		public int BitFadeSeconds;

		public bool StopOnFirstError;

		public bool PinThreads = true;

		public bool UseNonTemporal = true;

		public bool TryLargePages = true;

		public ulong Seed = 6840158756795433182uL;

		public TestId[] Tests;

		public CancellationToken Cancellation;

		public ManualResetEventSlim Pause;

		public Func<int, long, ulong, ulong> FaultInjector;
	}

	public sealed class ErrorEntry
	{
		public TestId Test;

		public string Phase = "";

		public int Cycle;

		public int Worker;

		public long ByteOffset;

		public ulong Expected;

		public ulong Actual;

		public DateTime Utc = DateTime.UtcNow;

		public ulong Xor => Expected ^ Actual;

		public int BitsFlipped => PopCount(Expected ^ Actual);
	}

	public sealed class Snapshot
	{
		public string State = "Idle";

		public string CurrentTest = "";

		public int Cycle;

		public int TestIndex;

		public int TestsPerCycle;

		public double Percent;

		public double CyclePercent;

		public double ThroughputGBs;

		public long Errors;

		public double ElapsedSeconds;

		public double? EtaSeconds;

		public long TestedBytes;

		public int Workers;

		public double[] WorkerProgress = new double[0];

		public bool[] WorkerHasError = new bool[0];

		public string Note = "";
	}

	public sealed class Result
	{
		public string State = "";

		public int CompletedCycles;

		public int TestsPerCycle;

		public long Errors;

		public List<ErrorEntry> ErrorList = new List<ErrorEntry>();

		public long DroppedErrors;

		public long TestedBytes;

		public long InstalledBytes;

		public long AvailableBytes;

		public int Workers;

		public double ElapsedSeconds;

		public double AvgThroughputGBs;

		public bool LargePages;

		public bool Locked;

		public bool NonTemporal;

		public string Backend = "";

		public string FailureReason = "";

		public List<string> Timeline = new List<string>();

		public Dictionary<int, long> ErrorsByBit = new Dictionary<int, long>();

		public Dictionary<int, long> ErrorsByWorker = new Dictionary<int, long>();

		public Dictionary<string, long> ErrorsByTest = new Dictionary<string, long>();
	}

	private sealed class Session
	{
		public Options Opt;

		public Worker[] Workers;

		public TestId[] Tests;

		public Stopwatch Clock = Stopwatch.StartNew();

		public long ProcessedBytes;

		public long ErrorCount;

		public readonly object ErrLock = new object();

		public List<ErrorEntry> Errors = new List<ErrorEntry>();

		public long Dropped;

		public volatile int Cycle;

		public volatile int TestIdx;

		public volatile string State = "Running";

		public volatile bool StopRequested;

		public volatile int Completed;

		public volatile bool ExitNow;

		public Barrier Barrier;

		public long BytesPerCycle;

		public long CycleStartProcessed;

		public long LastSampleBytes;

		public double LastSampleTime;

		public double RecentGBs;

		public bool AnyLocked = true;

		public bool AnyLarge;

		public bool NonTemporal;
	}

	private sealed class Worker
	{
		public int Index;

		public unsafe ulong* Base;

		public long Words;

		public long GlobalWordOffset;

		public long Done;

		public long Total;

		public bool HasError;

		public nint Alloc;

		public long AllocBytes;

		public bool Large;

		public bool Locked;

		public bool Managed;
	}

	private interface IPat
	{
		ulong At(long i);
	}

	private struct ConstPat : IPat
	{
		public ulong V;

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public ulong At(long i)
		{
			return V;
		}
	}

	private struct AddrPat : IPat
	{
		public long Base;

		public ulong Key;

		public bool Inv;

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public ulong At(long i)
		{
			ulong num = (ulong)((Base + i) * 8) ^ Key;
			if (!Inv)
			{
				return num;
			}
			return ~num;
		}
	}

	private struct WalkPat : IPat
	{
		public int Sh;

		public bool Inv;

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public ulong At(long i)
		{
			ulong num = (ulong)(1L << (int)((i + Sh) & 0x3F));
			if (!Inv)
			{
				return num;
			}
			return ~num;
		}
	}

	private struct CheckerPat : IPat
	{
		public bool Inv;

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public ulong At(long i)
		{
			ulong num = (((((i >> 3) ^ i) & 1) == 0L) ? 6148914691236517205uL : 12297829382473034410uL);
			if (!Inv)
			{
				return num;
			}
			return ~num;
		}
	}

	private struct Mod20Pat : IPat
	{
		public int Off;

		public ulong P1;

		public ulong P2;

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public ulong At(long i)
		{
			if (i % 20 != Off)
			{
				return P2;
			}
			return P1;
		}
	}

	private struct HashPat : IPat
	{
		public long Base;

		public ulong Seed;

		public bool Inv;

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public ulong At(long i)
		{
			ulong num = SplitMix(Seed ^ (ulong)(Base + i));
			if (!Inv)
			{
				return num;
			}
			return ~num;
		}
	}

	private struct MovePat : IPat
	{
		public ulong Key;

		public long Half;

		public bool First;

		public bool Second;

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static ulong F(ulong key, long i)
		{
			return RotL(key, (int)(i & 0x3F)) ^ (ulong)i;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public ulong At(long i)
		{
			if (i >= Half)
			{
				if (i >= 2 * Half)
				{
					return 0uL;
				}
				if (!Second)
				{
					return 0uL;
				}
				return F(Key, i - Half);
			}
			if (!First)
			{
				return 0uL;
			}
			return F(Key, i);
		}
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
	private sealed class MEMORYSTATUSEX
	{
		public uint dwLength;

		public uint dwMemoryLoad;

		public ulong ullTotalPhys;

		public ulong ullAvailPhys;

		public ulong ullTotalPageFile;

		public ulong ullAvailPageFile;

		public ulong ullTotalVirtual;

		public ulong ullAvailVirtual;

		public ulong ullAvailExtendedVirtual;

		public MEMORYSTATUSEX()
		{
			dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
		}
	}

	[StructLayout(LayoutKind.Sequential, Pack = 4)]
	private struct TOKEN_PRIVILEGES
	{
		public uint PrivilegeCount;

		public long Luid;

		public uint Attributes;
	}

	public const string EngineVersion = "RamTurbo/2.1";

	public const int MaxStoredErrors = 1000;

	private const long BlockBytes = 1048576L;

	private const long BlockWords = 131072L;

	private const long LargePage = 2097152L;

	private static Session _current;

	private const long RandBlockWords = 512L;

	private const uint MEM_COMMIT = 4096u;

	private const uint MEM_RESERVE = 8192u;

	private const uint MEM_RELEASE = 32768u;

	private const uint MEM_LARGE_PAGES = 536870912u;

	private const uint PAGE_READWRITE = 4u;

	private const uint QUOTA_LIMITS_HARDWS_MIN_DISABLE = 2u;

	private const uint QUOTA_LIMITS_HARDWS_MAX_DISABLE = 8u;

	private const uint TOKEN_ADJUST_PRIVILEGES = 32u;

	private const uint TOKEN_QUERY = 8u;

	private const uint SE_PRIVILEGE_ENABLED = 2u;

	public static TestId[] DefaultTests => new TestId[10]
	{
		TestId.OwnAddress,
		TestId.MovingInvWalk8,
		TestId.WalkingBits,
		TestId.RandomSeq,
		TestId.Checker,
		TestId.MovingInvRandom,
		TestId.RandomAccess,
		TestId.BlockMove,
		TestId.Modulo20,
		TestId.BitFade
	};

	public static string TestNameUi(TestId t)
	{
		if (!LanguageManager.IsEnglish)
		{
			return TestName(t);
		}
		return t switch
		{
			TestId.OwnAddress => "Address mapping", 
			TestId.MovingInvWalk8 => "Moving inversions (8-bit)", 
			TestId.MovingInvRandom => "Moving inversions (random)", 
			TestId.WalkingBits => "Walking 1/0 — 64 bit lane", 
			TestId.RandomSeq => "Random sequence + complement", 
			TestId.BlockMove => "4 MB block move", 
			TestId.Checker => "Coupling checkerboard", 
			TestId.RandomAccess => "Random access (row/bank)", 
			TestId.Modulo20 => "Modulo-20", 
			TestId.BitFade => "Bit fade (data retention)", 
			_ => t.ToString(), 
		};
	}

	public static string TestName(TestId t)
	{
		return t switch
		{
			TestId.OwnAddress => "Ánh xạ địa chỉ", 
			TestId.MovingInvWalk8 => "Moving inversions (8-bit)", 
			TestId.MovingInvRandom => "Moving inversions (ngẫu nhiên)", 
			TestId.WalkingBits => "Walking 1/0 — 64 bit lane", 
			TestId.RandomSeq => "Chuỗi ngẫu nhiên + đảo bù", 
			TestId.BlockMove => "Di chuyển khối 4 MB", 
			TestId.Checker => "Bàn cờ coupling", 
			TestId.RandomAccess => "Truy cập ngẫu nhiên (row/bank)", 
			TestId.Modulo20 => "Modulo-20", 
			TestId.BitFade => "Bit fade (giữ dữ liệu)", 
			_ => t.ToString(), 
		};
	}

	private static int SweepsOf(TestId t)
	{
		return t switch
		{
			TestId.OwnAddress => 4, 
			TestId.MovingInvWalk8 => 12, 
			TestId.MovingInvRandom => 3, 
			TestId.WalkingBits => 4, 
			TestId.RandomSeq => 4, 
			TestId.BlockMove => 5, 
			TestId.Checker => 4, 
			TestId.RandomAccess => 3, 
			TestId.Modulo20 => 8, 
			TestId.BitFade => 4, 
			_ => 2, 
		};
	}

	public static Snapshot GetSnapshot()
	{
		Session current = _current;
		Snapshot snapshot = new Snapshot();
		if (current == null)
		{
			return snapshot;
		}
		snapshot.State = ((current.State == "Running" && current.Opt.Pause != null && !current.Opt.Pause.IsSet) ? "Paused" : current.State);
		snapshot.Cycle = current.Cycle;
		snapshot.TestIndex = current.TestIdx + 1;
		snapshot.TestsPerCycle = current.Tests?.Length ?? 0;
		snapshot.CurrentTest = ((current.Tests != null && current.TestIdx >= 0 && current.TestIdx < current.Tests.Length) ? TestName(current.Tests[current.TestIdx]) : "");
		snapshot.Errors = Interlocked.Read(in current.ErrorCount);
		double num = (snapshot.ElapsedSeconds = current.Clock.Elapsed.TotalSeconds);
		long num2 = Interlocked.Read(in current.ProcessedBytes);
		if (num - current.LastSampleTime >= 0.5)
		{
			double num3 = (double)(num2 - current.LastSampleBytes) / Math.Max(1E-06, num - current.LastSampleTime) / 1000000000.0;
			current.RecentGBs = ((current.RecentGBs <= 0.0) ? num3 : (current.RecentGBs * 0.6 + num3 * 0.4));
			current.LastSampleBytes = num2;
			current.LastSampleTime = num;
		}
		snapshot.ThroughputGBs = current.RecentGBs;
		double num4 = ((current.BytesPerCycle > 0) ? Math.Min(1.0, (double)(num2 - Interlocked.Read(in current.CycleStartProcessed)) / (double)current.BytesPerCycle) : 0.0);
		snapshot.CyclePercent = num4 * 100.0;
		Snapshot snapshot2 = snapshot;
		(double, double?) tuple = ComputeProgress(current.Opt, current.Cycle, num4, num);
		snapshot2.Percent = tuple.Item1;
		snapshot.EtaSeconds = tuple.Item2;
		Worker[] workers = current.Workers;
		if (workers != null)
		{
			snapshot.Workers = workers.Length;
			snapshot.WorkerProgress = new double[workers.Length];
			snapshot.WorkerHasError = new bool[workers.Length];
			long num5 = 0L;
			for (int i = 0; i < workers.Length; i++)
			{
				Worker worker = workers[i];
				if (worker != null)
				{
					long num6 = Interlocked.Read(in worker.Total);
					snapshot.WorkerProgress[i] = ((num6 > 0) ? Math.Min(1.0, (double)Interlocked.Read(in worker.Done) / (double)num6) : 0.0);
					snapshot.WorkerHasError[i] = worker.HasError;
					num5 += worker.Words * 8;
				}
			}
			snapshot.TestedBytes = num5;
		}
		return snapshot;
	}

	internal static (double Percent, double? Eta) ComputeProgress(Options o, int cycle, double cycleFrac, double elapsed)
	{
		int num = Math.Max(1, (o.MaxCycles > 0) ? o.MaxCycles : o.MinCycles);
		double num2 = (double)Math.Max(0, cycle - 1) + Math.Max(0.0, Math.Min(1.0, cycleFrac));
		double num3 = Math.Min(100.0, num2 / (double)num * 100.0);
		double? item = ((num2 > 0.02 && elapsed > 5.0) ? new double?(elapsed * Math.Max(0.0, (double)num - num2) / num2) : ((double?)null));
		if (o.TimeBudgetSeconds <= 0)
		{
			return (Percent: num3, Eta: item);
		}
		double num4 = Math.Min(100.0, elapsed / (double)o.TimeBudgetSeconds * 100.0);
		double num5 = Math.Max(0.0, (double)o.TimeBudgetSeconds - elapsed);
		if (o.MinCycles <= 0)
		{
			return (Percent: num4, Eta: num5);
		}
		return (Percent: Math.Min(num4, num3), Eta: item.HasValue ? Math.Max(num5, item.Value) : num5);
	}

	public static void RequestStop()
	{
		Session current = _current;
		if (current != null)
		{
			current.StopRequested = true;
		}
	}

	public static Result Run(Options opt)
	{
		if (opt == null)
		{
			throw new ArgumentNullException("opt");
		}
		Result result = new Result
		{
			NonTemporal = (opt.UseNonTemporal && Sse2.X64.IsSupported)
		};
		(long Installed, long Available) systemMemory = GetSystemMemory();
		long item = systemMemory.Installed;
		long item2 = systemMemory.Available;
		result.InstalledBytes = item;
		result.AvailableBytes = item2;
		Session s = new Session
		{
			Opt = opt,
			Tests = ((opt.Tests == null || opt.Tests.Length == 0) ? DefaultTests : opt.Tests),
			State = "Allocating",
			NonTemporal = result.NonTemporal
		};
		if (opt.BitFadeSeconds <= 0)
		{
			s.Tests = Array.FindAll(s.Tests, (TestId testId) => testId != TestId.BitFade);
		}
		if (s.Tests.Length == 0)
		{
			s.Tests = new TestId[1] { TestId.RandomSeq };
		}
		result.TestsPerCycle = s.Tests.Length;
		_current = s;
		try
		{
			int val = ((opt.Threads > 0) ? opt.Threads : Environment.ProcessorCount);
			val = Math.Max(1, Math.Min(val, 256));
			long num = ((opt.RequestedBytes > 0) ? opt.RequestedBytes : AutoBudget(item, item2));
			if (num <= 0)
			{
				result.Timeline.Add("Không đủ RAM trống để test an toàn (RAM trống ≤ phần chừa cho Windows) — không chạy.");
				s.State = "Idle";
				return result;
			}
			long num2 = AlignDown(num / val, 2097152L);
			if (num2 < 16777216)
			{
				val = (int)Math.Max(1L, num / 16777216);
				num2 = AlignDown(num / val, 2097152L);
			}
			if (num2 < 4194304)
			{
				val = 1;
				num2 = AlignDown(num, 2097152L);
				if (num2 <= 0)
				{
					num2 = num;
				}
			}
			result.Timeline.Add("Ngân sách " + Gb(num) + " · " + val + " luồng × " + Gb(num2) + ".");
			bool tryLarge = opt.TryLargePages && TryEnableLockMemoryPrivilege();
			if (OperatingSystem.IsWindows())
			{
				TryRaiseWorkingSet(num2 * val);
			}
			Worker[] array = new Worker[val];
			long num3 = 0L;
			for (int num4 = 0; num4 < val; num4++)
			{
				if (opt.Cancellation.IsCancellationRequested || s.StopRequested)
				{
					for (int num5 = 0; num5 < num4; num5++)
					{
						if (array[num5] != null)
						{
							FreeWorker(array[num5]);
						}
					}
					result.State = "Cancelled";
					s.State = "Cancelled";
					result.Timeline.Add("Đã dừng khi đang cấp phát bộ nhớ.");
					return result;
				}
				Worker worker = AllocateWorker(num4, num2, tryLarge);
				if (worker == null)
				{
					if (num4 == 0)
					{
						throw new OutOfMemoryException("Không cấp phát được bộ nhớ test (" + Gb(num2) + ").");
					}
					Array.Resize(ref array, num4);
					result.Timeline.Add("Chỉ cấp phát được " + num4 + "/" + val + " vùng — tiếp tục với " + num4 + " luồng.");
					break;
				}
				worker.GlobalWordOffset = num3;
				num3 += worker.Words;
				array[num4] = worker;
			}
			s.Workers = array;
			Worker[] workers = s.Workers;
			foreach (Worker obj in workers)
			{
				if (!obj.Locked)
				{
					s.AnyLocked = false;
				}
				if (obj.Large)
				{
					s.AnyLarge = true;
				}
			}
			result.Workers = s.Workers.Length;
			result.LargePages = s.AnyLarge;
			result.Locked = s.AnyLocked;
			ref string backend = ref result.Backend;
			string text;
			if (OperatingSystem.IsWindows())
			{
				text = (s.AnyLarge ? "VirtualAlloc Large Pages 2MB" : "VirtualAlloc 4KB");
			}
			else
			{
				text = "Native (kiểm thử ngoài Windows)";
			}
			backend = text;
			result.TestedBytes = num3 * 8;
			long num7 = 0L;
			TestId[] tests = s.Tests;
			foreach (TestId t in tests)
			{
				num7 += SweepsOf(t);
			}
			s.BytesPerCycle = num7 * result.TestedBytes;
			result.Timeline.Add("Backend: " + result.Backend + (result.Locked ? " · đã khóa trong RAM" : " · KHÔNG khóa được (có thể bị đẩy ra pagefile)") + (result.NonTemporal ? " · ghi kiểu non-temporal" : "") + ".");
			s.Barrier = new Barrier(s.Workers.Length);
			s.State = "Running";
			s.Clock.Restart();
			Exception workerEx = null;
			StartAndJoinWorkers(s.Workers.Length, s.Barrier, () =>
			{
				s.StopRequested = true;
			}, (int i) =>
			{
				Worker w = s.Workers[i];
				return new Thread(() =>
				{
					try
					{
						WorkerLoop(s, w);
					}
					catch (Exception ex2)
					{
						workerEx = workerEx ?? ex2;
						s.StopRequested = true;
					}
				}, 262144)
				{
					IsBackground = true,
					Name = "RamTurbo-" + i,
					Priority = ThreadPriority.Normal
				};
			});
			result.ElapsedSeconds = s.Clock.Elapsed.TotalSeconds;
			result.CompletedCycles = s.Completed;
			result.Errors = Interlocked.Read(in s.ErrorCount);
			lock (s.ErrLock)
			{
				result.ErrorList = new List<ErrorEntry>(s.Errors);
				result.DroppedErrors = s.Dropped;
			}
			result.AvgThroughputGBs = ((result.ElapsedSeconds > 0.0) ? ((double)Interlocked.Read(in s.ProcessedBytes) / result.ElapsedSeconds / 1000000000.0) : 0.0);
			foreach (ErrorEntry error in result.ErrorList)
			{
				ulong xor = error.Xor;
				for (int num8 = 0; num8 < 64; num8++)
				{
					if (((xor >> num8) & 1) != 0L)
					{
						result.ErrorsByBit[num8] = (result.ErrorsByBit.TryGetValue(num8, out var value) ? value : 0) + 1;
					}
				}
				result.ErrorsByWorker[error.Worker] = (result.ErrorsByWorker.TryGetValue(error.Worker, out var value2) ? value2 : 0) + 1;
				string key = TestName(error.Test);
				result.ErrorsByTest[key] = (result.ErrorsByTest.TryGetValue(key, out var value3) ? value3 : 0) + 1;
			}
			if (workerEx != null)
			{
				result.State = "Failed";
				result.FailureReason = workerEx.Message;
				s.State = "Failed";
			}
			else if (result.Errors > 0)
			{
				result.State = "Errors";
				s.State = "Finished";
			}
			else if (opt.Cancellation.IsCancellationRequested || (s.StopRequested && result.CompletedCycles < Math.Max(1, opt.MinCycles)))
			{
				result.State = "Cancelled";
				s.State = "Cancelled";
			}
			else
			{
				result.State = "NoErrors";
				s.State = "Finished";
			}
			result.Timeline.Add("Kết thúc: " + ((result.State == "NoErrors") ? "Không lỗi" : ((result.State == "Errors") ? "Có lỗi" : ((result.State == "Cancelled") ? "Đã dừng" : ((result.State == "Failed") ? "Lỗi chạy" : result.State)))) + " · " + result.CompletedCycles + " chu kỳ · " + result.Errors + " lỗi · " + result.ElapsedSeconds.ToString("0") + " s · TB " + result.AvgThroughputGBs.ToString("0.0") + " GB/s.");
		}
		catch (Exception ex)
		{
			result.State = "Failed";
			result.FailureReason = ex.Message;
			s.State = "Failed";
			result.Timeline.Add("Lỗi thực thi: " + ex.Message);
		}
		finally
		{
			if (s.Workers != null)
			{
				Worker[] workers = s.Workers;
				foreach (Worker worker2 in workers)
				{
					if (worker2 != null)
					{
						FreeWorker(worker2);
					}
				}
			}
			s.Workers = s.Workers ?? new Worker[0];
		}
		return result;
	}

	internal static void StartAndJoinWorkers(int count, Barrier barrier, Action stop, Func<int, Thread> create)
	{
		Thread[] array = new Thread[count];
		int num = 0;
		try
		{
			for (int i = 0; i < count; i++)
			{
				array[i] = create(i);
				array[i].Start();
				num++;
			}
		}
		catch
		{
			stop();
			barrier.RemoveParticipants(count - num);
			throw;
		}
		finally
		{
			for (int j = 0; j < num; j++)
			{
				array[j].Join();
			}
		}
	}

	private static void WorkerLoop(Session s, Worker w)
	{
		Options opt = s.Opt;
		try
		{
			if (opt.PinThreads)
			{
				PinCurrentThread(w.Index);
			}
			int num = 0;
			do
			{
				num++;
				if (w.Index == 0)
				{
					s.Cycle = num;
					Interlocked.Exchange(ref s.CycleStartProcessed, Interlocked.Read(in s.ProcessedBytes));
				}
				for (int i = 0; i < s.Tests.Length; i++)
				{
					s.Barrier.SignalAndWait();
					if (w.Index == 0)
					{
						s.TestIdx = i;
					}
					if (ShouldStop(s))
					{
						return;
					}
					TestId t = s.Tests[i];
					Interlocked.Exchange(ref w.Done, 0L);
					Interlocked.Exchange(ref w.Total, w.Words * SweepsOf(t));
					RunTest(s, w, t, num);
					if (ShouldStop(s))
					{
						return;
					}
				}
				s.Barrier.SignalAndWait();
				if (w.Index == 0)
				{
					s.Completed = num;
					bool flag = opt.TimeBudgetSeconds > 0 && s.Clock.Elapsed.TotalSeconds >= (double)opt.TimeBudgetSeconds;
					bool flag2 = num >= Math.Max(1, opt.MinCycles);
					bool flag3 = opt.MaxCycles > 0 && num >= opt.MaxCycles;
					bool flag4 = opt.TimeBudgetSeconds <= 0 && opt.MaxCycles <= 0 && opt.MinCycles <= 0;
					s.ExitNow = flag3 || ((!flag4 & flag2) && ((opt.TimeBudgetSeconds > 0) ? flag : (opt.MaxCycles <= 0)));
				}
				s.Barrier.SignalAndWait();
			}
			while (!s.ExitNow && !ShouldStop(s));
		}
		finally
		{
			try
			{
				s.Barrier.RemoveParticipant();
			}
			catch
			{
			}
		}
	}

	private static bool ShouldStop(Session s)
	{
		if (!s.StopRequested && !s.Opt.Cancellation.IsCancellationRequested)
		{
			if (s.Opt.StopOnFirstError)
			{
				return Interlocked.Read(in s.ErrorCount) > 0;
			}
			return false;
		}
		return true;
	}

	private static bool Tick(Session s, Worker w, long wordsDone)
	{
		Interlocked.Add(ref w.Done, wordsDone);
		Interlocked.Add(ref s.ProcessedBytes, wordsDone * 8);
		ManualResetEventSlim pause = s.Opt.Pause;
		if (pause != null && !pause.IsSet)
		{
			if (w.Index == 0)
			{
				s.State = "Paused";
			}
			while (!pause.IsSet && !ShouldStop(s))
			{
				pause.Wait(100);
			}
			if (w.Index == 0)
			{
				s.State = "Running";
			}
		}
		return ShouldStop(s);
	}

	private static void Record(Session s, Worker w, TestId t, string phase, int cycle, long localWord, ulong exp, ulong act)
	{
		w.HasError = true;
		Interlocked.Increment(ref s.ErrorCount);
		lock (s.ErrLock)
		{
			if (s.Errors.Count >= 1000)
			{
				s.Dropped++;
				return;
			}
			s.Errors.Add(new ErrorEntry
			{
				Test = t,
				Phase = phase,
				Cycle = cycle,
				Worker = w.Index,
				ByteOffset = (w.GlobalWordOffset + localWord) * 8,
				Expected = exp,
				Actual = act
			});
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private unsafe static ulong Read(Session s, Worker w, long i)
	{
		ulong num = w.Base[i];
		return s.Opt.FaultInjector?.Invoke(w.Index, w.GlobalWordOffset + i, num) ?? num;
	}

	private static void RunTest(Session s, Worker w, TestId t, int cycle)
	{
		ulong num = s.Opt.Seed ^ (ulong)((uint)cycle * -7046029254386353131L);
		switch (t)
		{
		case TestId.OwnAddress:
		{
			AddrPat pat3 = new AddrPat
			{
				Base = w.GlobalWordOffset,
				Key = num
			};
			Fill(s, w, pat3);
			if (!Verify(s, w, t, "địa chỉ", cycle, pat3))
			{
				pat3.Inv = true;
				Fill(s, w, pat3);
				Verify(s, w, t, "địa chỉ đảo", cycle, pat3);
			}
			break;
		}
		case TestId.MovingInvWalk8:
		{
			for (int i = 0; i < 4; i++)
			{
				byte b = (byte)(1 << (i + cycle) % 8);
				ulong pat5 = (ulong)(72340172838076673L * b);
				if (MovingInversion(s, w, t, cycle, pat5, "mẫu 0x" + b.ToString("X2")))
				{
					break;
				}
			}
			break;
		}
		case TestId.MovingInvRandom:
		{
			ulong pat4 = SplitMix(num ^ 0xA5A5A5A5u);
			MovingInversion(s, w, t, cycle, pat4, "mẫu ngẫu nhiên");
			break;
		}
		case TestId.WalkingBits:
		{
			WalkPat pat2 = new WalkPat
			{
				Sh = cycle
			};
			Fill(s, w, pat2);
			if (!Verify(s, w, t, "walking 1", cycle, pat2))
			{
				pat2.Inv = true;
				Fill(s, w, pat2);
				Verify(s, w, t, "walking 0", cycle, pat2);
			}
			break;
		}
		case TestId.RandomSeq:
			if (!RandomFill(s, w, num, complement: false) && !RandomVerify(s, w, t, cycle, num, complement: false, "ngẫu nhiên") && !RandomFill(s, w, num, complement: true))
			{
				RandomVerify(s, w, t, cycle, num, complement: true, "ngẫu nhiên đảo bù");
			}
			break;
		case TestId.BlockMove:
			BlockMove(s, w, t, cycle, num);
			break;
		case TestId.Checker:
		{
			CheckerPat pat = default;
			Fill(s, w, pat);
			if (!Verify(s, w, t, "bàn cờ", cycle, pat))
			{
				pat.Inv = true;
				Fill(s, w, pat);
				Verify(s, w, t, "bàn cờ đảo", cycle, pat);
			}
			break;
		}
		case TestId.RandomAccess:
			RandomAccess(s, w, t, cycle, num);
			break;
		case TestId.Modulo20:
			Modulo20(s, w, t, cycle, num);
			break;
		case TestId.BitFade:
			BitFade(s, w, t, cycle, num);
			break;
		}
	}

	private unsafe static void Fill<T>(Session s, Worker w, T pat) where T : struct, IPat
	{
		ulong* ptr = w.Base;
		bool nonTemporal = s.NonTemporal;
		for (long num = 0L; num < w.Words; num += 131072)
		{
			long num2 = Math.Min(w.Words, num + 131072);
			if (nonTemporal)
			{
				for (long num3 = num; num3 < num2; num3++)
				{
					Sse2.X64.StoreNonTemporal((long*)(ptr + num3), (long)pat.At(num3));
				}
			}
			else
			{
				for (long num4 = num; num4 < num2; num4++)
				{
					ptr[num4] = pat.At(num4);
				}
			}
			if (Tick(s, w, num2 - num))
			{
				break;
			}
		}
		if (nonTemporal)
		{
			Sse.StoreFence();
		}
	}

	private unsafe static bool Verify<T>(Session s, Worker w, TestId t, string phase, int cycle, T pat) where T : struct, IPat
	{
		ulong* ptr = w.Base;
		bool flag = s.Opt.FaultInjector != null;
		for (long num = 0L; num < w.Words; num += 131072)
		{
			long num2 = Math.Min(w.Words, num + 131072);
			if (!flag)
			{
				for (long num3 = num; num3 < num2; num3++)
				{
					ulong num4 = pat.At(num3);
					ulong num5 = ptr[num3];
					if (num5 != num4)
					{
						Record(s, w, t, phase, cycle, num3, num4, num5);
					}
				}
			}
			else
			{
				for (long num6 = num; num6 < num2; num6++)
				{
					ulong num7 = pat.At(num6);
					ulong num8 = Read(s, w, num6);
					if (num8 != num7)
					{
						Record(s, w, t, phase, cycle, num6, num7, num8);
					}
				}
			}
			if (Tick(s, w, num2 - num))
			{
				return true;
			}
		}
		return false;
	}

	private unsafe static bool MovingInversion(Session s, Worker w, TestId t, int cycle, ulong pat, string phase)
	{
		ulong* ptr = w.Base;
		long words = w.Words;
		ulong num = ~pat;
		bool flag = Avx2.IsSupported && ((ulong)ptr & 0x1FuL) == 0L && s.Opt.FaultInjector == null;
		if (flag && s.NonTemporal)
		{
			Vector256<ulong> source = Vector256.Create(pat);
			for (long num2 = 0L; num2 < words; num2 += 131072)
			{
				long num3 = Math.Min(words, num2 + 131072);
				long num4;
				for (num4 = num2; num4 + 4 <= num3; num4 += 4)
				{
					Avx.StoreAlignedNonTemporal(ptr + num4, source);
				}
				for (; num4 < num3; num4++)
				{
					ptr[num4] = pat;
				}
				if (Tick(s, w, num3 - num2))
				{
					return true;
				}
			}
			Sse.StoreFence();
		}
		else
		{
			Fill(s, w, new ConstPat
			{
				V = pat
			});
		}
		if (flag)
		{
			Vector256<ulong> vector = Vector256.Create(pat);
			Vector256<ulong> vector2 = Vector256.Create(num);
			for (long num5 = 0L; num5 < words; num5 += 131072)
			{
				long num6 = Math.Min(words, num5 + 131072);
				long num7;
				for (num7 = num5; num7 + 4 <= num6; num7 += 4)
				{
					if (!Avx.LoadAlignedVector256(ptr + num7).Equals(vector))
					{
						for (int i = 0; i < 4; i++)
						{
							if (ptr[num7 + i] != pat)
							{
								Record(s, w, t, phase + " ⇑", cycle, num7 + i, pat, ptr[num7 + i]);
							}
						}
					}
					Avx.StoreAligned(ptr + num7, vector2);
				}
				for (; num7 < num6; num7++)
				{
					ulong num8 = ptr[num7];
					if (num8 != pat)
					{
						Record(s, w, t, phase + " ⇑", cycle, num7, pat, num8);
					}
					ptr[num7] = num;
				}
				if (Tick(s, w, num6 - num5))
				{
					return true;
				}
			}
			for (long num9 = words; num9 > 0; num9 -= 131072)
			{
				long num10 = Math.Max(0L, num9 - 131072);
				long num11 = num9;
				while (num11 > num10 && (num11 & 3) != 0L)
				{
					num11--;
					ulong num12 = ptr[num11];
					if (num12 != num)
					{
						Record(s, w, t, phase + " ⇓", cycle, num11, num, num12);
					}
					ptr[num11] = pat;
				}
				while (num11 - 4 >= num10)
				{
					if (!Avx.LoadAlignedVector256(ptr + num11 - 4).Equals(vector2))
					{
						for (int j = 0; j < 4; j++)
						{
							if (ptr[num11 - 4 + j] != num)
							{
								Record(s, w, t, phase + " ⇓", cycle, num11 - 4 + j, num, ptr[num11 - 4 + j]);
							}
						}
					}
					Avx.StoreAligned(ptr + num11 - 4, vector);
					num11 -= 4;
				}
				while (num11 > num10)
				{
					num11--;
					ulong num13 = ptr[num11];
					if (num13 != num)
					{
						Record(s, w, t, phase + " ⇓", cycle, num11, num, num13);
					}
					ptr[num11] = pat;
				}
				if (Tick(s, w, num9 - num10))
				{
					return true;
				}
			}
		}
		else
		{
			for (long num14 = 0L; num14 < words; num14 += 131072)
			{
				long num15 = Math.Min(words, num14 + 131072);
				for (long num16 = num14; num16 < num15; num16++)
				{
					ulong num17 = Read(s, w, num16);
					if (num17 != pat)
					{
						Record(s, w, t, phase + " ⇑", cycle, num16, pat, num17);
					}
					ptr[num16] = num;
				}
				if (Tick(s, w, num15 - num14))
				{
					return true;
				}
			}
			for (long num18 = words; num18 > 0; num18 -= 131072)
			{
				long num19 = Math.Max(0L, num18 - 131072);
				for (long num20 = num18 - 1; num20 >= num19; num20--)
				{
					ulong num21 = Read(s, w, num20);
					if (num21 != num)
					{
						Record(s, w, t, phase + " ⇓", cycle, num20, num, num21);
					}
					ptr[num20] = pat;
				}
				if (Tick(s, w, num18 - num19))
				{
					return true;
				}
			}
		}
		return false;
	}

	private unsafe static bool RandomFill(Session s, Worker w, ulong seed, bool complement)
	{
		ulong* ptr = w.Base;
		bool nonTemporal = s.NonTemporal;
		for (long num = 0L; num < w.Words; num += 131072)
		{
			long num2 = Math.Min(w.Words, num + 131072);
			for (long num3 = num; num3 < num2; num3 += 512)
			{
				ulong num4 = SplitMix(seed ^ (ulong)((w.GlobalWordOffset + num3) / 512));
				long num5 = Math.Min(num2, num3 + 512);
				for (long num6 = num3; num6 < num5; num6++)
				{
					num4 ^= num4 >> 12;
					num4 ^= num4 << 25;
					num4 ^= num4 >> 27;
					ulong num7 = num4 * 2685821657736338717L;
					if (complement)
					{
						num7 = ~num7;
					}
					if (nonTemporal)
					{
						Sse2.X64.StoreNonTemporal((long*)(ptr + num6), (long)num7);
					}
					else
					{
						ptr[num6] = num7;
					}
				}
			}
			if (Tick(s, w, num2 - num))
			{
				if (nonTemporal)
				{
					Sse.StoreFence();
				}
				return true;
			}
		}
		if (nonTemporal)
		{
			Sse.StoreFence();
		}
		return false;
	}

	private static bool RandomVerify(Session s, Worker w, TestId t, int cycle, ulong seed, bool complement, string phase)
	{
		for (long num = 0L; num < w.Words; num += 131072)
		{
			long num2 = Math.Min(w.Words, num + 131072);
			for (long num3 = num; num3 < num2; num3 += 512)
			{
				ulong num4 = SplitMix(seed ^ (ulong)((w.GlobalWordOffset + num3) / 512));
				long num5 = Math.Min(num2, num3 + 512);
				for (long num6 = num3; num6 < num5; num6++)
				{
					num4 ^= num4 >> 12;
					num4 ^= num4 << 25;
					num4 ^= num4 >> 27;
					ulong num7 = num4 * 2685821657736338717L;
					if (complement)
					{
						num7 = ~num7;
					}
					ulong num8 = Read(s, w, num6);
					if (num8 != num7)
					{
						Record(s, w, t, phase, cycle, num6, num7, num8);
					}
				}
			}
			if (Tick(s, w, num2 - num))
			{
				return true;
			}
		}
		return false;
	}

	private unsafe static void BlockMove(Session s, Worker w, TestId t, int cycle, ulong seed)
	{
		ulong* ptr = w.Base;
		long num = AlignDown(w.Words / 2, 4L);
		if (num < 1024)
		{
			RandomFill(s, w, seed, complement: false);
			RandomVerify(s, w, t, cycle, seed, complement: false, "khối nhỏ");
			return;
		}
		ulong key = 0x123456789ABCDEFL ^ seed;
		Fill(s, w, new MovePat
		{
			Key = key,
			Half = num,
			First = true
		});
		bool flag = Avx2.IsSupported && ((ulong)ptr & 0x1FuL) == 0L && s.NonTemporal;
		for (long num2 = 0L; num2 < num; num2 += 524288)
		{
			long num3 = Math.Min(524288L, num - num2);
			if (flag)
			{
				long num4;
				for (num4 = 0L; num4 + 4 <= num3; num4 += 4)
				{
					Avx.StoreAlignedNonTemporal(ptr + num + num2 + num4, Avx.LoadAlignedVector256(ptr + num2 + num4));
				}
				for (; num4 < num3; num4++)
				{
					ptr[num + num2 + num4] = ptr[num2 + num4];
				}
			}
			else
			{
				Buffer.MemoryCopy(ptr + num2, ptr + num + num2, num3 * 8, num3 * 8);
			}
			if (Tick(s, w, num3))
			{
				if (flag)
				{
					Sse.StoreFence();
				}
				return;
			}
		}
		if (flag)
		{
			Sse.StoreFence();
		}
		if (Verify(s, w, t, "copy ⇒ nửa sau", cycle, new MovePat
		{
			Key = key,
			Half = num,
			First = true,
			Second = true
		}))
		{
			return;
		}
		Fill(s, w, new MovePat
		{
			Key = key,
			Half = num,
			Second = true
		});
		for (long num5 = 0L; num5 < num; num5 += 524288)
		{
			long num6 = Math.Min(524288L, num - num5);
			Buffer.MemoryCopy(ptr + num + num5, ptr + num5, num6 * 8, num6 * 8);
			if (Tick(s, w, num6))
			{
				return;
			}
		}
		Verify(s, w, t, "copy ⇐ nửa đầu", cycle, new MovePat
		{
			Key = key,
			Half = num,
			First = true,
			Second = true
		});
	}

	private unsafe static void RandomAccess(Session s, Worker w, TestId t, int cycle, ulong seed)
	{
		ulong* ptr = w.Base;
		long num = w.Words / 512;
		if (num < 4)
		{
			RandomFill(s, w, seed, complement: false);
			RandomVerify(s, w, t, cycle, seed, complement: false, "ngẫu nhiên");
			return;
		}
		long num2 = FindCoprime(num, (long)((SplitMix(seed) % (ulong)num) | 1));
		long num3 = (long)(SplitMix(seed ^ 7) % (ulong)num);
		HashPat pat = new HashPat
		{
			Base = w.GlobalWordOffset,
			Seed = seed
		};
		long num4 = 0L;
		for (long num5 = 0L; num5 < num; num5++)
		{
			long num6 = (long)(((UInt128)(ulong)num2 * (UInt128)(ulong)num5 + (ulong)num3) % (ulong)num) * 512;
			for (long num7 = num6; num7 < num6 + 512; num7++)
			{
				ptr[num7] = pat.At(num7);
			}
			num4 += 512;
			if (num4 >= 131072)
			{
				if (Tick(s, w, num4))
				{
					return;
				}
				num4 = 0L;
			}
		}
		for (long num8 = num * 512; num8 < w.Words; num8++)
		{
			ptr[num8] = pat.At(num8);
		}
		if (Tick(s, w, num4 + (w.Words - num * 512)))
		{
			return;
		}
		num4 = 0L;
		for (long num9 = num - 1; num9 >= 0; num9--)
		{
			long num10 = (long)(((UInt128)(ulong)num2 * (UInt128)(ulong)num9 + (ulong)num3 + (ulong)(num / 2)) % (ulong)num) * 512;
			for (long num11 = num10; num11 < num10 + 512; num11++)
			{
				ulong num12 = pat.At(num11);
				ulong num13 = Read(s, w, num11);
				if (num13 != num12)
				{
					Record(s, w, t, "đọc ngẫu nhiên", cycle, num11, num12, num13);
				}
				ptr[num11] = ~num12;
			}
			num4 += 512;
			if (num4 >= 131072)
			{
				if (Tick(s, w, num4))
				{
					return;
				}
				num4 = 0L;
			}
		}
		for (long num14 = num * 512; num14 < w.Words; num14++)
		{
			ptr[num14] = ~pat.At(num14);
		}
		if (!Tick(s, w, num4))
		{
			pat.Inv = true;
			Verify(s, w, t, "xác nhận đảo", cycle, pat);
		}
	}

	private static void Modulo20(Session s, Worker w, TestId t, int cycle, ulong seed)
	{
		ulong num = SplitMix(seed ^ 0x20);
		ulong p = ~num;
		for (int i = 0; i < 4; i++)
		{
			int off = (i * 5 + cycle) % 20;
			Mod20Pat pat = new Mod20Pat
			{
				Off = off,
				P1 = num,
				P2 = p
			};
			Fill(s, w, pat);
			if (Verify(s, w, t, "offset " + off, cycle, pat))
			{
				break;
			}
		}
	}

	private static void BitFade(Session s, Worker w, TestId t, int cycle, ulong seed)
	{
		int num = Math.Max(1, s.Opt.BitFadeSeconds);
		for (int i = 0; i < 2; i++)
		{
			ulong v = (ulong)((i == 0) ? 0 : (-1));
			Fill(s, w, new ConstPat
			{
				V = v
			});
			Stopwatch stopwatch = Stopwatch.StartNew();
			while (stopwatch.Elapsed.TotalSeconds < (double)num)
			{
				if (ShouldStop(s))
				{
					return;
				}
				Thread.Sleep(100);
				ManualResetEventSlim pause = s.Opt.Pause;
				if (pause != null && !pause.IsSet)
				{
					pause.Wait(100);
				}
			}
			if (Verify(s, w, t, ((i == 0) ? "giữ 0x00 " : "giữ 0xFF ") + num + "s", cycle, new ConstPat
			{
				V = v
			}))
			{
				break;
			}
		}
	}

	private static ulong SplitMix(ulong z)
	{
		z += 11400714819323198485uL;
		z = (z ^ (z >> 30)) * 13787848793156543929uL;
		z = (z ^ (z >> 27)) * 10723151780598845931uL;
		return z ^ (z >> 31);
	}

	private static ulong RotL(ulong x, int r)
	{
		return (x << r) | (x >> ((64 - r) & 0x3F));
	}

	private static long AlignDown(long v, long a)
	{
		return v / a * a;
	}

	private static int PopCount(ulong x)
	{
		return BitOperations.PopCount(x);
	}

	private static long Gcd(long a, long b)
	{
		while (b != 0L)
		{
			long num = a % b;
			a = b;
			b = num;
		}
		return Math.Abs(a);
	}

	private static long FindCoprime(long n, long start)
	{
		if (n <= 1)
		{
			return 1L;
		}
		long num = Math.Max(1L, start % n);
		int num2 = 0;
		while (num2 < 1000)
		{
			if (num > 0 && Gcd(num, n) == 1)
			{
				return num;
			}
			num2++;
			num = (num + 2) % n;
		}
		return 1L;
	}

	private static string Gb(long b)
	{
		return ((double)b / 1073741824.0).ToString("0.00") + " GB";
	}

	public static long AutoBudget(long installed, long available)
	{
		long num = Math.Max(536870912L, (long)((double)available * 0.03));
		long num2 = available - num;
		if (num2 >= 67108864)
		{
			return num2;
		}
		return 0L;
	}

	private unsafe static Worker AllocateWorker(int index, long bytes, bool tryLarge)
	{
		Worker worker = new Worker
		{
			Index = index
		};
		if (OperatingSystem.IsWindows())
		{
			nint num = IntPtr.Zero;
			if (tryLarge)
			{
				long largePageMinimum = GetLargePageMinimum();
				if (largePageMinimum > 0)
				{
					long num2 = (bytes + largePageMinimum - 1) / largePageMinimum * largePageMinimum;
					num = VirtualAlloc(IntPtr.Zero, (nuint)num2, 536883200u, 4u);
					if (num != IntPtr.Zero)
					{
						worker.Large = true;
						worker.Locked = true;
						worker.AllocBytes = num2;
					}
				}
			}
			if (num == IntPtr.Zero)
			{
				num = VirtualAlloc(IntPtr.Zero, (nuint)bytes, 12288u, 4u);
				if (num == IntPtr.Zero)
				{
					return null;
				}
				worker.AllocBytes = bytes;
				try
				{
					worker.Locked = VirtualLock(num, (nuint)bytes);
				}
				catch
				{
					worker.Locked = false;
				}
			}
			worker.Alloc = num;
			worker.Base = (ulong*)num;
			worker.Words = bytes / 8;
			for (long num3 = 0L; num3 < bytes; num3 += 4096)
			{
				*(sbyte*)(num + (nint)num3) = 0;
			}
			return worker;
		}
		try
		{
			void* ptr = NativeMemory.AlignedAlloc((nuint)bytes, 2097152u);
			if (ptr == null)
			{
				return null;
			}
			worker.Base = (ulong*)ptr;
			worker.Words = bytes / 8;
			worker.Managed = false;
			worker.AllocBytes = bytes;
			worker.Alloc = (nint)ptr;
			worker.Locked = false;
			return worker;
		}
		catch (OutOfMemoryException)
		{
			return null;
		}
	}

	private unsafe static void FreeWorker(Worker w)
	{
		try
		{
			if (w.Alloc == IntPtr.Zero)
			{
				return;
			}
			if (OperatingSystem.IsWindows())
			{
				if (w.Locked && !w.Large)
				{
					try
					{
						VirtualUnlock(w.Alloc, (nuint)w.AllocBytes);
					}
					catch
					{
					}
				}
				VirtualFree(w.Alloc, UIntPtr.Zero, 32768u);
			}
			else
			{
				NativeMemory.AlignedFree((void*)w.Alloc);
			}
		}
		catch
		{
		}
		finally
		{
			w.Alloc = IntPtr.Zero;
			w.Base = null;
		}
	}

	private static void PinCurrentThread(int index)
	{
		if (!OperatingSystem.IsWindows())
		{
			return;
		}
		try
		{
			int processorCount = Environment.ProcessorCount;
			if (processorCount <= 64)
			{
				Thread.BeginThreadAffinity();
				SetThreadAffinityMask(GetCurrentThread(), (nuint)(1L << index % processorCount));
			}
		}
		catch
		{
		}
	}

	private static void TryRaiseWorkingSet(long total)
	{
		try
		{
			nint currentProcess = GetCurrentProcess();
			long num = total + 167772160;
			long num2 = total + 671088640;
			SetProcessWorkingSetSizeEx(currentProcess, (nuint)num, (nuint)num2, 10u);
		}
		catch
		{
		}
	}

	private static bool TryEnableLockMemoryPrivilege()
	{
		if (!OperatingSystem.IsWindows())
		{
			return false;
		}
		nint tok = IntPtr.Zero;
		try
		{
			if (!OpenProcessToken(GetCurrentProcess(), 40u, out tok))
			{
				return false;
			}
			if (!LookupPrivilegeValue(null, "SeLockMemoryPrivilege", out var luid))
			{
				return false;
			}
			TOKEN_PRIVILEGES n = new TOKEN_PRIVILEGES
			{
				PrivilegeCount = 1u,
				Luid = luid,
				Attributes = 2u
			};
			if (!AdjustTokenPrivileges(tok, disableAll: false, ref n, 0u, IntPtr.Zero, IntPtr.Zero))
			{
				return false;
			}
			return Marshal.GetLastWin32Error() == 0;
		}
		catch
		{
			return false;
		}
		finally
		{
			if (tok != IntPtr.Zero)
			{
				CloseHandle(tok);
			}
		}
	}

	private static long GetLargePageMinimum()
	{
		try
		{
			return (long)GetLargePageMinimumNative();
		}
		catch
		{
			return 0L;
		}
	}

	public static (long Installed, long Available) GetSystemMemory()
	{
		try
		{
			if (OperatingSystem.IsWindows())
			{
				MEMORYSTATUSEX mEMORYSTATUSEX = new MEMORYSTATUSEX();
				if (GlobalMemoryStatusEx(mEMORYSTATUSEX))
				{
					return (Installed: (long)mEMORYSTATUSEX.ullTotalPhys, Available: (long)mEMORYSTATUSEX.ullAvailPhys);
				}
			}
			else if (File.Exists("/proc/meminfo"))
			{
				long item = 0L;
				long item2 = 0L;
				string[] array = File.ReadAllLines("/proc/meminfo");
				for (int i = 0; i < array.Length; i++)
				{
					string[] array2 = array[i].Split(new char[2] { ' ', ':' }, StringSplitOptions.RemoveEmptyEntries);
					if (array2.Length >= 2 && long.TryParse(array2[1], out var result))
					{
						if (array2[0] == "MemTotal")
						{
							item = result * 1024;
						}
						if (array2[0] == "MemAvailable")
						{
							item2 = result * 1024;
						}
					}
				}
				return (Installed: item, Available: item2);
			}
		}
		catch
		{
		}
		return (Installed: 0L, Available: 0L);
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern nint VirtualAlloc(nint a, nuint size, uint type, uint protect);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool VirtualFree(nint a, nuint size, uint type);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool VirtualLock(nint a, nuint size);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool VirtualUnlock(nint a, nuint size);

	[DllImport("kernel32.dll", EntryPoint = "GetLargePageMinimum")]
	private static extern nuint GetLargePageMinimumNative();

	[DllImport("kernel32.dll")]
	private static extern nint GetCurrentThread();

	[DllImport("kernel32.dll")]
	private static extern nint GetCurrentProcess();

	[DllImport("kernel32.dll")]
	private static extern nuint SetThreadAffinityMask(nint h, nuint mask);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetProcessWorkingSetSizeEx(nint h, nuint min, nuint max, uint flags);

	[DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
	private static extern bool GlobalMemoryStatusEx([In][Out] MEMORYSTATUSEX b);

	[DllImport("kernel32.dll")]
	private static extern bool CloseHandle(nint h);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool OpenProcessToken(nint p, uint access, out nint tok);

	[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool LookupPrivilegeValue(string sys, string name, out long luid);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool AdjustTokenPrivileges(nint tok, bool disableAll, ref TOKEN_PRIVILEGES n, uint len, nint prev, nint retLen);
}
