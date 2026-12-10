using System;
using System.Globalization;
using System.Security;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.LunarClock;

public static class LunarClockLogic
{
	public const string Arg = "--lunar-clock";

	public static readonly Regex TimeInName = new Regex("\\b\\d{1,2}:\\d{2}\\b", RegexOptions.CultureInvariant);

	public const string WatchdogTask = "CA05\\Lunar Clock";

	public static string RunCommand(string exePath)
	{
		return "\"" + exePath + "\" --lunar-clock";
	}

	public static bool IsRunCommand(string value)
	{
		if (!string.IsNullOrWhiteSpace(value))
		{
			return value.TrimEnd().EndsWith(" --lunar-clock", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static bool IsClockButtonName(string name)
	{
		if (!string.IsNullOrEmpty(name))
		{
			return TimeInName.IsMatch(name);
		}
		return false;
	}

	public static string WatchdogXml(string exePath, DateTime start)
	{
		return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\n<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\n  <RegistrationInfo><Description>CA05 - lich am cho dong ho thanh tac vu</Description></RegistrationInfo>\n  <Triggers><LogonTrigger><Enabled>true</Enabled><Delay>PT10S</Delay></LogonTrigger><TimeTrigger><Repetition><Interval>PT15M</Interval><StopAtDurationEnd>false</StopAtDurationEnd></Repetition><StartBoundary>" + start.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture) + "</StartBoundary><Enabled>true</Enabled></TimeTrigger></Triggers>\n  <Principals><Principal id=\"Author\"><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\n  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><StartWhenAvailable>true</StartWhenAvailable><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><RestartOnFailure><Interval>PT1M</Interval><Count>999</Count></RestartOnFailure><Hidden>true</Hidden><Enabled>true</Enabled><IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings></Settings>\n  <Actions Context=\"Author\"><Exec><Command>" + X(exePath) + "</Command><Arguments>--lunar-clock</Arguments></Exec></Actions>\n</Task>";
		static string X(string s)
		{
			return SecurityElement.Escape(s ?? "");
		}
	}
}
