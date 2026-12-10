using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace SysInfoWpf.Services.Partition;

public static class DiskPartitionJournal
{
	private static readonly object Gate = new object();

	public static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SysInfo", "partition_operations.journal");

	public static void Write(string batch, string state, string text)
	{
		try
		{
			lock (Gate)
			{
				Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
				using FileStream fileStream = new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.Read);
				using StreamWriter streamWriter = new StreamWriter(fileStream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				streamWriter.WriteLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " | " + batch + " | " + state + " | " + (text ?? "").Replace("\r", " ").Replace("\n", " "));
				streamWriter.Flush();
				fileStream.Flush(flushToDisk: true);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Partition.Journal", ex);
		}
	}

	public static List<string> Interrupted()
	{
		try
		{
			if (!File.Exists(FilePath))
			{
				return new List<string>();
			}
			List<string> source = (from l in File.ReadAllLines(FilePath)
				where l.Contains(" | ")
				select l).ToList();
			string text = source.LastOrDefault((string l) => l.Split(new string[1] { " | " }, StringSplitOptions.None).ElementAtOrDefault(2) == "BEGIN");
			if (text == null)
			{
				return new List<string>();
			}
			string batch = text.Split(new string[1] { " | " }, StringSplitOptions.None)[1];
			List<string> list = source.Where((string l) => l.Split(new string[1] { " | " }, StringSplitOptions.None).ElementAtOrDefault(1) == batch).ToList();
			return list.Any((string l) => l.Split(new string[1] { " | " }, StringSplitOptions.None).ElementAtOrDefault(2) == "END") ? new List<string>() : list;
		}
		catch (Exception)
		{
			return new List<string>();
		}
	}

	public static void Acknowledge()
	{
		List<string> list = Interrupted();
		if (list.Count != 0)
		{
			Write(list[0].Split(new string[1] { " | " }, StringSplitOptions.None)[1], "END", "Người dùng đã xem cảnh báo lô bị gián đoạn");
		}
	}
}
