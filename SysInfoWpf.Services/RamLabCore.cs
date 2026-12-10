using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SysInfoWpf.Models.RamDeepTest;

namespace SysInfoWpf.Services;

public static class RamLabCore
{
	public struct RamLabPrng(ulong seed)
	{
		private ulong _state = ((seed == 0L) ? 11400714819323198485uL : seed);

		public ulong Next()
		{
			ulong state = _state;
			state ^= state >> 12;
			state ^= state << 25;
			return (_state = state ^ (state >> 27)) * 2685821657736338717L;
		}
	}

	public interface IRamLabMemory
	{
		long LengthWords { get; }

		string AllocationId { get; }

		ulong Read(long index);

		void Write(long index, ulong value);
	}

	public interface ISpanMemory
	{
		bool TryGetSpan(long offsetWords, int countWords, out Span<ulong> span);
	}

	public sealed class SpanRamLabMemory : IRamLabMemory, ISpanMemory
	{
		private readonly ulong[] _buf;

		public long LengthWords => _buf.LongLength;

		public string AllocationId { get; }

		public SpanRamLabMemory(ulong[] buf, string allocationId)
		{
			_buf = buf;
			AllocationId = allocationId;
		}

		public ulong Read(long index)
		{
			return _buf[index];
		}

		public void Write(long index, ulong value)
		{
			_buf[index] = value;
		}

		public bool TryGetSpan(long offsetWords, int countWords, out Span<ulong> span)
		{
			span = default;
			if (offsetWords < 0 || countWords < 0 || offsetWords + countWords > _buf.LongLength)
			{
				return false;
			}
			span = new Span<ulong>(_buf, (int)offsetWords, countWords);
			return true;
		}
	}

	public sealed class SliceMemory : IRamLabMemory, ISpanMemory
	{
		private readonly IRamLabMemory _inner;

		private readonly long _start;

		private readonly long _length;

		public long LengthWords => _length;

		public string AllocationId => _inner.AllocationId;

		public SliceMemory(IRamLabMemory inner, long startWords, long lengthWords)
		{
			_inner = inner ?? throw new ArgumentNullException("inner");
			if (startWords < 0 || lengthWords < 0 || startWords + lengthWords > inner.LengthWords)
			{
				throw new ArgumentOutOfRangeException("startWords");
			}
			_start = startWords;
			_length = lengthWords;
		}

		public ulong Read(long index)
		{
			return _inner.Read(_start + index);
		}

		public void Write(long index, ulong value)
		{
			_inner.Write(_start + index, value);
		}

		public bool TryGetSpan(long offsetWords, int countWords, out Span<ulong> span)
		{
			span = default;
			if (offsetWords < 0 || countWords < 0 || offsetWords + countWords > _length)
			{
				return false;
			}
			if (_inner is ISpanMemory spanMemory)
			{
				return spanMemory.TryGetSpan(_start + offsetWords, countWords, out span);
			}
			return false;
		}
	}

	public sealed class NativeRamLabMemory : IRamLabMemory, ISpanMemory, IDisposable
	{
		private nint _ptr;

		private readonly long _bytes;

		private bool _disposed;

		public long LengthWords => _bytes / 8;

		public string AllocationId { get; }

		public bool VirtualLockOk { get; }

		public NativeRamLabMemory(nint ptr, long bytes, string allocationId, bool virtualLockOk)
		{
			_ptr = ptr;
			_bytes = bytes;
			AllocationId = allocationId;
			VirtualLockOk = virtualLockOk;
		}

		public unsafe ulong Read(long index)
		{
			return ((ulong*)((IntPtr)_ptr).ToPointer())[index];
		}

		public unsafe void Write(long index, ulong value)
		{
			((long*)((IntPtr)_ptr).ToPointer())[index] = (long)value;
		}

		public unsafe bool TryGetSpan(long offsetWords, int countWords, out Span<ulong> span)
		{
			span = default;
			if (_disposed || _ptr == IntPtr.Zero || offsetWords < 0 || countWords < 0)
			{
				return false;
			}
			if (offsetWords + countWords > LengthWords)
			{
				return false;
			}
			span = new Span<ulong>((void*)(((IntPtr)_ptr).ToInt64() + offsetWords * 8), countWords);
			return true;
		}

		public void Dispose()
		{
			if (_disposed)
			{
				return;
			}
			_disposed = true;
			if (_ptr != IntPtr.Zero)
			{
				try
				{
					VirtualFree(_ptr, UIntPtr.Zero, 32768u);
				}
				catch (Exception)
				{
				}
				_ptr = IntPtr.Zero;
			}
		}

		[DllImport("kernel32.dll", SetLastError = true)]
		private static extern bool VirtualFree(nint lpAddress, nuint dwSize, uint dwFreeType);
	}

	public sealed class ChunkedRamLabMemory : IRamLabMemory, ISpanMemory, IDisposable
	{
		private readonly IRamLabMemory[] _chunks;

		private readonly long _chunkWords;

		private readonly long _totalWords;

		private bool _disposed;

		public long LengthWords => _totalWords;

		public string AllocationId { get; }

		public int ChunkCount => _chunks.Length;

		public long ChunkWords => _chunkWords;

		public ChunkedRamLabMemory(IReadOnlyList<IRamLabMemory> chunks, long chunkWords, string allocationId)
		{
			if (chunks == null || chunks.Count == 0)
			{
				throw new ArgumentException("Chunked memory cần ≥ 1 chunk.");
			}
			if (chunkWords <= 0)
			{
				throw new ArgumentOutOfRangeException("chunkWords");
			}
			_chunks = new IRamLabMemory[chunks.Count];
			for (int i = 0; i < chunks.Count; i++)
			{
				_chunks[i] = chunks[i] ?? throw new ArgumentNullException("chunks");
			}
			_chunkWords = chunkWords;
			AllocationId = allocationId;
			long num = 0L;
			for (int j = 0; j < _chunks.Length - 1; j++)
			{
				if (_chunks[j].LengthWords != chunkWords)
				{
					throw new ArgumentException("Mọi chunk trừ chunk cuối phải đúng chunkWords.");
				}
				num += _chunks[j].LengthWords;
			}
			num += _chunks[_chunks.Length - 1].LengthWords;
			_totalWords = num;
		}

		private int ChunkIndex(long index)
		{
			return (int)(index / _chunkWords);
		}

		private long LocalIndex(long index)
		{
			return index - ChunkIndex(index) * _chunkWords;
		}

		public ulong Read(long index)
		{
			return _chunks[ChunkIndex(index)].Read(LocalIndex(index));
		}

		public void Write(long index, ulong value)
		{
			_chunks[ChunkIndex(index)].Write(LocalIndex(index), value);
		}

		public bool TryGetSpan(long offsetWords, int countWords, out Span<ulong> span)
		{
			span = default;
			if (_disposed || offsetWords < 0 || countWords < 0)
			{
				return false;
			}
			if (offsetWords + countWords > _totalWords)
			{
				return false;
			}
			int num = ChunkIndex(offsetWords);
			long num2 = LocalIndex(offsetWords);
			if (num2 + countWords > _chunks[num].LengthWords)
			{
				return false;
			}
			if (_chunks[num] is ISpanMemory spanMemory)
			{
				return spanMemory.TryGetSpan(num2, countWords, out span);
			}
			return false;
		}

		public void Dispose()
		{
			if (!_disposed)
			{
				_disposed = true;
				IRamLabMemory[] chunks = _chunks;
				for (int i = 0; i < chunks.Length; i++)
				{
					(chunks[i] as IDisposable)?.Dispose();
				}
			}
		}
	}

	public sealed class RamLabAllocationResult
	{
		public IRamLabMemory Memory;

		public string BackendKind = "";

		public bool VirtualLockOk;

		public string FailureReason = "";

		public long RequestedBytes;
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
	private sealed class MemoryStatusEx
	{
		public uint DwLength;

		public uint DwMemoryLoad;

		public ulong UllTotalPhys;

		public ulong UllAvailPhys;

		public ulong UllTotalPageFile;

		public ulong UllAvailPageFile;

		public ulong UllTotalVirtual;

		public ulong UllAvailVirtual;

		public ulong UllAvailExtendedVirtual;

		public MemoryStatusEx()
		{
			DwLength = (uint)Marshal.SizeOf(typeof(MemoryStatusEx));
		}
	}

	public sealed class RamLabRunContext
	{
		public string SessionId = "";

		public string RunId = "";

		public ulong Seed;

		public int Pass;

		public string EngineVersion = "RamLabCore/1.0";

		public CancellationToken Cancellation;

		public ManualResetEventSlim PauseEvent;

		public Action<RamLabProgress> Progress;

		public Action<int, bool, ulong, ulong?> MarchTrace;

		public bool ConfirmErrors = true;

		public int MaxStoredErrors = 1000;

		public long IndexBase;

		public List<RamDeepErrorRecord> Errors = new List<RamDeepErrorRecord>();

		public long DroppedErrors;

		private readonly Stopwatch _sw = Stopwatch.StartNew();

		public bool StopOnFirstError;

		public string PhaseId = "";

		public int PhaseIndex;

		public int TotalPhases = 1;

		public const int ProgressThrottleMs = 250;

		private long _lastProgressMs = -1000000L;

		public long ElapsedMs => _sw.ElapsedMilliseconds;

		public ulong Pattern(long localIndex)
		{
			return PatternFor(Seed, Pass, IndexBase + localIndex);
		}

		public void WaitIfPaused()
		{
			if (PauseEvent != null)
			{
				while (!PauseEvent.IsSet && !Cancellation.IsCancellationRequested)
				{
					PauseEvent.Wait(100, Cancellation);
				}
			}
		}

		public bool Checkpoint(long done, long total)
		{
			WaitIfPaused();
			Tick(done, total);
			return Cancellation.IsCancellationRequested;
		}

		public void Tick(long done, long total)
		{
			if (Progress != null)
			{
				long elapsedMs = ElapsedMs;
				long num = Interlocked.Read(in _lastProgressMs);
				if (elapsedMs - num >= 250 && Interlocked.CompareExchange(ref _lastProgressMs, elapsedMs, num) == num)
				{
					double num2 = ((total > 0) ? Math.Max(0.0, Math.Min(1.0, (double)done / (double)total)) : 0.0);
					double overallFraction = ((TotalPhases > 1) ? (((double)PhaseIndex + num2) / (double)TotalPhases) : num2);
					ReportProgress(this, PhaseId, num2, overallFraction, "");
				}
			}
		}

		public void Record(string algorithm, string phase, long wordIndex, ulong expected, ulong actual, string cachePolicy, int worker, long allocationWords, string allocationId, bool isReread = false, int confirmsIndex = -1)
		{
			if (Errors.Count >= MaxStoredErrors)
			{
				DroppedErrors++;
				return;
			}
			ulong num = expected ^ actual;
			List<int> list = new List<int>();
			for (int i = 0; i < 64; i++)
			{
				if (((num >> i) & 1) != 0L)
				{
					list.Add(i);
				}
			}
			Errors.Add(new RamDeepErrorRecord
			{
				SessionId = SessionId,
				RunId = RunId,
				UtcTimestamp = DateTime.UtcNow,
				ElapsedMs = ElapsedMs,
				EngineVersion = EngineVersion,
				Algorithm = algorithm,
				AlgorithmVersion = "1.0",
				Phase = phase,
				Pass = Pass,
				Seed = Seed,
				Worker = worker,
				Processor = Thread.CurrentThread.ManagedThreadId,
				NumaNode = -1,
				AllocationId = allocationId,
				ByteOffset = wordIndex * 8,
				VirtualAddress = "VA+0x" + (wordIndex * 8).ToString("X"),
				PhysicalAddress = null,
				Expected = expected,
				Actual = actual,
				XorMask = num,
				Popcount = list.Count,
				WordWidthBits = 64,
				BitIndices = list.ToArray(),
				CachePolicy = cachePolicy,
				IsReread = isReread,
				ConfirmsRecordIndex = confirmsIndex
			});
		}

		public void RecordWithConfirm(IRamLabMemory mem, string algorithm, string phase, long wordIndex, ulong expected, ulong actual, string cachePolicy, int worker, string allocationId)
		{
			int count = Errors.Count;
			Record(algorithm, phase, wordIndex, expected, actual, cachePolicy, worker, mem.LengthWords, allocationId);
			if (!ConfirmErrors || Errors.Count >= MaxStoredErrors + 1)
			{
				return;
			}
			try
			{
				ulong num = mem.Read(wordIndex);
				if (num != expected)
				{
					Record(algorithm, phase, wordIndex, expected, num, cachePolicy, worker, mem.LengthWords, allocationId, isReread: true, count);
				}
			}
			catch (Exception)
			{
			}
		}
	}

	public sealed class RamLabProgress
	{
		public string Phase = "";

		public int Pass;

		public double Percent;

		public double ElapsedSeconds;

		public double? EtaSeconds;

		public long Errors;

		public string StatusText = "";
	}

	public sealed class RamLabRunRequest
	{
		public string SessionId = Guid.NewGuid().ToString();

		public RamDeepPreset Preset;

		public IRamLabMemory Memory;

		public RamDeepCoverage Coverage = new RamDeepCoverage();

		public CancellationToken Cancellation;

		public ManualResetEventSlim PauseEvent;

		public Action<RamLabProgress> Progress;

		public Action<int, bool, ulong, ulong?> MarchTrace;

		public bool ConfirmErrors = true;

		public int DwellMillisecondsOverride = -1;

		public int ParallelWorkers = 1;
	}

	public sealed class RamLabRunResult
	{
		public RamDeepResultState State;

		public bool IsPartial;

		public List<RamDeepErrorRecord> Errors = new List<RamDeepErrorRecord>();

		public long DroppedErrors;

		public RamDeepCoverage Coverage = new RamDeepCoverage();

		public double ElapsedSeconds;

		public List<string> Timeline = new List<string>();

		public string FailureReason = "";
	}

	private sealed class PartitionResult
	{
		public long Start;

		public long Found;

		public List<RamDeepErrorRecord> Errors = new List<RamDeepErrorRecord>();

		public long Dropped;
	}

	public static class RamLabReportWriter
	{
		public static string ToJson(RamDeepReport report)
		{
			return JsonSerializer.Serialize(report, new JsonSerializerOptions
			{
				WriteIndented = true
			});
		}

		private static string CsvCell(string s)
		{
			if (s == null)
			{
				s = "";
			}
			if (s.Length > 0 && "=+-@\t\r".IndexOf(s[0]) >= 0)
			{
				s = "'" + s;
			}
			if (s.IndexOfAny(new char[4] { ',', '"', '\n', '\r' }) >= 0)
			{
				s = "\"" + s.Replace("\"", "\"\"") + "\"";
			}
			return s;
		}

		public static void WriteCsvErrors(RamDeepReport report, string path)
		{
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.AppendLine("session_id,utc_timestamp,algorithm,phase,pass,seed,worker,byte_offset,expected,actual,xor_mask,popcount,bit_indices,cache_policy,is_reread");
			foreach (RamDeepErrorRecord error in report.Errors)
			{
				InlineArray15<string> buffer = default;
				buffer[0] = CsvCell(error.SessionId);
				buffer[1] = CsvCell(error.UtcTimestamp.ToString("o"));
				buffer[2] = CsvCell(error.Algorithm);
				buffer[3] = CsvCell(error.Phase);
				buffer[4] = error.Pass.ToString();
				buffer[5] = CsvCell(error.Seed.ToString());
				buffer[6] = error.Worker.ToString();
				buffer[7] = error.ByteOffset.ToString();
				buffer[8] = CsvCell(error.Expected.ToString("X16"));
				buffer[9] = CsvCell(error.Actual.ToString("X16"));
				buffer[10] = CsvCell(error.XorMask.ToString("X16"));
				buffer[11] = error.Popcount.ToString();
				buffer[12] = CsvCell(string.Join(";", error.BitIndices));
				buffer[13] = CsvCell(error.CachePolicy);
				buffer[14] = (error.IsReread ? "1" : "0");
				stringBuilder.AppendLine(string.Join(",", (ReadOnlySpan<string?>)buffer));
			}
			File.WriteAllText(path, stringBuilder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		}

		private static string H(string s)
		{
			return WebUtility.HtmlEncode(s ?? "");
		}

		private static string Gb(long bytes)
		{
			if (bytes <= 0)
			{
				return "—";
			}
			return ((double)bytes / 1073741824.0).ToString("0.0", CultureInfo.InvariantCulture).Replace(".", ",") + " GB";
		}

		private static string ResultVi(RamDeepResultState r)
		{
			return r switch
			{
				RamDeepResultState.NoErrorsDetected => "KHÔNG PHÁT HIỆN LỖI", 
				RamDeepResultState.ErrorsDetected => "PHÁT HIỆN LỖI RAM", 
				RamDeepResultState.ExecutionFailed => "KHÔNG CHẠY ĐƯỢC", 
				_ => "CHƯA HOÀN TẤT (đã dừng giữa chừng)", 
			};
		}

		private static string PresetVi(string p)
		{
			string text = (p ?? "").ToLowerInvariant();
			if (text.Contains("quick"))
			{
				return "Nhanh (~5 phút)";
			}
			if (text.Contains("standard") || text.Contains("normal"))
			{
				return "Tiêu chuẩn (~30 phút)";
			}
			if (text.Contains("extreme") || text.Contains("deep"))
			{
				return "Cực sâu (~2 giờ)";
			}
			if (text.Contains("night") || text.Contains("burn") || text.Contains("loop"))
			{
				return "Qua đêm (đến khi bấm Dừng)";
			}
			if (!string.IsNullOrEmpty(p))
			{
				return p;
			}
			return "—";
		}

		public static void WriteHtml(RamDeepReport report, string path)
		{
			CultureInfo invariantCulture = CultureInfo.InvariantCulture;
			bool flag = report.Result == RamDeepResultState.NoErrorsDetected;
			bool flag2 = report.Result == RamDeepResultState.ErrorsDetected;
			string value;
			if (flag)
			{
				value = "#059669";
			}
			else
			{
				value = (flag2 ? "#DC2626" : "#D97706");
			}
			StringBuilder sb = new StringBuilder();
			sb.Append("<!DOCTYPE html><html lang=\"vi\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>CA05 - Mở Rộng - Báo cáo kiểm tra RAM</title>");
			sb.Append("<style>body{font-family:'Segoe UI',Arial,sans-serif;margin:0;background:#F1F5F9;color:#0F172A}.top{background:#0F172A;color:#fff;padding:18px 28px}.top h1{margin:0;font-size:21px}.top .sub{opacity:.75;font-size:13px;margin-top:4px}").Append(".wrap{max-width:980px;margin:18px auto;padding:0 16px}.card{background:#fff;border:1px solid #E2E8F0;border-radius:12px;padding:16px 18px;margin-bottom:14px}h2{font-size:15px;margin:0 0 10px;text-transform:uppercase;letter-spacing:.3px;color:#334155}").Append(".verdict{border-left:6px solid ")
				.Append(value)
				.Append(";font-size:20px;font-weight:700;color:")
				.Append(value)
				.Append("}.kpis{display:grid;grid-template-columns:repeat(auto-fit,minmax(150px,1fr));gap:10px}.kpi{background:#F8FAFC;border:1px solid #E2E8F0;border-radius:10px;padding:10px 12px}.kpi b{display:block;font-size:19px;margin-top:3px}.kpi span{font-size:12px;color:#64748B}")
				.Append("table{border-collapse:collapse;width:100%}td,th{border-bottom:1px solid #E2E8F0;padding:7px 8px;text-align:left;font-size:13.5px;vertical-align:top}th{color:#475569;font-weight:600}td:first-child{color:#475569;width:38%}.warn{background:#FEF3C7;border:1px solid #F59E0B;border-radius:8px;padding:10px}ul{margin:4px 0 0 18px;padding:0}li{margin:3px 0;font-size:13.5px}.foot{color:#64748B;font-size:12px;text-align:center;margin:18px 0}</style></head><body>");
			sb.Append("<div class=\"top\"><h1>CA05 - Mở Rộng • Báo cáo kiểm tra RAM chuyên sâu</h1><div class=\"sub\">Bắt đầu ").Append(report.StartedUtc.ToLocalTime().ToString("HH:mm:ss dd/MM/yyyy", invariantCulture)).Append(report.FinishedUtc.HasValue ? (" • Kết thúc " + report.FinishedUtc.Value.ToLocalTime().ToString("HH:mm:ss dd/MM/yyyy", invariantCulture)) : "")
				.Append(" • Mức test: ")
				.Append(H(PresetVi(report.Preset)))
				.Append("</div></div><div class=\"wrap\">");
			if (report.IsSimulated)
			{
				sb.Append("<div class=\"card warn\">Báo cáo MÔ PHỎNG (SIMULATED) — dữ liệu giả lập để kiểm thử phần mềm, không phải lỗi phần cứng.</div>");
			}
			StringBuilder stringBuilder = sb.Append("<div class=\"card verdict\">");
			string value2;
			if (flag)
			{
				value2 = "✓ ";
			}
			else
			{
				value2 = (flag2 ? "✗ " : "⚠ ");
			}
			stringBuilder.Append(value2).Append(H(ResultVi(report.Result))).Append(" — ")
				.Append(report.Errors.Count + report.DroppedErrorCount)
				.Append(" lỗi</div>");
			RamDeepCoverage coverage = report.Coverage;
			TimeSpan timeSpan = TimeSpan.FromSeconds(Math.Max(0.0, report.ElapsedSeconds));
			sb.Append("<div class=\"card\"><h2>Tóm tắt</h2><div class=\"kpis\">");
			Kpi("RAM lắp trong máy", Gb(coverage.InstalledBytes));
			Kpi("Windows cho phép dùng", Gb(coverage.UsableBytes));
			Kpi("Đã cấp phát để test", Gb(coverage.AllocatedBytes));
			Kpi("Đã kiểm tra", Gb(coverage.VerifiedBytes) + ((coverage.AllocatedBytes > 0) ? (" (" + (coverage.VerifiedOfAllocated * 100.0).ToString("0", invariantCulture) + "%)") : ""));
			Kpi("Thời gian chạy", ((int)timeSpan.TotalHours).ToString("00", invariantCulture) + ":" + timeSpan.Minutes.ToString("00", invariantCulture) + ":" + timeSpan.Seconds.ToString("00", invariantCulture));
			Kpi("Số lỗi", (report.Errors.Count + report.DroppedErrorCount).ToString(invariantCulture));
			sb.Append("</div><p style=\"font-size:12.5px;color:#64748B;margin:10px 0 0\">Phần RAM không test được (").Append(Gb(coverage.ExcludedBytes)).Append(") là phần Windows và các ứng dụng khác đang dùng — test trong Windows chỉ kiểm tra được vùng RAM còn trống.");
			if (coverage.ExcludedReasons.Count > 0)
			{
				sb.Append(" ").Append(H(string.Join(" · ", coverage.ExcludedReasons)));
			}
			sb.Append("</p></div>");
			if (report.Hardware.Count > 0)
			{
				sb.Append("<div class=\"card\"><h2>Thông tin máy & RAM</h2><table>");
				foreach (KeyValuePair<string, string> item in report.Hardware)
				{
					sb.Append("<tr><td>").Append(H(item.Key)).Append("</td><td>")
						.Append(H(item.Value))
						.Append("</td></tr>");
				}
				sb.Append("</table></div>");
			}
			if (coverage.PatternCoverage.Count > 0)
			{
				sb.Append("<div class=\"card\"><h2>Thuật toán đã chạy</h2><ul>");
				foreach (string item2 in coverage.PatternCoverage)
				{
					sb.Append("<li>").Append(H(item2)).Append("</li>");
				}
				sb.Append("</ul></div>");
			}
			sb.Append("<div class=\"card\"><h2>Lỗi phát hiện (").Append(report.Errors.Count).Append(")</h2>");
			if (report.Errors.Count == 0)
			{
				sb.Append("<p style=\"margin:0;color:#059669;font-weight:600\">Không có lỗi nào trong vùng RAM đã kiểm tra.</p>");
			}
			else
			{
				sb.Append("<table><tr><th>Thuật toán</th><th>Pha</th><th>Vị trí (offset)</th><th>Giá trị đúng</th><th>Đọc được</th><th>Bit sai (XOR)</th></tr>");
				foreach (RamDeepErrorRecord error in report.Errors)
				{
					sb.Append("<tr><td>").Append(H(error.Algorithm)).Append("</td><td>")
						.Append(H(error.Phase))
						.Append("</td><td>0x")
						.Append(error.ByteOffset.ToString("X", invariantCulture))
						.Append("</td><td>")
						.Append(error.Expected.ToString("X16"))
						.Append("</td><td>")
						.Append(error.Actual.ToString("X16"))
						.Append("</td><td>")
						.Append(error.XorMask.ToString("X16"))
						.Append("</td></tr>");
				}
				sb.Append("</table>");
				if (report.DroppedErrorCount > 0)
				{
					sb.Append("<p>… và thêm ").Append(report.DroppedErrorCount).Append(" lỗi không ghi chi tiết (đã đạt giới hạn ghi).</p>");
				}
			}
			sb.Append("</div>");
			if (report.Timeline.Count > 0)
			{
				sb.Append("<div class=\"card\"><h2>Diễn biến</h2><ul>");
				foreach (string item3 in report.Timeline)
				{
					sb.Append("<li>").Append(H(item3)).Append("</li>");
				}
				sb.Append("</ul></div>");
			}
			List<string> list = new List<string>();
			foreach (string limitation in report.Limitations)
			{
				if (!list.Contains(limitation))
				{
					list.Add(limitation);
				}
			}
			if (report.VerificationSteps.Count > 0 || list.Count > 0)
			{
				sb.Append("<div class=\"card\"><h2>Lưu ý & bước kiểm chứng thêm</h2><ul>");
				foreach (string item4 in list)
				{
					sb.Append("<li>").Append(H(item4)).Append("</li>");
				}
				foreach (string verificationStep in report.VerificationSteps)
				{
					sb.Append("<li>").Append(H(verificationStep)).Append("</li>");
				}
				sb.Append("</ul></div>");
			}
			sb.Append("<div class=\"foot\">Mã phiên ").Append(H(report.SessionUuid)).Append(" • CA05 - Mở Rộng (báo cáo offline) • © Nguyễn Chí Công • hoangngocquanganh.com</div></div></body></html>");
			File.WriteAllText(path, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			void Kpi(string k, string v)
			{
				sb.Append("<div class=\"kpi\"><span>").Append(H(k)).Append("</span><b>")
					.Append(H(v))
					.Append("</b></div>");
			}
		}

		public static string MaskSerial(string serial)
		{
			if (string.IsNullOrEmpty(serial))
			{
				return "";
			}
			if (serial.Length <= 4)
			{
				return new string('*', serial.Length);
			}
			return new string('*', serial.Length - 4) + serial.Substring(serial.Length - 4);
		}
	}

	public const string EngineVersion = "RamLabCore/1.0";

	public const int MaxStoredErrors = 1000;

	public const long WalkWindowWords = 4194304L;

	public const int DefaultDwellMinutes = 5;

	public const int PatternBlockWords = 1048576;

	public const long DefaultChunkBytes = 1073741824L;

	public static ulong PatternFor(ulong seed, int pass, long index)
	{
		return new RamLabPrng(seed ^ ((ulong)(uint)pass << 32) ^ (ulong)index ^ 0xA5A5A5A5A5A5A5A5uL).Next();
	}

	public static void FillPatternBlock(ulong seed, int pass, long startIndex, Span<ulong> block)
	{
		for (int i = 0; i < block.Length; i++)
		{
			block[i] = PatternFor(seed, pass, startIndex + i);
		}
	}

	public static bool WritePatternRange(IRamLabMemory mem, long start, long count, ulong seed, int pass, RamLabRunContext ctx)
	{
		if (count <= 0)
		{
			return true;
		}
		ulong[] array = new ulong[Math.Min(count, 1048576L)];
		ISpanMemory spanMemory = mem as ISpanMemory;
		long num = ctx?.IndexBase ?? 0;
		for (long num2 = 0L; num2 < count; num2 += array.Length)
		{
			if ((num2 & 0xFFFFF) == 0L && ctx != null && ctx.Checkpoint(num2, count))
			{
				return false;
			}
			int num3 = (int)Math.Min(array.Length, count - num2);
			FillPatternBlock(seed, pass, num + start + num2, new Span<ulong>(array, 0, num3));
			if (spanMemory != null && spanMemory.TryGetSpan(start + num2, num3, out var span))
			{
				new Span<ulong>(array, 0, num3).CopyTo(span);
				continue;
			}
			for (int i = 0; i < num3; i++)
			{
				mem.Write(start + num2 + i, array[i]);
			}
		}
		return true;
	}

	public static bool FillConstantRange(IRamLabMemory mem, long start, long count, ulong value, RamLabRunContext ctx)
	{
		if (count <= 0)
		{
			return true;
		}
		ISpanMemory spanMemory = mem as ISpanMemory;
		for (long num = 0L; num < count; num += 1048576)
		{
			if ((num & 0xFFFFF) == 0L && ctx != null && ctx.Checkpoint(num, count))
			{
				return false;
			}
			int num2 = (int)Math.Min(1048576L, count - num);
			if (spanMemory != null && spanMemory.TryGetSpan(start + num, num2, out var span))
			{
				span.Fill(value);
				continue;
			}
			for (int i = 0; i < num2; i++)
			{
				mem.Write(start + num + i, value);
			}
		}
		return true;
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern nint VirtualAlloc(nint lpAddress, nuint dwSize, uint flAllocationType, uint flProtect);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool VirtualLock(nint lpAddress, nuint dwSize);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool VirtualUnlock(nint lpAddress, nuint dwSize);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool VirtualFree(nint lpAddress, nuint dwSize, uint dwFreeType);

	[DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
	private static extern bool GlobalMemoryStatusEx([In][Out] MemoryStatusEx lpBuffer);

	public static (long Installed, long Available) GetSystemMemory()
	{
		try
		{
			MemoryStatusEx memoryStatusEx = new MemoryStatusEx();
			if (GlobalMemoryStatusEx(memoryStatusEx))
			{
				return (Installed: (long)memoryStatusEx.UllTotalPhys, Available: (long)memoryStatusEx.UllAvailPhys);
			}
		}
		catch (Exception)
		{
		}
		return (Installed: 0L, Available: 0L);
	}

	public static long ComputeBudget(long installedBytes, long availableBytes, long requestedBytes, long reserveMinBytes = 2147483648L, double reserveFraction = 0.15)
	{
		long num = Math.Max(reserveMinBytes, (long)((double)installedBytes * reserveFraction));
		if (num > availableBytes)
		{
			num = availableBytes;
		}
		long num2 = availableBytes - num;
		if (num2 < 0)
		{
			num2 = 0L;
		}
		if (requestedBytes > 0 && requestedBytes < num2)
		{
			num2 = requestedBytes;
		}
		return num2;
	}

	public static double CalibrateThroughput()
	{
		RamLabAllocationResult ramLabAllocationResult = Allocate(268435456L, "calibrate", preferNative: true, 1073741824L);
		if (ramLabAllocationResult.Memory == null)
		{
			return 0.0;
		}
		try
		{
			RamLabRunContext ramLabRunContext = new RamLabRunContext
			{
				SessionId = "calibrate",
				Seed = 305419896uL,
				Pass = 1,
				ConfirmErrors = false
			};
			Stopwatch stopwatch = Stopwatch.StartNew();
			long lengthWords = ramLabAllocationResult.Memory.LengthWords;
			if (!WritePatternRange(ramLabAllocationResult.Memory, 0L, lengthWords, ramLabRunContext.Seed, 1, ramLabRunContext))
			{
				return 0.0;
			}
			long num = 0L;
			for (long num2 = 0L; num2 < lengthWords; num2++)
			{
				if (ramLabAllocationResult.Memory.Read(num2) != ramLabRunContext.Pattern(num2))
				{
					num++;
				}
				if (num > 0)
				{
					break;
				}
			}
			stopwatch.Stop();
			if (stopwatch.Elapsed.TotalSeconds <= 0.0)
			{
				return 0.0;
			}
			return 536870912.0 / stopwatch.Elapsed.TotalSeconds;
		}
		catch
		{
			return 0.0;
		}
		finally
		{
			(ramLabAllocationResult.Memory as IDisposable)?.Dispose();
		}
	}

	public static RamLabAllocationResult Allocate(long bytes, string allocationId, bool preferNative = true, long chunkBytes = 1073741824L)
	{
		RamLabAllocationResult ramLabAllocationResult = new RamLabAllocationResult
		{
			RequestedBytes = bytes
		};
		if (bytes < 8)
		{
			ramLabAllocationResult.FailureReason = "Ngân sách cấp phát < 8 byte — không cấp phát.";
			ramLabAllocationResult.BackendKind = "None";
			return ramLabAllocationResult;
		}
		if (chunkBytes < 8)
		{
			chunkBytes = 8L;
		}
		chunkBytes = chunkBytes / 8 * 8;
		long num = bytes / 8;
		long num2 = chunkBytes / 8;
		long num3 = (num + num2 - 1) / num2;
		if (num3 > int.MaxValue)
		{
			ramLabAllocationResult.FailureReason = "Ngân sách quá lớn cho số chunk (chunkCount > int.MaxValue).";
			ramLabAllocationResult.BackendKind = "None";
			return ramLabAllocationResult;
		}
		int num4 = (int)num3;
		if (preferNative)
		{
			List<NativeRamLabMemory> list = new List<NativeRamLabMemory>();
			bool flag = true;
			string text = "";
			bool flag2 = true;
			for (int i = 0; (i < num4) & flag2; i++)
			{
				long num5 = Math.Min(chunkBytes, bytes - i * chunkBytes);
				try
				{
					nint num6 = VirtualAlloc(IntPtr.Zero, (nuint)num5, 12288u, 4u);
					if (num6 == IntPtr.Zero)
					{
						text = "VirtualAlloc chunk " + i + " thất bại (Win32 error " + Marshal.GetLastWin32Error() + ").";
						flag2 = false;
						break;
					}
					bool flag3 = false;
					try
					{
						flag3 = VirtualLock(num6, (nuint)num5);
					}
					catch (Exception)
					{
						flag3 = false;
					}
					if (!flag3)
					{
						flag = false;
					}
					bool flag4 = true;
					try
					{
						for (long num7 = 0L; num7 < num5; num7 += 4096)
						{
							Marshal.WriteInt64(new IntPtr(((IntPtr)num6).ToInt64() + num7), 0L);
							if (Marshal.ReadInt64(new IntPtr(((IntPtr)num6).ToInt64() + num7)) != 0L)
							{
								flag4 = false;
								break;
							}
						}
					}
					catch (Exception)
					{
						flag4 = false;
					}
					if (!flag4)
					{
						try
						{
							VirtualFree(num6, UIntPtr.Zero, 32768u);
						}
						catch (Exception)
						{
						}
						text = "VirtualAlloc chunk " + i + " cấp phát được nhưng chạm page thất bại.";
						flag2 = false;
						break;
					}
					list.Add(new NativeRamLabMemory(num6, num5, allocationId, flag3));
				}
				catch (Exception ex4)
				{
					text = "VirtualAlloc chunk " + i + " không khả dụng (" + ex4.GetType().Name + ").";
					flag2 = false;
					break;
				}
			}
			if (flag2)
			{
				ramLabAllocationResult.Memory = new ChunkedRamLabMemory(list, num2, allocationId);
				ramLabAllocationResult.BackendKind = "VirtualAlloc";
				ramLabAllocationResult.VirtualLockOk = flag;
				ramLabAllocationResult.FailureReason = (flag ? "" : "VirtualLock thất bại ở ≥1 chunk (thiếu quyền Lock Pages in Memory) — tiếp tục không lock, đã báo rõ.");
				return ramLabAllocationResult;
			}
			foreach (NativeRamLabMemory item in list)
			{
				((IDisposable)item)?.Dispose();
			}
			ramLabAllocationResult.FailureReason = text + " — fallback mảng managed.";
		}
		try
		{
			List<IRamLabMemory> list2 = new List<IRamLabMemory>();
			for (int j = 0; j < num4; j++)
			{
				long val = num - j * num2;
				int num8 = (int)Math.Min(num2, val);
				list2.Add(new SpanRamLabMemory(new ulong[num8], allocationId));
			}
			ramLabAllocationResult.Memory = new ChunkedRamLabMemory(list2, num2, allocationId);
			ramLabAllocationResult.BackendKind = "Managed";
			if (string.IsNullOrEmpty(ramLabAllocationResult.FailureReason))
			{
				ramLabAllocationResult.FailureReason = "Dùng mảng managed (GC heap) — không phải RAM vật lý trực tiếp.";
			}
			return ramLabAllocationResult;
		}
		catch (OutOfMemoryException)
		{
			ramLabAllocationResult.BackendKind = "None";
			ramLabAllocationResult.FailureReason = "Hết bộ nhớ khi cấp phát mảng managed.";
			return ramLabAllocationResult;
		}
	}

	private static bool CheckCancel(RamLabRunContext ctx)
	{
		return ctx.Cancellation.IsCancellationRequested;
	}

	private static void ReportProgress(RamLabRunContext ctx, string phase, double phaseFraction, double overallFraction, string status)
	{
		if (ctx.Progress == null)
		{
			return;
		}
		double num = (double)ctx.ElapsedMs / 1000.0;
		double? etaSeconds = null;
		if (num > 10.0 && overallFraction > 0.01)
		{
			etaSeconds = num * (1.0 - overallFraction) / overallFraction;
		}
		try
		{
			ctx.Progress(new RamLabProgress
			{
				Phase = phase,
				Pass = ctx.Pass,
				Percent = Math.Max(0.0, Math.Min(100.0, overallFraction * 100.0)),
				ElapsedSeconds = num,
				EtaSeconds = etaSeconds,
				Errors = ctx.Errors.Count,
				StatusText = status
			});
		}
		catch (Exception)
		{
		}
	}

	public static long AddressDerived(IRamLabMemory mem, RamLabRunContext ctx, string cachePolicy, int worker)
	{
		long lengthWords = mem.LengthWords;
		long num = 0L;
		if (!WritePatternRange(mem, 0L, lengthWords, ctx.Seed, ctx.Pass, ctx))
		{
			return num;
		}
		for (long num2 = 0L; num2 < lengthWords; num2++)
		{
			if ((num2 & 0xFFFF) == 0L && ctx.Checkpoint(num2, lengthWords))
			{
				return num;
			}
			ulong num3 = ctx.Pattern(num2);
			ulong num4 = mem.Read(num2);
			if (num4 != num3)
			{
				num++;
				ctx.RecordWithConfirm(mem, "address-derived", "verify", num2, num3, num4, cachePolicy, worker, mem.AllocationId);
				if (ctx.StopOnFirstError)
				{
					return num;
				}
			}
		}
		return num;
	}

	public static long Walking(IRamLabMemory mem, RamLabRunContext ctx, bool ones, bool sampled, string cachePolicy, int worker)
	{
		long lengthWords = mem.LengthWords;
		long num = (sampled ? Math.Min(lengthWords, 4194304L) : lengthWords);
		long num2 = 0L;
		for (int i = 0; i < 64; i++)
		{
			if (CheckCancel(ctx))
			{
				return num2;
			}
			ulong num3 = (ulong)(ones ? (1L << i) : (~(1L << i)));
			if (!FillConstantRange(mem, 0L, num, num3, ctx))
			{
				return num2;
			}
			for (long num4 = 0L; num4 < num; num4++)
			{
				if ((num4 & 0xFFFF) == 0L && ctx.Checkpoint(num4, num))
				{
					return num2;
				}
				ulong num5 = mem.Read(num4);
				if (num5 != num3)
				{
					num2++;
					ctx.RecordWithConfirm(mem, ones ? "walking-ones" : "walking-zeros", "bit-" + i, num4, num3, num5, cachePolicy, worker, mem.AllocationId);
					if (ctx.StopOnFirstError)
					{
						return num2;
					}
				}
			}
		}
		return num2;
	}

	public static long SolidCheckerboard(IRamLabMemory mem, RamLabRunContext ctx, string cachePolicy, int worker)
	{
		ulong[] array = new ulong[4] { 0uL, 18446744073709551615uL, 12297829382473034410uL, 6148914691236517205uL };
		long lengthWords = mem.LengthWords;
		long num = 0L;
		ulong[] array2 = array;
		foreach (ulong num2 in array2)
		{
			if (CheckCancel(ctx))
			{
				return num;
			}
			if (!FillConstantRange(mem, 0L, lengthWords, num2, ctx))
			{
				return num;
			}
			for (long num3 = lengthWords - 1; num3 >= 0; num3--)
			{
				if ((num3 & 0xFFFF) == 0L && ctx.Checkpoint(lengthWords - 1 - num3, lengthWords))
				{
					return num;
				}
				ulong num4 = mem.Read(num3);
				if (num4 != num2)
				{
					num++;
					ctx.RecordWithConfirm(mem, "solid-checkerboard", "reverse", num3, num2, num4, cachePolicy, worker, mem.AllocationId);
					if (ctx.StopOnFirstError)
					{
						return num;
					}
				}
			}
		}
		return num;
	}

	public static long MovingInversions(IRamLabMemory mem, RamLabRunContext ctx, string variant, string cachePolicy, int worker)
	{
		long lengthWords = mem.LengthWords;
		long num = 0L;
		Func<long, ulong> func = (long i) =>
		{
			if (variant == "walking")
			{
				return (ulong)(1L << (int)(i % 64));
			}
			return (variant == "random") ? ctx.Pattern(i) : 11936128518282651045uL;
		};
		if (variant == "fixed")
		{
			if (!FillConstantRange(mem, 0L, lengthWords, 11936128518282651045uL, ctx))
			{
				return num;
			}
		}
		else if (variant == "random")
		{
			if (!WritePatternRange(mem, 0L, lengthWords, ctx.Seed, ctx.Pass, ctx))
			{
				return num;
			}
		}
		else
		{
			for (long num2 = 0L; num2 < lengthWords; num2++)
			{
				if ((num2 & 0xFFFF) == 0L && ctx.Checkpoint(num2, lengthWords))
				{
					return num;
				}
				mem.Write(num2, func(num2));
			}
		}
		for (long num3 = 0L; num3 < lengthWords; num3++)
		{
			if ((num3 & 0xFFFF) == 0L && ctx.Checkpoint(num3, lengthWords))
			{
				return num;
			}
			ulong num4 = func(num3);
			ulong num5 = mem.Read(num3);
			if (num5 != num4)
			{
				num++;
				ctx.RecordWithConfirm(mem, "moving-inversions", "up", num3, num4, num5, cachePolicy, worker, mem.AllocationId);
				if (ctx.StopOnFirstError)
				{
					return num;
				}
			}
			mem.Write(num3, ~num4);
		}
		for (long num6 = lengthWords - 1; num6 >= 0; num6--)
		{
			if ((num6 & 0xFFFF) == 0L && ctx.Checkpoint(lengthWords - 1 - num6, lengthWords))
			{
				return num;
			}
			ulong num7 = ~func(num6);
			ulong num8 = mem.Read(num6);
			if (num8 != num7)
			{
				num++;
				ctx.RecordWithConfirm(mem, "moving-inversions", "down", num6, num7, num8, cachePolicy, worker, mem.AllocationId);
				if (ctx.StopOnFirstError)
				{
					return num;
				}
			}
			mem.Write(num6, func(num6));
		}
		return num;
	}

	public static long MarchC(IRamLabMemory mem, RamLabRunContext ctx, string cachePolicy, int worker)
	{
		long lengthWords = mem.LengthWords;
		long num = 0L;
		Action<int, bool, ulong, ulong?> action = (int step, bool asc, ulong r, ulong? w) =>
		{
			try
			{
				ctx.MarchTrace?.Invoke(step, asc, r, w);
			}
			catch (Exception)
			{
			}
		};
		action(1, arg2: true, 0uL, 0uL);
		for (long num2 = 0L; num2 < lengthWords; num2++)
		{
			if ((num2 & 0xFFFF) == 0L && ctx.Checkpoint(num2, lengthWords))
			{
				return num;
			}
			mem.Write(num2, 0uL);
		}
		action(2, arg2: true, 0uL, ulong.MaxValue);
		for (long num3 = 0L; num3 < lengthWords; num3++)
		{
			if ((num3 & 0xFFFF) == 0L && ctx.Checkpoint(num3, lengthWords))
			{
				return num;
			}
			ulong num4 = mem.Read(num3);
			if (num4 != 0L)
			{
				num++;
				ctx.RecordWithConfirm(mem, "march-c", "step2-up", num3, 0uL, num4, cachePolicy, worker, mem.AllocationId);
				if (ctx.StopOnFirstError)
				{
					return num;
				}
			}
			mem.Write(num3, ulong.MaxValue);
		}
		action(3, arg2: true, ulong.MaxValue, 0uL);
		for (long num5 = 0L; num5 < lengthWords; num5++)
		{
			if ((num5 & 0xFFFF) == 0L && ctx.Checkpoint(num5, lengthWords))
			{
				return num;
			}
			ulong num6 = mem.Read(num5);
			if (num6 != ulong.MaxValue)
			{
				num++;
				ctx.RecordWithConfirm(mem, "march-c", "step3-up", num5, ulong.MaxValue, num6, cachePolicy, worker, mem.AllocationId);
				if (ctx.StopOnFirstError)
				{
					return num;
				}
			}
			mem.Write(num5, 0uL);
		}
		action(4, arg2: false, 0uL, ulong.MaxValue);
		for (long num7 = lengthWords - 1; num7 >= 0; num7--)
		{
			if ((num7 & 0xFFFF) == 0L && ctx.Checkpoint(lengthWords - 1 - num7, lengthWords))
			{
				return num;
			}
			ulong num8 = mem.Read(num7);
			if (num8 != 0L)
			{
				num++;
				ctx.RecordWithConfirm(mem, "march-c", "step4-down", num7, 0uL, num8, cachePolicy, worker, mem.AllocationId);
				if (ctx.StopOnFirstError)
				{
					return num;
				}
			}
			mem.Write(num7, ulong.MaxValue);
		}
		action(5, arg2: false, ulong.MaxValue, 0uL);
		for (long num9 = lengthWords - 1; num9 >= 0; num9--)
		{
			if ((num9 & 0xFFFF) == 0L && ctx.Checkpoint(lengthWords - 1 - num9, lengthWords))
			{
				return num;
			}
			ulong num10 = mem.Read(num9);
			if (num10 != ulong.MaxValue)
			{
				num++;
				ctx.RecordWithConfirm(mem, "march-c", "step5-down", num9, ulong.MaxValue, num10, cachePolicy, worker, mem.AllocationId);
				if (ctx.StopOnFirstError)
				{
					return num;
				}
			}
			mem.Write(num9, 0uL);
		}
		action(6, arg2: true, 0uL, null);
		for (long num11 = 0L; num11 < lengthWords; num11++)
		{
			if ((num11 & 0xFFFF) == 0L && ctx.Checkpoint(num11, lengthWords))
			{
				return num;
			}
			ulong num12 = mem.Read(num11);
			if (num12 != 0L)
			{
				num++;
				ctx.RecordWithConfirm(mem, "march-c", "step6-up", num11, 0uL, num12, cachePolicy, worker, mem.AllocationId);
				if (ctx.StopOnFirstError)
				{
					return num;
				}
			}
		}
		return num;
	}

	public static long MarchB(IRamLabMemory mem, RamLabRunContext ctx, string cachePolicy, int worker)
	{
		long lengthWords = mem.LengthWords;
		long errs = 0L;
		Action<int, bool, ulong, ulong?> action = (int step, bool asc, ulong r, ulong? w) =>
		{
			try
			{
				ctx.MarchTrace?.Invoke(step, asc, r, w);
			}
			catch (Exception)
			{
			}
		};
		Func<long, ulong, ulong, string, bool> func = (long i, ulong exp, ulong write, string phase) =>
		{
			ulong num6 = mem.Read(i);
			if (num6 != exp)
			{
				errs++;
				ctx.RecordWithConfirm(mem, "march-b", phase, i, exp, num6, cachePolicy, worker, mem.AllocationId);
				if (ctx.StopOnFirstError)
				{
					return false;
				}
			}
			mem.Write(i, write);
			return true;
		};
		action(1, arg2: true, 0uL, 0uL);
		for (long num = 0L; num < lengthWords; num++)
		{
			if ((num & 0xFFFF) == 0L && ctx.Checkpoint(num, lengthWords))
			{
				return errs;
			}
			mem.Write(num, 0uL);
		}
		action(2, arg2: true, 0uL, ulong.MaxValue);
		for (long num2 = 0L; num2 < lengthWords; num2++)
		{
			if ((num2 & 0xFFFF) == 0L && ctx.Checkpoint(num2, lengthWords))
			{
				return errs;
			}
			if (!func(num2, 0uL, ulong.MaxValue, "step2a"))
			{
				return errs;
			}
			if (!func(num2, ulong.MaxValue, 0uL, "step2b"))
			{
				return errs;
			}
			if (!func(num2, 0uL, ulong.MaxValue, "step2c"))
			{
				return errs;
			}
		}
		action(3, arg2: true, ulong.MaxValue, 0uL);
		for (long num3 = 0L; num3 < lengthWords; num3++)
		{
			if ((num3 & 0xFFFF) == 0L && ctx.Checkpoint(num3, lengthWords))
			{
				return errs;
			}
			if (!func(num3, ulong.MaxValue, 0uL, "step3a"))
			{
				return errs;
			}
			mem.Write(num3, ulong.MaxValue);
		}
		action(4, arg2: false, ulong.MaxValue, 0uL);
		for (long num4 = lengthWords - 1; num4 >= 0; num4--)
		{
			if ((num4 & 0xFFFF) == 0L && ctx.Checkpoint(lengthWords - 1 - num4, lengthWords))
			{
				return errs;
			}
			if (!func(num4, ulong.MaxValue, 0uL, "step4a"))
			{
				return errs;
			}
			mem.Write(num4, ulong.MaxValue);
			mem.Write(num4, 0uL);
		}
		action(5, arg2: false, 0uL, ulong.MaxValue);
		for (long num5 = lengthWords - 1; num5 >= 0; num5--)
		{
			if ((num5 & 0xFFFF) == 0L && ctx.Checkpoint(lengthWords - 1 - num5, lengthWords))
			{
				return errs;
			}
			if (!func(num5, 0uL, ulong.MaxValue, "step5a"))
			{
				return errs;
			}
			mem.Write(num5, 0uL);
		}
		return errs;
	}

	public static long AddressLine(IRamLabMemory mem, RamLabRunContext ctx, string cachePolicy, int worker)
	{
		long lengthWords = mem.LengthWords;
		if (lengthWords < 2)
		{
			return 0L;
		}
		long errs = 0L;
		Action<long, ulong, string> action = (long idx, ulong exp, string phase) =>
		{
			ulong num3 = mem.Read(idx);
			if (num3 != exp)
			{
				errs++;
				ctx.RecordWithConfirm(mem, "address-line", phase, idx, exp, num3, cachePolicy, worker, mem.AllocationId);
			}
		};
		for (int num = 0; num < 63; num++)
		{
			if (CheckCancel(ctx))
			{
				return errs;
			}
			long num2 = 1L << num;
			if (num2 >= lengthWords)
			{
				break;
			}
			mem.Write(0L, 12297829382473034410uL);
			mem.Write(num2, 6148914691236517205uL);
			action(0L, 12297829382473034410uL, "bit-" + num + "-a");
			action(num2, 6148914691236517205uL, "bit-" + num + "-a");
			if (ctx.StopOnFirstError && errs > 0)
			{
				return errs;
			}
			mem.Write(0L, 6148914691236517205uL);
			mem.Write(num2, 12297829382473034410uL);
			action(0L, 6148914691236517205uL, "bit-" + num + "-b");
			action(num2, 12297829382473034410uL, "bit-" + num + "-b");
			if (ctx.StopOnFirstError && errs > 0)
			{
				return errs;
			}
			if (num2 - 1 >= 0 && num2 - 1 != 0L)
			{
				mem.Write(num2 - 1, 12297829382473034410uL);
				mem.Write(num2, 6148914691236517205uL);
				action(num2 - 1, 12297829382473034410uL, "bit-" + num + "-edge");
				action(num2, 6148914691236517205uL, "bit-" + num + "-edge");
				if (ctx.StopOnFirstError && errs > 0)
				{
					return errs;
				}
			}
			if (num2 + 1 < lengthWords)
			{
				mem.Write(num2 + 1, 12297829382473034410uL);
				mem.Write(num2, 6148914691236517205uL);
				action(num2 + 1, 12297829382473034410uL, "bit-" + num + "-edge");
				action(num2, 6148914691236517205uL, "bit-" + num + "-edge");
				if (ctx.StopOnFirstError && errs > 0)
				{
					return errs;
				}
			}
		}
		return errs;
	}

	public static long RandomReproducible(IRamLabMemory mem, RamLabRunContext ctx, string cachePolicy, int worker)
	{
		long lengthWords = mem.LengthWords;
		long num = 0L;
		if (!WritePatternRange(mem, 0L, lengthWords, ctx.Seed, ctx.Pass, ctx))
		{
			return num;
		}
		for (long num2 = 0L; num2 < lengthWords; num2++)
		{
			if ((num2 & 0xFFFF) == 0L && ctx.Checkpoint(num2, lengthWords))
			{
				return num;
			}
			ulong num3 = ctx.Pattern(num2);
			ulong num4 = mem.Read(num2);
			if (num4 != num3)
			{
				num++;
				ctx.RecordWithConfirm(mem, "random", "verify", num2, num3, num4, cachePolicy, worker, mem.AllocationId);
				if (ctx.StopOnFirstError)
				{
					return num;
				}
			}
		}
		return num;
	}

	public static long BlockMove(IRamLabMemory mem, RamLabRunContext ctx, string cachePolicy, int worker)
	{
		long lengthWords = mem.LengthWords;
		if (lengthWords < 16)
		{
			return 0L;
		}
		long num = lengthWords / 2;
		long num2 = 0L;
		if (!WritePatternRange(mem, 0L, num, ctx.Seed, ctx.Pass, ctx))
		{
			return num2;
		}
		ulong[] array = new ulong[(num > 1024) ? 1024 : num];
		for (long num3 = 0L; num3 < num; num3 += array.Length)
		{
			if ((num3 & 0xFFFFF) == 0L && ctx.Checkpoint(num3, num))
			{
				return num2;
			}
			long num4 = Math.Min(array.Length, num - num3);
			for (long num5 = 0L; num5 < num4; num5++)
			{
				array[num5] = mem.Read(num3 + num5);
			}
			for (long num6 = 0L; num6 < num4; num6++)
			{
				mem.Write(num + num3 + num6, array[num6]);
			}
		}
		for (long num7 = 0L; num7 < num; num7++)
		{
			if ((num7 & 0xFFFF) == 0L && ctx.Checkpoint(num7, num))
			{
				return num2;
			}
			ulong num8 = PatternFor(ctx.Seed, ctx.Pass, num7);
			ulong num9 = mem.Read(num + num7);
			if (num9 != num8)
			{
				num2++;
				ctx.RecordWithConfirm(mem, "block-move", "copy", num + num7, num8, num9, cachePolicy, worker, mem.AllocationId);
				if (ctx.StopOnFirstError)
				{
					return num2;
				}
			}
		}
		long num10 = lengthWords / 4;
		long num11 = Math.Min(num, lengthWords - num10);
		ulong[] array2 = new ulong[(num11 > 4096) ? 4096 : num11];
		long num12 = num11;
		while (num12 > 0)
		{
			long num13 = Math.Min(array2.Length, num12);
			num12 -= num13;
			if (ctx.Checkpoint(num12, num11))
			{
				return num2;
			}
			for (long num14 = 0L; num14 < num13; num14++)
			{
				array2[num14] = mem.Read(num12 + num14);
			}
			for (long num15 = 0L; num15 < num13; num15++)
			{
				mem.Write(num10 + num12 + num15, array2[num15]);
			}
		}
		for (long num16 = 0L; num16 < num11; num16++)
		{
			if ((num16 & 0xFFFF) == 0L && ctx.Checkpoint(num16, num11))
			{
				return num2;
			}
			ulong num17 = PatternFor(ctx.Seed, ctx.Pass, num16);
			ulong num18 = mem.Read(num10 + num16);
			if (num18 != num17)
			{
				num2++;
				ctx.RecordWithConfirm(mem, "block-move", "overlap", num10 + num16, num17, num18, cachePolicy, worker, mem.AllocationId);
				if (ctx.StopOnFirstError)
				{
					return num2;
				}
			}
		}
		if (lengthWords >= 2)
		{
			mem.Write(lengthWords - 1, PatternFor(ctx.Seed, ctx.Pass, lengthWords - 1));
			if (mem.Read(lengthWords - 1) != PatternFor(ctx.Seed, ctx.Pass, lengthWords - 1))
			{
				num2++;
				ctx.RecordWithConfirm(mem, "block-move", "tail", lengthWords - 1, PatternFor(ctx.Seed, ctx.Pass, lengthWords - 1), mem.Read(lengthWords - 1), cachePolicy, worker, mem.AllocationId);
			}
		}
		return num2;
	}

	public static long Stride(IRamLabMemory mem, RamLabRunContext ctx, string cachePolicy, int worker)
	{
		long lengthWords = mem.LengthWords;
		long num = 0L;
		long[] array = new long[5] { 1L, 3L, 7L, 64L, 1024L };
		for (int i = 0; i < array.Length; i++)
		{
			long num2 = array[i];
			if (CheckCancel(ctx))
			{
				return num;
			}
			for (long num3 = 0L; num3 < num2; num3++)
			{
				for (long num4 = num3; num4 < lengthWords; num4 += num2)
				{
					if ((num4 & 0xFFFF) == 0L && ctx.Checkpoint(num4, lengthWords))
					{
						return num;
					}
					mem.Write(num4, ctx.Pattern(num4) ^ (ulong)num2);
				}
				for (long num5 = num3; num5 < lengthWords; num5 += num2)
				{
					if ((num5 & 0xFFFF) == 0L && ctx.Checkpoint(num5, lengthWords))
					{
						return num;
					}
					ulong num6 = ctx.Pattern(num5) ^ (ulong)num2;
					ulong num7 = mem.Read(num5);
					if (num7 != num6)
					{
						num++;
						ctx.RecordWithConfirm(mem, "stride", "stride-" + num2, num5, num6, num7, cachePolicy, worker, mem.AllocationId);
						if (ctx.StopOnFirstError)
						{
							return num;
						}
					}
				}
			}
		}
		return num;
	}

	public static long NarrowAccess(RamLabRunContext ctx, string cachePolicy, int worker)
	{
		byte[] buf = new byte[1048576];
		long errs = 0L;
		Action<int, ulong, int> action = (int off, ulong exp, int width) =>
		{
			ulong num = 0uL;
			num = width switch
			{
				1 => buf[off], 
				2 => BitConverter.ToUInt16(buf, off), 
				4 => BitConverter.ToUInt32(buf, off), 
				_ => BitConverter.ToUInt64(buf, off), 
			};
			if (num != exp)
			{
				errs++;
				ctx.Record("narrow", "width-" + width, off / 8, exp, num, cachePolicy, worker, 131072L, "narrow-scratch");
			}
		};
		buf[0] = 165;
		action(0, 165uL, 1);
		buf[4095] = 90;
		action(4095, 90uL, 1);
		buf[4096] = 60;
		action(4096, 60uL, 1);
		buf[1048575] = 195;
		action(1048575, 195uL, 1);
		Array.Copy(BitConverter.GetBytes((ushort)48879), 0, buf, 4094, 2);
		action(4094, 48879uL, 2);
		Array.Copy(BitConverter.GetBytes(3735928559u), 0, buf, 4096, 4);
		action(4096, 3735928559uL, 4);
		Array.Copy(BitConverter.GetBytes(81985529216486895uL), 0, buf, 1048568, 8);
		action(1048568, 81985529216486895uL, 8);
		return errs;
	}

	public static long Dwell(IRamLabMemory mem, RamLabRunContext ctx, int dwellMilliseconds, string cachePolicy, int worker)
	{
		long lengthWords = mem.LengthWords;
		long num = 0L;
		if (!WritePatternRange(mem, 0L, lengthWords, ctx.Seed, ctx.Pass, ctx))
		{
			return num;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		long num2;
		for (num2 = 0L; num2 < dwellMilliseconds; num2 = stopwatch.ElapsedMilliseconds)
		{
			if (CheckCancel(ctx))
			{
				return num;
			}
			ctx.WaitIfPaused();
			Thread.Sleep((int)Math.Min(100L, dwellMilliseconds - num2));
		}
		for (long num3 = 0L; num3 < lengthWords; num3++)
		{
			if ((num3 & 0xFFFF) == 0L && ctx.Checkpoint(num3, lengthWords))
			{
				return num;
			}
			ulong num4 = PatternFor(ctx.Seed, ctx.Pass, num3);
			ulong num5 = mem.Read(num3);
			if (num5 != num4)
			{
				num++;
				ctx.RecordWithConfirm(mem, "dwell", "after-" + num2 + "ms", num3, num4, num5, cachePolicy, worker, mem.AllocationId);
				if (ctx.StopOnFirstError)
				{
					return num;
				}
			}
		}
		return num;
	}

	public static long MixedTraffic(IRamLabMemory mem, RamLabRunContext ctx, long operations, string cachePolicy, int worker)
	{
		long lengthWords = mem.LengthWords;
		if (lengthWords == 0L)
		{
			return 0L;
		}
		long num = 0L;
		RamLabPrng ramLabPrng = new RamLabPrng(ctx.Seed ^ 0x5DEECE66DL ^ (ulong)ctx.Pass);
		for (long num2 = 0L; num2 < operations; num2++)
		{
			if ((num2 & 0x3FFF) == 0L && ctx.Checkpoint(num2, operations))
			{
				return num;
			}
			long num3 = (long)(ramLabPrng.Next() % (ulong)lengthWords);
			switch ((int)(num2 % 4))
			{
			case 0:
				mem.Write(num3, PatternFor(ctx.Seed, ctx.Pass, num3));
				break;
			case 1:
				if (mem.Read(num3) != ulong.MaxValue)
				{
				}
				break;
			case 2:
			{
				long index = (num3 + lengthWords / 2) % lengthWords;
				mem.Write(index, mem.Read(num3));
				break;
			}
			default:
				mem.Read(num3);
				_ = -1;
				break;
			}
		}
		for (long num4 = 0L; num4 < lengthWords; num4++)
		{
			if ((num4 & 0xFFFF) == 0L && ctx.Checkpoint(num4, lengthWords))
			{
				return num;
			}
			ulong num5 = mem.Read(num4);
			ulong num6 = mem.Read(num4);
			if (num5 != num6)
			{
				num++;
				ctx.RecordWithConfirm(mem, "mixed", "reread", num4, num5, num6, cachePolicy, worker, mem.AllocationId);
				if (ctx.StopOnFirstError)
				{
					return num;
				}
			}
		}
		return num;
	}

	public static long CrossWorkerHandoff(IRamLabMemory mem, RamLabRunContext ctx, string cachePolicy)
	{
		long n = mem.LengthWords;
		if (n < 4)
		{
			return 0L;
		}
		long half = n / 2;
		long errs = 0L;
		Barrier barrier = new Barrier(2);
		Exception workerEx = null;
		bool flag = false;
		Task task = Task.Run(() =>
		{
			try
			{
				for (long num5 = 0L; num5 < half; num5++)
				{
					mem.Write(num5, PatternFor(ctx.Seed, ctx.Pass, num5));
				}
				if (!barrier.SignalAndWait(TimeSpan.FromSeconds(30L)))
				{
					throw new TimeoutException("Barrier timeout (worker A).");
				}
				for (long num6 = half; num6 < n; num6++)
				{
					ulong num7 = PatternFor(ctx.Seed, ctx.Pass, num6);
					ulong num8 = mem.Read(num6);
					if (num8 != num7)
					{
						lock (ctx)
						{
							errs++;
							ctx.RecordWithConfirm(mem, "handoff", "a-verifies-b", num6, num7, num8, cachePolicy, 0, mem.AllocationId);
						}
					}
				}
			}
			catch (Exception ex2)
			{
				workerEx = ex2;
			}
		});
		try
		{
			for (long num = half; num < n; num++)
			{
				mem.Write(num, PatternFor(ctx.Seed, ctx.Pass, num));
			}
			if (!barrier.SignalAndWait(TimeSpan.FromSeconds(30L)))
			{
				throw new TimeoutException("Barrier timeout (worker B).");
			}
			for (long num2 = 0L; num2 < half; num2++)
			{
				ulong num3 = PatternFor(ctx.Seed, ctx.Pass, num2);
				ulong num4 = mem.Read(num2);
				if (num4 != num3)
				{
					lock (ctx)
					{
						errs++;
						ctx.RecordWithConfirm(mem, "handoff", "b-verifies-a", num2, num3, num4, cachePolicy, 1, mem.AllocationId);
					}
				}
			}
			flag = task.Wait(TimeSpan.FromSeconds(30L));
		}
		catch (Exception ex)
		{
			workerEx = workerEx ?? ex;
		}
		if (workerEx != null)
		{
			throw new InvalidOperationException("Cross-worker handoff thất bại thực thi (không phải PASS): " + workerEx.Message, workerEx);
		}
		if (!flag)
		{
			throw new TimeoutException("Worker A chưa hoàn tất trong 30 giây — cross-worker handoff INCOMPLETE, KHÔNG tính PASS.");
		}
		return errs;
	}

	public static RamLabRunResult RunPreset(RamLabRunRequest req)
	{
		RamLabRunResult ramLabRunResult = new RamLabRunResult
		{
			Coverage = req.Coverage
		};
		Stopwatch stopwatch = Stopwatch.StartNew();
		RamLabRunContext ramLabRunContext = new RamLabRunContext
		{
			SessionId = req.SessionId,
			RunId = Guid.NewGuid().ToString(),
			Seed = ((req.Preset != null) ? req.Preset.Seed : 305419896),
			Pass = 1,
			Cancellation = req.Cancellation,
			PauseEvent = req.PauseEvent,
			Progress = req.Progress,
			MarchTrace = req.MarchTrace,
			ConfirmErrors = req.ConfirmErrors,
			StopOnFirstError = (req.Preset != null && req.Preset.StopMode == RamDeepStopMode.StopOnFirstError)
		};
		RamDeepPreset preset = req.Preset;
		IRamLabMemory memory = req.Memory;
		try
		{
			if (preset == null || memory == null)
			{
				throw new ArgumentException("Preset hoặc memory null.");
			}
			ramLabRunResult.Timeline.Add("Bắt đầu preset " + preset.Id + " (seed=" + ramLabRunContext.Seed.ToString("X") + ").");
			long num = (preset.TimeBudgetMinutes.HasValue ? ((long)preset.TimeBudgetMinutes.Value * 60L * 1000) : long.MaxValue);
			HashSet<string> hashSet = new HashSet<string>();
			bool flag = false;
			int num2 = preset.Phases.Count * Math.Max(1, preset.PassBudget);
			int num3 = 0;
			for (int i = 1; i <= Math.Max(1, preset.PassBudget); i++)
			{
				ramLabRunContext.Pass = i;
				foreach (RamDeepPhaseSpec phase in preset.Phases)
				{
					num3++;
					ramLabRunContext.WaitIfPaused();
					if (ramLabRunContext.Cancellation.IsCancellationRequested)
					{
						ramLabRunResult.Timeline.Add("Hủy ở pha " + phase.AlgorithmId + " (pass " + i + ").");
						goto end_IL_03da;
					}
					if (stopwatch.ElapsedMilliseconds > num)
					{
						ramLabRunResult.Timeline.Add("Hết time budget giữa pha " + phase.AlgorithmId + " → INCOMPLETE.");
						ramLabRunResult.IsPartial = true;
						goto end_IL_03da;
					}
					string cachePolicy = phase.CachePolicy.ToString();
					ramLabRunContext.PhaseId = phase.AlgorithmId ?? "";
					ramLabRunContext.PhaseIndex = num3 - 1;
					ramLabRunContext.TotalPhases = num2;
					long num4 = ((req.ParallelWorkers > 1 && IsPartitionablePhase(phase.AlgorithmId)) ? RunPhasePartitioned(memory, ramLabRunContext, phase, cachePolicy, req, req.ParallelWorkers) : RunPhase(memory, ramLabRunContext, phase, cachePolicy, req, 0));
					hashSet.Add(phase.AlgorithmId);
					if (!ramLabRunContext.Cancellation.IsCancellationRequested && (!ramLabRunContext.StopOnFirstError || num4 <= 0) && IsFullCoverageVerify(phase.AlgorithmId))
					{
						flag = true;
					}
					ramLabRunResult.Timeline.Add("Pha " + phase.AlgorithmId + " (pass " + i + "): " + num4 + " lỗi mới (tổng " + ramLabRunContext.Errors.Count + ").");
					ReportProgress(ramLabRunContext, phase.AlgorithmId, 1.0, (double)num3 / (double)Math.Max(1, num2), "Pha " + phase.NameVi + " xong.");
				}
				continue;
				end_IL_03da:
				break;
			}
			ramLabRunResult.ElapsedSeconds = stopwatch.Elapsed.TotalSeconds;
			ramLabRunResult.Errors = ramLabRunContext.Errors;
			ramLabRunResult.DroppedErrors = ramLabRunContext.DroppedErrors;
			req.Coverage.PatternCoverage = new List<string>(hashSet);
			req.Coverage.SweepKind = ((preset != null && preset.Id == "custom") ? RamDeepSweepKind.SampledSweep.ToString() : RamDeepSweepKind.FullSweep.ToString());
			if (flag && !ramLabRunResult.IsPartial && !ramLabRunContext.Cancellation.IsCancellationRequested)
			{
				req.Coverage.VerifiedBytes = req.Coverage.AllocatedBytes;
			}
			ramLabRunResult.Coverage = req.Coverage;
			bool isCancellationRequested = ramLabRunContext.Cancellation.IsCancellationRequested;
			if (ramLabRunContext.Errors.Count > 0)
			{
				ramLabRunResult.State = RamDeepResultState.ErrorsDetected;
				if (isCancellationRequested || ramLabRunResult.IsPartial)
				{
					ramLabRunResult.IsPartial = true;
				}
			}
			else if (isCancellationRequested || ramLabRunResult.IsPartial)
			{
				ramLabRunResult.State = RamDeepResultState.Incomplete;
				ramLabRunResult.IsPartial = true;
			}
			else
			{
				ramLabRunResult.State = RamDeepResultState.NoErrorsDetected;
			}
			ramLabRunResult.Timeline.Add("Kết thúc: " + ramLabRunResult.State.ToString() + " sau " + ramLabRunResult.ElapsedSeconds.ToString("F1") + "s.");
		}
		catch (Exception ex)
		{
			ramLabRunResult.State = RamDeepResultState.ExecutionFailed;
			ramLabRunResult.FailureReason = ex.Message;
			ramLabRunResult.Errors = ramLabRunContext.Errors;
			ramLabRunResult.DroppedErrors = ramLabRunContext.DroppedErrors;
			ramLabRunResult.ElapsedSeconds = stopwatch.Elapsed.TotalSeconds;
			ramLabRunResult.Timeline.Add("EXECUTION_FAILED: " + ex.Message);
		}
		return ramLabRunResult;
	}

	private static bool IsPartitionablePhase(string algorithmId)
	{
		switch (algorithmId)
		{
		case "march-b":
		case "march-c":
		case "random":
		case "stride":
		case "solid":
		case "checkerboard":
		case "moving-inversions":
		case "moving-inversions-random":
			return true;
		default:
			return false;
		}
	}

	private static bool IsFullCoverageVerify(string algorithmId)
	{
		switch (algorithmId)
		{
		case "walking":
		case "march-c":
		case "march-b":
		case "handoff":
		case "random":
		case "stride":
		case "solid":
		case "checkerboard":
		case "moving-inversions":
		case "moving-inversions-random":
			return true;
		default:
			return false;
		}
	}

	private static long RunPhasePartitioned(IRamLabMemory mem, RamLabRunContext ctx, RamDeepPhaseSpec phase, string cachePolicy, RamLabRunRequest req, int workers)
	{
		long lengthWords = mem.LengthWords;
		if (workers < 2)
		{
			return RunPhase(mem, ctx, phase, cachePolicy, req, 0);
		}
		if (lengthWords < workers * 4096)
		{
			return RunPhase(mem, ctx, phase, cachePolicy, req, 0);
		}
		workers = (int)Math.Min(workers, Math.Max(1L, lengthWords / 4096));
		Task<PartitionResult>[] array = new Task<PartitionResult>[workers];
		for (int i = 0; i < workers; i++)
		{
			long start = lengthWords * i / workers;
			long end = lengthWords * (i + 1) / workers;
			int wid = i;
			array[i] = Task.Run(() =>
			{
				RamLabRunContext ramLabRunContext = new RamLabRunContext
				{
					SessionId = ctx.SessionId,
					RunId = ctx.RunId,
					Seed = ctx.Seed,
					Pass = ctx.Pass,
					IndexBase = start,
					Cancellation = ctx.Cancellation,
					PauseEvent = ctx.PauseEvent,
					Progress = null,
					MarchTrace = ctx.MarchTrace,
					ConfirmErrors = ctx.ConfirmErrors,
					MaxStoredErrors = ctx.MaxStoredErrors,
					StopOnFirstError = ctx.StopOnFirstError
				};
				long found = RunPhase(new SliceMemory(mem, start, end - start), ramLabRunContext, phase, cachePolicy, req, wid);
				return new PartitionResult
				{
					Start = start,
					Found = found,
					Errors = ramLabRunContext.Errors,
					Dropped = ramLabRunContext.DroppedErrors
				};
			});
		}
		Task[] array2 = array;
		Task.WaitAll((ReadOnlySpan<Task>)array2);
		long num = 0L;
		Task<PartitionResult>[] array3 = array;
		for (int num2 = 0; num2 < array3.Length; num2++)
		{
			PartitionResult result = array3[num2].Result;
			num += result.Found;
			int count = ctx.Errors.Count;
			foreach (RamDeepErrorRecord error in result.Errors)
			{
				if (ctx.Errors.Count >= ctx.MaxStoredErrors)
				{
					ctx.DroppedErrors++;
					continue;
				}
				error.ByteOffset += result.Start * 8;
				error.VirtualAddress = "VA+0x" + error.ByteOffset.ToString("X");
				if (error.ConfirmsRecordIndex >= 0)
				{
					error.ConfirmsRecordIndex += count;
				}
				ctx.Errors.Add(error);
			}
			ctx.DroppedErrors += result.Dropped;
		}
		return num;
	}

	private static long RunPhase(IRamLabMemory mem, RamLabRunContext ctx, RamDeepPhaseSpec phase, string cachePolicy, RamLabRunRequest req, int worker)
	{
		string text = phase.AlgorithmId ?? "";
		switch (text)
		{
		case "address-derived":
			return AddressDerived(mem, ctx, cachePolicy, worker);
		case "walking":
			return Walking(mem, ctx, ones: true, sampled: false, cachePolicy, worker) + Walking(mem, ctx, ones: false, sampled: false, cachePolicy, worker);
		case "walking-sampled":
			return Walking(mem, ctx, ones: true, sampled: true, cachePolicy, worker) + Walking(mem, ctx, ones: false, sampled: true, cachePolicy, worker);
		case "solid":
		case "checkerboard":
			return SolidCheckerboard(mem, ctx, cachePolicy, worker);
		case "moving-inversions":
			return MovingInversions(mem, ctx, "fixed", cachePolicy, worker);
		case "moving-inversions-random":
			return MovingInversions(mem, ctx, "random", cachePolicy, worker);
		case "march-c":
			return MarchC(mem, ctx, cachePolicy, worker);
		case "march-b":
			return MarchB(mem, ctx, cachePolicy, worker);
		case "address-line":
			return AddressLine(mem, ctx, cachePolicy, worker);
		case "random":
			return RandomReproducible(mem, ctx, cachePolicy, worker);
		case "block-move":
			return BlockMove(mem, ctx, cachePolicy, worker);
		case "stride":
			return Stride(mem, ctx, cachePolicy, worker);
		case "narrow":
			return NarrowAccess(ctx, cachePolicy, worker);
		case "dwell":
		{
			int dwellMilliseconds = ((req.DwellMillisecondsOverride >= 0) ? req.DwellMillisecondsOverride : (phase.DwellMinutes * 60 * 1000));
			return Dwell(mem, ctx, dwellMilliseconds, cachePolicy, worker);
		}
		case "mixed":
			return MixedTraffic(mem, ctx, Math.Max(1000L, mem.LengthWords / 4), cachePolicy, worker);
		case "handoff":
			return CrossWorkerHandoff(mem, ctx, cachePolicy);
		case "confirm":
			return ConfirmRetest(mem, ctx, cachePolicy, worker);
		default:
			throw new ArgumentException("AlgorithmId không hỗ trợ: " + text);
		}
	}

	private static long ConfirmRetest(IRamLabMemory mem, RamLabRunContext ctx, string cachePolicy, int worker)
	{
		List<long> list = new List<long>();
		foreach (RamDeepErrorRecord error in ctx.Errors)
		{
			if (!error.IsReread)
			{
				list.Add(error.ByteOffset / 8);
			}
		}
		long num = 0L;
		HashSet<long> hashSet = new HashSet<long>();
		foreach (long item in list)
		{
			for (long num2 = Math.Max(0L, item - 8); num2 < Math.Min(mem.LengthWords, item + 9); num2++)
			{
				if (hashSet.Add(num2))
				{
					ulong num3 = PatternFor(ctx.Seed, ctx.Pass, num2);
					mem.Write(num2, num3);
					ulong num4 = mem.Read(num2);
					if (num4 != num3)
					{
						num++;
						ctx.RecordWithConfirm(mem, "confirm", "same-seed", num2, num3, num4, cachePolicy, worker, mem.AllocationId);
					}
					ulong num5 = ~PatternFor(ctx.Seed ^ 0x9E3779B97F4A7C15uL, ctx.Pass, num2);
					mem.Write(num2, num5);
					ulong num6 = mem.Read(num2);
					if (num6 != num5)
					{
						num++;
						ctx.RecordWithConfirm(mem, "confirm", "other-seed-complement", num2, num5, num6, cachePolicy, worker, mem.AllocationId);
					}
				}
			}
		}
		return num;
	}
}
