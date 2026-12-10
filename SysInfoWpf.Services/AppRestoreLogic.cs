using System;
using System.Collections.Generic;
using System.Text;

namespace SysInfoWpf.Services;

public static class AppRestoreLogic
{
	public enum AppxScope
	{
		CurrentUser,
		AllUsersAndProvisioned
	}

	public enum AllUsersCheck
	{
		Removed,
		StillProvisioned,
		StillInstalledForOthers,
		Unknown
	}

	public enum RemovalOutcome
	{
		Success,
		Partial,
		NotRemoved,
		Unknown
	}

	public enum Preflight
	{
		Ok,
		QueryFailed,
		Protected,
		Missing,
		HasDependents
	}

	public static bool? PresenceFromExit(int code)
	{
		return code switch
		{
			1 => (bool?)false, 
			0 => true, 
			_ => null, 
		};
	}

	public static bool? PresenceFromWingetExit(int code)
	{
		return code switch
		{
			-1978335212 => (bool?)false, 
			0 => true, 
			_ => null, 
		};
	}

	public static (int Installed, int Pending, int StoreOpened, int StoreFailed, int Unverified) Tally(bool checkOk, IEnumerable<(AppRestoreStep Step, bool Installed)> items)
	{
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		int num5 = 0;
		foreach (var (appRestoreStep, flag) in items)
		{
			if (!checkOk)
			{
				num5++;
				continue;
			}
			if (flag)
			{
				num++;
				continue;
			}
			switch (appRestoreStep)
			{
			case AppRestoreStep.Requested:
				num2++;
				break;
			case AppRestoreStep.StoreOpened:
				num3++;
				break;
			default:
				num4++;
				break;
			}
		}
		return (Installed: num, Pending: num2, StoreOpened: num3, StoreFailed: num4, Unverified: num5);
	}

	private static string Q(string s)
	{
		StringBuilder stringBuilder = new StringBuilder("'");
		string text = s ?? "";
		foreach (char c in text)
		{
			if (!char.IsControl(c))
			{
				if (c == '\'' || c == '‘' || c == '’' || c == '‚' || c == '‛')
				{
					stringBuilder.Append(c);
				}
				stringBuilder.Append(c);
			}
		}
		return stringBuilder.Append('\'').ToString();
	}

	public static string AppxAllUsersCheckScript(string packageName)
	{
		return "$ErrorActionPreference='Stop'; $n=" + Q(packageName) + "; $p=@(Get-AppxProvisionedPackage -Online | Where-Object { $_.DisplayName -eq $n }).Count; $a=@(Get-AppxPackage -AllUsers -Name $n | Where-Object { @($_.PackageUserInformation | Where-Object { \"$($_.InstallState)\" -eq 'Installed' }).Count -gt 0 }).Count; Write-Output \"PROV:$p\"; Write-Output \"ALL:$a\"";
	}

	public static AllUsersCheck ParseAllUsersCheck(int exitCode, string output)
	{
		if (exitCode != 0 || string.IsNullOrEmpty(output))
		{
			return AllUsersCheck.Unknown;
		}
		int? num = null;
		int? num2 = null;
		string[] array = output.Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text = array[i].Trim();
			int result2;
			if (text.StartsWith("PROV:") && int.TryParse(text.Substring(5), out var result))
			{
				num = result;
			}
			else if (text.StartsWith("ALL:") && int.TryParse(text.Substring(4), out result2))
			{
				num2 = result2;
			}
		}
		if (!num.HasValue || !num2.HasValue)
		{
			return AllUsersCheck.Unknown;
		}
		if (num > 0)
		{
			return AllUsersCheck.StillProvisioned;
		}
		if (num2 > 0)
		{
			return AllUsersCheck.StillInstalledForOthers;
		}
		return AllUsersCheck.Removed;
	}

	public static string AppxCurrentUserPresenceScript(string packageName)
	{
		return "try { if (Get-AppxPackage -Name " + Q(packageName) + " -ErrorAction Stop) { exit 0 } else { exit 1 } } catch { exit 2 }";
	}

	public static RemovalOutcome DecideAppxRemoval(AppxScope scope, bool? userPresent, AllUsersCheck allCheck)
	{
		if (!userPresent.HasValue)
		{
			return RemovalOutcome.Unknown;
		}
		if (scope == AppxScope.CurrentUser)
		{
			if (!userPresent.Value)
			{
				return RemovalOutcome.Success;
			}
			return RemovalOutcome.NotRemoved;
		}
		if (allCheck == AllUsersCheck.Unknown)
		{
			return RemovalOutcome.Unknown;
		}
		if (!userPresent.Value && allCheck == AllUsersCheck.Removed)
		{
			return RemovalOutcome.Success;
		}
		if (userPresent.Value && allCheck == AllUsersCheck.StillProvisioned)
		{
			return RemovalOutcome.NotRemoved;
		}
		return RemovalOutcome.Partial;
	}

	public static bool KeepUndoRecord(RemovalOutcome outcome, AppxScope scope)
	{
		if (outcome == RemovalOutcome.NotRemoved)
		{
			return scope != AppxScope.CurrentUser;
		}
		return true;
	}

	public static bool SameUser(string recordedSid, string currentSid)
	{
		if (!string.IsNullOrWhiteSpace(recordedSid))
		{
			return string.Equals(recordedSid, currentSid, StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static string AppxPreflightScript(string packageFullName)
	{
		return "$f=" + Q(packageFullName) + "; try { $all=@(Get-AppxPackage -ErrorAction Stop) } catch { exit 2 }; $p=$all | Where-Object { $_.PackageFullName -eq $f } | Select-Object -First 1; if (-not $p) { exit 4 }; if ($p.IsFramework -or $p.NonRemovable -or $p.IsResourcePackage -or \"$($p.SignatureKind)\" -eq 'System') { exit 3 }; if (@($all | Where-Object { $_.PackageFullName -ne $f -and @($_.Dependencies | Where-Object { $_.PackageFullName -eq $f }).Count -gt 0 }).Count -gt 0) { exit 5 }; exit 0";
	}

	public static int PreflightCode(bool queryOk, bool found, bool isFramework, bool isResource, bool systemSigned, bool hasDependents)
	{
		if (queryOk)
		{
			if (found)
			{
				if (!(isFramework | isResource | systemSigned))
				{
					if (!hasDependents)
					{
						return 0;
					}
					return 5;
				}
				return 3;
			}
			return 4;
		}
		return 2;
	}

	public static Preflight ParsePreflight(int exitCode)
	{
		return exitCode switch
		{
			0 => Preflight.Ok, 
			3 => Preflight.Protected, 
			4 => Preflight.Missing, 
			5 => Preflight.HasDependents, 
			_ => Preflight.QueryFailed, 
		};
	}

	public static string ProvisionedPreflightScript(string provisionedPackageName)
	{
		return "$p=" + Q(provisionedPackageName) + "; try { $prov=@(Get-AppxProvisionedPackage -Online -ErrorAction Stop) } catch { exit 2 }; if (@($prov | Where-Object { $_.PackageName -eq $p }).Count -eq 0) { exit 4 }; exit 0";
	}

	public static string ProvisionedRemoveScript(string provisionedPackageName, string packageName)
	{
		return $"$ErrorActionPreference='Stop'; Remove-AppxProvisionedPackage -Online -PackageName {Q(provisionedPackageName)} | Out-Null; Get-AppxPackage -AllUsers -Name {Q(packageName)} | Remove-AppxPackage -AllUsers";
	}

	public static string AppxRemoveScript(string packageFullName, string packageName, AppxScope scope)
	{
		if (scope == AppxScope.CurrentUser)
		{
			return "$ErrorActionPreference='Stop'; Remove-AppxPackage -Package " + Q(packageFullName);
		}
		string text = "$ErrorActionPreference='Stop'; Remove-AppxPackage -Package " + Q(packageFullName) + " -AllUsers";
		if (!string.IsNullOrWhiteSpace(packageName))
		{
			text = text + "; Get-AppxProvisionedPackage -Online | Where-Object { $_.DisplayName -eq " + Q(packageName) + " } | Remove-AppxProvisionedPackage -Online | Out-Null";
		}
		return text;
	}
}
