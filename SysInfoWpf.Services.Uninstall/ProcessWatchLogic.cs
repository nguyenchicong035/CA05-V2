using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SysInfoWpf.Services.Uninstall;

internal static class ProcessWatchLogic
{
	private static readonly HashSet<string> NeverWait = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"chrome", "msedge", "firefox", "iexplore", "opera", "brave", "browser", "coccoc", "vivaldi", "explorer",
		"msedgewebview2", "werfault", "searchprotocolhost", "searchfilterhost", "dllhost", "backgroundtaskhost", "runtimebroker", "applicationframehost", "textinputhost", "ctfmon",
		"conhost"
	};

	public static int Grow(IEnumerable<ProcInfo> procs, ISet<int> tracked)
	{
		List<ProcInfo> list = procs?.ToList() ?? new List<ProcInfo>();
		int num = 0;
		bool flag = true;
		while (flag)
		{
			flag = false;
			foreach (ProcInfo item in list)
			{
				if (!tracked.Contains(item.Pid) && item.Pid != item.ParentPid && tracked.Contains(item.ParentPid))
				{
					tracked.Add(item.Pid);
					num++;
					flag = true;
				}
			}
		}
		return num;
	}

	private static string Name(string image)
	{
		return Path.GetFileNameWithoutExtension(image ?? "");
	}

	public static bool Waitable(ProcInfo p, ISet<int> tracked, ISet<int> baseline, IEnumerable<string> tempDirs)
	{
		string text = Name(p.Image);
		if (text.Length > 0 && NeverWait.Contains(text))
		{
			return false;
		}
		if (tracked.Contains(p.Pid))
		{
			return true;
		}
		if (baseline.Contains(p.Pid))
		{
			return false;
		}
		if (!string.IsNullOrEmpty(p.Image))
		{
			return DeepMatch.InAny(p.Image, tempDirs ?? Enumerable.Empty<string>());
		}
		return false;
	}

	public static bool AnyWaitable(IEnumerable<ProcInfo> procs, ISet<int> tracked, ISet<int> baseline, IEnumerable<string> tempDirs, int selfPid)
	{
		List<ProcInfo> obj = procs?.ToList() ?? new List<ProcInfo>();
		Grow(obj, tracked);
		return obj.Any((ProcInfo p) => p.Pid != selfPid && Waitable(p, tracked, baseline, tempDirs));
	}
}
