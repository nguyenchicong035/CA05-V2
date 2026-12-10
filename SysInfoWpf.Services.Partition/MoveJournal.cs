using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Services.Partition;

public sealed class MoveJournal
{
	public sealed class ProgressWriter : IDisposable
	{
		private readonly FileStream _f;

		internal ProgressWriter(string path)
		{
			_f = new FileStream(path + ".log", FileMode.Append, FileAccess.Write, FileShare.Read, 1, FileOptions.WriteThrough);
		}

		public void Append(string line)
		{
			byte[] bytes = Encoding.ASCII.GetBytes(line + "\n");
			_f.Write(bytes, 0, bytes.Length);
			_f.Flush();
		}

		public void Dispose()
		{
			_f.Dispose();
		}
	}

	[JsonIgnore]
	public long BytesRead;

	[JsonIgnore]
	public long BytesWritten;

	[JsonIgnore]
	public long BytesVerified;

	[JsonIgnore]
	public long ChunksCopied;

	[JsonIgnore]
	public long JournalWrites;

	[JsonIgnore]
	public long Pieces;

	[JsonIgnore]
	public double MsRead;

	[JsonIgnore]
	public double MsWrite;

	[JsonIgnore]
	public double MsVerify;

	[JsonIgnore]
	public double MsJournal;

	[JsonIgnore]
	public double MsFlush;

	public string Id { get; set; } = "";

	public string DiskId { get; set; } = "";

	public int DiskNumber { get; set; }

	public int PartitionNumber { get; set; }

	public long OldOffset { get; set; }

	public long NewOffset { get; set; }

	public long Length { get; set; }

	public int ChunkSize { get; set; }

	public long ChunksDone { get; set; }

	public long IntentChunk { get; set; } = -1L;

	public long RolledBack { get; set; }

	public long SkippedChunks { get; set; }

	public bool MetadataOnly { get; set; }

	public long NewLength { get; set; }

	public bool Hidden { get; set; }

	public string OrigTypeHex { get; set; } = "";

	public string HideTypeHex { get; set; } = "";

	public bool BitmapSnapshot { get; set; }

	public bool BootScheduled { get; set; }

	public bool CopyDone { get; set; }

	public bool TableUpdated { get; set; }

	public string State { get; set; } = "planned";

	public long ChunkCount => (Length + ChunkSize - 1) / ChunkSize;

	public string StatsText()
	{
		return "đọc " + PartFmt.Size(BytesRead) + " (" + (MsRead / 1000.0).ToString("0.0") + " s) · ghi " + PartFmt.Size(BytesWritten) + " (" + (MsWrite / 1000.0).ToString("0.0") + " s) · đọc lại xác minh " + PartFmt.Size(BytesVerified) + " (" + (MsVerify / 1000.0).ToString("0.0") + " s) · nhật ký " + JournalWrites + " lần (" + (MsJournal / 1000.0).ToString("0.0") + " s) · flush " + (MsFlush / 1000.0).ToString("0.0") + " s · khối chép " + ChunksCopied + " (" + Pieces + " đoạn cluster) / bỏ qua " + SkippedChunks + (MetadataOnly ? " · CHỈ METADATA (không chép sector dữ liệu)" : "");
	}

	public static void AppendProgress(string path, string line)
	{
		using FileStream fileStream = new FileStream(path + ".log", FileMode.Append, FileAccess.Write, FileShare.Read, 64, FileOptions.WriteThrough);
		byte[] bytes = Encoding.ASCII.GetBytes(line + "\n");
		fileStream.Write(bytes, 0, bytes.Length);
	}

	public static ProgressWriter OpenProgress(string path)
	{
		return new ProgressWriter(path);
	}

	private static void Replay(MoveJournal j, string path)
	{
		if (!File.Exists(path + ".log"))
		{
			return;
		}
		string[] array;
		using (FileStream stream = new FileStream(path + ".log", FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
		{
			using StreamReader streamReader = new StreamReader(stream, Encoding.ASCII);
			array = streamReader.ReadToEnd().Split('\n');
		}
		string[] array2 = array;
		for (int i = 0; i < array2.Length; i++)
		{
			string text = array2[i].Trim();
			if (text.Length < 3 || text[1] != ' ' || !long.TryParse(text.Substring(2), out var result))
			{
				continue;
			}
			if (text[0] == 'I')
			{
				j.IntentChunk = result;
			}
			else if (text[0] == 'D')
			{
				if (result > j.ChunksDone)
				{
					j.ChunksDone = result;
				}
				if (j.IntentChunk == result - 1)
				{
					j.IntentChunk = -1L;
				}
			}
			else if (text[0] == 'R')
			{
				if (result > j.RolledBack)
				{
					j.RolledBack = result;
				}
			}
			else if (text[0] == 'C')
			{
				j.CopyDone = result != 0;
			}
			else if (text[0] == 'T')
			{
				j.TableUpdated = result != 0;
			}
			else if (text[0] == 'H')
			{
				j.Hidden = result != 0;
			}
			else if (text[0] == 'B')
			{
				j.BitmapSnapshot = result != 0;
			}
		}
	}

	public void Save(string path)
	{
		string text = path + ".new";
		string s = JsonSerializer.Serialize(this);
		using (FileStream fileStream = new FileStream(text, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
		{
			byte[] bytes = Encoding.UTF8.GetBytes(s);
			fileStream.Write(bytes, 0, bytes.Length);
			fileStream.Flush(flushToDisk: true);
		}
		MoveJournal moveJournal = JsonSerializer.Deserialize<MoveJournal>(File.ReadAllText(text));
		if (moveJournal == null || moveJournal.Id != Id || moveJournal.ChunksDone != ChunksDone || moveJournal.State != State)
		{
			throw new IOException("Nhật ký vừa ghi đọc lại không khớp - dừng để an toàn.");
		}
		if (File.Exists(path))
		{
			DurableFile.Replace(text, path, path + ".bak");
		}
		else
		{
			DurableFile.Move(text, path);
		}
	}

	public static MoveJournal Load(string path)
	{
		Exception ex = null;
		string[] array = new string[2]
		{
			path,
			path + ".bak"
		};
		foreach (string text in array)
		{
			try
			{
				if (File.Exists(text))
				{
					MoveJournal moveJournal = JsonSerializer.Deserialize<MoveJournal>(File.ReadAllText(text));
					if (moveJournal != null && !string.IsNullOrEmpty(moveJournal.Id) && moveJournal.Length > 0 && moveJournal.ChunkSize > 0)
					{
						Replay(moveJournal, path);
						return moveJournal;
					}
					ex = ex ?? new InvalidDataException("Nhật ký thiếu trường bắt buộc: " + text);
				}
			}
			catch (Exception ex2)
			{
				ex = ex ?? ex2;
			}
		}
		throw new InvalidDataException("Nhật ký dời phân vùng HỎNG (cả bản chính và .bak): " + path, ex);
	}
}
