using System.Collections.Generic;
using System.Linq;
using SysInfoWpf.Services.SoftwareCenter;

namespace SysInfoWpf.Services.Uninstall;

internal static class SafeModeLogic
{
	public const string ClearLine = "bcdedit /deletevalue {current} safeboot";

	public const string SetArgs = "/set {current} safeboot minimal";

	public const string ClearArgs = "/deletevalue {current} safeboot";

	public const string MainValue = "*CA05AvClean";

	public const string BackupValue = "*CA05SafeBootOff";

	public static string BitLockerArgs(string drive = "C:")
	{
		return "-protectors -disable " + drive + " -RebootCount 3";
	}

	public static List<SafeModeAction> Plan(bool bitLockerOn)
	{
		List<SafeModeAction> list = new List<SafeModeAction>
		{
			SafeModeAction.WriteScript,
			SafeModeAction.RunOnceMain,
			SafeModeAction.RunOnceBackup
		};
		if (bitLockerOn)
		{
			list.Add(SafeModeAction.SuspendBitLocker);
		}
		list.Add(SafeModeAction.SetSafeBoot);
		return list;
	}

	public static string Script(string toolPath, IEnumerable<string> args)
	{
		string text = string.Join(" ", (args ?? Enumerable.Empty<string>()).Where((string x) => SoftwareCatalogParser.ParseSilentArgs(x).Count == 1));
		return "bcdedit /deletevalue {current} safeboot\r\nstart \"\" /wait \"" + (toolPath ?? "").Replace("\"", "") + "\"" + ((text.Length > 0) ? (" " + text) : "") + "\r\n";
	}

	public static List<(string Name, string Command)> RunOnce(string scriptPath, string cmdExe, string bcdeditExe)
	{
		List<(string, string)> list = new List<(string, string)>();
		list.Add(("*CA05AvClean", "\"" + cmdExe + "\" /c \"" + scriptPath + "\""));
		list.Add(("*CA05SafeBootOff", "\"" + bcdeditExe + "\" /deletevalue {current} safeboot"));
		return list;
	}

	public static bool ShouldClearOnStart(AvStage stage, bool normalBoot)
	{
		if (normalBoot)
		{
			return stage == AvStage.SafeModeArmed;
		}
		return false;
	}
}
