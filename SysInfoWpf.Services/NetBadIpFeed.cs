using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace SysInfoWpf.Services;

public static class NetBadIpFeed
{
	public static readonly (string file, string url)[] Sources = new (string, string)[2]
	{
		("badip_firehol_level1.netset", "https://raw.githubusercontent.com/firehol/blocklist-ipsets/master/firehol_level1.netset"),
		("badip_spamhaus_drop.txt", "https://www.spamhaus.org/drop/drop.txt")
	};

	private static string Dir(string dir)
	{
		return dir ?? Path.Combine(AppPaths.Local, "NetMonitor");
	}

	public static NetBadIpList LoadCached(string dir = null)
	{
		List<string> list = new List<string>();
		(string, string)[] sources = Sources;
		for (int i = 0; i < sources.Length; i++)
		{
			string item = sources[i].Item1;
			try
			{
				string path = Path.Combine(Dir(dir), item);
				if (File.Exists(path))
				{
					list.Add(File.ReadAllText(path));
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("NetMonitor.BadIpLoad", ex);
			}
		}
		if (list.Count != 0)
		{
			return NetBadIpList.Parse(list.ToArray());
		}
		return NetBadIpList.Empty;
	}

	public static string DropPartialLastLine(string text)
	{
		if (string.IsNullOrEmpty(text) || text.EndsWith('\n'))
		{
			return text ?? "";
		}
		int num = text.LastIndexOf('\n');
		if (num >= 0)
		{
			return text.Substring(0, num + 1);
		}
		return "";
	}

	public static DateTime NextCheck(DateTime now, bool haveList)
	{
		return now + (haveList ? TimeSpan.FromHours(24) : TimeSpan.FromHours(1));
	}

	public static async Task<bool> UpdateIfStaleAsync(Func<string, Task<string>> download, string dir = null, DateTime? now = null)
	{
		bool any = false;
		DateTime t = now ?? DateTime.Now;
		(string file, string url)[] sources = Sources;
		for (int i = 0; i < sources.Length; i++)
		{
			(string file, string url) tuple = sources[i];
			string item = tuple.file;
			string item2 = tuple.url;
			string p = Path.Combine(Dir(dir), item);
			try
			{
				if (!File.Exists(p) || !(t - File.GetLastWriteTime(p) < TimeSpan.FromDays(1)))
				{
					string text = DropPartialLastLine(await download(item2).ConfigureAwait(continueOnCapturedContext: false));
					if (NetBadIpList.Parse(text).RangeCount != 0)
					{
						Directory.CreateDirectory(Dir(dir));
						File.WriteAllText(p + ".tmp", text);
						File.Move(p + ".tmp", p, overwrite: true);
						any = true;
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("NetMonitor.BadIpUpdate", ex);
			}
		}
		return any;
	}
}
