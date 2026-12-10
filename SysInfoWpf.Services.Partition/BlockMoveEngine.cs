using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.Partition;

public static class BlockMoveEngine
{
	public const int DefaultChunk = 33554432;

	public const int IoBlock = 8388608;

	public const int RangeAlign = 4096;

	public const int MergeGap = 262144;

	private static readonly List<(int Off, int Len)> NoPieces = new List<(int, int)>();

	public static int ChunkFor(long delta, int sectorSize = 4096)
	{
		long val = Math.Abs(delta);
		long num = Math.Min(33554432L, val) / sectorSize * sectorSize;
		if (num < sectorSize)
		{
			throw new InvalidOperationException("Khoảng dời quá nhỏ (< 1 sector).");
		}
		return (int)num;
	}

	private static long ChunkStart(MoveJournal j, long k)
	{
		long chunkCount = j.ChunkCount;
		return ((j.NewOffset > j.OldOffset) ? (chunkCount - 1 - k) : k) * j.ChunkSize;
	}

	private static List<(int Off, int Len)> Whole(int len)
	{
		return new List<(int, int)> { (0, len) };
	}

	public static void Run(IBlockDevice dev, MoveJournal j, Action<MoveJournal> save, Action<double> progress = null, long stopAfter = -1L, Func<long, int, bool> needCopy = null, Action<string> append = null, IBlockDevice prefetchDev = null, Func<long, int, List<(int Off, int Len)>> ranges = null)
	{
		Stopwatch sw = new Stopwatch();
		if (j.Length <= 0 || j.OldOffset == j.NewOffset || j.MetadataOnly)
		{
			j.CopyDone = true;
			j.State = "copied";
			save(j);
			SafeProgress(progress, 1.0);
			return;
		}
		if (Math.Abs(j.NewOffset - j.OldOffset) < j.ChunkSize)
		{
			throw new InvalidOperationException("Cỡ khối lớn hơn khoảng dời - không an toàn.");
		}
		if (j.NewOffset + j.Length > dev.Length || j.OldOffset + j.Length > dev.Length || j.NewOffset < 0)
		{
			throw new InvalidOperationException("Vùng dời vượt ngoài ổ.");
		}
		bool flag = prefetchDev != null && Math.Abs(j.NewOffset - j.OldOffset) >= 2L * (long)j.ChunkSize;
		Stack<byte[]> pool = new Stack<byte[]>();
		for (int i = 0; i < ((prefetchDev == null) ? 1 : (flag ? 3 : 2)); i++)
		{
			pool.Push(new byte[j.ChunkSize]);
		}
		byte[] chk = new byte[j.ChunkSize];
		byte[] io = new byte[Math.Min(8388608, j.ChunkSize)];
		byte[] array = ((prefetchDev != null) ? new byte[Math.Min(8388608, j.ChunkSize)] : null);
		byte[] vIo = (flag ? new byte[Math.Min(8388608, j.ChunkSize)] : null);
		Task task = null;
		long num = -1L;
		byte[] array2 = null;
		object pfGate = new object();
		Task<bool> vf = null;
		long vfK = -1L;
		byte[] vfBuf = null;
		long vfBytes = 0L;
		double vfMs = 0.0;
		long cacheK = -1L;
		List<(int Off, int Len)> cacheP = null;
		j.State = "copying";
		save(j);
		long num2 = 0L;
		long chunksDone = j.ChunksDone;
		try
		{
			for (long num3 = j.ChunksDone; num3 < j.ChunkCount; num3++)
			{
				long num4 = ChunkStart(j, num3);
				List<(int, int)> list = Pieces(num3);
				if (list.Count == 0)
				{
					if (vf == null)
					{
						j.ChunksDone = num3 + 1;
					}
					j.SkippedChunks++;
					if (vf == null && j.ChunksDone - chunksDone >= 4096)
					{
						Mark("D " + j.ChunksDone);
						chunksDone = j.ChunksDone;
					}
					SafeProgress(progress, (double)(num3 + 1) / (double)j.ChunkCount);
					continue;
				}
				if (vf != null && num3 != vfK + 1)
				{
					FinishVerify();
					chunksDone = j.ChunksDone;
				}
				if (vf == null && j.ChunksDone < num3)
				{
					j.ChunksDone = num3;
				}
				if (vf == null && j.ChunksDone > chunksDone)
				{
					Mark("D " + j.ChunksDone);
					chunksDone = j.ChunksDone;
				}
				j.IntentChunk = num3;
				Mark("I " + num3);
				int num5 = 0;
				foreach (var item2 in list)
				{
					num5 += item2.Item2;
				}
				sw.Restart();
				byte[] array3;
				if (task != null && num == num3)
				{
					try
					{
						task.Wait();
					}
					catch (AggregateException ex)
					{
						throw ex.InnerException ?? ex;
					}
					array3 = array2;
				}
				else
				{
					array3 = pool.Pop();
					ReadPieces(dev, j.OldOffset + num4, array3, list, io);
					if (task != null)
					{
						try
						{
							task.Wait();
						}
						catch (Exception ex2)
						{
							Diag.Silent("BlockMoveEngine.Catch", ex2);
						}
						pool.Push(array2);
					}
				}
				task = null;
				array2 = null;
				j.MsRead += sw.Elapsed.TotalMilliseconds;
				j.BytesRead += num5;
				if (prefetchDev != null && pool.Count > 0)
				{
					long num6 = NextCopy(num3 + 1);
					if (num6 >= 0)
					{
						long ns = ChunkStart(j, num6);
						List<(int Off, int Len)> npcs = Pieces(num6);
						byte[] target = pool.Pop();
						byte[] tio = array;
						num = num6;
						array2 = target;
						task = Task.Run(() =>
						{
							lock (pfGate)
							{
								ReadPieces(prefetchDev, j.OldOffset + ns, target, npcs, tio);
							}
						});
					}
				}
				sw.Restart();
				WritePieces(dev, j.NewOffset + num4, array3, list, io);
				j.MsWrite += sw.Elapsed.TotalMilliseconds;
				j.BytesWritten += num5;
				if (append == null || !dev.WriteThrough)
				{
					sw.Restart();
					dev.Flush();
					j.MsFlush += sw.Elapsed.TotalMilliseconds;
				}
				if (stopAfter >= 0 && ++num2 > stopAfter)
				{
					throw new IOException("Giả lập mất điện");
				}
				j.ChunksCopied++;
				j.Pieces += list.Count;
				if (flag)
				{
					FinishVerify();
					chunksDone = j.ChunksDone;
					long num7 = num3;
					byte[] vb = array3;
					List<(int Off, int Len)> vp = list;
					long vbase = j.NewOffset + num4;
					vfK = num7;
					vfBuf = vb;
					vfBytes = num5;
					vf = Task.Run(() =>
					{
						Stopwatch stopwatch = Stopwatch.StartNew();
						lock (pfGate)
						{
							ReadPieces(prefetchDev, vbase, chk, vp, vIo);
						}
						bool result = true;
						foreach (var item3 in vp)
						{
							if (!((ReadOnlySpan<byte>)chk.AsSpan(item3.Off, item3.Len)).SequenceEqual((ReadOnlySpan<byte>)vb.AsSpan(item3.Off, item3.Len)))
							{
								result = false;
								break;
							}
						}
						vfMs = stopwatch.Elapsed.TotalMilliseconds;
						return result;
					});
				}
				else
				{
					sw.Restart();
					ReadPieces(dev, j.NewOffset + num4, chk, list, io);
					j.MsVerify += sw.Elapsed.TotalMilliseconds;
					j.BytesVerified += num5;
					foreach (var item4 in list)
					{
						if (!((ReadOnlySpan<byte>)chk.AsSpan(item4.Item1, item4.Item2)).SequenceEqual((ReadOnlySpan<byte>)array3.AsSpan(item4.Item1, item4.Item2)))
						{
							throw new IOException("Đọc lại không khớp tại khối " + num3 + " - ổ có lỗi ghi. ĐÃ DỪNG (có thể chạy tiếp sau khi kiểm tra ổ).");
						}
					}
					j.ChunksDone = num3 + 1;
					j.IntentChunk = -1L;
					Mark("D " + j.ChunksDone);
					chunksDone = j.ChunksDone;
					pool.Push(array3);
				}
				SafeProgress(progress, (double)(num3 + 1) / (double)j.ChunkCount);
			}
			FinishVerify();
			if (j.ChunksDone < j.ChunkCount)
			{
				j.ChunksDone = j.ChunkCount;
				Mark("D " + j.ChunksDone);
			}
		}
		finally
		{
			try
			{
				task?.Wait();
			}
			catch (Exception ex3)
			{
				Diag.Silent("BlockMoveEngine.Catch", ex3);
			}
			try
			{
				vf?.Wait();
			}
			catch (Exception ex4)
			{
				Diag.Silent("BlockMoveEngine.Catch", ex4);
			}
		}
		sw.Restart();
		dev.Flush();
		j.MsFlush += sw.Elapsed.TotalMilliseconds;
		j.CopyDone = true;
		j.State = "copied";
		save(j);
		void FinishVerify()
		{
			if (vf != null)
			{
				bool result;
				try
				{
					result = vf.Result;
				}
				catch (AggregateException ex5)
				{
					throw ex5.InnerException ?? ex5;
				}
				long num8 = vfK;
				byte[] item = vfBuf;
				vf = null;
				vfBuf = null;
				j.MsVerify += vfMs;
				j.BytesVerified += vfBytes;
				if (!result)
				{
					throw new IOException("Đọc lại không khớp tại khối " + num8 + " - ổ có lỗi ghi. ĐÃ DỪNG (có thể chạy tiếp sau khi kiểm tra ổ).");
				}
				if (j.ChunksDone < num8 + 1)
				{
					j.ChunksDone = num8 + 1;
				}
				if (j.IntentChunk == num8)
				{
					j.IntentChunk = -1L;
				}
				Mark("D " + (num8 + 1));
				pool.Push(item);
			}
		}
		void Jr(Action a)
		{
			sw.Restart();
			a();
			j.MsJournal += sw.Elapsed.TotalMilliseconds;
			j.JournalWrites++;
		}
		void Mark(string line)
		{
			Jr(() =>
			{
				if (append != null)
				{
					append(line);
				}
				else
				{
					save(j);
				}
			});
		}
		long NextCopy(long from)
		{
			for (long num8 = from; num8 < j.ChunkCount; num8++)
			{
				if (Pieces(num8).Count > 0)
				{
					return num8;
				}
			}
			return -1L;
		}
		List<(int Off, int Len)> Pieces(long k)
		{
			if (k == cacheK)
			{
				return cacheP;
			}
			long num8 = ChunkStart(j, k);
			int num9 = (int)Math.Min(j.ChunkSize, j.Length - num8);
			List<(int, int)> list2;
			if (num8 == 0L || num8 + num9 >= j.Length || (needCopy == null && ranges == null))
			{
				list2 = Whole(num9);
			}
			else if (ranges == null)
			{
				list2 = (needCopy(num8, num9) ? Whole(num9) : NoPieces);
			}
			else
			{
				list2 = CheckPieces(ranges(num8, num9), num9);
			}
			cacheK = k;
			cacheP = list2;
			return list2;
		}
	}

	private static List<(int Off, int Len)> CheckPieces(List<(int Off, int Len)> p, int chunkLen)
	{
		if (p == null)
		{
			return Whole(chunkLen);
		}
		int num = 0;
		foreach (var (num2, num3) in p)
		{
			if (num3 <= 0 || num2 < num || (long)num2 + (long)num3 > chunkLen || num2 % 512 != 0 || (num3 % 512 != 0 && num2 + num3 != chunkLen))
			{
				throw new InvalidOperationException("Danh sách đoạn cluster không hợp lệ (" + num2 + "+" + num3 + " trong khối " + chunkLen + ") - dừng để an toàn.");
			}
			num = num2 + num3;
		}
		return p;
	}

	private static void ReadPieces(IBlockDevice d, long baseOff, byte[] dst, List<(int Off, int Len)> pcs, byte[] io)
	{
		foreach (var pc in pcs)
		{
			int item = pc.Off;
			int item2 = pc.Len;
			int num;
			for (int i = 0; i < item2; i += num)
			{
				num = Math.Min(io.Length, item2 - i);
				if (item == 0 && i == 0 && num == item2 && item2 == dst.Length)
				{
					d.Read(baseOff, dst, item2);
					break;
				}
				d.Read(baseOff + item + i, io, num);
				Buffer.BlockCopy(io, 0, dst, item + i, num);
			}
		}
	}

	private static void WritePieces(IBlockDevice d, long baseOff, byte[] src, List<(int Off, int Len)> pcs, byte[] io)
	{
		foreach (var pc in pcs)
		{
			int item = pc.Off;
			int item2 = pc.Len;
			int num;
			for (int i = 0; i < item2; i += num)
			{
				num = Math.Min(io.Length, item2 - i);
				if (item == 0 && i == 0 && num == item2 && item2 == src.Length)
				{
					d.Write(baseOff, src, item2);
					break;
				}
				Buffer.BlockCopy(src, item + i, io, 0, num);
				d.Write(baseOff + item + i, io, num);
			}
		}
	}

	public static Func<long, int, List<(int Off, int Len)>> RangesFromBitmap(byte[] bitmap, long clusterCount, int clusterSize)
	{
		if (bitmap == null || clusterSize <= 0)
		{
			throw new ArgumentException("Bitmap không hợp lệ.");
		}
		return (long offset, int len) =>
		{
			List<(int Off, int Len)> res = new List<(int, int)>();
			long end = offset + len;
			long num = offset / clusterSize;
			long num2 = (end - 1) / clusterSize;
			int runStart = -1;
			int runEnd = -1;
			while (num <= num2)
			{
				if (num >= clusterCount)
				{
					Add(num * clusterSize, end);
					break;
				}
				if ((num & 7) == 0L && num + 8 <= Math.Min(clusterCount, num2 + 1) && bitmap[num >> 3] == 0)
				{
					num += 8;
				}
				else if ((bitmap[num >> 3] & (1 << (int)(num & 7))) == 0)
				{
					num++;
				}
				else
				{
					long num3 = num;
					for (; num <= num2 && num < clusterCount && (bitmap[num >> 3] & (1 << (int)(num & 7))) != 0; num++)
					{
					}
					Add(Math.Max(offset, num3 * clusterSize), Math.Min(end, num * clusterSize));
				}
			}
			if (runStart >= 0)
			{
				res.Add((runStart, runEnd - runStart));
			}
			return res;
			void Add(long a, long b)
			{
				long num4 = Math.Max(offset, a / 4096 * 4096);
				long num5 = Math.Min(end, (b + 4096 - 1) / 4096 * 4096);
				int num6 = (int)(num4 - offset);
				int num7 = (int)(num5 - offset);
				if (runStart >= 0 && num6 - runEnd < 262144)
				{
					runEnd = Math.Max(runEnd, num7);
				}
				else
				{
					if (runStart >= 0)
					{
						res.Add((runStart, runEnd - runStart));
					}
					runStart = num6;
					runEnd = num7;
				}
			}
		};
	}

	public static void Rollback(IBlockDevice dev, MoveJournal j, Action<MoveJournal> save, Action<double> progress = null)
	{
		if (j.TableUpdated)
		{
			throw new InvalidOperationException("Bảng phân vùng đã trỏ vị trí mới - không hoàn tác dữ liệu (phân vùng đã dùng được ở vị trí mới).");
		}
		long num = Math.Min(j.ChunkCount, j.ChunksDone + ((j.IntentChunk >= 0) ? 1 : 0));
		long lastW = Math.Max(j.IntentChunk, j.ChunksDone - 1);
		long wLo = 0L;
		long wHi = 0L;
		if (lastW >= 0)
		{
			long num2 = ChunkStart(j, lastW);
			if (j.NewOffset > j.OldOffset)
			{
				wLo = j.NewOffset + num2;
				wHi = j.NewOffset + j.Length;
			}
			else
			{
				wLo = j.NewOffset;
				wHi = j.NewOffset + num2 + Math.Min(j.ChunkSize, j.Length - num2);
			}
		}
		byte[] array = new byte[j.ChunkSize];
		byte[] array2 = new byte[j.ChunkSize];
		j.State = "rolling-back";
		save(j);
		for (long num3 = j.RolledBack; num3 < num; num3++)
		{
			long num4 = num - 1 - num3;
			long num5 = ChunkStart(j, num4);
			int num6 = (int)Math.Min(j.ChunkSize, j.Length - num5);
			if ((j.IntentChunk == num4 && num4 >= j.ChunksDone) || !Overwritten(num4))
			{
				j.RolledBack = num3 + 1;
				save(j);
				continue;
			}
			dev.Read(j.NewOffset + num5, array, num6);
			dev.Write(j.OldOffset + num5, array, num6);
			dev.Flush();
			dev.Read(j.OldOffset + num5, array2, num6);
			for (int i = 0; i < num6; i++)
			{
				if (array2[i] != array[i])
				{
					throw new IOException("Đọc lại không khớp khi hoàn tác tại byte " + (j.OldOffset + num5 + i));
				}
			}
			j.RolledBack = num3 + 1;
			save(j);
			progress?.Invoke((double)j.RolledBack / (double)Math.Max(1L, num));
		}
		j.State = "rolled-back";
		j.ChunksDone = 0L;
		j.IntentChunk = -1L;
		save(j);
		bool Overwritten(long k)
		{
			if (lastW < 0)
			{
				return false;
			}
			long num7 = ChunkStart(j, k);
			long num8 = j.OldOffset + num7;
			long num9 = num8 + Math.Min(j.ChunkSize, j.Length - num7);
			if (num8 < wHi)
			{
				return wLo < num9;
			}
			return false;
		}
	}

	private static void SafeProgress(Action<double> p, double f)
	{
		if (p == null)
		{
			return;
		}
		try
		{
			p(f);
		}
		catch (Exception ex)
		{
			Diag.Silent("BlockMoveEngine.Catch", ex);
		}
	}

	public static Func<long, int, bool> FromBitmap(byte[] bitmap, long clusterCount, int clusterSize)
	{
		return (long offset, int len) =>
		{
			long num = offset / clusterSize;
			long num2 = (offset + len - 1) / clusterSize;
			if (num2 >= clusterCount)
			{
				return true;
			}
			for (long num3 = num; num3 <= num2; num3++)
			{
				if ((bitmap[num3 >> 3] & (1 << (int)(num3 & 7))) != 0)
				{
					return true;
				}
			}
			return false;
		};
	}

	public static string Hash(IBlockDevice dev, long offset, long length)
	{
		using SHA256 sHA = SHA256.Create();
		byte[] array = new byte[4194304];
		int num2;
		for (long num = 0L; num < length; num += num2)
		{
			num2 = (int)Math.Min(array.Length, length - num);
			dev.Read(offset + num, array, num2);
			sHA.TransformBlock(array, 0, num2, null, 0);
		}
		sHA.TransformFinalBlock(new byte[0], 0, 0);
		return Convert.ToHexString(sHA.Hash);
	}
}
