using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace SysInfoWpf.Services.Partition;

public sealed class FsEditLog
{
	public sealed class Writer : IDisposable
	{
		private readonly FsEditLog _l;

		private readonly FileStream _f;

		private readonly BinaryWriter _w;

		private readonly string _tmp;

		private ulong _h = 14695981039346656037uL;

		private bool _done;

		internal Writer(FsEditLog l, string path)
		{
			_l = l;
			_tmp = path + ".new";
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			_f = new FileStream(_tmp, FileMode.Create, FileAccess.Write, FileShare.None, 1048576, FileOptions.None);
			_w = new BinaryWriter(_f);
			_w.Write(Encoding.ASCII.GetBytes("CA05REDO2"));
			byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(l.Head()));
			_w.Write(bytes.Length);
			_w.Write(bytes);
		}

		public void Add(long off, byte[] data)
		{
			Add(off, data, 0, data.Length);
		}

		public void Add(long off, byte[] data, int start, int len)
		{
			if (len <= 0 || len > 67108864)
			{
				throw new InvalidDataException("Mục nhật ký sửa hệ thống tệp quá lớn (" + len + " byte).");
			}
			int num = Math.Max(512, _l.Sector);
			if (off % num != 0L || len % num != 0)
			{
				throw new InvalidDataException("Mục nhật ký không tròn sector (byte " + off + ", dài " + len + ").");
			}
			_w.Write(off);
			_w.Write(len);
			_w.Write(data, start, len);
			_h = Fnv(_h, BitConverter.GetBytes(off));
			_h = Fnv(_h, data.AsSpan(start, len));
			_l.Entries++;
			_l.Bytes += len;
		}

		public void Commit(string finalPath)
		{
			_w.Write(-1L);
			_w.Write(_h);
			_w.Flush();
			_f.Flush(flushToDisk: true);
			_w.Dispose();
			_done = true;
			if (Open(_tmp) == null)
			{
				throw new IOException("Nhật ký redo vừa ghi đọc lại không hợp lệ - dừng, chưa ghi gì lên ổ.");
			}
			if (InDir(finalPath))
			{
				SecureDirs.WriteMac(_tmp, finalPath);
			}
			DurableFile.Move(_tmp, finalPath);
		}

		public void Dispose()
		{
			if (!_done)
			{
				try
				{
					_w.Dispose();
					File.Delete(_tmp);
				}
				catch (Exception ex)
				{
					Diag.Silent("FsEditLog.Catch", ex);
				}
			}
		}
	}

	public string Id = "";

	public string Kind = "";

	public string DiskId = "";

	public int DiskNumber;

	public int PartitionNumber;

	public int Sector = 512;

	public long OldOffset;

	public long OldLength;

	public long NewOffset;

	public long NewLength;

	public long DiskSize;

	public string OrigTypeHex = "";

	public string HideTypeHex = "";

	public long Entries;

	public long Bytes;

	private const string Magic = "CA05REDO2";

	public static string Dir => Path.Combine(AppPaths.Common, "PartitionMoves");

	public string FilePath => Path.Combine(Dir, "fsedit_" + Id + ".redo");

	public string DonePath => FilePath + ".done";

	public static string SecureDir()
	{
		return SecureDirs.Ensure("PartitionMoves");
	}

	private static bool InDir(string path)
	{
		return string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)), Path.GetFullPath(Dir), StringComparison.OrdinalIgnoreCase);
	}

	public static bool IsTrusted(string path)
	{
		if (path != null && InDir(path) && SecureDir() != null)
		{
			return SecureDirs.VerifyMac(path);
		}
		return false;
	}

	private Dictionary<string, string> Head()
	{
		return new Dictionary<string, string>
		{
			["id"] = Id,
			["kind"] = Kind,
			["diskid"] = DiskId,
			["disk"] = DiskNumber.ToString(),
			["part"] = PartitionNumber.ToString(),
			["sector"] = Sector.ToString(),
			["oldoff"] = OldOffset.ToString(),
			["oldlen"] = OldLength.ToString(),
			["newoff"] = NewOffset.ToString(),
			["newlen"] = NewLength.ToString(),
			["disksize"] = DiskSize.ToString(),
			["origtype"] = OrigTypeHex,
			["hidetype"] = HideTypeHex
		};
	}

	private static ulong Fnv(ulong h, ReadOnlySpan<byte> b)
	{
		ReadOnlySpan<byte> readOnlySpan = b;
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			byte b2 = readOnlySpan[i];
			h ^= b2;
			h *= 1099511628211L;
		}
		return h;
	}

	public Writer BeginWrite(string path = null)
	{
		return new Writer(this, path ?? FilePath);
	}

	public static FsEditLog Open(string path)
	{
		try
		{
			FsEditLog l = null;
			long n = 0L;
			long b = 0L;
			if (!Scan(path, (FsEditLog h) =>
			{
				l = h;
			}, (long off, byte[] data, int len) =>
			{
				n++;
				b += len;
			}) || l == null)
			{
				return null;
			}
			l.Entries = n;
			l.Bytes = b;
			return l;
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static bool Scan(string path, Action<FsEditLog> head, Action<long, byte[], int> entry)
	{
		using FileStream input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576);
		using BinaryReader binaryReader = new BinaryReader(input);
		if (Encoding.ASCII.GetString(binaryReader.ReadBytes("CA05REDO2".Length)) != "CA05REDO2")
		{
			return false;
		}
		int num = binaryReader.ReadInt32();
		if (num <= 0 || num > 1048576)
		{
			return false;
		}
		Dictionary<string, string> dictionary = JsonSerializer.Deserialize<Dictionary<string, string>>(Encoding.UTF8.GetString(binaryReader.ReadBytes(num)));
		head(new FsEditLog
		{
			Id = dictionary["id"],
			Kind = dictionary["kind"],
			DiskId = dictionary["diskid"],
			DiskNumber = int.Parse(dictionary["disk"]),
			PartitionNumber = int.Parse(dictionary["part"]),
			Sector = int.Parse(dictionary["sector"]),
			OldOffset = long.Parse(dictionary["oldoff"]),
			OldLength = long.Parse(dictionary["oldlen"]),
			NewOffset = long.Parse(dictionary["newoff"]),
			NewLength = long.Parse(dictionary["newlen"]),
			DiskSize = long.Parse(dictionary["disksize"]),
			OrigTypeHex = dictionary["origtype"],
			HideTypeHex = dictionary["hidetype"]
		});
		ulong num2 = 14695981039346656037uL;
		byte[] array = new byte[1048576];
		while (true)
		{
			long num3 = binaryReader.ReadInt64();
			if (num3 == -1)
			{
				return binaryReader.ReadUInt64() == num2;
			}
			int num4 = binaryReader.ReadInt32();
			if (num4 <= 0 || num4 > 67108864)
			{
				return false;
			}
			if (array.Length < num4)
			{
				array = new byte[num4];
			}
			if (binaryReader.Read(array, 0, num4) != num4)
			{
				break;
			}
			num2 = Fnv(num2, BitConverter.GetBytes(num3));
			num2 = Fnv(num2, array.AsSpan(0, num4));
			entry(num3, array, num4);
		}
		return false;
	}

	public void Replay(IBlockDevice dev, Action<double> progress = null, string path = null)
	{
		long i = 0L;
		long total = Math.Max(1L, Entries);
		byte[] chk = new byte[1048576];
		if (!Scan(path ?? FilePath, (FsEditLog _) =>
		{
		}, (long off, byte[] data, int len) =>
		{
			dev.Write(off, data, len);
			if (chk.Length < len)
			{
				chk = new byte[len];
			}
			dev.Read(off, chk, len);
			if (!((ReadOnlySpan<byte>)chk.AsSpan(0, len)).SequenceEqual((ReadOnlySpan<byte>)data.AsSpan(0, len)))
			{
				throw new IOException("Đọc lại không khớp tại byte " + off + " khi ghi metadata - ĐÃ DỪNG (Chạy tiếp sẽ ghi lại).");
			}
			progress?.Invoke((double)(++i) / (double)total);
		}))
		{
			throw new InvalidDataException("Nhật ký redo hỏng khi đọc lại.");
		}
		dev.Flush();
	}

	public static List<string> Pending()
	{
		List<string> list = new List<string>();
		try
		{
			if (Directory.Exists(Dir) && SecureDir() != null)
			{
				string[] files = Directory.GetFiles(Dir, "fsedit_*.redo");
				foreach (string text in files)
				{
					if (!File.Exists(text + ".done"))
					{
						if (SecureDirs.VerifyMac(text))
						{
							list.Add(text);
						}
						else
						{
							Diag.Log("FsEditLog", "Warn", "Nhật ký redo không có MAC hợp lệ của máy, bỏ qua: " + text);
						}
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("FsEditLog.Catch", ex);
		}
		return list;
	}

	public void MarkDone()
	{
		Directory.CreateDirectory(Dir);
		using (FileStream fileStream = new FileStream(DonePath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
		{
			byte[] bytes = Encoding.UTF8.GetBytes(DateTime.Now.ToString("o"));
			fileStream.Write(bytes, 0, bytes.Length);
			fileStream.Flush(flushToDisk: true);
		}
		try
		{
			File.Delete(HidePath(Id));
		}
		catch (Exception ex)
		{
			Diag.Silent("FsEditLog.Catch", ex);
		}
	}

	public static string HidePath(string id)
	{
		return Path.Combine(Dir, "fsedit_" + id + ".hide");
	}

	public void WriteHideMarker()
	{
		if (SecureDir() == null)
		{
			throw new UnauthorizedAccessException("Unsafe PartitionMoves folder.");
		}
		byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(Head()));
		using (MemoryStream content = new MemoryStream(bytes, writable: false))
		{
			SecureDirs.WriteMac(content, HidePath(Id));
		}
		using FileStream fileStream = new FileStream(HidePath(Id), FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough);
		fileStream.Write(bytes, 0, bytes.Length);
		fileStream.Flush(flushToDisk: true);
	}

	public static List<FsEditLog> OrphanHideMarkers()
	{
		List<FsEditLog> list = new List<FsEditLog>();
		try
		{
			if (!Directory.Exists(Dir) || SecureDir() == null)
			{
				return list;
			}
			string[] files = Directory.GetFiles(Dir, "fsedit_*.hide");
			foreach (string text in files)
			{
				if (!SecureDirs.VerifyMac(text))
				{
					Diag.Log("FsEditLog", "Warn", "Dấu ẩn phân vùng không có MAC hợp lệ của máy, bỏ qua: " + text);
					continue;
				}
				try
				{
					Dictionary<string, string> dictionary = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(text));
					FsEditLog fsEditLog = new FsEditLog
					{
						Id = dictionary["id"],
						Kind = dictionary["kind"],
						DiskId = dictionary["diskid"],
						DiskNumber = int.Parse(dictionary["disk"]),
						PartitionNumber = int.Parse(dictionary["part"]),
						Sector = int.Parse(dictionary["sector"]),
						OldOffset = long.Parse(dictionary["oldoff"]),
						OldLength = long.Parse(dictionary["oldlen"]),
						NewOffset = long.Parse(dictionary["newoff"]),
						NewLength = long.Parse(dictionary["newlen"]),
						DiskSize = long.Parse(dictionary["disksize"]),
						OrigTypeHex = dictionary["origtype"],
						HideTypeHex = dictionary["hidetype"]
					};
					if (!File.Exists(fsEditLog.FilePath))
					{
						list.Add(fsEditLog);
					}
				}
				catch (Exception ex)
				{
					Diag.Log("FsEditLog", "Warn", "Marker ẩn phân vùng hỏng, bỏ qua: " + text + " - " + Diag.Reason(ex), ex);
				}
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("FsEditLog.Catch", ex2);
		}
		return list;
	}
}
