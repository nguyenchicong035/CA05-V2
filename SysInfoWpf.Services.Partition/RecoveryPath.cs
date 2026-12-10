using System;

namespace SysInfoWpf.Services.Partition;

public static class RecoveryPath
{
	public static string Canon(string folder)
	{
		if (string.IsNullOrWhiteSpace(folder) || folder == "\\Thư mục gốc (Root)")
		{
			return "\\";
		}
		string text = folder.Replace('/', '\\').Trim();
		if (text.Length >= 2 && text[1] == ':')
		{
			text = text.Substring(2);
		}
		text = text.TrimEnd('\\');
		if (!text.StartsWith("\\"))
		{
			text = "\\" + text;
		}
		if (text.Length != 0)
		{
			return text;
		}
		return "\\";
	}

	public static char DriveOf(string userPath)
	{
		string text = (userPath ?? "").Trim();
		if (text.Length < 2 || text[1] != ':' || !char.IsLetter(text[0]))
		{
			return '\0';
		}
		return char.ToUpperInvariant(text[0]);
	}

	public static bool Under(DeletedFile f, string want)
	{
		string text = Canon(want);
		if (text == "\\")
		{
			return true;
		}
		string origFolder = f.OrigFolder;
		if (!origFolder.Equals(text, StringComparison.OrdinalIgnoreCase))
		{
			return origFolder.StartsWith(text + "\\", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static string Relative(DeletedFile f, string want)
	{
		string text = f.OrigFolder;
		string text2 = Canon(want);
		if (text2 != "\\" && (text.Equals(text2, StringComparison.OrdinalIgnoreCase) || text.StartsWith(text2 + "\\", StringComparison.OrdinalIgnoreCase)))
		{
			int startIndex = text2.LastIndexOf('\\');
			text = text.Substring(startIndex);
		}
		return text.TrimStart('\\');
	}
}
