using System;

namespace SysInfoWpf.Services.SoftwareCenter.Install;

public static class InstallerLogArgs
{
	public static string[] For(InstallerType type, SoftwareInstallEngine.ExeKind kind, string logPath)
	{
		if (string.IsNullOrEmpty(logPath))
		{
			return Array.Empty<string>();
		}
		bool flag;
		switch (type)
		{
		case InstallerType.Msi:
			return new string[2] { "/l*v", logPath };
		case InstallerType.ExeInteractive:
		case InstallerType.WebInstaller:
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag)
		{
			return Array.Empty<string>();
		}
		return kind switch
		{
			SoftwareInstallEngine.ExeKind.Burn => new string[2] { "/log", logPath }, 
			SoftwareInstallEngine.ExeKind.Inno => new string[1] { "/LOG=" + logPath }, 
			_ => Array.Empty<string>(), 
		};
	}

	public static bool UsesMsi(InstallerType type, SoftwareInstallEngine.ExeKind kind)
	{
		bool flag = type == InstallerType.Msi;
		if (!flag)
		{
			bool flag2 = (uint)(kind - 3) <= 2u;
			flag = flag2;
		}
		return flag;
	}
}
