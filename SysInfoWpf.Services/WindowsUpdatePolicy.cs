using System;
using System.Collections.Generic;
using System.Globalization;

namespace SysInfoWpf.Services;

internal static class WindowsUpdatePolicy
{
	public enum BlockState
	{
		Open,
		Partial,
		Blocked
	}

	public enum ForceOpenMode
	{
		UndoOnly,
		BroadFix,
		Stop
	}

	public const string GuardTaskName = "CA05UpdateGuard";

	public const string GuardArg = "--guard-update";

	public static readonly DateTime SoftPauseEndUtc = new DateTime(2099, 11, 18, 0, 0, 0, DateTimeKind.Utc);

	public static readonly IReadOnlyList<string> HardServices = new string[6] { "wuauserv", "UsoSvc", "WaaSMedicSvc", "BITS", "DoSvc", "uhssvc" };

	public static readonly IReadOnlyList<string> SoftKeepServices = new string[3] { "wuauserv", "BITS", "DoSvc" };

	public static readonly IReadOnlyList<string> KeyTasks = new string[3] { "\\Microsoft\\Windows\\WindowsUpdate\\Scheduled Start", "\\Microsoft\\Windows\\UpdateOrchestrator\\Schedule Scan", "\\Microsoft\\Windows\\WaaSMedic\\PerformRemediation" };

	public static readonly IReadOnlyList<string> AllUpdateTasks = new string[8] { "\\Microsoft\\Windows\\WindowsUpdate\\Scheduled Start", "\\Microsoft\\Windows\\WindowsUpdate\\sih", "\\Microsoft\\Windows\\WindowsUpdate\\sihboot", "\\Microsoft\\Windows\\UpdateOrchestrator\\Schedule Scan", "\\Microsoft\\Windows\\UpdateOrchestrator\\Schedule Scan Static Task", "\\Microsoft\\Windows\\UpdateOrchestrator\\USO_UxBroker_Display", "\\Microsoft\\Windows\\UpdateOrchestrator\\USO_UxBroker_ReadyToReboot", "\\Microsoft\\Windows\\WaaSMedic\\PerformRemediation" };

	public static readonly IReadOnlyList<string> StoreFriendlyDisabledServices = new string[3] { "UsoSvc", "WaaSMedicSvc", "uhssvc" };

	public static readonly IReadOnlyList<string> StoreFriendlyKeepServices = new string[3] { "wuauserv", "BITS", "DoSvc" };

	public static readonly IReadOnlyList<string> HardOnlyWuValues = new string[3] { "DoNotConnectToWindowsUpdateInternetLocations", "DisableWindowsUpdateAccess", "SetDisableUXWUAccess" };

	public static string FormatPauseTime(DateTime utc)
	{
		return utc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
	}

	public static int ReleaseOrder(string release)
	{
		string text = (release ?? "").Trim().ToUpperInvariant();
		if (text.Length == 4 && text[2] == 'H' && char.IsDigit(text[0]) && char.IsDigit(text[1]) && (text[3] == '1' || text[3] == '2'))
		{
			return ((text[0] - 48) * 10 + (text[1] - 48)) * 10 + (text[3] - 48);
		}
		if (text.Length == 4 && int.TryParse(text, out var result) && result >= 1500 && result <= 2112)
		{
			return result / 100 * 10 + ((result % 100 <= 6) ? 1 : 2);
		}
		return -1;
	}

	public static IReadOnlyList<string> FeatureLockPresets(string product, string displayVersion, int ahead = 2)
	{
		List<string> list = new List<string>();
		int num = ReleaseOrder(displayVersion);
		if (num < 0)
		{
			return list;
		}
		bool flag = (product ?? "").IndexOf("Windows 10", StringComparison.OrdinalIgnoreCase) >= 0;
		int num2 = num / 10;
		list.Add($"{num2:00}H{num % 10}");
		if (flag)
		{
			return list;
		}
		for (int i = num2 + 1; i <= num2 + ahead && i <= 99; i++)
		{
			list.Add($"{i:00}H2");
		}
		return list;
	}

	public static bool IsTargetBelowCurrent(string target, string currentDisplayVersion)
	{
		int num = ReleaseOrder(target);
		int num2 = ReleaseOrder(currentDisplayVersion);
		if (num >= 0 && num2 >= 0)
		{
			return num < num2;
		}
		return false;
	}

	public static bool IsSoftPaused(string pauseEndIso, bool hardBlocked)
	{
		if (hardBlocked)
		{
			return false;
		}
		if (string.IsNullOrWhiteSpace(pauseEndIso))
		{
			return false;
		}
		if (DateTime.TryParse(pauseEndIso, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var result))
		{
			return result.Year >= 2090;
		}
		return false;
	}

	public static bool IsHardBlocked(bool autoPolicyOff, bool disableOsUpgrade, bool doNotConnect, bool wuauservDisabled, bool usoDisabled, bool medicDisabled)
	{
		return autoPolicyOff & disableOsUpgrade & doNotConnect & wuauservDisabled & usoDisabled & medicDisabled;
	}

	public static bool IsStoreFriendlyBlocked(bool autoPolicyOff, bool disableOsUpgrade, bool doNotConnect, bool wuAccessDisabled, bool wuauservDisabled, bool usoDisabled, bool medicDisabled)
	{
		if ((autoPolicyOff & disableOsUpgrade & usoDisabled & medicDisabled) && !wuauservDisabled && !doNotConnect)
		{
			return !wuAccessDisabled;
		}
		return false;
	}

	public static BlockState Classify(bool hardBlocked, bool storeFriendlyBlocked, bool partial)
	{
		if (!(hardBlocked | storeFriendlyBlocked))
		{
			if (!partial)
			{
				return BlockState.Open;
			}
			return BlockState.Partial;
		}
		return BlockState.Blocked;
	}

	public static bool AllUpdateTasksDisabled(int tasksDisabled, int tasksChecked)
	{
		if (tasksChecked > 0)
		{
			return tasksDisabled >= tasksChecked;
		}
		return false;
	}

	public static ForceOpenMode PlanForceOpen(bool? hardRestoreOk, bool? softRestoreOk)
	{
		if (hardRestoreOk == false || softRestoreOk == false)
		{
			return ForceOpenMode.Stop;
		}
		if (hardRestoreOk == true || softRestoreOk == true)
		{
			return ForceOpenMode.UndoOnly;
		}
		return ForceOpenMode.BroadFix;
	}
}
