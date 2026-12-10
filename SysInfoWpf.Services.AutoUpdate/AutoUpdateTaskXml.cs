using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace SysInfoWpf.Services.AutoUpdate;

public static class AutoUpdateTaskXml
{
	private sealed class Utf16Writer : StringWriter
	{
		public override Encoding Encoding => Encoding.Unicode;
	}

	public sealed class TaskInfo
	{
		public string Command = "";

		public string Arguments = "";

		public int? DailyMinutes;

		public bool DisallowOnBattery;

		public bool HasLogonTrigger;

		public bool Highest;
	}

	public const string TaskName = "CA05 Auto Update";

	public const string Arg = "--auto-update";

	private static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

	public static string Build(string exePath, string userId, int dailyMinutes, bool allowOnBattery, DateTime today)
	{
		if (string.IsNullOrWhiteSpace(exePath) || !Path.IsPathFullyQualified(exePath))
		{
			throw new ArgumentException("exePath must be a full path", "exePath");
		}
		if (string.IsNullOrWhiteSpace(userId))
		{
			throw new ArgumentException("userId required", "userId");
		}
		dailyMinutes = Math.Clamp(dailyMinutes, 0, 1439);
		DateTime dateTime = today.Date.AddMinutes(dailyMinutes);
		XDocument xDocument = new XDocument(new XDeclaration("1.0", "UTF-16", null), E("Task", new object[6]
		{
			new XAttribute("version", "1.2"),
			E("RegistrationInfo", new object[3]
			{
				E("Author", new object[1] { "CA05" }),
				E("Description", new object[1] { "CA05: tu cap nhat phan mem nen (CA05 background app updates). Tat trong CA05 > Cai dat." }),
				E("URI", new object[1] { "\\CA05 Auto Update" })
			}),
			E("Triggers", new object[2]
			{
				E("CalendarTrigger", new object[3]
				{
					E("StartBoundary", new object[1] { dateTime.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture) }),
					E("Enabled", new object[1] { "true" }),
					E("ScheduleByDay", new object[1] { E("DaysInterval", new object[1] { "1" }) })
				}),
				E("LogonTrigger", new object[3]
				{
					E("Enabled", new object[1] { "true" }),
					E("UserId", new object[1] { userId }),
					E("Delay", new object[1] { "PT10M" })
				})
			}),
			E("Principals", new object[1] { E("Principal", new object[4]
			{
				new XAttribute("id", "Author"),
				E("UserId", new object[1] { userId }),
				E("LogonType", new object[1] { "InteractiveToken" }),
				E("RunLevel", new object[1] { "HighestAvailable" })
			}) }),
			E("Settings", new object[14]
			{
				E("MultipleInstancesPolicy", new object[1] { "IgnoreNew" }),
				E("DisallowStartIfOnBatteries", new object[1] { B(!allowOnBattery) }),
				E("StopIfGoingOnBatteries", new object[1] { "false" }),
				E("AllowHardTerminate", new object[1] { "true" }),
				E("StartWhenAvailable", new object[1] { "true" }),
				E("RunOnlyIfNetworkAvailable", new object[1] { "true" }),
				E("IdleSettings", new object[2]
				{
					E("StopOnIdleEnd", new object[1] { "false" }),
					E("RestartOnIdle", new object[1] { "false" })
				}),
				E("AllowStartOnDemand", new object[1] { "true" }),
				E("Enabled", new object[1] { "true" }),
				E("Hidden", new object[1] { "false" }),
				E("RunOnlyIfIdle", new object[1] { "false" }),
				E("WakeToRun", new object[1] { "false" }),
				E("ExecutionTimeLimit", new object[1] { "PT2H" }),
				E("Priority", new object[1] { "7" })
			}),
			E("Actions", new object[2]
			{
				new XAttribute("Context", "Author"),
				E("Exec", new object[3]
				{
					E("Command", new object[1] { exePath }),
					E("Arguments", new object[1] { "--auto-update" }),
					E("WorkingDirectory", new object[1] { Path.GetDirectoryName(exePath) ?? "" })
				})
			})
		}));
		using (Utf16Writer utf16Writer = new Utf16Writer())
		{
			xDocument.Save(utf16Writer);
			return utf16Writer.ToString();
		}
		static string B(bool v)
		{
			if (!v)
			{
				return "false";
			}
			return "true";
		}
		static XElement E(string n, params object[] c)
		{
			return new XElement(Ns + n, c);
		}
	}

	public static TaskInfo Parse(string xml)
	{
		try
		{
			XElement root = XDocument.Parse(xml ?? "").Root;
			if (root == null)
			{
				return null;
			}
			XNamespace xNamespace = root.Name.Namespace;
			XElement xElement = root.Element(xNamespace + "Actions")?.Element(xNamespace + "Exec");
			TaskInfo taskInfo = new TaskInfo
			{
				Command = V(xElement?.Element(xNamespace + "Command")).Trim('"'),
				Arguments = V(xElement?.Element(xNamespace + "Arguments")),
				DisallowOnBattery = (V(root.Element(xNamespace + "Settings")?.Element(xNamespace + "DisallowStartIfOnBatteries")) == "true"),
				HasLogonTrigger = (root.Element(xNamespace + "Triggers")?.Element(xNamespace + "LogonTrigger") != null),
				Highest = (V(root.Element(xNamespace + "Principals")?.Element(xNamespace + "Principal")?.Element(xNamespace + "RunLevel")) == "HighestAvailable")
			};
			Match match = Regex.Match(V(root.Element(xNamespace + "Triggers")?.Element(xNamespace + "CalendarTrigger")?.Element(xNamespace + "StartBoundary")), "T(\\d{2}):(\\d{2})");
			if (match.Success)
			{
				taskInfo.DailyMinutes = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * 60 + int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
			}
			return taskInfo;
		}
		catch (Exception)
		{
			return null;
		}
		static string V(XElement e)
		{
			return e?.Value?.Trim() ?? "";
		}
	}

	public static bool Matches(TaskInfo t, string exePath, int dailyMinutes, bool allowOnBattery)
	{
		if (t != null && string.Equals(t.Command, exePath, StringComparison.OrdinalIgnoreCase) && t.Arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains("--auto-update", StringComparer.OrdinalIgnoreCase) && t.DailyMinutes == Math.Clamp(dailyMinutes, 0, 1439) && t.DisallowOnBattery == !allowOnBattery && t.HasLogonTrigger)
		{
			return t.Highest;
		}
		return false;
	}
}
