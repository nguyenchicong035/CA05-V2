using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.Partition;

public static class NtfsUndelete
{
	public sealed class Volume : IDisposable
	{
		public IBlockDevice Dev;

		public int Bps;

		public int ClusterSize;

		public int RecordSize;

		public List<(long Lcn, long Count)> MftRuns;

		public void Dispose()
		{
			Dev?.Dispose();
		}
	}

	internal sealed class Dir
	{
		public long Parent;

		public int ParentSeq;

		public string Name = "";

		public int Seq;
	}

	public const string RootFolder = "\\Thư mục gốc (Root)";

	public const string ExactCarveLabel = "Quét sâu - đủ cấu trúc tệp (cỡ chính xác)";

	private static readonly string[] Mp4TopBoxes = new string[18]
	{
		"ftyp", "moov", "mdat", "free", "skip", "wide", "uuid", "meta", "pnot", "udta",
		"moof", "mfra", "styp", "sidx", "pdin", "prft", "emsg", "ssix"
	};

	public const string RunsLostLabel = "Mất vị trí dữ liệu (NTFS đã xóa danh sách cụm) - hãy dùng Quét sâu";

	public const string RunsLostMessage = "NTFS đã xóa danh sách vị trí dữ liệu của tệp khi xóa (thường gặp với tệp lớn / phân mảnh nhiều) - không cứu được theo MFT. Hãy dùng Quét sâu (Signature Carving).";

	public const string ZeroDataMessage = "Dữ liệu đọc ra toàn số 0 - vùng đĩa đã bị xóa trắng (SSD đã TRIM sau khi xóa, hoặc bị ghi đè) - không cứu được.";

	public static bool ApplyFixups(byte[] rec, int bytesPerSector)
	{
		if (rec == null || rec.Length < 48 || Encoding.ASCII.GetString(rec, 0, 4) != "FILE")
		{
			return false;
		}
		int num = BitConverter.ToUInt16(rec, 4);
		int num2 = BitConverter.ToUInt16(rec, 6);
		if (num + num2 * 2 > rec.Length || num2 < 2)
		{
			return false;
		}
		ushort num3 = BitConverter.ToUInt16(rec, num);
		for (int i = 1; i < num2; i++)
		{
			int num4 = i * bytesPerSector - 2;
			if (num4 + 2 > rec.Length)
			{
				break;
			}
			if (BitConverter.ToUInt16(rec, num4) != num3)
			{
				return false;
			}
			rec[num4] = rec[num + i * 2];
			rec[num4 + 1] = rec[num + i * 2 + 1];
		}
		return true;
	}

	public static List<(long Lcn, long Count)> ParseRuns(byte[] b, int off, int end)
	{
		List<(long, long)> list = new List<(long, long)>();
		long num = 0L;
		while (off < end && b[off] != 0)
		{
			byte b2 = b[off];
			int num2 = b2 & 0xF;
			int num3 = b2 >> 4;
			off++;
			if (num2 == 0 || off + num2 + num3 > end)
			{
				break;
			}
			long num4 = 0L;
			for (int i = 0; i < num2; i++)
			{
				num4 |= (long)((ulong)b[off + i] << 8 * i);
			}
			off += num2;
			if (num3 == 0)
			{
				list.Add((-1L, num4));
				continue;
			}
			long num5 = 0L;
			for (int j = 0; j < num3; j++)
			{
				num5 |= (long)((ulong)b[off + j] << 8 * j);
			}
			if ((b[off + num3 - 1] & 0x80) != 0)
			{
				num5 -= 1L << 8 * num3;
			}
			off += num3;
			num += num5;
			list.Add((num, num4));
		}
		return list;
	}

	public static string ClassifyExtension(string fileName)
	{
		switch ((Path.GetExtension(fileName ?? "") ?? "").ToLowerInvariant())
		{
		case ".doc":
		case ".xls":
		case ".ppt":
		case ".pdf":
		case ".txt":
		case ".rtf":
		case ".csv":
		case ".sql":
		case ".xml":
		case ".docx":
		case ".xlsx":
		case ".pptx":
		case ".json":
		case ".md":
			return "Tài liệu";
		case ".jpg":
		case ".psd":
		case ".bmp":
		case ".png":
		case ".gif":
		case ".svg":
		case ".ico":
		case ".jpeg":
		case ".webp":
		case ".heic":
			return "Hình ảnh";
		case ".mov":
		case ".mp4":
		case ".mp3":
		case ".wmv":
		case ".avi":
		case ".mkv":
		case ".wav":
		case ".m4a":
		case ".flac":
			return "Video & Âm thanh";
		case ".iso":
		case ".zip":
		case ".rar":
		case ".tar":
		case ".7z":
		case ".gz":
			return "Tập tin nén";
		case ".dll":
		case ".exe":
		case ".msi":
		case ".ps1":
		case ".bat":
		case ".sys":
			return "Thực thi & Hệ thống";
		default:
			return "Khác";
		}
	}

	internal static bool TryParseDirectoryRecord(byte[] rec, out long parentRec, out string dirName)
	{
		int parentSeq;
		return TryParseDirectoryRecord(rec, out parentRec, out parentSeq, out dirName);
	}

	internal static bool TryParseDirectoryRecord(byte[] rec, out long parentRec, out int parentSeq, out string dirName)
	{
		parentRec = -1L;
		dirName = "";
		parentSeq = 0;
		if ((BitConverter.ToUInt16(rec, 22) & 2) == 0)
		{
			return false;
		}
		int i = BitConverter.ToUInt16(rec, 20);
		int num = -1;
		int num3;
		for (; i + 16 <= rec.Length; i += num3)
		{
			uint num2 = BitConverter.ToUInt32(rec, i);
			if (num2 == uint.MaxValue || num2 == 0)
			{
				break;
			}
			num3 = BitConverter.ToInt32(rec, i + 4);
			if (num3 <= 0 || i + num3 > rec.Length)
			{
				break;
			}
			bool flag = rec[i + 8] != 0;
			if (num2 != 48 || flag)
			{
				continue;
			}
			int num4 = i + BitConverter.ToUInt16(rec, i + 20);
			if (num4 + 66 <= rec.Length)
			{
				long num5 = BitConverter.ToInt64(rec, num4);
				long num6 = num5 & 0xFFFFFFFFFFFFL;
				int num7 = rec[num4 + 64];
				int num8 = rec[num4 + 65];
				if (num4 + 66 + num7 * 2 <= rec.Length && (num8 != 2 || num < 0))
				{
					dirName = Encoding.Unicode.GetString(rec, num4 + 66, num7 * 2);
					parentRec = num6;
					parentSeq = (int)(num5 >>> 48);
					num = num8;
				}
			}
		}
		return dirName.Length > 0;
	}

	internal static string PeekName(byte[] rec)
	{
		int i = BitConverter.ToUInt16(rec, 20);
		int num = -1;
		string result = null;
		int num3;
		for (; i + 16 <= rec.Length; i += num3)
		{
			uint num2 = BitConverter.ToUInt32(rec, i);
			if (num2 == uint.MaxValue || num2 == 0)
			{
				break;
			}
			num3 = BitConverter.ToInt32(rec, i + 4);
			if (num3 <= 0 || i + num3 > rec.Length)
			{
				break;
			}
			if (num2 != 48 || rec[i + 8] != 0)
			{
				continue;
			}
			int num4 = i + BitConverter.ToUInt16(rec, i + 20);
			if (num4 + 66 <= rec.Length)
			{
				int num5 = rec[num4 + 64];
				int num6 = rec[num4 + 65];
				if (num4 + 66 + num5 * 2 <= rec.Length && (num6 != 2 || num < 0))
				{
					result = Encoding.Unicode.GetString(rec, num4 + 66, num5 * 2);
					num = num6;
				}
			}
		}
		return result;
	}

	public static DeletedFile ParseRecord(byte[] rec, long number, bool includeLive = false)
	{
		ushort num = BitConverter.ToUInt16(rec, 22);
		if ((num & 2) != 0)
		{
			return null;
		}
		bool flag = (num & 1) != 0;
		if (flag && !includeLive)
		{
			return null;
		}
		if ((BitConverter.ToInt64(rec, 32) & 0xFFFFFFFFFFFFL) != 0L)
		{
			return null;
		}
		int i = BitConverter.ToUInt16(rec, 20);
		DeletedFile deletedFile = new DeletedFile
		{
			Record = number,
			Deleted = !flag
		};
		int num2 = -1;
		bool flag2 = false;
		int num4;
		for (; i + 16 <= rec.Length; i += num4)
		{
			uint num3 = BitConverter.ToUInt32(rec, i);
			if (num3 == uint.MaxValue || num3 == 0)
			{
				break;
			}
			num4 = BitConverter.ToInt32(rec, i + 4);
			if (num4 <= 0 || i + num4 > rec.Length)
			{
				break;
			}
			bool flag3 = rec[i + 8] != 0;
			int num5 = rec[i + 9];
			if (num3 == 48 && !flag3)
			{
				int num6 = i + BitConverter.ToUInt16(rec, i + 20);
				if (num6 + 66 <= rec.Length)
				{
					long num7 = BitConverter.ToInt64(rec, num6);
					long parentRecord = num7 & 0xFFFFFFFFFFFFL;
					long num8 = BitConverter.ToInt64(rec, num6 + 24);
					long num9 = BitConverter.ToInt64(rec, num6 + 48);
					if (num9 > deletedFile.NameSize)
					{
						deletedFile.NameSize = num9;
					}
					int num10 = rec[num6 + 64];
					int num11 = rec[num6 + 65];
					if (num6 + 66 + num10 * 2 <= rec.Length && (num11 != 2 || num2 < 0))
					{
						deletedFile.Name = Encoding.Unicode.GetString(rec, num6 + 66, num10 * 2);
						deletedFile.ParentRecord = parentRecord;
						deletedFile.ParentSeq = (int)(num7 >>> 48);
						if (num8 > 0)
						{
							try
							{
								deletedFile.ModifiedUtc = DateTime.FromFileTimeUtc(num8);
							}
							catch (Exception ex)
							{
								Diag.Silent("NtfsUndelete.Catch", ex);
							}
						}
						num2 = num11;
					}
				}
			}
			if (num3 == 32)
			{
				if (!flag3)
				{
					int num12 = BitConverter.ToInt32(rec, i + 16);
					int num13 = i + BitConverter.ToUInt16(rec, i + 20);
					if (num12 > 0 && num13 + num12 <= rec.Length)
					{
						deletedFile.AttrList = ParseAttrList(rec, num13, num13 + num12);
					}
				}
				else if (i + 56 <= rec.Length)
				{
					deletedFile.AttrListSize = BitConverter.ToInt64(rec, i + 48);
					deletedFile.AttrListRuns = ParseRuns(rec, i + BitConverter.ToUInt16(rec, i + 32), i + num4);
				}
			}
			if (num3 != 128 || num5 != 0)
			{
				continue;
			}
			ushort num14 = BitConverter.ToUInt16(rec, i + 12);
			if ((num14 & 0xFF) != 0)
			{
				deletedFile.Compressed = true;
			}
			if ((num14 & 0x4000) != 0)
			{
				deletedFile.Encrypted = true;
			}
			if (!flag3)
			{
				if (!flag2)
				{
					int num15 = BitConverter.ToInt32(rec, i + 16);
					int num16 = i + BitConverter.ToUInt16(rec, i + 20);
					if (num16 + num15 <= rec.Length && num15 >= 0)
					{
						deletedFile.Resident = true;
						deletedFile.ResidentData = new byte[num15];
						Array.Copy(rec, num16, deletedFile.ResidentData, 0, num15);
						deletedFile.Size = num15;
					}
				}
				flag2 = true;
			}
			else
			{
				if (i + 56 > rec.Length)
				{
					continue;
				}
				long num17 = BitConverter.ToInt64(rec, i + 16);
				List<(long, long)> item = ParseRuns(rec, i + BitConverter.ToUInt16(rec, i + 32), i + num4);
				DeletedFile deletedFile2 = deletedFile;
				(deletedFile2.DataPieces ?? (deletedFile2.DataPieces = new List<(long, List<(long, long)>)>())).Add((num17, item));
				if (num17 == 0L)
				{
					deletedFile.Size = BitConverter.ToInt64(rec, i + 48);
					if (deletedFile.Compressed)
					{
						deletedFile.CompressionUnit = rec[i + 34];
					}
				}
				flag2 = true;
			}
		}
		if (deletedFile.Name.Length == 0)
		{
			return null;
		}
		if (!flag2 && deletedFile.AttrList == null && deletedFile.AttrListRuns == null)
		{
			return null;
		}
		deletedFile.Category = ClassifyExtension(deletedFile.Name);
		AssembleRuns(deletedFile);
		SetIntegrity(deletedFile);
		return deletedFile;
	}

	internal static void AssembleRuns(DeletedFile f)
	{
		if (f.DataPieces == null || f.DataPieces.Count == 0)
		{
			return;
		}
		List<(long, long)> list = new List<(long, long)>();
		long num = 0L;
		foreach (var item in f.DataPieces.OrderBy(((long StartVcn, List<(long Lcn, long Count)> Runs) p) => p.StartVcn))
		{
			if (item.StartVcn > num)
			{
				list.Add((-1L, item.StartVcn - num));
				f.Partial = true;
				(num, _) = item;
			}
			foreach (var item2 in item.Runs)
			{
				list.Add(item2);
				num += item2.Count;
			}
		}
		f.Runs = list;
	}

	internal static void SetIntegrity(DeletedFile f)
	{
		if (!f.Deleted)
		{
			f.Integrity = "Đang tồn tại (chưa xóa)";
		}
		else if (f.Resident)
		{
			f.Integrity = "Tốt (Nguyên vẹn - Nội trú MFT)";
		}
		else if (f.Runs != null && f.Runs.Count > 0 && f.Size > 0)
		{
			f.Integrity = ((f.Runs.Count <= 4) ? "Tốt (Nguyên vẹn)" : ("Khá (Phân mảnh " + f.Runs.Count + " đoạn)"));
		}
		else if (f.RunsLost)
		{
			f.Integrity = "Mất vị trí dữ liệu (NTFS đã xóa danh sách cụm) - hãy dùng Quét sâu";
		}
		else
		{
			f.Integrity = "Ghi đè một phần";
		}
		if (f.Overwritten > 0.0)
		{
			f.Integrity = ((f.Overwritten >= 0.999) ? "Đã bị ghi đè hoàn toàn" : ("Bị ghi đè " + Math.Max(1, (int)Math.Round(f.Overwritten * 100.0)) + " %"));
		}
		if (f.Encrypted)
		{
			f.Integrity += " · mã hóa EFS (cần chứng chỉ gốc để mở)";
		}
		else if (f.Compressed)
		{
			f.Integrity += " · nén NTFS";
		}
		if (f.Note.Length > 0)
		{
			f.Integrity = f.Integrity + " · " + f.Note;
		}
	}

	internal static List<(long StartVcn, long Rec)> ParseAttrList(byte[] b, int off, int end)
	{
		List<(long, long)> list = new List<(long, long)>();
		while (off + 26 <= end)
		{
			uint num = BitConverter.ToUInt32(b, off);
			int num2 = BitConverter.ToUInt16(b, off + 4);
			if (num2 < 26 || off + num2 > end)
			{
				break;
			}
			if (num == 128 && b[off + 6] == 0)
			{
				list.Add((BitConverter.ToInt64(b, off + 8), BitConverter.ToInt64(b, off + 16) & 0xFFFFFFFFFFFFL));
			}
			off += num2;
		}
		return list;
	}

	public static Volume Open(IBlockDevice dev)
	{
		byte[] array = new byte[512];
		dev.Read(0L, array, 512);
		if (Encoding.ASCII.GetString(array, 3, 8) != "NTFS    ")
		{
			throw new InvalidDataException("Phân vùng này không phải định dạng NTFS (hãy dùng chế độ Quét sâu từng Sector / Signature Carving cho ổ FAT32 / exFAT / RAW).");
		}
		if (array[510] != 85 || array[511] != 170)
		{
			throw new InvalidDataException("Boot sector thiếu dấu 0x55AA.");
		}
		int num = BitConverter.ToUInt16(array, 11);
		int num2 = array[13];
		if (num < 256 || num > 4096 || (num & (num - 1)) != 0)
		{
			throw new InvalidDataException("Byte/sector không hợp lệ (" + num + ").");
		}
		if (num2 < 1 || num2 > 128 || (num2 & (num2 - 1)) != 0)
		{
			throw new InvalidDataException("Sector/cluster không hợp lệ (" + num2 + ").");
		}
		int num3 = num * num2;
		long num4 = BitConverter.ToInt64(array, 48);
		if (num4 <= 0 || num4 > long.MaxValue / num3)
		{
			throw new InvalidDataException("Vị trí $MFT không hợp lệ.");
		}
		sbyte b = (sbyte)array[64];
		int num5 = ((b > 0) ? (b * num3) : ((b >= -31) ? (1 << -b) : 0));
		if (num5 < 256 || num5 > 1048576)
		{
			throw new InvalidDataException("Cỡ bản ghi $MFT không hợp lệ (" + num5 + ").");
		}
		byte[] array2 = ReadAligned(dev, num4 * num3, num5, num);
		if (!ApplyFixups(array2, 512))
		{
			throw new InvalidDataException("Bản ghi $MFT hỏng.");
		}
		int i = BitConverter.ToUInt16(array2, 20);
		List<(long, long)> list = null;
		int num7;
		for (; i + 16 <= array2.Length; i += num7)
		{
			uint num6 = BitConverter.ToUInt32(array2, i);
			num7 = BitConverter.ToInt32(array2, i + 4);
			if (num6 == uint.MaxValue || num7 <= 0)
			{
				break;
			}
			if (num6 == 128 && array2[i + 8] != 0)
			{
				list = ParseRuns(array2, i + BitConverter.ToUInt16(array2, i + 32), i + num7);
				break;
			}
		}
		if (list == null)
		{
			throw new InvalidDataException("Không đọc được vị trí $MFT.");
		}
		return new Volume
		{
			Dev = dev,
			Bps = num,
			ClusterSize = num3,
			RecordSize = num5,
			MftRuns = list
		};
	}

	private static byte[] ReadAligned(IBlockDevice dev, long off, int len, int bps)
	{
		long num = off / bps * bps;
		int num2 = (int)(off - num);
		int num3 = (num2 + len + bps - 1) / bps * bps;
		byte[] array = new byte[num3];
		dev.Read(num, array, num3);
		byte[] array2 = new byte[len];
		Array.Copy(array, num2, array2, 0, len);
		return array2;
	}

	internal static bool IsRecycleName(string n, char kind)
	{
		if (n != null && n.Length >= 8 && n[0] == '$' && n[1] == kind && (n.Length == 8 || n[8] == '.'))
		{
			return n.Skip(2).Take(6).All((char c) => (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'));
		}
		return false;
	}

	public static List<DeletedFile> Scan(Volume v, Action<double> progress, CancellationToken ct, int max = 25000, bool includeLive = false)
	{
		List<DeletedFile> list = new List<DeletedFile>();
		Dictionary<long, Dir> dictionary = new Dictionary<long, Dir>();
		Dictionary<string, DeletedFile> dictionary2 = new Dictionary<string, DeletedFile>(StringComparer.OrdinalIgnoreCase);
		List<(long, long)> list2 = new List<(long, long)>();
		bool flag = false;
		long num = 0L;
		foreach (var mftRun in v.MftRuns)
		{
			num += mftRun.Count * v.ClusterSize / v.RecordSize;
		}
		long num2 = 0L;
		byte[] array = new byte[1048576];
		foreach (var mftRun2 in v.MftRuns)
		{
			long item = mftRun2.Lcn;
			long num3 = mftRun2.Count * v.ClusterSize;
			long num4 = (v.RecordSize - num2 % v.RecordSize) % v.RecordSize;
			long num5 = (num2 + num4) / v.RecordSize;
			num2 += num3;
			if (item < 0)
			{
				continue;
			}
			for (long num6 = num4; num6 < num3 && !flag; num6 += array.Length)
			{
				ct.ThrowIfCancellationRequested();
				int num7 = (int)Math.Min(array.Length, num3 - num6);
				num7 -= num7 % v.RecordSize;
				if (num7 <= 0)
				{
					break;
				}
				long num8 = num5 + (num6 - num4) / v.RecordSize;
				try
				{
					v.Dev.Read(item * v.ClusterSize + num6, array, num7);
				}
				catch (Exception ex)
				{
					Diag.Silent("NtfsUndelete.ReadMft", ex);
					continue;
				}
				for (int i = 0; i + v.RecordSize <= num7; i += v.RecordSize, num8++)
				{
					byte[] array2 = new byte[v.RecordSize];
					Array.Copy(array, i, array2, 0, v.RecordSize);
					if (!ApplyFixups(array2, 512))
					{
						continue;
					}
					if (TryParseDirectoryRecord(array2, out var parentRec, out var parentSeq, out var dirName))
					{
						if (num8 != 5 && dirName != ".")
						{
							dictionary[num8] = new Dir
							{
								Parent = parentRec,
								ParentSeq = parentSeq,
								Name = dirName,
								Seq = BitConverter.ToUInt16(array2, 16)
							};
						}
					}
					else
					{
						if (num8 < 24)
						{
							continue;
						}
						if ((BitConverter.ToUInt16(array2, 22) & 1) != 0 && !includeLive)
						{
							string n = PeekName(array2);
							if (!IsRecycleName(n, 'R') && !IsRecycleName(n, 'I'))
							{
								long num9 = PeekParent(array2);
								if (num9 > 0 && (BitConverter.ToInt64(array2, 32) & 0xFFFFFFFFFFFFL) == 0L)
								{
									list2.Add((num8, num9));
								}
								continue;
							}
						}
						DeletedFile deletedFile = ParseRecord(array2, num8, includeLive: true);
						if (deletedFile == null)
						{
							continue;
						}
						if (IsRecycleName(deletedFile.Name, 'I'))
						{
							dictionary2[deletedFile.Name.Substring(2)] = deletedFile;
						}
						else if (!deletedFile.Name.StartsWith("$", StringComparison.Ordinal) || IsRecycleName(deletedFile.Name, 'R'))
						{
							list.Add(deletedFile);
							if (list.Count >= max)
							{
								flag = true;
								break;
							}
						}
					}
				}
				progress?.Invoke(Math.Min(0.95, (double)num8 / (double)Math.Max(1L, num)));
			}
			if (flag)
			{
				break;
			}
		}
		if (flag)
		{
			Diag.Log("Partition", "Info", "Khôi phục: dừng ở " + max + " tệp (giới hạn)");
		}
		if (!includeLive && list2.Count > 0)
		{
			Dictionary<long, bool> memo = new Dictionary<long, bool>();
			foreach (var (num10, dir) in list2)
			{
				if (list.Count >= max)
				{
					break;
				}
				if (UnderRecycleBin(dir, dictionary, memo))
				{
					byte[] array3 = ReadRecord(v, num10);
					DeletedFile deletedFile2 = ((array3 != null) ? ParseRecord(array3, num10, includeLive: true) : null);
					if (deletedFile2 != null)
					{
						list.Add(deletedFile2);
					}
				}
			}
		}
		ResolveAttributeLists(v, list, ct);
		foreach (DeletedFile item2 in list)
		{
			item2.FolderPath = ResolveFolderPath(item2.ParentRecord, item2.ParentSeq, dictionary);
		}
		MapRecycleBin(v, list, dictionary2, includeLive);
		MarkOverwritten(v, list, ct);
		foreach (DeletedFile item3 in list)
		{
			SetIntegrity(item3);
		}
		progress?.Invoke(1.0);
		return list;
	}

	internal static long PeekParent(byte[] rec)
	{
		int num2;
		for (int i = BitConverter.ToUInt16(rec, 20); i + 16 <= rec.Length; i += num2)
		{
			uint num = BitConverter.ToUInt32(rec, i);
			num2 = BitConverter.ToInt32(rec, i + 4);
			if (num == uint.MaxValue || num == 0 || num2 <= 0 || i + num2 > rec.Length)
			{
				break;
			}
			if (num == 48 && rec[i + 8] == 0)
			{
				int num3 = i + BitConverter.ToUInt16(rec, i + 20);
				if (num3 + 8 <= rec.Length)
				{
					return BitConverter.ToInt64(rec, num3) & 0xFFFFFFFFFFFFL;
				}
			}
		}
		return -1L;
	}

	private static bool UnderRecycleBin(long dir, Dictionary<long, Dir> dirs, Dictionary<long, bool> memo)
	{
		List<long> list = new List<long>();
		bool flag = false;
		long num = dir;
		while (num > 5 && list.Count < 255)
		{
			if (memo.TryGetValue(num, out var value))
			{
				flag = value;
				break;
			}
			if (!dirs.TryGetValue(num, out var value2))
			{
				break;
			}
			list.Add(num);
			if (value2.Name.Equals("$Recycle.Bin", StringComparison.OrdinalIgnoreCase))
			{
				flag = true;
				break;
			}
			if (value2.Parent == num)
			{
				break;
			}
			num = value2.Parent;
		}
		foreach (long item in list)
		{
			memo[item] = flag;
		}
		return flag;
	}

	private static bool SeqOk(int want, Dir d)
	{
		if (want != 0 && d.Seq != want)
		{
			return d.Seq == ((want + 1) & 0xFFFF);
		}
		return true;
	}

	internal static string ResolveFolderPath(long parentRec, Dictionary<long, (long Parent, string Name)> dirs)
	{
		return ResolveFolderPath(parentRec, 0, dirs.ToDictionary((KeyValuePair<long, (long Parent, string Name)> k) => k.Key, (KeyValuePair<long, (long Parent, string Name)> k) => new Dir
		{
			Parent = k.Value.Parent,
			Name = k.Value.Name
		}));
	}

	internal static string ResolveFolderPath(long parentRec, int parentSeq, Dictionary<long, Dir> dirs)
	{
		if (parentRec < 0 || parentRec == 5)
		{
			return "\\Thư mục gốc (Root)";
		}
		List<string> list = new List<string>();
		HashSet<long> hashSet = new HashSet<long>();
		long num = parentRec;
		int want = parentSeq;
		while (num > 0 && num != 5 && list.Count < 255 && hashSet.Add(num))
		{
			if (!dirs.TryGetValue(num, out var value) || !SeqOk(want, value))
			{
				list.Add("Thư_mục_#" + num);
				break;
			}
			if (!string.IsNullOrEmpty(value.Name) && value.Name != ".")
			{
				list.Add(value.Name);
			}
			if (value.Parent == num || value.Parent <= 0)
			{
				break;
			}
			num = value.Parent;
			want = value.ParentSeq;
		}
		list.Reverse();
		if (list.Count != 0)
		{
			return "\\" + string.Join("\\", list);
		}
		return "\\Thư mục gốc (Root)";
	}

	internal static long MftOffset(Volume v, long n)
	{
		long num = n * v.RecordSize;
		long num2 = 0L;
		foreach (var mftRun in v.MftRuns)
		{
			long item = mftRun.Lcn;
			long num3 = mftRun.Count * v.ClusterSize;
			if (num < num2 + num3)
			{
				return (item < 0) ? (-1) : (item * v.ClusterSize + (num - num2));
			}
			num2 += num3;
		}
		return -1L;
	}

	internal static byte[] ReadRecord(Volume v, long n)
	{
		long num = MftOffset(v, n);
		if (num < 0)
		{
			return null;
		}
		try
		{
			byte[] array = ReadAligned(v.Dev, num, v.RecordSize, v.Bps);
			return ApplyFixups(array, 512) ? array : null;
		}
		catch (Exception)
		{
			return null;
		}
	}

	internal static byte[] ReadSmallStream(Volume v, List<(long Lcn, long Count)> runs, long size)
	{
		if (runs == null || size <= 0 || size > 67108864)
		{
			return null;
		}
		byte[] array = new byte[size];
		long num = 0L;
		foreach (var run in runs)
		{
			long item = run.Lcn;
			long num2 = run.Count * v.ClusterSize;
			if (item >= 0 && num < size)
			{
				byte[] array2 = new byte[num2];
				v.Dev.Read(item * v.ClusterSize, array2, (int)num2);
				Array.Copy(array2, 0L, array, num, Math.Min(num2, size - num));
			}
			num += num2;
			if (num >= size)
			{
				break;
			}
		}
		return array;
	}

	private static void ResolveAttributeLists(Volume v, List<DeletedFile> res, CancellationToken ct)
	{
		for (int num = res.Count - 1; num >= 0; num--)
		{
			DeletedFile deletedFile = res[num];
			if (deletedFile.AttrList == null && deletedFile.AttrListRuns != null)
			{
				try
				{
					byte[] array = ReadSmallStream(v, deletedFile.AttrListRuns, deletedFile.AttrListSize);
					if (array != null)
					{
						deletedFile.AttrList = ParseAttrList(array, 0, array.Length);
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("NtfsUndelete.AttrList", ex);
				}
			}
			if (deletedFile.AttrList == null)
			{
				if (deletedFile.DataPieces == null && !deletedFile.Resident)
				{
					res.RemoveAt(num);
				}
			}
			else
			{
				ct.ThrowIfCancellationRequested();
				HashSet<long> hashSet = new HashSet<long>((deletedFile.DataPieces ?? new List<(long, List<(long, long)>)>()).Select(((long StartVcn, List<(long Lcn, long Count)> Runs) p) => p.StartVcn));
				bool flag = false;
				foreach (var (num2, num3) in deletedFile.AttrList)
				{
					if (num3 == deletedFile.Record || hashSet.Contains(num2))
					{
						continue;
					}
					byte[] array2 = ReadRecord(v, num3);
					if (array2 == null || (BitConverter.ToInt64(array2, 32) & 0xFFFFFFFFFFFFL) != deletedFile.Record)
					{
						flag = true;
						continue;
					}
					int num6;
					for (int num4 = BitConverter.ToUInt16(array2, 20); num4 + 16 <= array2.Length; num4 += num6)
					{
						uint num5 = BitConverter.ToUInt32(array2, num4);
						num6 = BitConverter.ToInt32(array2, num4 + 4);
						if (num5 == uint.MaxValue || num5 == 0 || num6 <= 0 || num4 + num6 > array2.Length)
						{
							break;
						}
						if (num5 != 128 || array2[num4 + 9] != 0 || array2[num4 + 8] == 0 || BitConverter.ToInt64(array2, num4 + 16) != num2)
						{
							continue;
						}
						List<(long, long)> item = ParseRuns(array2, num4 + BitConverter.ToUInt16(array2, num4 + 32), num4 + num6);
						DeletedFile deletedFile2 = deletedFile;
						(deletedFile2.DataPieces ?? (deletedFile2.DataPieces = new List<(long, List<(long, long)>)>())).Add((num2, item));
						hashSet.Add(num2);
						if (num2 == 0L)
						{
							deletedFile.Size = BitConverter.ToInt64(array2, num4 + 48);
							ushort num7 = BitConverter.ToUInt16(array2, num4 + 12);
							deletedFile.Compressed |= (num7 & 0xFF) != 0;
							deletedFile.Encrypted |= (num7 & 0x4000) != 0;
							if (deletedFile.Compressed)
							{
								deletedFile.CompressionUnit = array2[num4 + 34];
							}
						}
					}
				}
				if (deletedFile.DataPieces == null || !hashSet.Contains(0L))
				{
					if (!deletedFile.Resident)
					{
						res.RemoveAt(num);
					}
				}
				else
				{
					AssembleRuns(deletedFile);
					long num8 = deletedFile.Runs.Sum(((long Lcn, long Count) r) => r.Count);
					if (flag || deletedFile.Partial || num8 * v.ClusterSize < deletedFile.Size)
					{
						deletedFile.Partial = true;
						deletedFile.Note = "thiếu một phần (tệp lớn, bản ghi phụ đã bị dùng lại)";
					}
				}
			}
		}
	}

	private static void MapRecycleBin(Volume v, List<DeletedFile> res, Dictionary<string, DeletedFile> info, bool includeLive)
	{
		Dictionary<string, string> orig = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (KeyValuePair<string, DeletedFile> item in info)
		{
			try
			{
				DeletedFile value = item.Value;
				string text = ParseRecycleInfo(value.Resident ? value.ResidentData : ReadSmallStream(v, value.Runs, value.Size));
				if (text.Length > 0)
				{
					orig[item.Key] = text;
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("NtfsUndelete.RecycleInfo", ex);
			}
		}
		for (int num = res.Count - 1; num >= 0; num--)
		{
			DeletedFile deletedFile = res[num];
			if (deletedFile.FolderPath.IndexOf("\\$Recycle.Bin", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				if (IsRecycleName(deletedFile.Name, 'R') && orig.TryGetValue(deletedFile.Name.Substring(2), out var value2))
				{
					deletedFile.Name = Path.GetFileName(value2);
					deletedFile.FolderPath = FolderOf(value2);
					deletedFile.Note = (deletedFile.Deleted ? "từ Thùng rác đã dọn" : "đang trong Thùng rác");
					deletedFile.Deleted = true;
					deletedFile.Category = ClassifyExtension(deletedFile.Name);
					continue;
				}
				string[] array = deletedFile.FolderPath.Split('\\');
				int num2 = Array.FindIndex(array, (string s) => IsRecycleName(s, 'R') && orig.ContainsKey(s.Substring(2)));
				if (num2 >= 0)
				{
					string text2 = orig[array[num2].Substring(2)];
					string text3 = string.Join("\\", array.Skip(num2 + 1));
					deletedFile.FolderPath = RecoveryPath.Canon(FolderOf(text2 + "\\x")) + ((text3.Length > 0) ? ("\\" + text3) : "");
					deletedFile.Note = (deletedFile.Deleted ? "từ Thùng rác đã dọn" : "đang trong Thùng rác");
					deletedFile.Deleted = true;
					continue;
				}
			}
			if (!deletedFile.Deleted && !includeLive)
			{
				res.RemoveAt(num);
			}
		}
	}

	private static string FolderOf(string full)
	{
		string text = Path.GetDirectoryName(full) ?? "";
		if (text.Length >= 2 && text[1] == ':')
		{
			text = text.Substring(2);
		}
		text = text.TrimEnd('\\');
		if (text.Length != 0)
		{
			if (!text.StartsWith("\\"))
			{
				return "\\" + text;
			}
			return text;
		}
		return "\\Thư mục gốc (Root)";
	}

	internal static string ParseRecycleInfo(byte[] d)
	{
		if (d == null || d.Length < 28)
		{
			return "";
		}
		string text;
		switch (BitConverter.ToInt64(d, 0))
		{
		case 2L:
		{
			int num = BitConverter.ToInt32(d, 24);
			if (num <= 0 || 28 + num * 2 > d.Length)
			{
				num = (d.Length - 28) / 2;
			}
			text = Encoding.Unicode.GetString(d, 28, num * 2);
			break;
		}
		case 1L:
			text = Encoding.Unicode.GetString(d, 24, Math.Min(520, d.Length - 24));
			break;
		default:
			return "";
		}
		int num2 = text.IndexOf('\0');
		if (num2 >= 0)
		{
			text = text.Substring(0, num2);
		}
		if (text.Length < 3 || text[1] != ':')
		{
			return "";
		}
		return text;
	}

	internal static byte[] LoadBitmap(Volume v)
	{
		try
		{
			byte[] array = ReadRecord(v, 6L);
			if (array == null)
			{
				return null;
			}
			int num2;
			for (int i = BitConverter.ToUInt16(array, 20); i + 16 <= array.Length; i += num2)
			{
				uint num = BitConverter.ToUInt32(array, i);
				num2 = BitConverter.ToInt32(array, i + 4);
				if (num != uint.MaxValue && num != 0 && num2 > 0 && i + num2 <= array.Length)
				{
					if (num == 128 && array[i + 9] == 0 && array[i + 8] != 0)
					{
						long size = BitConverter.ToInt64(array, i + 48);
						List<(long, long)> runs = ParseRuns(array, i + BitConverter.ToUInt16(array, i + 32), i + num2);
						return ReadSmallStream(v, runs, size);
					}
					continue;
				}
				break;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NtfsUndelete.Bitmap", ex);
		}
		return null;
	}

	internal static double OverwrittenFraction(byte[] bm, List<(long Lcn, long Count)> runs)
	{
		long num = 0L;
		long num2 = 0L;
		foreach (var (num3, num4) in runs)
		{
			if (num3 < 0)
			{
				continue;
			}
			long num5 = num3;
			long num6 = num3 + num4;
			num += num4;
			while (num5 < num6)
			{
				long num7 = num5 >> 3;
				if (num7 >= bm.Length)
				{
					num2 += num6 - num5;
					break;
				}
				if ((num5 & 7) == 0L && num5 + 8 <= num6)
				{
					num2 += BitOperations.PopCount(bm[num7]);
					num5 += 8;
					continue;
				}
				if ((bm[num7] & (1 << (int)(num5 & 7))) != 0)
				{
					num2++;
				}
				num5++;
			}
		}
		if (num != 0L)
		{
			return (double)num2 / (double)num;
		}
		return 0.0;
	}

	private static void MarkOverwritten(Volume v, List<DeletedFile> res, CancellationToken ct)
	{
		byte[] array = null;
		bool flag = false;
		foreach (DeletedFile re in res)
		{
			if (re.Deleted && !re.Resident && re.Runs != null && re.Runs.Count != 0 && !(re.Note == "đang trong Thùng rác"))
			{
				if (!flag)
				{
					array = LoadBitmap(v);
					flag = true;
				}
				if (array == null)
				{
					break;
				}
				ct.ThrowIfCancellationRequested();
				re.Overwritten = OverwrittenFraction(array, re.Runs);
			}
		}
	}

	public static List<DeletedFile> DeepScanCarve(IBlockDevice dev, long maxScanBytes, Action<double> progress, CancellationToken ct, int maxFiles = 3000)
	{
		List<DeletedFile> list = new List<DeletedFile>();
		long devLen = Math.Min(dev.Length, (maxScanBytes > 0) ? maxScanBytes : 17179869184L);
		if (devLen <= 65536)
		{
			return list;
		}
		int num = 1048576;
		byte[] array = new byte[num];
		int num2 = 1;
		long num3 = 0L;
		byte[][] array2 = new byte[2][]
		{
			new byte[num * 8],
			new byte[num * 8]
		};
		int num4 = 0;
		byte[] src = null;
		long num5 = -1L;
		int num6 = 0;
		bool flag = false;
		long num7 = 65536L;
		Task<int> task = ReadBig(num7, array2[0]);
		for (long num8 = 65536L; num8 + 4096 <= devLen; num8 += num)
		{
			ct.ThrowIfCancellationRequested();
			if (num5 < 0 || num8 >= num5 + (long)num * 8L)
			{
				int result = task.Result;
				src = array2[num4];
				num4 ^= 1;
				num5 = num7;
				num6 = Math.Max(0, result);
				flag = result < 0;
				num7 = num5 + (long)num * 8L;
				task = ((num7 + 4096 <= devLen) ? ReadBig(num7, array2[num4]) : Task.FromResult(0));
				if (result == 0)
				{
					break;
				}
			}
			int num9 = (int)Math.Min(num, devLen - num8);
			num9 = num9 / 4096 * 4096;
			if (num9 <= 0)
			{
				break;
			}
			if (flag)
			{
				try
				{
					dev.Read(num8, array, num9);
				}
				catch (Exception ex)
				{
					Diag.Silent("NtfsUndelete.Catch", ex);
					continue;
				}
			}
			else
			{
				int num10 = (int)(num8 - num5);
				if (num10 + num9 > num6)
				{
					num9 = Math.Max(0, num6 - num10) / 4096 * 4096;
				}
				if (num9 <= 0)
				{
					break;
				}
				Buffer.BlockCopy(src, num10, array, 0, num9);
			}
			for (int i = 0; i + 512 <= num9; i += 4096)
			{
				if (num8 + i < num3)
				{
					continue;
				}
				string text = null;
				string text2 = "Khác";
				long val = 0L;
				byte b = array[i];
				byte b2 = array[i + 1];
				byte b3 = array[i + 2];
				byte b4 = array[i + 3];
				if (b == byte.MaxValue && b2 == 216 && b3 == byte.MaxValue && (b4 == 224 || b4 == 225 || b4 == 219 || b4 == 238))
				{
					text = ".jpg";
					text2 = "Hình ảnh";
					val = EstimateJpegSize(array, i, num9) ?? 2097152;
				}
				else if (b == 137 && b2 == 80 && b3 == 78 && b4 == 71 && array[i + 4] == 13 && array[i + 5] == 10)
				{
					text = ".png";
					text2 = "Hình ảnh";
					val = EstimatePngSize(array, i, num9) ?? 1572864;
				}
				else if (b == 37 && b2 == 80 && b3 == 68 && b4 == 70 && array[i + 4] == 45)
				{
					text = ".pdf";
					text2 = "Tài liệu";
					val = EstimatePdfSize(array, i, num9) ?? 4194304;
				}
				else if (b == 80 && b2 == 75 && b3 == 3 && b4 == 4)
				{
					text = DetectPkOfficeExtension(array, i, Math.Min(num9 - i, 4096));
					text2 = ((text == ".zip") ? "Tập tin nén" : "Tài liệu");
					val = 2097152L;
				}
				else if (b == 82 && b2 == 97 && b3 == 114 && b4 == 33 && array[i + 4] == 26 && array[i + 5] == 7)
				{
					text = ".rar";
					text2 = "Tập tin nén";
					val = 5242880L;
				}
				else if (b == 55 && b2 == 122 && b3 == 188 && b4 == 175 && array[i + 4] == 39 && array[i + 5] == 28)
				{
					text = ".7z";
					text2 = "Tập tin nén";
					val = 5242880L;
				}
				else if (array[i + 4] == 102 && array[i + 5] == 116 && array[i + 6] == 121 && array[i + 7] == 112)
				{
					text = ".mp4";
					text2 = "Video & Âm thanh";
					val = 12582912L;
				}
				else if (b == 73 && b2 == 68 && b3 == 51 && array[i + 3] <= 4)
				{
					text = ".mp3";
					text2 = "Video & Âm thanh";
					val = 6291456L;
				}
				long num11 = 0L;
				if (text == null)
				{
					(text, text2, num11) = DetectMoreSignatures(array, i, num8 + i);
				}
				if (text == null)
				{
					continue;
				}
				long num12 = num8 + i + num11;
				if (num12 < 0)
				{
					continue;
				}
				long? num13 = ExactCarveSize(dev, num12, text);
				string integrity = "Quét sâu (RAW Signature)";
				if (num13 > 0)
				{
					val = num13.Value;
					integrity = "Quét sâu - đủ cấu trúc tệp (cỡ chính xác)";
					num3 = num12 + (num13.Value + 4095) / 4096 * 4096;
				}
				long num14 = Math.Min(val, dev.Length - num12);
				if (num14 > 128)
				{
					list.Add(new DeletedFile
					{
						Record = 1000000 + num2,
						Name = $"KhoiPhuc_Raw_{num2:D4}{text}",
						FolderPath = "\\Quét sâu chữ ký tệp (RAW\\" + text2 + ")",
						Size = num14,
						Category = text2,
						Integrity = integrity,
						IsRawCarved = true,
						RawOffset = num12,
						ModifiedUtc = DateTime.UtcNow
					});
					num2++;
					if (list.Count >= maxFiles)
					{
						return list;
					}
				}
			}
			progress?.Invoke((double)num8 / (double)Math.Max(1L, devLen));
		}
		return list;
		Task<int> ReadBig(long o, byte[] array3)
		{
			return Task.Run(() =>
			{
				int num15 = (int)(Math.Min(array3.Length, devLen - o) / 4096 * 4096);
				if (num15 <= 0)
				{
					return 0;
				}
				try
				{
					dev.Read(o, array3, num15);
					return num15;
				}
				catch (Exception ex2)
				{
					Diag.Silent("NtfsUndelete.BigRead", ex2);
					return -1;
				}
			});
		}
	}

	internal static long? ExactCarveSize(IBlockDevice dev, long fileOff, string ext)
	{
		try
		{
			if (ext != null)
			{
				long num8;
				switch (ext.Length)
				{
				case 4:
					switch (ext[2])
					{
					case 'p':
						goto IL_00d1;
					case 'n':
						if (!(ext == ".png"))
						{
							break;
						}
						return Grow(dev, fileOff, (byte[] b, int n) => EstimatePngSize(b, 0, n), 268435456L);
					case 'd':
						if (!(ext == ".pdf"))
						{
							break;
						}
						return Grow(dev, fileOff, (byte[] b, int n) => EstimatePdfSize(b, 0, n), 268435456L);
					case 'i':
						goto IL_0120;
					case 's':
					{
						if (!(ext == ".iso"))
						{
							break;
						}
						byte[] value = Head(dev, fileOff + 32768, 256);
						long num4 = BitConverter.ToUInt32(value, 80);
						int num5 = BitConverter.ToUInt16(value, 128);
						return (num4 > 0 && (num5 == 2048 || num5 == 512 || num5 == 4096)) ? new long?(num4 * num5) : ((long?)null);
					}
					case 'x':
						if (!(ext == ".exe"))
						{
							break;
						}
						return PeSize(Grow1(dev, fileOff, 65536));
					case 'v':
						goto IL_017f;
					case 'a':
						goto IL_0194;
					case 'k':
						if (!(ext == ".mkv"))
						{
							break;
						}
						return MkvSize(Head(dev, fileOff, 4096));
					case 'm':
					{
						if (!(ext == ".bmp"))
						{
							break;
						}
						long num3 = BitConverter.ToUInt32(Head(dev, fileOff, 32), 2);
						return (num3 > 54) ? new long?(num3) : ((long?)null);
					}
					}
					break;
				case 5:
				{
					char c = ext[1];
					if ((uint)c <= 112u)
					{
						switch (c)
						{
						default:
							goto end_IL_0010;
						case 'd':
							if (ext == ".docx")
							{
								break;
							}
							goto end_IL_0010;
						case 'p':
							if (ext == ".pptx")
							{
								break;
							}
							goto end_IL_0010;
						}
					}
					else
					{
						if (c == 'w')
						{
							if (!(ext == ".webp"))
							{
								break;
							}
							goto IL_0409;
						}
						if (c != 'x' || !(ext == ".xlsx"))
						{
							break;
						}
					}
					goto IL_02e7;
				}
				case 3:
				{
					if (!(ext == ".7z"))
					{
						break;
					}
					byte[] value2 = Head(dev, fileOff, 32);
					long num6 = BitConverter.ToInt64(value2, 12);
					long num7 = BitConverter.ToInt64(value2, 20);
					return (num6 >= 0 && num7 > 0 && num6 < 4398046511104L) ? new long?(32 + num6 + num7) : ((long?)null);
				}
				case 7:
				{
					if (!(ext == ".sqlite"))
					{
						break;
					}
					byte[] array = Head(dev, fileOff, 100);
					int num = (array[16] << 8) | array[17];
					if (num == 1)
					{
						num = 65536;
					}
					long num2 = (long)(((ulong)array[28] << 24) | ((ulong)array[29] << 16) | ((ulong)array[30] << 8) | array[31]);
					return (num >= 512 && num2 > 0) ? new long?(num * num2) : ((long?)null);
				}
				case 6:
					break;
					IL_02e7:
					return Grow(dev, fileOff, ZipSize, 1073741824L);
					IL_0194:
					if (!(ext == ".wav"))
					{
						break;
					}
					goto IL_0409;
					IL_017f:
					if (!(ext == ".avi"))
					{
						break;
					}
					goto IL_0409;
					IL_00d1:
					if (!(ext == ".jpg"))
					{
						if (!(ext == ".mp4"))
						{
							break;
						}
						return Mp4Size(dev, fileOff);
					}
					return Grow(dev, fileOff, (byte[] b, int n) => EstimateJpegSize(b, 0, n), 268435456L);
					IL_0120:
					switch (ext)
					{
					default:
						goto end_IL_0010;
					case ".zip":
						break;
					case ".wim":
						return WimSize(Head(dev, fileOff, 208));
					case ".gif":
						return Grow(dev, fileOff, GifSize, 268435456L);
					}
					goto IL_02e7;
					IL_0409:
					num8 = BitConverter.ToUInt32(Head(dev, fileOff, 12), 4);
					return (num8 > 4) ? new long?(num8 + 8) : ((long?)null);
					end_IL_0010:
					break;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NtfsUndelete.ExactCarve", ex);
		}
		return null;
	}

	internal static (string Ext, string Cat, long Adjust) DetectMoreSignatures(byte[] b, int s, long abs)
	{
		if (b[s] == 1 && At(1, "CD001") && b[s + 6] == 1 && abs >= 32768)
		{
			return (Ext: ".iso", Cat: "Khác", Adjust: -32768L);
		}
		if (At(0, "MSWIM\0\0\0"))
		{
			return (Ext: ".wim", Cat: "Tập tin nén", Adjust: 0L);
		}
		if (At(0, "RIFF") && At(8, "AVI "))
		{
			return (Ext: ".avi", Cat: "Video & Âm thanh", Adjust: 0L);
		}
		if (At(0, "RIFF") && At(8, "WAVE"))
		{
			return (Ext: ".wav", Cat: "Video & Âm thanh", Adjust: 0L);
		}
		if (At(0, "RIFF") && At(8, "WEBP"))
		{
			return (Ext: ".webp", Cat: "Hình ảnh", Adjust: 0L);
		}
		if (b[s] == 26 && b[s + 1] == 69 && b[s + 2] == 223 && b[s + 3] == 163)
		{
			return (Ext: ".mkv", Cat: "Video & Âm thanh", Adjust: 0L);
		}
		if (At(0, "GIF87a") || At(0, "GIF89a"))
		{
			return (Ext: ".gif", Cat: "Hình ảnh", Adjust: 0L);
		}
		if (At(0, "SQLite format 3\0"))
		{
			return (Ext: ".sqlite", Cat: "Khác", Adjust: 0L);
		}
		if (At(0, "BM") && BitConverter.ToUInt32(b, s + 6) == 0)
		{
			uint num = BitConverter.ToUInt32(b, s + 14);
			if (num == 12 || num == 40 || num == 52 || num == 56 || num == 108 || num == 124)
			{
				return (Ext: ".bmp", Cat: "Hình ảnh", Adjust: 0L);
			}
		}
		if (At(0, "MZ"))
		{
			int num2 = BitConverter.ToInt32(b, s + 60);
			if (num2 >= 64 && num2 < 4072 && s + num2 + 4 < b.Length && b[s + num2] == 80 && b[s + num2 + 1] == 69 && b[s + num2 + 2] == 0 && b[s + num2 + 3] == 0)
			{
				return (Ext: ".exe", Cat: "Khác", Adjust: 0L);
			}
		}
		return (Ext: null, Cat: null, Adjust: 0L);
		bool At(int k, string sig)
		{
			for (int i = 0; i < sig.Length; i++)
			{
				if (b[s + k + i] != (byte)sig[i])
				{
					return false;
				}
			}
			return true;
		}
	}

	private static byte[] Head(IBlockDevice dev, long off, int n)
	{
		long num = off / 512 * 512;
		int num2 = (int)(off - num);
		int num3 = (num2 + n + 511) / 512 * 512;
		byte[] array = new byte[num3];
		dev.Read(num, array, num3);
		byte[] array2 = new byte[n];
		Array.Copy(array, num2, array2, 0, n);
		return array2;
	}

	private static byte[] Grow1(IBlockDevice dev, long off, int n)
	{
		n = (int)Math.Min(n, (dev.Length - off) / 4096 * 4096);
		byte[] array = new byte[n];
		dev.Read(off, array, n);
		return array;
	}

	internal static long? WimSize(byte[] h)
	{
		long num = 0L;
		int[] array = new int[4] { 48, 72, 96, 124 };
		foreach (int num2 in array)
		{
			long num3 = BitConverter.ToInt64(h, num2) & 0xFFFFFFFFFFFFFFL;
			long num4 = BitConverter.ToInt64(h, num2 + 8);
			if (num3 > 0 && num4 > 0 && num4 + num3 > num)
			{
				num = num4 + num3;
			}
		}
		if (num <= 208)
		{
			return null;
		}
		return num;
	}

	internal static long? PeSize(byte[] b)
	{
		int num = BitConverter.ToInt32(b, 60);
		if (num < 64 || num + 24 > b.Length)
		{
			return null;
		}
		int num2 = BitConverter.ToUInt16(b, num + 6);
		int num3 = BitConverter.ToUInt16(b, num + 20);
		int num4 = num + 24;
		if (num2 <= 0 || num2 > 96 || num4 + num3 + num2 * 40 > b.Length)
		{
			return null;
		}
		long num5 = 0L;
		for (int i = 0; i < num2; i++)
		{
			int num6 = num4 + num3 + i * 40;
			long num7 = BitConverter.ToUInt32(b, num6 + 16);
			long num8 = BitConverter.ToUInt32(b, num6 + 20);
			if (num7 > 0 && num8 + num7 > num5)
			{
				num5 = num8 + num7;
			}
		}
		int num9 = ((BitConverter.ToUInt16(b, num4) == 523) ? (num4 + 112) : (num4 + 96));
		if (num9 + 40 <= num4 + num3)
		{
			long num10 = BitConverter.ToUInt32(b, num9 + 32);
			long num11 = BitConverter.ToUInt32(b, num9 + 32 + 4);
			if (num10 > 0 && num11 > 0 && num10 + num11 > num5)
			{
				num5 = num10 + num11;
			}
		}
		if (num5 <= 512)
		{
			return null;
		}
		return num5;
	}

	private static long ReadVint(byte[] b, ref int p, bool raw)
	{
		int num = b[p];
		int i;
		for (i = 1; i <= 8 && (num & (128 >> i - 1)) == 0; i++)
		{
		}
		if (i > 8)
		{
			return -1L;
		}
		long num2 = (raw ? num : (num & (255 >> i)));
		bool flag = (num & (255 >> i)) == 255 >> i;
		for (int j = 1; j < i; j++)
		{
			num2 = (num2 << 8) | b[p + j];
			if (b[p + j] != byte.MaxValue)
			{
				flag = false;
			}
		}
		p += i;
		if (!(!raw & flag))
		{
			return num2;
		}
		return -2L;
	}

	internal static long? MkvSize(byte[] b)
	{
		int p = 0;
		ReadVint(b, ref p, raw: true);
		long num = ReadVint(b, ref p, raw: false);
		if (num < 0 || p + num + 12 > b.Length)
		{
			return null;
		}
		p += (int)num;
		if (b[p] != 24 || b[p + 1] != 83 || b[p + 2] != 128 || b[p + 3] != 103)
		{
			return null;
		}
		p += 4;
		long num2 = ReadVint(b, ref p, raw: false);
		if (num2 <= 0)
		{
			return null;
		}
		return p + num2;
	}

	internal static long? GifSize(byte[] b, int n)
	{
		if (n < 13)
		{
			return null;
		}
		int num = 13;
		if ((b[10] & 0x80) != 0)
		{
			num += 3 << (b[10] & 7) + 1;
		}
		while (num < n)
		{
			if (b[num] == 59)
			{
				return num + 1;
			}
			if (b[num] == 33)
			{
				if (num + 2 >= n)
				{
					return null;
				}
				num = Skip(num + 2);
				if (num < 0)
				{
					return null;
				}
				continue;
			}
			if (b[num] == 44)
			{
				if (num + 10 >= n)
				{
					return null;
				}
				int num2 = b[num + 9];
				num += 10;
				if ((num2 & 0x80) != 0)
				{
					num += 3 << (num2 & 7) + 1;
				}
				num++;
				num = Skip(num);
				if (num < 0)
				{
					return null;
				}
				continue;
			}
			return null;
		}
		return null;
		int Skip(int q)
		{
			while (q < n)
			{
				int num3 = b[q];
				q++;
				if (num3 == 0)
				{
					return q;
				}
				q += num3;
			}
			return -1;
		}
	}

	private static long? Grow(IBlockDevice dev, long off, Func<byte[], int, long?> est, long cap = 268435456L)
	{
		long num = 4194304L;
		while (true)
		{
			long num2 = Math.Min(Math.Min(num, cap), dev.Length - off) / 4096 * 4096;
			if (num2 <= 0)
			{
				return null;
			}
			byte[] array = new byte[num2];
			dev.Read(off, array, (int)num2);
			long? num3 = est(array, (int)num2);
			if (num3 > 0)
			{
				return num3;
			}
			if (num2 < Math.Min(num, cap) || num >= cap)
			{
				break;
			}
			num *= 4;
		}
		return null;
	}

	internal static long? ZipSize(byte[] b, int n)
	{
		for (int i = 30; i + 22 <= n; i++)
		{
			if (b[i] == 80 && b[i + 1] == 75 && b[i + 2] == 5 && b[i + 3] == 6)
			{
				uint num = BitConverter.ToUInt32(b, i + 12);
				uint num2 = BitConverter.ToUInt32(b, i + 16);
				int num3 = BitConverter.ToUInt16(b, i + 20);
				if (num2 == uint.MaxValue || num == uint.MaxValue)
				{
					return null;
				}
				if ((long)num2 + (long)num == i && i + 22 + num3 <= n)
				{
					return i + 22 + num3;
				}
			}
		}
		return null;
	}

	internal static long? Mp4Size(IBlockDevice dev, long off)
	{
		byte[] h = new byte[4096];
		long num = 0L;
		int num2 = 0;
		long size;
		string type;
		while (off + num < dev.Length && num2 < 4096 && Head(num, out size, out type))
		{
			if (num2 == 0 && type != "ftyp")
			{
				return null;
			}
			if (num2 > 0 && Array.IndexOf(Mp4TopBoxes, type) < 0)
			{
				break;
			}
			if (off + num + size > dev.Length)
			{
				return null;
			}
			num += size;
			num2++;
		}
		if (num2 < 2)
		{
			return null;
		}
		return num;
		bool Head(long rel, out long reference, out string reference2)
		{
			reference = 0L;
			reference2 = "";
			long num3 = off + rel;
			long num4 = num3 / 512 * 512;
			int num5 = (int)(num3 - num4);
			if (num4 + 4096 > dev.Length)
			{
				return false;
			}
			dev.Read(num4, h, 4096);
			reference = (long)(((ulong)h[num5] << 24) | ((ulong)h[num5 + 1] << 16) | ((ulong)h[num5 + 2] << 8) | h[num5 + 3]);
			for (int i = 4; i < 8; i++)
			{
				byte b = h[num5 + i];
				if (b < 32 || b > 126)
				{
					return false;
				}
				reference2 += (char)b;
			}
			if (reference == 1)
			{
				reference = (long)(((ulong)h[num5 + 8] << 56) | ((ulong)h[num5 + 9] << 48) | ((ulong)h[num5 + 10] << 40) | ((ulong)h[num5 + 11] << 32) | ((ulong)h[num5 + 12] << 24) | ((ulong)h[num5 + 13] << 16) | ((ulong)h[num5 + 14] << 8) | h[num5 + 15]);
			}
			return reference >= 8;
		}
	}

	private static string DetectPkOfficeExtension(byte[] buf, int start, int len)
	{
		string text = Encoding.ASCII.GetString(buf, start, Math.Min(len, 512));
		if (text.IndexOf("word/", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return ".docx";
		}
		if (text.IndexOf("xl/", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return ".xlsx";
		}
		if (text.IndexOf("ppt/", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return ".pptx";
		}
		return ".zip";
	}

	internal static long? EstimateJpegSize(byte[] buf, int start, int limit)
	{
		int i = start + 2;
		while (i + 3 < limit)
		{
			if (buf[i] != byte.MaxValue)
			{
				return null;
			}
			byte b = buf[i + 1];
			switch (b)
			{
			case byte.MaxValue:
				i++;
				continue;
			case 217:
				return i + 2 - start;
			case 1:
			case 208:
			case 209:
			case 210:
			case 211:
			case 212:
			case 213:
			case 214:
			case 215:
				i += 2;
				continue;
			}
			int num = (buf[i + 2] << 8) | buf[i + 3];
			if (num < 2)
			{
				return null;
			}
			i += 2 + num;
			if (b != 218)
			{
				continue;
			}
			for (; i + 1 < limit; i++)
			{
				if (buf[i] == byte.MaxValue)
				{
					byte b2 = buf[i + 1];
					switch (b2)
					{
					case 0:
					case 208:
					case 209:
					case 210:
					case 211:
					case 212:
					case 213:
					case 214:
					case 215:
						continue;
					}
					if (b2 != byte.MaxValue)
					{
						break;
					}
				}
			}
		}
		return null;
	}

	private static long? EstimatePngSize(byte[] buf, int start, int limit)
	{
		for (int i = start + 8; i + 8 <= limit; i++)
		{
			if (buf[i] == 73 && buf[i + 1] == 69 && buf[i + 2] == 78 && buf[i + 3] == 68)
			{
				return i + 8 - start;
			}
		}
		return null;
	}

	private static long? EstimatePdfSize(byte[] buf, int start, int limit)
	{
		for (int i = start + 8; i + 5 <= limit; i++)
		{
			if (buf[i] == 37 && buf[i + 1] == 37 && buf[i + 2] == 69 && buf[i + 3] == 79 && buf[i + 4] == 70)
			{
				return i + 6 - start;
			}
		}
		return null;
	}

	public static void Recover(Volume v, DeletedFile f, string destPath)
	{
		if (f.IsRawCarved && v?.Dev != null)
		{
			RecoverRaw(v.Dev, f, destPath);
			return;
		}
		if (f.RunsLost)
		{
			throw new InvalidDataException("NTFS đã xóa danh sách vị trí dữ liệu của tệp khi xóa (thường gặp với tệp lớn / phân mảnh nhiều) - không cứu được theo MFT. Hãy dùng Quét sâu (Signature Carving).");
		}
		WriteOut(destPath, f, (FileStream o) =>
		{
			if (f.Resident)
			{
				if (f.ResidentData != null)
				{
					o.Write(f.ResidentData, 0, f.ResidentData.Length);
				}
			}
			else if (f.Compressed && !f.Encrypted && f.CompressionUnit > 0)
			{
				WriteCompressed(v, f, o);
			}
			else
			{
				long num = f.Size;
				byte[] array = new byte[v.ClusterSize * 256];
				bool flag = false;
				bool flag2 = false;
				foreach (var run in f.Runs)
				{
					long item = run.Lcn;
					long num2 = run.Count * v.ClusterSize;
					for (long num3 = 0L; num3 < num2; num3 += array.Length)
					{
						if (num <= 0)
						{
							break;
						}
						int num4 = (int)Math.Min(array.Length, num2 - num3);
						if (item < 0)
						{
							Array.Clear(array, 0, num4);
						}
						else
						{
							v.Dev.Read(item * v.ClusterSize + num3, array, num4);
							flag = true;
							if (!flag2 && ((ReadOnlySpan<byte>)array.AsSpan(0, num4)).IndexOfAnyExcept((byte)0) >= 0)
							{
								flag2 = true;
							}
						}
						int num5 = (int)Math.Min(num4, num);
						o.Write(array, 0, num5);
						num -= num5;
					}
					if (num <= 0)
					{
						break;
					}
				}
				if (num > 0)
				{
					if (!f.Partial)
					{
						throw new InvalidDataException("Run list ngắn hơn kích thước tệp - thiếu " + num + " byte cuối.");
					}
					Array.Clear(array, 0, array.Length);
					while (num > 0)
					{
						int num6 = (int)Math.Min(array.Length, num);
						o.Write(array, 0, num6);
						num -= num6;
					}
				}
				if ((f.Deleted & flag) && !flag2)
				{
					throw new InvalidDataException("Dữ liệu đọc ra toàn số 0 - vùng đĩa đã bị xóa trắng (SSD đã TRIM sau khi xóa, hoặc bị ghi đè) - không cứu được.");
				}
			}
		});
	}

	public static void RecoverRaw(IBlockDevice dev, DeletedFile f, string destPath)
	{
		WriteOut(destPath, f, (FileStream o) =>
		{
			long num = Math.Max(0L, f.Size);
			List<(long Off, long Len)> obj = f.ByteRuns ?? new List<(long, long)> { (f.RawOffset, num) };
			int num2 = 65536;
			byte[] array = new byte[num2];
			foreach (var item3 in obj)
			{
				long item = item3.Off;
				long item2 = item3.Len;
				long num3 = item;
				long num4 = Math.Min(item2, num);
				while (num4 > 0)
				{
					int num5 = (int)Math.Min(num2, (num4 + 4095) / 4096 * 4096);
					if (num3 + num5 > dev.Length)
					{
						num5 = (int)Math.Max(0L, (dev.Length - num3) / 512 * 512);
					}
					if (num5 <= 0)
					{
						throw new InvalidDataException("Tệp vượt quá cuối vùng đĩa.");
					}
					dev.Read(num3, array, num5);
					int num6 = (int)Math.Min(num4, num5);
					o.Write(array, 0, num6);
					num4 -= num6;
					num -= num6;
					num3 += num5;
				}
				if (num <= 0)
				{
					break;
				}
			}
		});
	}

	private static void WriteOut(string destPath, DeletedFile f, Action<FileStream> body)
	{
		bool flag = false;
		try
		{
			using (FileStream obj = new FileStream(destPath, FileMode.CreateNew, FileAccess.Write))
			{
				flag = true;
				body(obj);
			}
			if (f.ModifiedUtc.Year > 1980)
			{
				try
				{
					File.SetLastWriteTimeUtc(destPath, f.ModifiedUtc);
					return;
				}
				catch (Exception ex)
				{
					Diag.Silent("NtfsUndelete.Time", ex);
					return;
				}
			}
		}
		catch
		{
			if (flag)
			{
				try
				{
					File.Delete(destPath);
				}
				catch (Exception ex2)
				{
					Diag.Silent("NtfsUndelete.Cleanup", ex2);
				}
			}
			throw;
		}
	}

	private static void WriteCompressed(Volume v, DeletedFile f, Stream o)
	{
		int num = 1 << f.CompressionUnit;
		int clusterSize = v.ClusterSize;
		int num2 = num * clusterSize;
		List<long> list = new List<long>();
		foreach (var run in f.Runs)
		{
			long item = run.Lcn;
			long item2 = run.Count;
			for (long num3 = 0L; num3 < item2; num3++)
			{
				list.Add((item < 0) ? (-1) : (item + num3));
			}
		}
		byte[] array = new byte[num2];
		byte[] array2 = new byte[num2];
		long num4 = f.Size;
		int num5 = 0;
		while (num4 > 0)
		{
			int num6 = num5 * num;
			int num7 = 0;
			for (int i = 0; i < num && num6 + i < list.Count; i++)
			{
				if (list[num6 + i] >= 0)
				{
					num7++;
				}
			}
			int num8 = Math.Min(num, Math.Max(0, list.Count - num6));
			if (num7 == 0)
			{
				Array.Clear(array2, 0, num2);
			}
			else
			{
				int j = 0;
				int num9 = 0;
				for (; j < num && num6 + j < list.Count; j++)
				{
					if (list[num6 + j] >= 0)
					{
						v.Dev.Read(list[num6 + j] * clusterSize, array, clusterSize);
						Array.Copy(array, 0, array2, num9 * clusterSize, clusterSize);
						num9++;
					}
				}
				if (num7 < num8 || (num8 < num && num7 < num))
				{
					Buffer.BlockCopy(array2, 0, array, 0, num7 * clusterSize);
					Array.Clear(array2, 0, num2);
					Lznt1.Decompress(array, num7 * clusterSize, array2, num2);
				}
			}
			int num10 = (int)Math.Min(num4, num2);
			o.Write(array2, 0, num10);
			num4 -= num10;
			if (num6 + num >= list.Count && num4 > 0 && !f.Partial)
			{
				throw new InvalidDataException("Run list tệp nén ngắn hơn kích thước tệp.");
			}
			num5++;
		}
	}
}
