using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SysInfoWpf.Services.Uninstall;

internal static class DeepSnapshotLogic
{
	public static List<string> InstallDirs(string location, string displayIcon, string uninstall, bool sharedUninstaller, Func<string, bool> safe)
	{
		List<string> list = new List<string>();
		Try(location);
		string text = UninstallLogic.ExeFromIcon(displayIcon);
		if (text.Length > 0)
		{
			Try(Path.GetDirectoryName(text));
		}
		if (!sharedUninstaller && (uninstall ?? "").IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) < 0)
		{
			string text2 = UninstallLogic.ExePart(uninstall);
			if (text2.Length > 0 && Path.IsPathFullyQualified(text2))
			{
				Try(Path.GetDirectoryName(text2));
			}
		}
		return list;
		void Try(string d)
		{
			d = (d ?? "").Trim().Trim('"').TrimEnd('\\');
			if (d.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
			{
				d = Path.GetDirectoryName(d) ?? "";
			}
			if (d.Length >= 4 && Path.IsPathFullyQualified(d))
			{
				if (Path.GetFileName(d).Equals("uninstall", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(d).Equals("uninst", StringComparison.OrdinalIgnoreCase))
				{
					d = Path.GetDirectoryName(d) ?? "";
				}
				if (d.Length >= 4 && safe(d) && !list.Any((string x) => string.Equals(x, d, StringComparison.OrdinalIgnoreCase) || LeftoverRules.Inside(d, x)))
				{
					list.RemoveAll((string x) => LeftoverRules.Inside(x, d));
					list.Add(d);
				}
			}
		}
	}

	public static (List<DeepService> Services, List<DeepTask> Tasks) Related(IEnumerable<string> dirs, DeepSystemView sys, string windowsDir)
	{
		List<string> d = (dirs ?? Enumerable.Empty<string>()).ToList();
		if (d.Count == 0 || sys == null)
		{
			return (Services: new List<DeepService>(), Tasks: new List<DeepTask>());
		}
		return (Services: sys.Services.Where((DeepService s) => DeepMatch.InAny(DeepMatch.ImageOf(s.Image, windowsDir), d)).ToList(), Tasks: sys.Tasks.Where((DeepTask t) => DeepMatch.InAny(DeepMatch.ImageOf(t.Command, windowsDir), d)).ToList());
	}
}
