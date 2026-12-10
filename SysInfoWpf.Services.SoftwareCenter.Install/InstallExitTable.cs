namespace SysInfoWpf.Services.SoftwareCenter.Install;

public static class InstallExitTable
{
	public const int MsiBusy = 1618;

	public const int MsiFatal = 1603;

	public const int MsiUserExit = 1602;

	public const int UacCancelled = 1223;

	public const int RebootRequired = 3010;

	public const int RebootInitiated = 1641;

	public const int WingetHashMismatch = -1978335215;

	public const int WingetUpdateNotApplicable = -1978335189;

	public const int WingetRebootToFinish = -1978334967;

	public const int NsisMultiUserBadParams = 666660;

	public const int StatusControlCExit = -1073741510;

	public const int CrashRetryDelayMs = 5000;

	public const int WingetMissingDependency = -1978334972;

	public const int MissingDependencyRetryDelayMs = 5000;

	public const int DupRebootRequired = 2;

	public static (string Vi, string En) MissingDependencyText => (Vi: "Thiếu thành phần phụ thuộc (VD Windows App Runtime) — thử lại hoặc cài thành phần đó trước.", En: "A required dependency is missing (e.g. Windows App Runtime) — try again or install that component first.");

	public static bool ShouldRetryNsisAllUsers(SoftwareInstallEngine.ExeKind kind, bool? perMachine, bool ranSilent, int? exitCode, bool alreadyRetried)
	{
		if (((kind == SoftwareInstallEngine.ExeKind.Nsis && !perMachine.HasValue) & ranSilent) && exitCode == 666660)
		{
			return !alreadyRetried;
		}
		return false;
	}

	public static bool IsCrashExit(int? code)
	{
		if (code.HasValue)
		{
			int valueOrDefault = code.GetValueOrDefault();
			if ((valueOrDefault & -4096) == -1073741824)
			{
				return valueOrDefault != -1073741510;
			}
		}
		return false;
	}

	public static bool IsMissingDependencyExit(int? code)
	{
		return code == -1978334972;
	}

	public static int WingetRetryDelayMs(int? code, bool started, bool timedOut)
	{
		if (!(!started | timedOut))
		{
			if (!IsCrashExit(code))
			{
				if (!IsMissingDependencyExit(code))
				{
					return 3000;
				}
				return 5000;
			}
			return 5000;
		}
		return 3000;
	}

	public static ExitClass Classify(InstallerFamily family, int code)
	{
		if (family == InstallerFamily.Dup)
		{
			return code switch
			{
				2 => ExitClass.SuccessReboot, 
				0 => ExitClass.Success, 
				_ => ExitClass.Failed, 
			};
		}
		switch (code)
		{
		case 0:
			return ExitClass.Success;
		case 1641:
		case 3010:
			return ExitClass.SuccessReboot;
		case 1223:
			return ExitClass.UacDeclined;
		default:
			return family switch
			{
				InstallerFamily.Winget => code switch
				{
					-1978334967 => ExitClass.SuccessReboot, 
					-1978335189 => ExitClass.AlreadyCurrent, 
					-1978335215 => ExitClass.HashMismatch, 
					_ => ExitClass.Failed, 
				}, 
				InstallerFamily.Inno => ExitClass.Failed, 
				_ => code switch
				{
					1618 => ExitClass.RetryBusy, 
					1602 => ExitClass.UserCancelled, 
					_ => ExitClass.Failed, 
				}, 
			};
		}
	}

	public static InstallerFamily FamilyOf(InstallerKind kind)
	{
		switch (kind)
		{
		case InstallerKind.Msi:
			return InstallerFamily.Msi;
		case InstallerKind.Inno:
			return InstallerFamily.Inno;
		case InstallerKind.Nsis:
			return InstallerFamily.Nsis;
		case InstallerKind.InstallShieldBasicMsi:
		case InstallerKind.InstallShieldScript:
			return InstallerFamily.InstallShield;
		case InstallerKind.Burn:
			return InstallerFamily.Burn;
		case InstallerKind.WingetOnly:
			return InstallerFamily.Winget;
		case InstallerKind.Dup:
			return InstallerFamily.Dup;
		default:
			return InstallerFamily.Other;
		}
	}

	public static InstallerFamily FamilyOf(InstallerType type, SoftwareInstallEngine.ExeKind kind)
	{
		return type switch
		{
			InstallerType.Msi => InstallerFamily.Msi, 
			InstallerType.Winget => InstallerFamily.Winget, 
			_ => kind switch
			{
				SoftwareInstallEngine.ExeKind.Inno => InstallerFamily.Inno, 
				SoftwareInstallEngine.ExeKind.Nsis => InstallerFamily.Nsis, 
				SoftwareInstallEngine.ExeKind.InstallShield => InstallerFamily.InstallShield, 
				SoftwareInstallEngine.ExeKind.Burn => InstallerFamily.Burn, 
				SoftwareInstallEngine.ExeKind.Dup => InstallerFamily.Dup, 
				_ => InstallerFamily.Other, 
			}, 
		};
	}
}
