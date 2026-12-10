using SysInfoWpf.Services.SoftwareCenter;
using SysInfoWpf.Services.SoftwareCenter.Install;

namespace SysInfoWpf.Services.Phien5;

internal static class HubWorkLogic
{
	public static CloseAction Close(bool busy, bool officeBusy, CloseChoice choice)
	{
		if (!(busy & officeBusy) || choice != CloseChoice.StopAllAndClose)
		{
			return HubCloseLogic.Decide(busy, choice);
		}
		return CloseAction.StayOpen;
	}

	public static FlowItem Requeue(DownloadFirstPlan plan, string id, string name, FlowKind kind)
	{
		FlowItem flowItem = plan.Find(id);
		if (flowItem != null && !flowItem.Finished)
		{
			return flowItem;
		}
		if (flowItem != null)
		{
			plan.Items.Remove(flowItem);
		}
		return plan.Add(id, name, kind);
	}

	public static string FlowKey(string id, string slug, string name)
	{
		if (string.IsNullOrEmpty(id))
		{
			return ":" + ((!string.IsNullOrEmpty(slug)) ? slug : (name ?? ""));
		}
		return id;
	}

	public static bool TryNextVersion(bool failed, bool stopped, bool hasNext, SoftwareInstallError? error, int? exitCode)
	{
		int num;
		if (((failed && !stopped) & hasNext) && !HubListLogic.IsCancelExit(exitCode))
		{
			if (exitCode.HasValue)
			{
				int valueOrDefault = exitCode.GetValueOrDefault();
				num = ((!HubListLogic.IsRebootExit(valueOrDefault)) ? 1 : 0);
			}
			else
			{
				num = 1;
			}
		}
		else
		{
			num = 0;
		}
		bool flag = (byte)num != 0;
		if (flag)
		{
			bool flag2;
			switch (error)
			{
			case SoftwareInstallError.None:
			case SoftwareInstallError.NoInternet:
			case SoftwareInstallError.LowDiskSpace:
			case SoftwareInstallError.UacDeclined:
			case SoftwareInstallError.UserCancelled:
			case SoftwareInstallError.RebootRequired:
			case SoftwareInstallError.InstallerTimedOut:
			case SoftwareInstallError.CertRevoked:
			case SoftwareInstallError.KillSwitchBlocked:
			case SoftwareInstallError.CatalogNotFresh:
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			flag = !flag2;
		}
		return flag;
	}

	public static (string Vi, string En) NextVersionNote(bool store)
	{
		if (!store)
		{
			return (Vi: "Bản tải trực tiếp lỗi — đã cài qua WinGet", En: "Direct download failed — installed via WinGet");
		}
		return (Vi: "Bản tải trực tiếp lỗi — đã cài qua Microsoft Store", En: "Direct download failed — installed via Microsoft Store");
	}

	public static string AttentionPage(bool appsNeed, bool uninstallNeed, bool newPcNeed, bool officeRan)
	{
		if (!officeRan)
		{
			if (!newPcNeed)
			{
				if (!uninstallNeed)
				{
					if (!appsNeed)
					{
						return null;
					}
					return "apps";
				}
				return "*uninstall";
			}
			return "*newpc";
		}
		return "office";
	}

	public static JobState FinalJobState(bool done, bool failed, bool resultOk, int? exitCode)
	{
		if (!done)
		{
			if (!failed)
			{
				return JobState.Cancelled;
			}
			if (!HubListLogic.IsCancelExit(exitCode))
			{
				return JobState.Failed;
			}
			return JobState.Cancelled;
		}
		if (!resultOk)
		{
			return JobState.Unverified;
		}
		return JobState.Done;
	}

	public static FlowStatus FinalFlowStatus(bool done, bool failed, bool resultOk, int? exitCode)
	{
		if (!(done & resultOk))
		{
			if (!failed || !HubListLogic.IsCancelExit(exitCode))
			{
				if (!(done | failed))
				{
					return FlowStatus.Cancelled;
				}
				return FlowStatus.InstallFailed;
			}
			return FlowStatus.Cancelled;
		}
		if (!AlreadyPresentExit(exitCode))
		{
			return FlowStatus.Installed;
		}
		return FlowStatus.AlreadyPresent;
	}

	public static bool AlreadyPresentExit(int? exitCode)
	{
		if (exitCode.HasValue)
		{
			int valueOrDefault = exitCode.GetValueOrDefault();
			if (valueOrDefault != 1638 && valueOrDefault != -1978335189)
			{
				return HubListLogic.IsAlreadyInstalledExit(valueOrDefault);
			}
			return true;
		}
		return false;
	}

	public static RemoveOutcome AfterLeftovers(int found, bool deleteChosen, int notDeleted)
	{
		if (found > 0)
		{
			if (deleteChosen)
			{
				if (notDeleted > 0)
				{
					return RemoveOutcome.LeftoversStuck;
				}
				return RemoveOutcome.CleanedLeftovers;
			}
			return RemoveOutcome.KeptLeftovers;
		}
		return RemoveOutcome.RemovedClean;
	}

	public static bool RemoveOk(RemoveOutcome o)
	{
		bool flag = (uint)o <= 1u;
		return !flag;
	}

	public static bool MatchStatus(string status, bool installed, bool hasUpdate)
	{
		return status switch
		{
			"new" => !installed, 
			"inst" => installed, 
			"upd" => hasUpdate, 
			_ => true, 
		};
	}

	public static bool SilentMsiNeedsUi(bool msi, bool machineWide, bool elevated)
	{
		if (msi & machineWide)
		{
			return !elevated;
		}
		return false;
	}
}
