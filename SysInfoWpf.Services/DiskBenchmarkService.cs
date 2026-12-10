using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using SysInfoWpf.Models;

namespace SysInfoWpf.Services;

public static class DiskBenchmarkService
{
	[StructLayout(LayoutKind.Sequential, Pack = 4)]
	private struct TOKEN_PRIVILEGES
	{
		public int PrivilegeCount;

		public long Luid;

		public uint Attributes;
	}

	private const uint GENERIC_READ = 2147483648u;

	private const uint GENERIC_WRITE = 1073741824u;

	private const uint CREATE_ALWAYS = 2u;

	private const uint OPEN_EXISTING = 3u;

	private const uint FILE_ATTRIBUTE_NORMAL = 128u;

	private const uint FILE_FLAG_OVERLAPPED = 1073741824u;

	private const uint FILE_FLAG_NO_BUFFERING = 536870912u;

	private const uint FILE_FLAG_WRITE_THROUGH = 2147483648u;

	private const int ERROR_ACCESS_DENIED = 5;

	private const int ERROR_IO_PENDING = 997;

	private const int ERROR_OPERATION_ABORTED = 995;

	private const int ERROR_NOT_ALL_ASSIGNED = 1300;

	private const uint TOKEN_ADJUST_PRIVILEGES = 32u;

	private const uint TOKEN_QUERY = 8u;

	private const uint SE_PRIVILEGE_ENABLED = 2u;

	private static int _privState;

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateFileW", SetLastError = true)]
	private static extern SafeFileHandle CreateFile(string lpFileName, uint dwDesiredAccess, uint dwShareMode, nint lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, nint hTemplateFile);

	[DllImport("kernel32.dll", SetLastError = true)]
	private unsafe static extern bool WriteFile(SafeFileHandle hFile, byte* lpBuffer, uint nNumberOfBytesToWrite, nint lpNumberOfBytesWritten, NativeOverlapped* lpOverlapped);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern nint CreateIoCompletionPort(SafeFileHandle fileHandle, nint existingPort, nuint completionKey, uint threads);

	[DllImport("kernel32.dll", SetLastError = true)]
	private unsafe static extern bool GetQueuedCompletionStatus(nint port, out uint bytes, out nuint key, out NativeOverlapped* overlapped, uint ms);

	[DllImport("kernel32.dll", SetLastError = true)]
	private unsafe static extern bool ReadFile(SafeFileHandle hFile, byte* lpBuffer, uint nNumberOfBytesToRead, nint lpNumberOfBytesRead, NativeOverlapped* lpOverlapped);

	[DllImport("kernel32.dll", SetLastError = true)]
	private unsafe static extern bool GetOverlappedResult(SafeFileHandle hFile, NativeOverlapped* lpOverlapped, out uint lpNumberOfBytesTransferred, bool bWait);

	[DllImport("kernel32.dll", SetLastError = true)]
	private unsafe static extern bool CancelIoEx(SafeFileHandle hFile, NativeOverlapped* lpOverlapped);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool FlushFileBuffers(SafeFileHandle hFile);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetFilePointerEx(SafeFileHandle hFile, long liDistanceToMove, nint lpNewFilePointer, uint dwMoveMethod);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetEndOfFile(SafeFileHandle hFile);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetFileValidData(SafeFileHandle hFile, long validDataLength);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateEventW", SetLastError = true)]
	private static extern nint CreateEvent(nint lpEventAttributes, bool bManualReset, bool bInitialState, string lpName);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool ResetEvent(nint hEvent);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool CloseHandle(nint hObject);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool OpenProcessToken(nint processHandle, uint desiredAccess, out nint tokenHandle);

	[DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "LookupPrivilegeValueW", SetLastError = true)]
	private static extern bool LookupPrivilegeValue(string lpSystemName, string lpName, out long lpLuid);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool AdjustTokenPrivileges(nint tokenHandle, bool disableAllPrivileges, ref TOKEN_PRIVILEGES newState, int bufferLength, nint previousState, nint returnLength);

	public static Task<DiskBenchResult> RunAsync(string volume, int fileSizeMiB, DiskBenchMode mode, IProgress<string> status = null, CancellationToken ct = default(CancellationToken))
	{
		DiskBenchOptions options = new DiskBenchOptions
		{
			FileSizeMiB = fileSizeMiB,
			Mode = mode
		};
		return RunAsync(volume, options, status, null, ct);
	}

	public static Task<DiskBenchResult> RunAsync(string volume, DiskBenchOptions options, IProgress<string> status, IProgress<DiskBenchProgress> progress, CancellationToken ct)
	{
		DiskBenchOptions opt = options ?? new DiskBenchOptions();
		return Task.Run(() => Run(volume, opt, status, progress, ct), ct);
	}

	public static Task<DiskBenchResult> RunAsync(string volume, DiskBenchOptions options = null, IProgress<DiskBenchProgress> progress = null, CancellationToken ct = default(CancellationToken))
	{
		return RunAsync(volume, options, null, progress, ct);
	}

	private unsafe static DiskBenchResult Run(string volume, DiskBenchOptions opt, IProgress<string> status, IProgress<DiskBenchProgress> progress, CancellationToken ct)
	{
		Validate(opt);
		string text = NormalizeRoot(volume);
		bool flag = opt.Mode != DiskBenchMode.ReadOnly;
		bool flag2 = opt.Mode != DiskBenchMode.WriteOnly;
		string usedPath = null;
		byte* ptr = null;
		try
		{
			Say(status, "Đang kiểm tra dung lượng trống trên " + text + " ...");
			CheckFreeSpace(text, opt);
			ct.ThrowIfCancellationRequested();
			nuint num = (nuint)((ulong)opt.QueueDepth * (ulong)opt.BlockSize);
			ptr = (byte*)NativeMemory.AlignedAlloc(num, 4096u);
			RandomNumberGenerator.Fill(new Span<byte>(ptr, checked((int)num)));
			double writeMBps = 0.0;
			double readMBps = 0.0;
			string text2 = FormatSize(opt.FileSizeBytes);
			Say(status, "Đang tạo file test " + text2 + " trên " + text + " ...");
			SafeFileHandle safeFileHandle = OpenForWrite(text, opt, 3758096512u, out usedPath);
			using (safeFileHandle)
			{
				Preallocate(safeFileHandle, opt.FileSizeBytes);
				ct.ThrowIfCancellationRequested();
				writeMBps = RunPass(safeFileHandle, write: true, opt, ptr, flag ? MeasuredReporter("Write", "Đang đo Ghi tuần tự", status, progress) : PrepareReporter("Đang tạo file test " + text2, status), ct);
				if (!flag)
				{
					writeMBps = 0.0;
				}
			}
			if (flag2)
			{
				ct.ThrowIfCancellationRequested();
				Say(status, "Đang đo Đọc tuần tự ...");
				using SafeFileHandle safeFileHandle2 = CreateFile(usedPath, 2147483648u, 0u, IntPtr.Zero, 3u, 3758096512u, IntPtr.Zero);
				if (safeFileHandle2.IsInvalid)
				{
					throw Win32Error("Không mở lại được file test để đọc", Marshal.GetLastWin32Error());
				}
				readMBps = RunPass(safeFileHandle2, write: false, opt, ptr, MeasuredReporter("Read", "Đang đo Đọc tuần tự", status, progress), ct);
			}
			return new DiskBenchResult
			{
				ReadMBps = readMBps,
				WriteMBps = writeMBps,
				ReadMeasured = flag2,
				WriteMeasured = flag,
				Mode = opt.Mode,
				FileSizeBytes = opt.FileSizeBytes,
				BlockSize = opt.BlockSize,
				QueueDepth = opt.QueueDepth,
				Volume = text
			};
		}
		finally
		{
			if (ptr != null)
			{
				NativeMemory.AlignedFree(ptr);
			}
			if (usedPath != null)
			{
				Say(status, "Đang dọn dẹp file tạm ...");
				TryDelete(usedPath);
			}
		}
	}

	public static Task<List<DiskSuiteRow>> RunSuiteAsync(string volume, int fileSizeMiB, IProgress<string> status, Action<DiskSuiteRow> rowDone, CancellationToken ct, string mode = "all")
	{
		return Task.Run(() => RunSuite(volume, fileSizeMiB, status, rowDone, ct, mode), ct);
	}

	private unsafe static List<DiskSuiteRow> RunSuite(string volume, int fileSizeMiB, IProgress<string> status, Action<DiskSuiteRow> rowDone, CancellationToken ct, string mode)
	{
		bool flag = mode != "write";
		bool flag2 = mode != "read";
		DiskBenchOptions diskBenchOptions = new DiskBenchOptions
		{
			FileSizeMiB = fileSizeMiB,
			BlockSize = 1048576,
			QueueDepth = 8
		};
		Validate(diskBenchOptions);
		string text = NormalizeRoot(volume);
		List<DiskSuiteRow> list = new List<DiskSuiteRow>();
		string usedPath = null;
		byte* ptr = null;
		try
		{
			Say(status, "Đang kiểm tra dung lượng trống trên " + text + " ...");
			CheckFreeSpace(text, diskBenchOptions);
			nuint num = 33554432u;
			ptr = (byte*)NativeMemory.AlignedAlloc(num, 4096u);
			RandomNumberGenerator.Fill(new Span<byte>(ptr, (int)num));
			DiskSuiteRow diskSuiteRow = new DiskSuiteRow
			{
				Name = "SEQ1M Q8T1",
				BlockSize = diskBenchOptions.BlockSize
			};
			using (SafeFileHandle h = OpenForWrite(text, diskBenchOptions, 3758096512u, out usedPath))
			{
				Preallocate(h, diskBenchOptions.FileSizeBytes);
				double writeMBps = RunPass(h, write: true, diskBenchOptions, ptr, MeasuredReporter("Write", flag2 ? "SEQ1M Q8T1 - Ghi" : "Chuẩn bị file test", status, null), ct);
				if (flag2)
				{
					diskSuiteRow.WriteMBps = writeMBps;
				}
			}
			if (flag)
			{
				using SafeFileHandle h2 = OpenExisting(usedPath, 2147483648u, 3758096512u);
				diskSuiteRow.ReadMBps = RunPass(h2, write: false, diskBenchOptions, ptr, MeasuredReporter("Read", "SEQ1M Q8T1 - Đọc", status, null), ct);
			}
			list.Add(diskSuiteRow);
			rowDone?.Invoke(diskSuiteRow);
			DiskBenchOptions diskBenchOptions2 = new DiskBenchOptions
			{
				FileSizeMiB = fileSizeMiB,
				BlockSize = 1048576,
				QueueDepth = 1
			};
			DiskSuiteRow diskSuiteRow2 = new DiskSuiteRow
			{
				Name = "SEQ1M Q1T1",
				BlockSize = diskBenchOptions2.BlockSize
			};
			ct.ThrowIfCancellationRequested();
			if (flag)
			{
				using SafeFileHandle h3 = OpenExisting(usedPath, 2147483648u, 3758096512u);
				diskSuiteRow2.ReadMBps = RunPass(h3, write: false, diskBenchOptions2, ptr, MeasuredReporter("Read", "SEQ1M Q1T1 - Đọc", status, null), ct);
			}
			if (flag2)
			{
				using SafeFileHandle h4 = OpenExisting(usedPath, 1073741824u, 3758096512u);
				diskSuiteRow2.WriteMBps = RunPass(h4, write: true, diskBenchOptions2, ptr, MeasuredReporter("Write", "SEQ1M Q1T1 - Ghi", status, null), ct);
			}
			list.Add(diskSuiteRow2);
			rowDone?.Invoke(diskSuiteRow2);
			int[] array = new int[2] { 32, 1 };
			for (int i = 0; i < array.Length; i++)
			{
				int queueDepth = array[i];
				DiskBenchOptions opt = new DiskBenchOptions
				{
					FileSizeMiB = fileSizeMiB,
					BlockSize = 4096,
					QueueDepth = queueDepth,
					RandomAccess = true,
					DurationSec = 5.0
				};
				DiskSuiteRow diskSuiteRow3 = new DiskSuiteRow
				{
					Name = "RND4K Q" + queueDepth + "T1",
					BlockSize = 4096
				};
				ct.ThrowIfCancellationRequested();
				if (flag)
				{
					using SafeFileHandle h5 = OpenExisting(usedPath, 2147483648u, 3758096512u);
					diskSuiteRow3.ReadMBps = RunPass(h5, write: false, opt, ptr, MeasuredReporter("Read", diskSuiteRow3.Name + " - Đọc", status, null), ct);
				}
				ct.ThrowIfCancellationRequested();
				if (flag2)
				{
					using SafeFileHandle h6 = OpenExisting(usedPath, 1073741824u, 3758096512u);
					diskSuiteRow3.WriteMBps = RunPass(h6, write: true, opt, ptr, MeasuredReporter("Write", diskSuiteRow3.Name + " - Ghi", status, null), ct);
				}
				list.Add(diskSuiteRow3);
				rowDone?.Invoke(diskSuiteRow3);
			}
			return list;
		}
		finally
		{
			if (ptr != null)
			{
				NativeMemory.AlignedFree(ptr);
			}
			if (usedPath != null)
			{
				Say(status, "Đang dọn dẹp file tạm ...");
				TryDelete(usedPath);
			}
		}
	}

	private static SafeFileHandle OpenExisting(string path, uint access, uint flags)
	{
		SafeFileHandle safeFileHandle = CreateFile(path, access, 0u, IntPtr.Zero, 3u, flags, IntPtr.Zero);
		if (safeFileHandle.IsInvalid)
		{
			throw Win32Error("Không mở lại được file test", Marshal.GetLastWin32Error());
		}
		return safeFileHandle;
	}

	private static void Say(IProgress<string> status, string message)
	{
		if (status == null)
		{
			return;
		}
		try
		{
			status.Report(message);
		}
		catch (Exception ex)
		{
			Diag.Silent("Báo trạng thái benchmark", ex);
		}
	}

	private static Action<double, double> MeasuredReporter(string phase, string label, IProgress<string> status, IProgress<DiskBenchProgress> progress)
	{
		return (double fraction, double mbps) =>
		{
			Say(status, label + " ... " + fraction.ToString("P0", CultureInfo.InvariantCulture) + " · " + mbps.ToString("N0", CultureInfo.InvariantCulture) + " MB/s");
			if (progress != null)
			{
				try
				{
					progress.Report(new DiskBenchProgress
					{
						Phase = phase,
						Fraction = fraction,
						MBps = mbps
					});
				}
				catch (Exception ex)
				{
					Diag.Silent("Báo tiến độ benchmark", ex);
				}
			}
		};
	}

	private static Action<double, double> PrepareReporter(string label, IProgress<string> status)
	{
		return (double fraction, double mbps) =>
		{
			Say(status, label + " ... " + fraction.ToString("P0", CultureInfo.InvariantCulture));
		};
	}

	private static string FormatSize(long bytes)
	{
		if (bytes < 1073741824 || bytes % 1073741824 != 0L)
		{
			return (bytes / 1048576).ToString(CultureInfo.InvariantCulture) + " MiB";
		}
		return (bytes / 1073741824).ToString(CultureInfo.InvariantCulture) + " GiB";
	}

	private unsafe static double RunPass(SafeFileHandle h, bool write, DiskBenchOptions opt, byte* buffer, Action<double, double> report, CancellationToken ct)
	{
		int blockSize = opt.BlockSize;
		int queueDepth = opt.QueueDepth;
		long num = opt.FileSizeBytes / blockSize;
		bool randomAccess = opt.RandomAccess;
		long num2 = (randomAccess ? long.MaxValue : num);
		ulong num3 = (ulong)(-7046029254386353131L ^ Environment.TickCount64);
		long num4 = (long)(Math.Max(1.0, opt.DurationSec) * (double)Stopwatch.Frequency);
		bool flag = false;
		nint num5 = CreateIoCompletionPort(h, IntPtr.Zero, UIntPtr.Zero, 1u);
		if (num5 == IntPtr.Zero)
		{
			throw Win32Error("Không tạo được cổng hoàn tất I/O", Marshal.GetLastWin32Error());
		}
		NativeOverlapped* ptr = (NativeOverlapped*)NativeMemory.AllocZeroed((nuint)queueDepth, (nuint)sizeof(NativeOverlapped));
		bool[] array = new bool[queueDepth];
		int num6 = 0;
		bool flag2 = false;
		nuint key;
		try
		{
			long num7 = 0L;
			long num8 = 0L;
			long num9 = 0L;
			Stopwatch stopwatch = Stopwatch.StartNew();
			while (true)
			{
				bool num10;
				if (!randomAccess)
				{
					num10 = num8 < num;
				}
				else
				{
					if (num8 < num7)
					{
						goto IL_00c4;
					}
					num10 = !flag;
				}
				if (!num10)
				{
					break;
				}
				goto IL_00c4;
				IL_00c4:
				ct.ThrowIfCancellationRequested();
				if (randomAccess && !flag && stopwatch.ElapsedTicks >= num4)
				{
					flag = true;
				}
				for (; num7 < num2; num7++)
				{
					if (flag)
					{
						break;
					}
					if (num6 >= queueDepth)
					{
						break;
					}
					int i;
					for (i = 0; array[i]; i++)
					{
					}
					long num11;
					if (randomAccess)
					{
						num3 ^= num3 << 13;
						num3 ^= num3 >> 7;
						num3 ^= num3 << 17;
						num11 = (long)(num3 % (ulong)num) * (long)blockSize;
					}
					else
					{
						num11 = num7 * blockSize;
					}
					ptr[i] = default;
					ptr[i].OffsetLow = (int)(num11 & 0xFFFFFFFFu);
					ptr[i].OffsetHigh = (int)(num11 >> 32);
					byte* lpBuffer = buffer + (long)i * (long)blockSize;
					if (!(write ? WriteFile(h, lpBuffer, (uint)blockSize, IntPtr.Zero, ptr + i) : ReadFile(h, lpBuffer, (uint)blockSize, IntPtr.Zero, ptr + i)))
					{
						int lastWin32Error = Marshal.GetLastWin32Error();
						if (lastWin32Error != 997)
						{
							throw Win32Error(write ? "Ghi file test thất bại" : "Đọc file test thất bại", lastWin32Error);
						}
					}
					array[i] = true;
					num6++;
				}
				if (num6 == 0)
				{
					continue;
				}
				bool queuedCompletionStatus = GetQueuedCompletionStatus(num5, out var bytes, out key, out var overlapped, uint.MaxValue);
				if (overlapped == null)
				{
					throw Win32Error("Chờ yêu cầu I/O thất bại", Marshal.GetLastWin32Error());
				}
				int num12 = (int)(overlapped - ptr);
				array[num12] = false;
				num6--;
				if (!queuedCompletionStatus)
				{
					throw Win32Error(write ? "Ghi file test thất bại" : "Đọc file test thất bại", Marshal.GetLastWin32Error());
				}
				if (bytes != (uint)blockSize)
				{
					throw new DiskBenchException("Số byte truyền thực tế (" + bytes + ") khác kích thước khối (" + blockSize + ").");
				}
				num8++;
				if (report != null)
				{
					long elapsedTicks = stopwatch.ElapsedTicks;
					if (num8 == num || elapsedTicks - num9 >= Stopwatch.Frequency / 10)
					{
						num9 = elapsedTicks;
						double num13 = Math.Max(stopwatch.Elapsed.TotalSeconds, 1E-06);
						double arg = (randomAccess ? Math.Min(1.0, (double)elapsedTicks / (double)num4) : ((double)num8 / (double)num));
						report(arg, (double)num8 * (double)blockSize / 1000000.0 / num13);
					}
				}
			}
			if (write && !FlushFileBuffers(h))
			{
				throw Win32Error("Không xả được bộ đệm ghi của file test", Marshal.GetLastWin32Error());
			}
			stopwatch.Stop();
			flag2 = true;
			double num14 = Math.Max(stopwatch.Elapsed.TotalSeconds, 1E-06);
			return (randomAccess ? ((double)num8 * (double)blockSize) : ((double)opt.FileSizeBytes)) / 1000000.0 / num14;
		}
		finally
		{
			if (num6 > 0)
			{
				if (!flag2)
				{
					for (int j = 0; j < queueDepth; j++)
					{
						if (array[j])
						{
							CancelIoEx(h, ptr + j);
						}
					}
				}
				long num15 = Environment.TickCount64 + 10000;
				while (num6 > 0 && Environment.TickCount64 < num15)
				{
					GetQueuedCompletionStatus(num5, out var _, out key, out var overlapped2, 1000u);
					if (overlapped2 != null)
					{
						array[(int)(overlapped2 - ptr)] = false;
						num6--;
					}
				}
			}
			CloseHandle(num5);
			if (num6 == 0)
			{
				NativeMemory.Free(ptr);
			}
		}
	}

	private static void Validate(DiskBenchOptions o)
	{
		if (!Enum.IsDefined(typeof(DiskBenchMode), o.Mode))
		{
			throw new DiskBenchException("Chế độ đo không hợp lệ.");
		}
		if (o.BlockSize <= 0 || o.BlockSize % 4096 != 0)
		{
			throw new DiskBenchException("Kích thước khối phải là bội số của 4096 byte.");
		}
		if (o.QueueDepth < 1 || o.QueueDepth > 64)
		{
			throw new DiskBenchException("Queue Depth phải trong khoảng 1 - 64.");
		}
		if (o.FileSizeBytes < o.BlockSize || o.FileSizeBytes % o.BlockSize != 0L)
		{
			throw new DiskBenchException("Kích thước file test phải là bội số của kích thước khối.");
		}
	}

	private static string NormalizeRoot(string volume)
	{
		string text = (volume ?? "").Trim();
		if (text.Length >= 2 && text[1] == ':' && char.IsLetter(text[0]))
		{
			return char.ToUpperInvariant(text[0]) + ":\\";
		}
		throw new DiskBenchException("Ổ đĩa này không có ký tự phân vùng để tạo file test.");
	}

	private static void CheckFreeSpace(string root, DiskBenchOptions o)
	{
		try
		{
			DriveInfo driveInfo = new DriveInfo(root);
			long num = o.FileSizeBytes + o.FreeSpaceMargin;
			if (driveInfo.IsReady && driveInfo.AvailableFreeSpace < num)
			{
				throw new DiskBenchException("Phân vùng " + root + " không đủ dung lượng trống: cần " + (num / 1000000).ToString("N0") + " MB, còn " + (driveInfo.AvailableFreeSpace / 1000000).ToString("N0") + " MB.");
			}
		}
		catch (DiskBenchException)
		{
			throw;
		}
		catch (ArgumentException ex2)
		{
			Diag.Silent("DiskBenchmarkService.Catch", ex2);
		}
	}

	private static SafeFileHandle OpenForWrite(string root, DiskBenchOptions opt, uint flags, out string usedPath)
	{
		string text = Path.Combine(root, opt.FileName);
		SafeFileHandle safeFileHandle = CreateFile(text, 3221225472u, 0u, IntPtr.Zero, 2u, flags, IntPtr.Zero);
		if (!safeFileHandle.IsInvalid)
		{
			usedPath = text;
			return safeFileHandle;
		}
		int lastWin32Error = Marshal.GetLastWin32Error();
		safeFileHandle.Dispose();
		if (lastWin32Error == 5)
		{
			string tempPath = Path.GetTempPath();
			if (string.Equals(Path.GetPathRoot(tempPath), root, StringComparison.OrdinalIgnoreCase))
			{
				string text2 = Path.Combine(tempPath, opt.FileName);
				SafeFileHandle safeFileHandle2 = CreateFile(text2, 3221225472u, 0u, IntPtr.Zero, 2u, flags, IntPtr.Zero);
				if (!safeFileHandle2.IsInvalid)
				{
					usedPath = text2;
					return safeFileHandle2;
				}
				lastWin32Error = Marshal.GetLastWin32Error();
				safeFileHandle2.Dispose();
			}
		}
		usedPath = null;
		throw Win32Error("Không tạo được file test trên " + root, lastWin32Error);
	}

	private static void Preallocate(SafeFileHandle h, long size)
	{
		if (!SetFilePointerEx(h, size, IntPtr.Zero, 0u) || !SetEndOfFile(h))
		{
			throw Win32Error("Không cấp được kích thước cho file test", Marshal.GetLastWin32Error());
		}
		if (EnableManageVolumePrivilege())
		{
			SetFileValidData(h, size);
		}
		SetFilePointerEx(h, 0L, IntPtr.Zero, 0u);
	}

	private static bool EnableManageVolumePrivilege()
	{
		if (_privState != 0)
		{
			return _privState == 1;
		}
		bool flag = false;
		nint tokenHandle = IntPtr.Zero;
		try
		{
			if (OpenProcessToken(Process.GetCurrentProcess().Handle, 40u, out tokenHandle) && LookupPrivilegeValue(null, "SeManageVolumePrivilege", out var lpLuid))
			{
				TOKEN_PRIVILEGES newState = new TOKEN_PRIVILEGES
				{
					PrivilegeCount = 1,
					Luid = lpLuid,
					Attributes = 2u
				};
				flag = AdjustTokenPrivileges(tokenHandle, disableAllPrivileges: false, ref newState, 0, IntPtr.Zero, IntPtr.Zero) && Marshal.GetLastWin32Error() != 1300;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Bật SeManageVolumePrivilege", ex);
		}
		finally
		{
			if (tokenHandle != IntPtr.Zero)
			{
				CloseHandle(tokenHandle);
			}
		}
		_privState = (flag ? 1 : 2);
		return flag;
	}

	public static void SweepStaleTempFiles()
	{
		List<string> list = new List<string>();
		string fileName = new DiskBenchOptions().FileName;
		try
		{
			DriveInfo[] drives = DriveInfo.GetDrives();
			foreach (DriveInfo driveInfo in drives)
			{
				try
				{
					if (driveInfo.DriveType == DriveType.Fixed && driveInfo.IsReady)
					{
						list.Add(Path.Combine(driveInfo.RootDirectory.FullName, fileName));
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("DiskBench.Sweep.Drive", ex);
				}
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("DiskBench.Sweep.Drives", ex2);
		}
		try
		{
			string tempPath = Path.GetTempPath();
			list.Add(Path.Combine(tempPath, fileName));
			string diskFilePath = StressEngine.DiskFilePath;
			list.Add(diskFilePath);
			list.Add(diskFilePath + ".part");
		}
		catch (Exception ex3)
		{
			Diag.Silent("DiskBench.Sweep.Temp", ex3);
		}
		foreach (string item in list)
		{
			try
			{
				if (File.Exists(item))
				{
					long bytes = 0L;
					try
					{
						bytes = new FileInfo(item).Length;
					}
					catch (Exception ex4)
					{
						Diag.Silent("DiskBench.Sweep.Size", ex4);
					}
					File.Delete(item);
					Diag.Log("Storage", "Info", "Đã xóa file test tạm còn sót từ lần chạy trước: " + item + " (" + FormatSize(bytes) + ")");
				}
			}
			catch (Exception ex5)
			{
				Diag.Silent("DiskBench.Sweep", ex5);
			}
		}
	}

	private static void TryDelete(string path)
	{
		for (int i = 0; i < 5; i++)
		{
			try
			{
				if (File.Exists(path))
				{
					File.Delete(path);
				}
				break;
			}
			catch (Exception ex)
			{
				if (i == 4)
				{
					Diag.Log("Storage", "Warn", "Không xóa được file test tạm '" + path + "': " + Diag.Reason(ex), ex);
				}
				else
				{
					Thread.Sleep(150);
				}
			}
		}
	}

	private static DiskBenchException Win32Error(string what, int err)
	{
		string text = ((err == 995) ? "thao tác bị hủy" : new Win32Exception(err).Message);
		return new DiskBenchException(what + " (mã lỗi " + err + ": " + text + ").", new Win32Exception(err));
	}
}
