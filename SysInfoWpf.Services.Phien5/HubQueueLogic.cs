using System;
using System.Collections.Generic;
using System.Linq;
using SysInfoWpf.Services.SoftwareCenter.Install;

namespace SysInfoWpf.Services.Phien5;

internal static class HubQueueLogic
{
	public static bool ShouldNotStartInstaller(bool itemStopRequested, bool windowClosing)
	{
		return itemStopRequested | windowClosing;
	}

	public static bool IsReinstall(bool isInstalled, bool hasUpdate)
	{
		if (isInstalled)
		{
			return !hasUpdate;
		}
		return false;
	}

	public static InstallJob LatestUnverified(IEnumerable<InstallJob> jobs, string wingetId, string slug)
	{
		return jobs?.Where((InstallJob j) => j != null && j.State == JobState.Unverified && j.Action != "uninstall" && Match(j)).OrderByDescending((InstallJob j) => j.UpdatedUtc).FirstOrDefault();
		bool Match(InstallJob j)
		{
			if (string.IsNullOrEmpty(wingetId) || !string.Equals(j.WingetId, wingetId, StringComparison.OrdinalIgnoreCase))
			{
				if (string.IsNullOrEmpty(wingetId) && !string.IsNullOrEmpty(slug))
				{
					return string.Equals(j.Slug, slug, StringComparison.OrdinalIgnoreCase);
				}
				return false;
			}
			return true;
		}
	}

	public static void MarkReverified(InstallJob j)
	{
		if (j != null)
		{
			j.State = JobState.Done;
			j.MessageVi = "Đã cài xong · đã xác minh lại trên máy";
			j.MessageEn = "Installed · verified on this PC";
		}
	}
}
