using System;
using System.IO;
using System.Text.Json;

namespace SysInfoWpf.Services.SoftwareCenter.Inventory;

public static class InstalledListCache
{
	public sealed class Entry
	{
		public string Fingerprint { get; set; } = "";

		public long AtUnix { get; set; }

		public string Out { get; set; } = "";
	}

	public static readonly TimeSpan MaxAge = TimeSpan.FromHours(3);

	public static bool CanReuse(Entry e, string fingerprint, long nowUnix, TimeSpan maxAge)
	{
		if (e != null && !string.IsNullOrEmpty(e.Out) && !string.IsNullOrEmpty(fingerprint) && e.Fingerprint == fingerprint && nowUnix >= e.AtUnix)
		{
			return nowUnix - e.AtUnix < (long)maxAge.TotalSeconds;
		}
		return false;
	}

	public static Entry Load(string path)
	{
		try
		{
			return File.Exists(path) ? JsonSerializer.Deserialize<Entry>(File.ReadAllText(path)) : null;
		}
		catch (Exception)
		{
			return null;
		}
	}

	public static void Save(string path, Entry e)
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			string text = path + ".tmp";
			File.WriteAllText(text, JsonSerializer.Serialize(e));
			File.Move(text, path, overwrite: true);
		}
		catch (Exception)
		{
		}
	}
}
