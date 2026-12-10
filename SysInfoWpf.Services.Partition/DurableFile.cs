using System;
using System.IO;
using System.Runtime.InteropServices;

namespace SysInfoWpf.Services.Partition;

internal static class DurableFile
{
	private const uint MOVEFILE_REPLACE_EXISTING = 1u;

	private const uint MOVEFILE_WRITE_THROUGH = 8u;

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool MoveFileEx(string existing, string target, uint flags);

	public static void Move(string from, string to)
	{
		if (!OperatingSystem.IsWindows())
		{
			File.Move(from, to, overwrite: true);
		}
		else if (!MoveFileEx(from, to, 9u))
		{
			throw new IOException("Không đổi tên được " + from + " → " + to + " (mã " + Marshal.GetLastWin32Error() + ")");
		}
	}

	public static void Replace(string from, string to, string backup)
	{
		File.Replace(from, to, backup, ignoreMetadataErrors: true);
		Flush(to);
	}

	public static void Flush(string path)
	{
		using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.None);
		fileStream.Flush(flushToDisk: true);
	}
}
