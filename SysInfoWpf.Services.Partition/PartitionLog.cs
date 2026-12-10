using System;
using System.IO;
using System.Text;

namespace SysInfoWpf.Services.Partition;

public static class PartitionLog
{
	private static readonly object Gate = new object();

	public static string DirOverride;

	public static string Dir => DirOverride ?? Path.Combine(AppPaths.Common, "PartitionLogs");

	public static string Current { get; private set; }

	public static string Begin(string header)
	{
		lock (Gate)
		{
			try
			{
				Directory.CreateDirectory(Dir);
				Current = Path.Combine(Dir, "apply_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".log");
			}
			catch (Exception)
			{
				Current = null;
			}
		}
		Line("==== BẮT ĐẦU ÁP DỤNG ====");
		string[] array = (header ?? "").Split('\n');
		foreach (string text in array)
		{
			if (text.Trim().Length > 0)
			{
				Line(text.TrimEnd('\r'));
			}
		}
		return Current;
	}

	public static void Line(string text)
	{
		string current = Current;
		if (current == null)
		{
			return;
		}
		lock (Gate)
		{
			try
			{
				using FileStream fileStream = new FileStream(current, FileMode.Append, FileAccess.Write, FileShare.ReadWrite, 4096, FileOptions.WriteThrough);
				byte[] bytes = Encoding.UTF8.GetBytes(DateTime.Now.ToString("HH:mm:ss.fff") + "  " + text + Environment.NewLine);
				fileStream.Write(bytes, 0, bytes.Length);
			}
			catch (Exception ex)
			{
				Diag.Silent("PartitionLog.Catch", ex);
			}
		}
	}

	public static void End(string result)
	{
		Line("==== KẾT THÚC: " + result + " ====");
	}
}
