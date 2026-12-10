using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace SysInfoWpf.Services;

public static class StressEngine
{
	private struct PowerThrottlingState
	{
		public uint Version;

		public uint ControlMask;

		public uint StateMask;
	}

	public sealed class MemPlan
	{
		public long TotalBytes;

		public long AvailBytes;

		public long BudgetBytes;

		public long ReserveBytes;

		public int TargetPercent;

		public string Note = "";

		public int BudgetMB => (int)(BudgetBytes >> 20);
	}

	private static volatile bool _run;

	private static CancellationTokenSource _cts;

	private const int StopDeadlineMs = 2500;

	private static readonly List<Thread> Threads = new List<Thread>();

	private static readonly object Gate = new object();

	private static long _stopSeq;

	private static int _active;

	public static ulong SinkI;

	public static double SinkD;

	private const int ProcessPowerThrottling = 4;

	private const int ThreadPowerThrottling = 3;

	private const uint PROCESS_POWER_THROTTLING_EXECUTION_SPEED = 1u;

	private const uint THREAD_POWER_THROTTLING_EXECUTION_SPEED = 1u;

	private const int ChunkBytes = 33554432;

	private const int SliceBytes = 1048576;

	private const int NPatterns = 6;

	private static bool _memOn;

	private static long _memAlloc;

	private static long _memTested;

	private static long _memPasses;

	private static long _memErrors;

	private static long _memTargetBytes;

	private static long _memReserveBytes;

	private static int _memWorkersLive;

	private static string _memFirstError;

	private static long _lastTested;

	private static long _lastTick;

	public static volatile string MemPhase = "Chưa chạy";

	private const FileOptions NoBuffering = (FileOptions)536870912;

	private const long DiskFileBytes = 268435456L;

	public static long StopSeq => Interlocked.Read(in _stopSeq);

	public static bool IsRunning => _run;

	public static int ActiveThreads => Volatile.Read(in _active);

	public static string ThrottleNote { get; private set; } = "";

	public static long MemAllocatedMB => Interlocked.Read(in _memAlloc) >> 20;

	public static long MemTargetMB => Interlocked.Read(in _memTargetBytes) >> 20;

	public static long MemPasses => Interlocked.Read(in _memPasses);

	public static long MemErrors => Interlocked.Read(in _memErrors);

	public static string MemFirstError => _memFirstError;

	public static bool MemActive => _memOn;

	public static string DiskFilePath => Path.Combine(Path.GetTempPath(), "sysinfo_stress_disk.tmp");

	private static void Spawn(ThreadStart fn, ThreadPriority pr, int stackBytes = 262144)
	{
		Thread thread = new Thread(fn, stackBytes)
		{
			IsBackground = true,
			Priority = pr
		};
		lock (Threads)
		{
			Threads.Add(thread);
		}
		thread.Start();
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetProcessInformation(nint h, int cls, ref PowerThrottlingState info, int size);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetThreadInformation(nint h, int cls, ref PowerThrottlingState info, int size);

	[DllImport("kernel32.dll")]
	private static extern nint GetCurrentProcess();

	[DllImport("kernel32.dll")]
	private static extern nint GetCurrentThread();

	[DllImport("kernel32.dll")]
	private static extern uint SetThreadIdealProcessor(nint h, uint ideal);

	private static void DisableProcessThrottling()
	{
		try
		{
			PowerThrottlingState info = new PowerThrottlingState
			{
				Version = 1u,
				ControlMask = 1u,
				StateMask = 0u
			};
			ThrottleNote = (SetProcessInformation(GetCurrentProcess(), 4, ref info, Marshal.SizeOf<PowerThrottlingState>()) ? "Đã tắt chế độ tiết kiệm năng lượng (EcoQoS) của Windows cho app trong lúc test" : "Không tắt được EcoQoS (Windows cũ - không ảnh hưởng)");
		}
		catch (Exception ex)
		{
			ThrottleNote = "";
			Diag.Silent("Stress.ProcessThrottling", ex);
		}
	}

	private static void PrepareLoadThread(int slot)
	{
		try
		{
			PowerThrottlingState info = new PowerThrottlingState
			{
				Version = 1u,
				ControlMask = 1u,
				StateMask = 0u
			};
			SetThreadInformation(GetCurrentThread(), 3, ref info, Marshal.SizeOf<PowerThrottlingState>());
			int processorCount = Environment.ProcessorCount;
			if (processorCount > 1 && processorCount <= 64)
			{
				SetThreadIdealProcessor(GetCurrentThread(), (uint)(slot % processorCount));
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Stress.ThreadPrep", ex);
		}
	}

	public static bool StartIfNotStoppedSince(StressOptions o, long stopSeq)
	{
		lock (Gate)
		{
			if (Interlocked.Read(in _stopSeq) != stopSeq)
			{
				return false;
			}
			StartCore(o);
			return true;
		}
	}

	public static void Start(StressOptions o)
	{
		lock (Gate)
		{
			StartCore(o);
		}
	}

	private static void StartCore(StressOptions o)
	{
		StopCore();
		DisableProcessThrottling();
		_cts = new CancellationTokenSource();
		CancellationToken ct = _cts.Token;
		_run = true;
		int num = Math.Max(1, o.Threads);
		ThreadPriority pr = (o.LowPriority ? ThreadPriority.BelowNormal : ThreadPriority.Normal);
		if (o.Cpu || o.Fpu)
		{
			for (int i = 0; i < num; i++)
			{
				bool num2 = o.Fpu && (!o.Cpu || i % 2 == 1);
				int slot = i;
				Spawn(num2 ? ((ThreadStart)(() =>
				{
					PrepareLoadThread(slot);
					FpuLoop(ct);
				})) : ((ThreadStart)(() =>
				{
					PrepareLoadThread(slot);
					IntLoop(ct);
				})), pr);
			}
		}
		if (o.Cache)
		{
			int num3 = Math.Min(4, Math.Max(1, num / 4));
			for (int num4 = 0; num4 < num3; num4++)
			{
				int slot2 = num4;
				Spawn(() =>
				{
					PrepareLoadThread(slot2);
					CacheLoop(ct);
				}, pr);
			}
		}
		if (o.Mem)
		{
			StartMem(o, pr);
		}
		if (o.Disk && !string.IsNullOrEmpty(o.DiskPath))
		{
			string p = o.DiskPath;
			Spawn(() =>
			{
				PrepareLoadThread(0);
				DiskLoop(p, ct);
			}, pr);
		}
		if (o.Gpu)
		{
			Spawn(() =>
			{
				GpuStress.Run(ct);
			}, ThreadPriority.Normal, 4194304);
		}
	}

	public static bool RestartGpu()
	{
		lock (Gate)
		{
			CancellationTokenSource cts = _cts;
			if (!_run || cts == null)
			{
				return false;
			}
			CancellationToken ct = cts.Token;
			Spawn(() =>
			{
				GpuStress.Run(ct);
			}, ThreadPriority.Normal, 4194304);
			return true;
		}
	}

	public static void Stop()
	{
		lock (Gate)
		{
			Interlocked.Increment(ref _stopSeq);
			StopCore();
		}
	}

	private static void StopCore()
	{
		_run = false;
		CancellationTokenSource cts = _cts;
		_cts = null;
		try
		{
			cts?.Cancel();
		}
		catch (Exception ex)
		{
			Diag.Log("Stress", "Warn", "Hủy token lỗi: " + ex.Message, ex);
		}
		Thread[] array;
		lock (Threads)
		{
			array = Threads.ToArray();
			Threads.Clear();
		}
		long num = Stopwatch.GetTimestamp() + 2500 * Stopwatch.Frequency / 1000;
		int num2 = 0;
		Thread[] array2 = array;
		foreach (Thread thread in array2)
		{
			try
			{
				long num3 = num - Stopwatch.GetTimestamp();
				int millisecondsTimeout = (int)((num3 > 0) ? Math.Min(2500L, num3 * 1000 / Stopwatch.Frequency) : 0);
				if (!thread.Join(millisecondsTimeout))
				{
					num2++;
				}
			}
			catch (Exception ex2)
			{
				Diag.Log("Stress", "Warn", "Join thread lỗi: " + ex2.Message, ex2);
			}
		}
		if (num2 == 0)
		{
			try
			{
				cts?.Dispose();
			}
			catch (Exception ex3)
			{
				Diag.Log("Stress", "Warn", "Dispose token lỗi: " + ex3.Message, ex3);
			}
			Interlocked.Exchange(ref _active, 0);
		}
		else
		{
			Diag.Log("Stress", "Warn", $"Còn {num2} luồng chưa dừng sau {2500} ms - sẽ tự thoát ngay khi nhận token hủy");
		}
		if (_memOn)
		{
			_memOn = false;
			MemPhase = "Đã dừng";
		}
	}

	private static void IntLoop(CancellationToken ct)
	{
		Interlocked.Increment(ref _active);
		try
		{
			ulong num = 305419896uL;
			ulong num2 = 11400714819323198485uL;
			ulong num3 = 1uL;
			while (!ct.IsCancellationRequested)
			{
				for (int i = 0; i < 4000000; i++)
				{
					num = num * num2 + num3;
					num ^= num >> 13;
					num3 += num | 1;
				}
				SinkI = num + num3;
			}
		}
		finally
		{
			Interlocked.Decrement(ref _active);
		}
	}

	private static void FpuLoop(CancellationToken ct)
	{
		Interlocked.Increment(ref _active);
		try
		{
			double num = 1.0000001;
			double num2 = 0.5;
			while (!ct.IsCancellationRequested)
			{
				for (int i = 0; i < 1000000; i++)
				{
					num = Math.Sqrt(num * 1.0000003 + 1.0);
					num2 = num2 * 0.9999997 + Math.Sqrt(num + (double)(i % 97)) * 1E-09;
					num += num2;
				}
				SinkD = num + num2;
			}
		}
		finally
		{
			Interlocked.Decrement(ref _active);
		}
	}

	private static void CacheLoop(CancellationToken ct)
	{
		Interlocked.Increment(ref _active);
		try
		{
			int[] array = new int[8192];
			int[] array2 = new int[262144];
			int[] array3 = new int[4194304];
			long num = 0L;
			while (!ct.IsCancellationRequested)
			{
				for (int i = 0; i < 200; i++)
				{
					if (ct.IsCancellationRequested)
					{
						break;
					}
					for (int j = 0; j < array.Length; j++)
					{
						array[j] += j;
						num += array[j];
					}
				}
				for (int k = 0; k < 20; k++)
				{
					if (ct.IsCancellationRequested)
					{
						break;
					}
					for (int l = 0; l < array2.Length; l += 16)
					{
						array2[l] += l;
						num += array2[l];
					}
				}
				for (int m = 0; m < array3.Length; m += 16)
				{
					if (ct.IsCancellationRequested)
					{
						break;
					}
					array3[m] += m;
					num += array3[m];
				}
				SinkI = (ulong)num;
			}
		}
		finally
		{
			Interlocked.Decrement(ref _active);
		}
	}

	public static double MemThroughputGBps()
	{
		long tickCount = Environment.TickCount64;
		long num = Interlocked.Read(in _memTested);
		long num2 = tickCount - _lastTick;
		long num3 = num - _lastTested;
		_lastTick = tickCount;
		_lastTested = num;
		if (num2 > 0 && num2 <= 10000 && num3 >= 0)
		{
			return (double)num3 / 1073741824.0 / ((double)num2 / 1000.0);
		}
		return 0.0;
	}

	private static bool ReadMem(out long total, out long avail)
	{
		total = 0L;
		avail = 0L;
		try
		{
			Native.MEMORYSTATUSEX m = new Native.MEMORYSTATUSEX
			{
				dwLength = (uint)Marshal.SizeOf<Native.MEMORYSTATUSEX>()
			};
			if (!Native.GlobalMemoryStatusEx(ref m))
			{
				return false;
			}
			total = (long)m.ullTotalPhys;
			avail = (long)m.ullAvailPhys;
			return total > 0;
		}
		catch (Exception ex)
		{
			Diag.Log("Stress", "Warn", "Không đọc được RAM hệ thống: " + ex.Message, ex);
			return false;
		}
	}

	public static MemPlan PlanMem(int percent)
	{
		MemPlan memPlan = new MemPlan
		{
			TargetPercent = Math.Max(50, Math.Min(92, (percent <= 0) ? 85 : percent))
		};
		if (!ReadMem(out var total, out var avail))
		{
			memPlan.TotalBytes = 4294967296L;
			memPlan.AvailBytes = 2147483648L;
			memPlan.ReserveBytes = 536870912L;
			memPlan.BudgetBytes = 268435456L;
			memPlan.Note = "Không đọc được RAM hệ thống - dùng 256 MB";
			return memPlan;
		}
		memPlan.TotalBytes = total;
		memPlan.AvailBytes = avail;
		memPlan.ReserveBytes = Math.Max(536870912L, total / 100 * 8);
		long num = total - avail;
		long num2 = total / 100 * memPlan.TargetPercent - num;
		long num3 = avail - memPlan.ReserveBytes;
		long num4 = Math.Min(num2, num3);
		if (num4 < 268435456)
		{
			num4 = Math.Min(num3, 268435456L);
		}
		if ((memPlan.BudgetBytes = Math.Max(0L, num4) / 33554432 * 33554432) == 0L)
		{
			memPlan.Note = "RAM trống quá ít để test an toàn - hãy đóng bớt ứng dụng";
		}
		else if (num2 <= 0)
		{
			memPlan.Note = "RAM hệ thống đã dùng vượt mức mục tiêu, chỉ cấp phát tối thiểu";
		}
		return memPlan;
	}

	private static void StartMem(StressOptions o, ThreadPriority pr)
	{
		MemPlan memPlan = PlanMem(o.MemTargetPercent);
		Interlocked.Exchange(ref _memAlloc, 0L);
		Interlocked.Exchange(ref _memTested, 0L);
		Interlocked.Exchange(ref _memPasses, 0L);
		Interlocked.Exchange(ref _memErrors, 0L);
		Interlocked.Exchange(ref _memTargetBytes, memPlan.BudgetBytes);
		Interlocked.Exchange(ref _memReserveBytes, memPlan.ReserveBytes);
		_memFirstError = null;
		_lastTested = 0L;
		_lastTick = Environment.TickCount64;
		_memOn = true;
		if (memPlan.BudgetBytes < 33554432)
		{
			MemPhase = "Không đủ RAM trống";
			Diag.Log("Stress", "Warn", "Stress RAM: " + ((memPlan.Note.Length > 0) ? memPlan.Note : "không đủ RAM trống") + $" (trống {memPlan.AvailBytes >> 20} MB, chừa lại {memPlan.ReserveBytes >> 20} MB)");
			return;
		}
		int num = ((o.MemThreads > 0) ? o.MemThreads : Math.Max(2, Math.Min(8, Environment.ProcessorCount / 2)));
		num = (int)Math.Max(1L, Math.Min(num, memPlan.BudgetBytes / 33554432));
		long num2 = memPlan.BudgetBytes / 33554432;
		MemPhase = "Đang cấp phát...";
		CancellationToken ct = _cts.Token;
		Interlocked.Exchange(ref _memWorkersLive, num);
		for (int i = 0; i < num; i++)
		{
			int id = i;
			int chunks = (int)(num2 / num + ((i < num2 % num) ? 1 : 0));
			Spawn(() =>
			{
				MemWorker(id, chunks, ct);
			}, pr);
		}
		Diag.Log("Stress", "Info", $"Stress RAM: {num} luồng, mục tiêu {memPlan.BudgetBytes >> 20} MB (hệ thống ~{memPlan.TargetPercent} %), trống {memPlan.AvailBytes >> 20} MB, chừa {memPlan.ReserveBytes >> 20} MB");
	}

	private static ulong ConstPattern(int mode, long pass)
	{
		return mode switch
		{
			0 => 6148914691236517205uL, 
			1 => 12297829382473034410uL, 
			2 => 0uL, 
			3 => ulong.MaxValue, 
			_ => (ulong)(1L << (int)(pass % 64)), 
		};
	}

	private static ulong AddrWord(long index, ulong seed)
	{
		return (ulong)(index * -7046029254386353131L) ^ seed;
	}

	internal unsafe static void FillSlice(ulong* p, int n, int mode, long pass, long baseIndex)
	{
		if (mode == 5)
		{
			ulong seed = (ulong)(-2960836687051489901L * (pass + 1));
			for (int i = 0; i < n; i++)
			{
				p[i] = AddrWord(baseIndex + i, seed);
			}
		}
		else
		{
			new Span<ulong>(p, n).Fill(ConstPattern(mode, pass));
		}
	}

	internal unsafe static int VerifySlice(ulong* p, int n, int mode, long pass, long baseIndex, out int firstBad, out ulong actual, out ulong expected)
	{
		firstBad = -1;
		actual = 0uL;
		expected = 0uL;
		int num = 0;
		if (mode == 5)
		{
			ulong seed = (ulong)(-2960836687051489901L * (pass + 1));
			for (int i = 0; i < n; i++)
			{
				ulong num2 = AddrWord(baseIndex + i, seed);
				if (p[i] != num2 && num++ == 0)
				{
					firstBad = i;
					actual = p[i];
					expected = num2;
				}
			}
			return num;
		}
		ulong num3 = ConstPattern(mode, pass);
		int num4 = new ReadOnlySpan<ulong>(p, n).IndexOfAnyExcept(num3);
		if (num4 < 0)
		{
			return 0;
		}
		firstBad = num4;
		actual = p[num4];
		expected = num3;
		for (int j = num4; j < n; j++)
		{
			if (p[j] != num3)
			{
				num++;
			}
		}
		return num;
	}

	private static void ReportMemError(int worker, long pass, int mode, long qwordIndex, ulong actual, ulong expected, int bad)
	{
		long num = Interlocked.Add(ref _memErrors, bad);
		ulong num2 = actual ^ expected;
		int value = BitOperations.PopCount(num2);
		if (_memFirstError == null)
		{
			List<int> list = new List<int>();
			for (int i = 0; i < 64; i++)
			{
				if (((num2 >> i) & 1) != 0L)
				{
					list.Add(i);
				}
			}
			string value2 = ((list.Count > 0) ? string.Join(", ", list.ConvertAll((int b) => $"Bit {b}")) : "");
			_memFirstError = $"Sai dữ liệu ở offset 0x{qwordIndex * 8:X} (mẫu {mode}): đọc 0x{actual:X16} ≠ 0x{expected:X16} (Lỗi {value} bit: {value2})";
		}
		if (num <= 20)
		{
			Diag.Log("Stress", "Error", $"LỖI RAM (luồng {worker}, vòng {pass}): offset 0x{qwordIndex * 8:X}, đọc 0x{actual:X16} ≠ 0x{expected:X16} (XOR 0x{num2:X16}, {value} bit sai); {bad} qword sai trong lát này");
		}
	}

	private unsafe static void MemWorker(int id, int chunkCount, CancellationToken ct)
	{
		Interlocked.Increment(ref _active);
		List<nint> list = new List<nint>(chunkCount);
		long num = 0L;
		bool flag = false;
		try
		{
			int num2 = 32;
			int num3 = 131072;
			long num4 = 4194304L;
			for (int i = 0; i < chunkCount; i++)
			{
				if (ct.IsCancellationRequested)
				{
					break;
				}
				if (ReadMem(out var _, out var avail) && avail < Interlocked.Read(in _memReserveBytes) + 33554432)
				{
					Diag.Log("Stress", "Info", $"Stress RAM luồng {id}: dừng cấp phát ở {num >> 20} MB vì RAM trống sắp chạm mức chừa lại cho Windows");
					break;
				}
				void* ptr;
				try
				{
					ptr = (void*)Marshal.AllocHGlobal(33554432);
				}
				catch (OutOfMemoryException)
				{
					Diag.Log("Stress", "Warn", $"Stress RAM luồng {id}: hết bộ nhớ ở {num >> 20} MB, dùng số đã cấp phát");
					break;
				}
				list.Add((nint)ptr);
				num += 33554432;
				Interlocked.Add(ref _memAlloc, 33554432L);
				for (int j = 0; j < num2; j++)
				{
					if (ct.IsCancellationRequested)
					{
						break;
					}
					FillSlice((ulong*)((byte*)ptr + (long)j * 1048576L), num3, 0, 0L, 0L);
				}
			}
			if (list.Count == 0 || ct.IsCancellationRequested)
			{
				return;
			}
			flag = true;
			if (Interlocked.Decrement(ref _memWorkersLive) == 0 && !ct.IsCancellationRequested)
			{
				MemPhase = "Đang ghi / kiểm tra RAM";
			}
			long num5 = id;
			while (!ct.IsCancellationRequested)
			{
				int mode = (int)(num5 % 6);
				long pass = num5 / 6;
				for (int k = 0; k < 2; k++)
				{
					if (ct.IsCancellationRequested)
					{
						break;
					}
					bool flag2 = k == 0;
					for (int l = 0; l < list.Count; l++)
					{
						if (ct.IsCancellationRequested)
						{
							break;
						}
						byte* ptr2 = (byte*)list[l];
						for (int m = 0; m < num2; m++)
						{
							if (ct.IsCancellationRequested)
							{
								break;
							}
							ulong* p = (ulong*)(ptr2 + (long)m * 1048576L);
							long num6 = l * num4 + (long)m * (long)num3;
							if (flag2)
							{
								FillSlice(p, num3, mode, pass, num6);
								continue;
							}
							int num7 = VerifySlice(p, num3, mode, pass, num6, out var firstBad, out var actual, out var expected);
							if (num7 > 0)
							{
								ReportMemError(id, num5, mode, num6 + firstBad, actual, expected, num7);
							}
						}
						Interlocked.Add(ref _memTested, 33554432L);
					}
				}
				if (!ct.IsCancellationRequested)
				{
					Interlocked.Increment(ref _memPasses);
					num5++;
				}
			}
		}
		catch (Exception ex2)
		{
			Diag.Log("Stress", "Error", $"Worker RAM {id} lỗi: {Diag.Reason(ex2)}", ex2);
		}
		finally
		{
			foreach (nint item in list)
			{
				try
				{
					Marshal.FreeHGlobal(item);
				}
				catch (Exception ex3)
				{
					Diag.Log("Stress", "Warn", "Giải phóng khối RAM lỗi: " + ex3.Message, ex3);
				}
			}
			if (num > 0)
			{
				Interlocked.Add(ref _memAlloc, -num);
			}
			if (!flag && Interlocked.Decrement(ref _memWorkersLive) == 0 && !ct.IsCancellationRequested && MemAllocatedMB > 0)
			{
				MemPhase = "Đang ghi / kiểm tra RAM";
			}
			Interlocked.Decrement(ref _active);
		}
	}

	private static SafeFileHandle OpenForDiskTest(string path)
	{
		try
		{
			return File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read, (FileOptions)671088640, 0L);
		}
		catch (Exception ex)
		{
			Diag.Log("Stress", "Warn", "Không mở được file ở chế độ NO_BUFFERING, dùng đọc thường (kết quả có thể bị cache RAM): " + ex.Message, ex);
			return File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read, FileOptions.SequentialScan, 0L);
		}
	}

	private unsafe static void DiskLoop(string path, CancellationToken ct)
	{
		Interlocked.Increment(ref _active);
		void* ptr = null;
		try
		{
			ptr = NativeMemory.AlignedAlloc(1048576u, 4096u);
			Span<byte> buffer = new Span<byte>(ptr, 1048576);
			while (!ct.IsCancellationRequested)
			{
				try
				{
					using SafeFileHandle handle = OpenForDiskTest(path);
					long length = RandomAccess.GetLength(handle);
					long num = 0L;
					if (length < 1048576)
					{
						if (ct.WaitHandle.WaitOne(500))
						{
							break;
						}
						continue;
					}
					while (!ct.IsCancellationRequested && num + 1048576 <= length)
					{
						int num2 = RandomAccess.Read(handle, buffer, num);
						if (num2 > 0)
						{
							num += num2;
							SinkI += (ulong)num2;
							continue;
						}
						break;
					}
				}
				catch (Exception ex)
				{
					Diag.Log("Stress", "Warn", "Đọc file test đĩa lỗi: " + ex.Message, ex);
					if (ct.WaitHandle.WaitOne(200))
					{
						break;
					}
				}
			}
		}
		finally
		{
			if (ptr != null)
			{
				NativeMemory.AlignedFree(ptr);
			}
			Interlocked.Decrement(ref _active);
		}
	}

	public static string PrepareDiskFile()
	{
		string diskFilePath = DiskFilePath;
		if (File.Exists(diskFilePath) && new FileInfo(diskFilePath).Length == 268435456)
		{
			return diskFilePath;
		}
		string text = diskFilePath + ".part";
		byte[] array = new byte[1048576];
		new Random().NextBytes(array);
		File.Delete(text);
		using (FileStream fileStream = new FileStream(text, FileMode.CreateNew, FileAccess.Write, FileShare.None))
		{
			for (int i = 0; i < 256; i++)
			{
				fileStream.Write(array, 0, array.Length);
			}
		}
		File.Move(text, diskFilePath, overwrite: true);
		return diskFilePath;
	}

	public static void DeleteDiskFile()
	{
		try
		{
			string diskFilePath = DiskFilePath;
			if (File.Exists(diskFilePath))
			{
				File.Delete(diskFilePath);
			}
			if (File.Exists(diskFilePath + ".part"))
			{
				File.Delete(diskFilePath + ".part");
			}
		}
		catch (Exception ex)
		{
			Diag.Log("Stress", "Warn", "Không xóa được file tạm test đĩa: " + ex.Message, ex);
		}
	}
}
