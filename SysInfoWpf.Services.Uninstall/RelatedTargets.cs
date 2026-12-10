using System;
using System.Collections.Generic;
using System.IO;

namespace SysInfoWpf.Services.Uninstall;

internal static class RelatedTargets
{
	public static List<RelatedTarget> Pick(string installDir, bool installDirSafe, string windowsDir, string selfExe, IEnumerable<(int Pid, string Name, string Path)> processes, IEnumerable<(string Name, string ImagePath)> services, IEnumerable<(string Name, string Command)> tasks, IEnumerable<(string Name, string Command)> startup)
	{
		List<RelatedTarget> list = new List<RelatedTarget>();
		if (!installDirSafe || string.IsNullOrWhiteSpace(installDir))
		{
			return list;
		}
		string selfDir = (string.IsNullOrEmpty(selfExe) ? "" : (Path.GetDirectoryName(selfExe) ?? ""));
		foreach (var process in processes)
		{
			if (Ours(process.Path))
			{
				list.Add(new RelatedTarget(RelatedKind.Process, process.Name, process.Path, process.Pid));
			}
		}
		foreach (var service in services)
		{
			if (Ours(service.ImagePath))
			{
				list.Add(new RelatedTarget(RelatedKind.Service, service.Name, UninstallLogic.ExePart(service.ImagePath)));
			}
		}
		foreach (var task in tasks)
		{
			if (Ours(task.Command))
			{
				list.Add(new RelatedTarget(RelatedKind.Task, task.Name, UninstallLogic.ExePart(task.Command)));
			}
		}
		foreach (var item in startup)
		{
			if (Ours(item.Command))
			{
				list.Add(new RelatedTarget(RelatedKind.Startup, item.Name, UninstallLogic.ExePart(item.Command)));
			}
		}
		return list;
		bool Ours(string cmd)
		{
			string text = UninstallLogic.ExePart(cmd);
			if (text.Length == 0 || !LeftoverRules.Inside(text, installDir))
			{
				return false;
			}
			if (!string.IsNullOrEmpty(windowsDir) && LeftoverRules.Inside(text, windowsDir))
			{
				return false;
			}
			if (!string.IsNullOrEmpty(selfExe) && (string.Equals(text, selfExe, StringComparison.OrdinalIgnoreCase) || LeftoverRules.Inside(text, selfDir)))
			{
				return false;
			}
			if (selfDir.Length > 0 && (string.Equals(selfDir.TrimEnd('\\'), installDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) || LeftoverRules.Inside(selfDir, installDir)))
			{
				return false;
			}
			return true;
		}
	}
}
