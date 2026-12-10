using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services;

public static class DefenderLogic
{
	public enum Level
	{
		Ok,
		Info,
		Warn,
		Bad
	}

	public enum Area
	{
		Policy,
		Service,
		Ifeo,
		Files,
		Exclusion,
		Status,
		OtherAv,
		Managed
	}

	public sealed class Check
	{
		public string Id = "";

		public Area Area;

		public Level Level;

		public (string Vi, string En) Label;

		public (string Vi, string En) Detail;
	}

	public sealed class ServiceDef
	{
		public string Name;

		public int Default;

		public int[] Accept;

		public bool Core;

		public bool Driver;
	}

	public enum ServiceState
	{
		Ok,
		Missing,
		Disabled,
		Changed,
		OptionalAbsent
	}

	public enum ExclusionKind
	{
		Normal,
		DisablerTool,
		SuspiciousTemp
	}

	public enum StepKind
	{
		Backup,
		RemovePolicies,
		RemoveIfeo,
		RemoveToolExclusions,
		ResetServices,
		StartServices,
		RepairImage,
		ReRegisterSecurityApp,
		UpdatePlatform,
		EnableRealtime,
		NeedReboot,
		TamperGuide
	}

	public sealed class Plan
	{
		public List<StepKind> Steps = new List<StepKind>();

		public bool Blocked;

		public bool AlreadyOn;

		public bool LikelyUnrecoverable;

		public (string Vi, string En) Reason;

		public List<(string Vi, string En)> Notes = new List<(string, string)>();
	}

	public sealed class RegOp
	{
		public string Key = "";

		public string Value = "";

		public bool Delete;

		public int Dword;

		public string Why = "";

		public string ToRegExe()
		{
			if (Delete)
			{
				return $"reg.exe delete \"HKLM\\{Key}\" /v \"{Value}\" /f /reg:64";
			}
			return $"reg.exe add \"HKLM\\{Key}\" /v \"{Value}\" /t REG_DWORD /d {Dword} /f /reg:64";
		}

		public bool IsSatisfied(long? current)
		{
			if (!Delete)
			{
				return current == Dword;
			}
			return !current.HasValue;
		}
	}

	public sealed class CompareRow
	{
		public string Id = "";

		public (string Vi, string En) Label;

		public Level? Before;

		public Level? After;

		public (string Vi, string En) AfterDetail;

		public bool Improved
		{
			get
			{
				if (Before == Level.Bad && After.HasValue)
				{
					return After != Level.Bad;
				}
				return false;
			}
		}

		public bool StillBad => After == Level.Bad;
	}

	public const string PolicyRoot = "SOFTWARE\\Policies\\Microsoft";

	public const string LocalRoot = "SOFTWARE\\Microsoft\\Windows Defender";

	public const string ServicesRoot = "SYSTEM\\CurrentControlSet\\Services";

	public const string IfeoRoot = "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Image File Execution Options";

	public const string IfeoRootWow = "SOFTWARE\\WOW6432Node\\Microsoft\\Windows NT\\CurrentVersion\\Image File Execution Options";

	public static readonly string[] IfeoExes = new string[5] { "MsMpEng.exe", "MpCmdRun.exe", "SecHealthUI.exe", "SecurityHealthSystray.exe", "smartscreen.exe" };

	public static readonly ServiceDef[] Services = new ServiceDef[9]
	{
		new ServiceDef
		{
			Name = "WinDefend",
			Default = 2,
			Accept = new int[1] { 2 },
			Core = true
		},
		new ServiceDef
		{
			Name = "WdNisSvc",
			Default = 3,
			Accept = new int[2] { 2, 3 },
			Core = true
		},
		new ServiceDef
		{
			Name = "WdNisDrv",
			Default = 3,
			Accept = new int[1] { 3 },
			Core = true,
			Driver = true
		},
		new ServiceDef
		{
			Name = "WdFilter",
			Default = 0,
			Accept = new int[1],
			Core = true,
			Driver = true
		},
		new ServiceDef
		{
			Name = "WdBoot",
			Default = 0,
			Accept = new int[1],
			Core = true,
			Driver = true
		},
		new ServiceDef
		{
			Name = "SecurityHealthService",
			Default = 2,
			Accept = new int[2] { 2, 3 },
			Core = true
		},
		new ServiceDef
		{
			Name = "wscsvc",
			Default = 2,
			Accept = new int[1] { 2 },
			Core = true
		},
		new ServiceDef
		{
			Name = "Sense",
			Default = 3,
			Accept = new int[2] { 2, 3 }
		},
		new ServiceDef
		{
			Name = "MDCoreSvc",
			Default = 2,
			Accept = new int[2] { 2, 3 }
		}
	};

	private static readonly string[] DisableSubtrees = new string[10] { "Windows Defender", "Windows Defender\\Real-Time Protection", "Windows Defender\\Spynet", "Windows Defender\\Signature Updates", "Windows Defender\\UX Configuration", "Windows Defender\\MpEngine", "Windows Defender Security Center\\Virus and threat protection", "Windows Defender Security Center\\Systray", "Windows Defender Security Center\\Notifications", "Windows Defender Security Center\\App and Browser protection" };

	private static readonly (string Key, long Bad)[] SpecificBad = new (string, long)[8]
	{
		("Windows Defender\\ServiceKeepAlive", 0L),
		("Windows Defender\\AllowFastServiceStartup", 0L),
		("Windows Defender\\Spynet\\SpynetReporting", 0L),
		("Windows Defender\\Spynet\\SubmitSamplesConsent", 2L),
		("Windows Defender\\UX Configuration\\UILockdown", 1L),
		("Windows Defender\\UX Configuration\\Notification_Suppress", 1L),
		("Windows Defender Security Center\\Virus and threat protection\\UILockdown", 1L),
		("Windows Defender Security Center\\Systray\\HideSystray", 1L)
	};

	private static readonly string[] ToolTokens = new string[5] { "dcontrol", "defendercontrol", "defenderremover", "nsudo", "sordum" };

	private static readonly string[] BuiltInEnrollmentProviders = new string[4] { "Deploy Authority", "Cloud Authority", "Local Authority", "WMI_Bridge_Server" };

	private static string Parent(string key)
	{
		int num = key.LastIndexOf('\\');
		if (num >= 0)
		{
			return key.Substring(0, num);
		}
		return "";
	}

	private static string Leaf(string key)
	{
		int num = key.LastIndexOf('\\');
		if (num >= 0)
		{
			return key.Substring(num + 1);
		}
		return key;
	}

	public static bool IsBadPolicy(string key, long value)
	{
		if (string.IsNullOrEmpty(key))
		{
			return false;
		}
		(string, long)[] specificBad = SpecificBad;
		for (int i = 0; i < specificBad.Length; i++)
		{
			(string, long) tuple = specificBad[i];
			if (string.Equals(tuple.Item1, key, StringComparison.OrdinalIgnoreCase))
			{
				return value == tuple.Item2;
			}
		}
		string parent = Parent(key);
		if (Leaf(key).StartsWith("Disable", StringComparison.OrdinalIgnoreCase) && value == 1 && DisableSubtrees.Any((string t) => string.Equals(t, parent, StringComparison.OrdinalIgnoreCase)))
		{
			return true;
		}
		return false;
	}

	public static List<string> BadPolicies(DefenderSnapshot s)
	{
		return (from kv in s?.PolicyValues ?? new Dictionary<string, long>()
			where IsBadPolicy(kv.Key, kv.Value)
			select kv.Key).OrderBy((string k) => k, StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static List<string> BadLocalValues(DefenderSnapshot s)
	{
		return (from kv in s?.LocalValues ?? new Dictionary<string, long>()
			where kv.Value == 1 && (string.Equals(kv.Key, "DisableAntiSpyware", StringComparison.OrdinalIgnoreCase) || string.Equals(kv.Key, "DisableAntiVirus", StringComparison.OrdinalIgnoreCase) || string.Equals(kv.Key, "Real-Time Protection\\DisableRealtimeMonitoring", StringComparison.OrdinalIgnoreCase))
			select kv.Key).OrderBy((string k) => k, StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static ServiceState StateOf(ServiceDef d, int? start)
	{
		if (!start.HasValue)
		{
			if (!d.Core)
			{
				return ServiceState.OptionalAbsent;
			}
			return ServiceState.Missing;
		}
		if (d.Accept.Contains(start.Value))
		{
			return ServiceState.Ok;
		}
		if (start.Value != 4)
		{
			return ServiceState.Changed;
		}
		return ServiceState.Disabled;
	}

	private static int? StartOf(DefenderSnapshot s, string name)
	{
		if (s?.ServiceStart == null || !s.ServiceStart.TryGetValue(name, out var value))
		{
			return null;
		}
		return value;
	}

	public static List<ServiceDef> ServicesToReset(DefenderSnapshot s)
	{
		List<ServiceDef> list = new List<ServiceDef>();
		ServiceDef[] services = Services;
		foreach (ServiceDef serviceDef in services)
		{
			if (s?.ServiceStart != null && s.ServiceStart.ContainsKey(serviceDef.Name))
			{
				ServiceState serviceState = StateOf(serviceDef, StartOf(s, serviceDef.Name));
				if (serviceState == ServiceState.Disabled || (serviceState == ServiceState.Changed && serviceDef.Core))
				{
					list.Add(serviceDef);
				}
			}
		}
		return list;
	}

	public static List<string> MissingCoreServices(DefenderSnapshot s)
	{
		return (from d in Services
			where d.Core && s?.ServiceStart != null && s.ServiceStart.ContainsKey(d.Name) && !StartOf(s, d.Name).HasValue
			select d.Name).ToList();
	}

	private static (string Vi, string En) StartText(int v)
	{
		return v switch
		{
			0 => (Vi: "0 (Boot)", En: "0 (Boot)"), 
			1 => (Vi: "1 (System)", En: "1 (System)"), 
			2 => (Vi: "2 (Tự động)", En: "2 (Automatic)"), 
			3 => (Vi: "3 (Thủ công)", En: "3 (Manual)"), 
			4 => (Vi: "4 (ĐÃ TẮT)", En: "4 (DISABLED)"), 
			_ => (Vi: v.ToString(), En: v.ToString()), 
		};
	}

	public static ExclusionKind ClassifyExclusion(string item)
	{
		string text = (item ?? "").Trim().Trim('"').ToLowerInvariant();
		if (text.Length == 0)
		{
			return ExclusionKind.Normal;
		}
		string squashed = new string(text.Where((char ch) => ch != ' ' && ch != '_' && ch != '-' && ch != '.').ToArray());
		if (ToolTokens.Any((string t) => squashed.Contains(t)))
		{
			return ExclusionKind.DisablerTool;
		}
		string text2 = text.Replace('/', '\\').TrimEnd(new char[2] { '\\', '*' });
		if (text2.Length == 0 || (text2.Length == 2 && text2[1] == ':'))
		{
			return ExclusionKind.SuspiciousTemp;
		}
		if (text2.EndsWith("\\temp") || text2.Contains("\\temp\\") || text2.Contains("%temp%") || text2.Contains("%tmp%"))
		{
			return ExclusionKind.SuspiciousTemp;
		}
		return ExclusionKind.Normal;
	}

	public static IEnumerable<string> AllExclusions(DefenderSnapshot s)
	{
		return (from x in (s?.ExclusionPaths ?? new List<string>()).Concat(s?.ExclusionProcesses ?? new List<string>()).Concat((s?.PolicyExclusions ?? new List<(string, string)>()).Select(((string Key, string Item) x) => x.Item))
			where !string.IsNullOrWhiteSpace(x) && !x.StartsWith("N/A", StringComparison.OrdinalIgnoreCase)
			select x).Distinct(StringComparer.OrdinalIgnoreCase);
	}

	public static bool IsAvActive(int productState)
	{
		return ((productState >> 12) & 0xF) == 1;
	}

	public static bool IsDefenderProduct(DefenderAvProduct p)
	{
		string text = (p?.Name ?? "").ToLowerInvariant();
		string text2 = (p?.Path ?? "").ToLowerInvariant();
		if (!text.Contains("windows defender") && !text.Contains("microsoft defender"))
		{
			return text2.Contains("windows defender\\msmpeng");
		}
		return true;
	}

	public static List<string> ActiveThirdPartyAv(DefenderSnapshot s)
	{
		return (from p in s?.AvProducts ?? new List<DefenderAvProduct>()
			where p != null && !IsDefenderProduct(p) && IsAvActive(p.State)
			select p.Name.Trim() into n
			where n.Length > 0
			select n).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static bool IsMdmEnrollment(string providerId, long? enrollmentState)
	{
		string p = (providerId ?? "").Trim();
		if (p.Length == 0 || enrollmentState != 1)
		{
			return false;
		}
		return !BuiltInEnrollmentProviders.Any((string b) => string.Equals(b, p, StringComparison.OrdinalIgnoreCase));
	}

	public static bool IsManaged(DefenderSnapshot s)
	{
		if (s != null)
		{
			if (!s.DomainJoined)
			{
				return s.MdmEnrolled;
			}
			return true;
		}
		return false;
	}

	public static bool IsSuccess(DefenderMpStatus m)
	{
		if (m != null && m.AMServiceEnabled == true)
		{
			return m.RealTimeProtectionEnabled == true;
		}
		return false;
	}

	private static (string, string) YesNo(bool? b)
	{
		if (b.HasValue)
		{
			if (!b.Value)
			{
				return ("False", "False");
			}
			return ("True", "True");
		}
		return ("không đọc được", "unreadable");
	}

	public static List<Check> Evaluate(DefenderSnapshot s)
	{
		if (s == null)
		{
			s = new DefenderSnapshot();
		}
		List<Check> list = new List<Check>();
		bool flag = IsManaged(s);
		List<string> list2 = BadPolicies(s);
		foreach (string item in list2)
		{
			Add("policy:" + item, Area.Policy, Level.Bad, ("Chính sách: " + item, "Policy: " + item), flag ? ($"= {s.PolicyValues[item]} — đang tắt / làm yếu Defender (chính sách công ty, CA05 không ghi đè)", $"= {s.PolicyValues[item]} — disables / weakens Defender (company policy, CA05 will not override)") : ($"= {s.PolicyValues[item]} — đang tắt / làm yếu Defender", $"= {s.PolicyValues[item]} — disables / weakens Defender"));
		}
		if (list2.Count == 0)
		{
			Add("policy", Area.Policy, Level.Ok, ("Khoá chính sách Windows Defender", "Windows Defender policy keys"), ("Không có chính sách tắt Defender", "No policy disabling Defender"));
		}
		foreach (string item2 in BadLocalValues(s))
		{
			Add("local:" + item2, Area.Policy, Level.Bad, ("Registry Defender: " + item2, "Defender registry: " + item2), ("= 1 — đang tắt Defender", "= 1 — Defender turned off"));
		}
		ServiceDef[] services = Services;
		foreach (ServiceDef serviceDef in services)
		{
			if (s.ServiceStart != null && s.ServiceStart.ContainsKey(serviceDef.Name))
			{
				int? start = StartOf(s, serviceDef.Name);
				ServiceState serviceState = StateOf(serviceDef, start);
				(string, string) label = (serviceDef.Driver ? ("Driver " + serviceDef.Name, "Driver " + serviceDef.Name) : ("Dịch vụ " + serviceDef.Name, "Service " + serviceDef.Name));
				(string, string) tuple = StartText(serviceDef.Default);
				switch (serviceState)
				{
				case ServiceState.Ok:
					Add("svc:" + serviceDef.Name, Area.Service, Level.Ok, label, ("Start = " + StartText(start.Value).Vi, "Start = " + StartText(start.Value).En));
					break;
				case ServiceState.Missing:
					Add("svc:" + serviceDef.Name, Area.Service, Level.Bad, label, ("Khoá dịch vụ đã bị XOÁ", "Service key has been DELETED"));
					break;
				case ServiceState.OptionalAbsent:
					Add("svc:" + serviceDef.Name, Area.Service, Level.Info, label, ("Không có trên máy này (bình thường)", "Not present on this PC (normal)"));
					break;
				case ServiceState.Disabled:
					Add("svc:" + serviceDef.Name, Area.Service, serviceDef.Core ? Level.Bad : Level.Warn, label, ("Start = " + StartText(start.Value).Vi + ", mặc định " + tuple.Item1, "Start = " + StartText(start.Value).En + ", default " + tuple.Item2));
					break;
				default:
					Add("svc:" + serviceDef.Name, Area.Service, serviceDef.Core ? Level.Bad : Level.Warn, label, ("Start = " + StartText(start.Value).Vi + ", mặc định " + tuple.Item1, "Start = " + StartText(start.Value).En + ", default " + tuple.Item2));
					break;
				}
			}
		}
		List<(string, string, string)> list3 = (s.IfeoDebuggers ?? new List<(string, string, string)>()).Where(((string Exe, string KeyPath, string Debugger) x) => !string.IsNullOrWhiteSpace(x.Debugger)).ToList();
		foreach (var item3 in list3)
		{
			Add("ifeo:" + item3.Item1 + ":" + item3.Item2, Area.Ifeo, Level.Bad, ("IFEO chặn " + item3.Item1, "IFEO blocks " + item3.Item1), ("Debugger = " + item3.Item3, "Debugger = " + item3.Item3));
		}
		if (list3.Count == 0)
		{
			Add("ifeo", Area.Ifeo, Level.Ok, ("IFEO Debugger chặn exe Defender", "IFEO Debugger blocking Defender exes"), ("Không có", "None"));
		}
		int l = ((s.MsMpEngExists != true) ? ((s.MsMpEngExists == false) ? 3 : 2) : 0);
		(string, string) label2 = ("Tệp %ProgramFiles%\\Windows Defender\\MsMpEng.exe", "File %ProgramFiles%\\Windows Defender\\MsMpEng.exe");
		(string, string) detail;
		if (s.MsMpEngExists == true)
		{
			detail = ("Còn", "Present");
		}
		else
		{
			detail = ((s.MsMpEngExists == false) ? ("MẤT TỆP", "File MISSING") : ("Không đọc được", "Unreadable"));
		}
		Add("file:msmpeng", Area.Files, (Level)l, label2, detail);
		int num = s.PlatformVersions?.Count ?? 0;
		int l2 = ((num <= 0) ? ((!s.PlatformDirExists.HasValue) ? 2 : 3) : 0);
		(string, string) label3 = ("Thư mục %ProgramData%\\Microsoft\\Windows Defender\\Platform", "Folder %ProgramData%\\Microsoft\\Windows Defender\\Platform");
		(string, string) detail2;
		if (num > 0)
		{
			detail2 = ("Phiên bản " + s.PlatformVersions.Max(StringComparer.OrdinalIgnoreCase), "Version " + s.PlatformVersions.Max(StringComparer.OrdinalIgnoreCase));
		}
		else if (s.PlatformDirExists == false)
		{
			detail2 = ("Đã bị XOÁ", "Folder DELETED");
		}
		else
		{
			detail2 = ((s.PlatformDirExists == true) ? ("Không còn bản nền tảng nào", "No platform version left") : ("Không đọc được", "Unreadable"));
		}
		Add("file:platform", Area.Files, (Level)l2, label3, detail2);
		int l3 = ((s.SecHealthUiInstalled != true) ? ((s.SecHealthUiInstalled == false) ? 3 : 2) : 0);
		(string, string) label4 = ("Ứng dụng Bảo mật Windows (Microsoft.SecHealthUI)", "Windows Security app (Microsoft.SecHealthUI)");
		(string, string) detail3;
		if (s.SecHealthUiInstalled == true)
		{
			detail3 = ("Còn", "Installed");
		}
		else
		{
			detail3 = ((s.SecHealthUiInstalled == false) ? ("ĐÃ GỠ", "App REMOVED") : ("Không đọc được", "Unreadable"));
		}
		Add("file:sechealthui", Area.Files, (Level)l3, label4, detail3);
		List<string> list4 = AllExclusions(s).ToList();
		List<string> list5 = list4.Where((string e) => ClassifyExclusion(e) == ExclusionKind.DisablerTool).ToList();
		List<string> list6 = list4.Where((string e) => ClassifyExclusion(e) == ExclusionKind.SuspiciousTemp).ToList();
		foreach (string item4 in list5)
		{
			Add("excl:" + item4, Area.Exclusion, Level.Bad, ("Loại trừ trỏ tới tool tắt Defender", "Exclusion pointing to a Defender-disabling tool"), (item4, item4));
		}
		foreach (string item5 in list6)
		{
			Add("excl:" + item5, Area.Exclusion, Level.Warn, ("Loại trừ thư mục tạm / gốc ổ (lạ)", "Exclusion of a temp folder / drive root (unusual)"), (item5 + " — CA05 giữ nguyên, tự xem lại", item5 + " — CA05 keeps it, review it yourself"));
		}
		if (list5.Count == 0 && list6.Count == 0)
		{
			Add("excl", Area.Exclusion, Level.Ok, ("Loại trừ (exclusion) đáng ngờ", "Suspicious exclusions"), (list4.Count == 0) ? ("Không có", "None") : ($"Không có ({list4.Count} loại trừ khác được giữ nguyên)", $"None ({list4.Count} other exclusions kept)"));
		}
		DefenderMpStatus defenderMpStatus = s.Mp ?? new DefenderMpStatus();
		if (!defenderMpStatus.AMServiceEnabled.HasValue && !defenderMpStatus.RealTimeProtectionEnabled.HasValue)
		{
			Add("mp", Area.Status, Level.Bad, ("Get-MpComputerStatus", "Get-MpComputerStatus"), string.IsNullOrWhiteSpace(defenderMpStatus.Error) ? ("Không đọc được — dịch vụ Defender không chạy", "Unreadable — the Defender service is not running") : ("Không đọc được — " + defenderMpStatus.Error, "Unreadable — " + defenderMpStatus.Error));
		}
		else
		{
			Add("mp:am", Area.Status, (defenderMpStatus.AMServiceEnabled != true) ? Level.Bad : Level.Ok, ("AMServiceEnabled", "AMServiceEnabled"), YesNo(defenderMpStatus.AMServiceEnabled));
			Add("mp:rtp", Area.Status, (defenderMpStatus.RealTimeProtectionEnabled != true) ? Level.Bad : Level.Ok, ("RealTimeProtectionEnabled", "RealTimeProtectionEnabled"), YesNo(defenderMpStatus.RealTimeProtectionEnabled));
			Add("mp:tamper", Area.Status, (defenderMpStatus.IsTamperProtected != true) ? Level.Warn : Level.Ok, ("IsTamperProtected", "IsTamperProtected"), (defenderMpStatus.IsTamperProtected == false) ? ("False — nên bật Tamper Protection để tool khác không tắt được Defender", "False — turn on Tamper Protection so other tools cannot turn Defender off") : YesNo(defenderMpStatus.IsTamperProtected));
			string text = (defenderMpStatus.AMRunningMode ?? "").Trim();
			Add("mp:mode", Area.Status, (!string.Equals(text, "Normal", StringComparison.OrdinalIgnoreCase)) ? ((text.Length != 0) ? Level.Info : Level.Warn) : Level.Ok, ("AMRunningMode", "AMRunningMode"), (text.Length == 0) ? ("không đọc được", "unreadable") : (text, text));
			if (defenderMpStatus.DisableRealtimeMonitoringPref == true)
			{
				Add("mp:pref", Area.Status, Level.Bad, ("Get-MpPreference DisableRealtimeMonitoring", "Get-MpPreference DisableRealtimeMonitoring"), ("True — bảo vệ thời gian thực đang bị tắt tay", "True — real-time protection turned off manually"));
			}
		}
		foreach (string item6 in ActiveThirdPartyAv(s))
		{
			Add("av:" + item6, Area.OtherAv, Level.Info, ("Trình diệt virus khác", "Other antivirus"), ("Đang dùng " + item6 + " — Defender tự để Passive, CA05 không ép bật", "Using " + item6 + " — Defender stays Passive, CA05 will not force it on"));
		}
		if (flag)
		{
			Add("managed", Area.Managed, Level.Warn, ("Máy domain / MDM", "Domain / MDM PC"), s.DomainJoined ? ("Máy vào domain — chính sách công ty, CA05 không ghi đè chính sách", "Domain-joined PC — company policy, CA05 will not override policies") : ("Máy đăng ký MDM — chính sách công ty, CA05 không ghi đè chính sách", "MDM-enrolled PC — company policy, CA05 will not override policies"));
		}
		return list;
		void Add(string id, Area a, Level level, (string, string) label5, (string, string) detail4)
		{
			list.Add(new Check
			{
				Id = id,
				Area = a,
				Level = level,
				Label = label5,
				Detail = detail4
			});
		}
	}

	public static Plan BuildPlan(DefenderSnapshot s)
	{
		if (s == null)
		{
			s = new DefenderSnapshot();
		}
		Plan plan = new Plan();
		List<string> list = ActiveThirdPartyAv(s);
		if (list.Count > 0)
		{
			plan.Blocked = true;
			string value = string.Join(", ", list);
			plan.Reason = (Vi: $"Đang dùng {value}. Windows tự để Defender ở chế độ Passive khi có trình diệt virus khác — CA05 không ép bật. Muốn dùng Defender: gỡ {value} rồi chẩn đoán lại.", En: $"Using {value}. Windows keeps Defender in Passive mode while another antivirus is active — CA05 will not force it on. To use Defender, uninstall {value} and diagnose again.");
			return plan;
		}
		bool flag = IsManaged(s);
		List<string> list2 = BadPolicies(s);
		List<string> list3 = BadLocalValues(s);
		bool flag2 = (s.IfeoDebuggers ?? new List<(string, string, string)>()).Any(((string Exe, string KeyPath, string Debugger) x) => !string.IsNullOrWhiteSpace(x.Debugger));
		bool flag3 = AllExclusions(s).Any((string e) => ClassifyExclusion(e) == ExclusionKind.DisablerTool);
		List<ServiceDef> list4 = ServicesToReset(s);
		List<string> list5 = MissingCoreServices(s);
		bool flag4 = s.MsMpEngExists == false;
		List<string> platformVersions = s.PlatformVersions;
		bool flag5 = (platformVersions == null || platformVersions.Count == 0) && s.PlatformDirExists.HasValue;
		bool flag6 = s.SecHealthUiInstalled == false;
		bool flag7 = s.Mp?.DisableRealtimeMonitoringPref.GetValueOrDefault() ?? false;
		bool flag8 = (list2.Count > 0 && !flag) || list3.Count > 0;
		bool flag9 = (((flag8 | flag2 | flag3) || list4.Count > 0 || list5.Count > 0) | flag4 | flag5 | flag6 | flag7) || list2.Count > 0;
		if (IsSuccess(s.Mp) && !flag9)
		{
			plan.AlreadyOn = true;
			if (s.Mp.IsTamperProtected != true)
			{
				plan.Steps.Add(StepKind.TamperGuide);
			}
			plan.Reason = (Vi: "Defender đang chạy và bảo vệ thời gian thực đang bật — không cần ép bật.", En: "Defender is running and real-time protection is on — nothing to force.");
			return plan;
		}
		if (flag && list2.Count > 0)
		{
			plan.Notes.Add(("Máy domain / MDM: chính sách tắt Defender do công ty đặt — CA05 không xoá. Liên hệ quản trị IT.", "Domain / MDM PC: the policy disabling Defender is set by the organisation — CA05 will not remove it. Contact your IT admin."));
		}
		if ((flag8 | flag2 | flag3) || list4.Count > 0)
		{
			plan.Steps.Add(StepKind.Backup);
		}
		if (flag8)
		{
			plan.Steps.Add(StepKind.RemovePolicies);
		}
		if (flag2)
		{
			plan.Steps.Add(StepKind.RemoveIfeo);
		}
		if (flag3)
		{
			plan.Steps.Add(StepKind.RemoveToolExclusions);
		}
		if (list4.Count > 0)
		{
			plan.Steps.Add(StepKind.ResetServices);
		}
		if (!list5.Contains("WinDefend"))
		{
			plan.Steps.Add(StepKind.StartServices);
		}
		if ((list5.Count > 0) | flag4)
		{
			plan.Steps.Add(StepKind.RepairImage);
		}
		if (flag6)
		{
			plan.Steps.Add(StepKind.ReRegisterSecurityApp);
		}
		if (flag5)
		{
			plan.Steps.Add(StepKind.UpdatePlatform);
		}
		plan.Steps.Add(StepKind.EnableRealtime);
		if ((list4.Any((ServiceDef d) => d.Driver || d.Name == "WinDefend") || list5.Count > 0) | flag4 | flag8)
		{
			plan.Steps.Add(StepKind.NeedReboot);
		}
		DefenderMpStatus mp = s.Mp;
		if (mp == null || mp.IsTamperProtected != true)
		{
			plan.Steps.Add(StepKind.TamperGuide);
		}
		if ((list5.Count > 0) & flag4 & flag5)
		{
			plan.LikelyUnrecoverable = true;
			plan.Notes.Add(("Dịch vụ, MsMpEng.exe và thư mục Platform đều đã bị xoá (kiểu bản Windows lite / Defender Remover). DISM có thể không có nguồn để khôi phục — nếu vẫn hỏng, cần cài đè Windows (chạy setup.exe từ ISO cùng phiên bản, chọn giữ dữ liệu và ứng dụng).", "The services, MsMpEng.exe and the Platform folder have all been deleted (Windows lite build / Defender Remover). DISM may have no source to restore them — if it is still broken, do an in-place upgrade (run setup.exe from an ISO of the same version, keep files and apps)."));
		}
		return plan;
	}

	public static List<RegOp> BuildRegOps(DefenderSnapshot s, IEnumerable<StepKind> steps)
	{
		if (s == null)
		{
			s = new DefenderSnapshot();
		}
		HashSet<StepKind> hashSet = new HashSet<StepKind>(steps ?? Enumerable.Empty<StepKind>());
		List<RegOp> list = new List<RegOp>();
		if (hashSet.Contains(StepKind.RemovePolicies))
		{
			if (!IsManaged(s))
			{
				foreach (string item in BadPolicies(s))
				{
					list.Add(new RegOp
					{
						Key = "SOFTWARE\\Policies\\Microsoft\\" + Parent(item),
						Value = Leaf(item),
						Delete = true,
						Why = "policy:" + item
					});
				}
			}
			foreach (string item2 in BadLocalValues(s))
			{
				list.Add(new RegOp
				{
					Key = ((Parent(item2).Length == 0) ? "SOFTWARE\\Microsoft\\Windows Defender" : ("SOFTWARE\\Microsoft\\Windows Defender\\" + Parent(item2))),
					Value = Leaf(item2),
					Delete = true,
					Why = "local:" + item2
				});
			}
		}
		if (hashSet.Contains(StepKind.RemoveIfeo))
		{
			foreach (var item3 in (s.IfeoDebuggers ?? new List<(string, string, string)>()).Where(((string Exe, string KeyPath, string Debugger) x) => !string.IsNullOrWhiteSpace(x.Debugger)))
			{
				list.Add(new RegOp
				{
					Key = item3.KeyPath,
					Value = "Debugger",
					Delete = true,
					Why = "ifeo:" + item3.Exe + ":" + item3.KeyPath
				});
			}
		}
		if (hashSet.Contains(StepKind.RemoveToolExclusions) && !IsManaged(s))
		{
			foreach (var item4 in (s.PolicyExclusions ?? new List<(string, string)>()).Where(((string Key, string Item) x) => ClassifyExclusion(x.Item) == ExclusionKind.DisablerTool))
			{
				list.Add(new RegOp
				{
					Key = "SOFTWARE\\Policies\\Microsoft\\" + item4.Key,
					Value = item4.Item,
					Delete = true,
					Why = "excl:" + item4.Item
				});
			}
		}
		if (hashSet.Contains(StepKind.ResetServices))
		{
			foreach (ServiceDef item5 in ServicesToReset(s))
			{
				list.Add(new RegOp
				{
					Key = "SYSTEM\\CurrentControlSet\\Services\\" + item5.Name,
					Value = "Start",
					Dword = item5.Default,
					Why = "svc:" + item5.Name
				});
			}
		}
		return list;
	}

	public static (List<string> Paths, List<string> Processes) PreferenceExclusionsToRemove(DefenderSnapshot s)
	{
		return (Paths: (s?.ExclusionPaths ?? new List<string>()).Where((string e) => ClassifyExclusion(e) == ExclusionKind.DisablerTool).ToList(), Processes: (s?.ExclusionProcesses ?? new List<string>()).Where((string e) => ClassifyExclusion(e) == ExclusionKind.DisablerTool).ToList());
	}

	public static string PsQuote(string s)
	{
		return PsQuoting.Quote(s);
	}

	public static List<KeyValuePair<string, string>> ParseKeyValues(string output)
	{
		List<KeyValuePair<string, string>> list = new List<KeyValuePair<string, string>>();
		string[] array = (output ?? "").Replace("\r", "").Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text = array[i].Trim(new char[3] { '\ufeff', ' ', '\t' });
			int num = text.IndexOf('=');
			if (num > 0)
			{
				list.Add(new KeyValuePair<string, string>(text.Substring(0, num).Trim(), text.Substring(num + 1).Trim()));
			}
		}
		return list;
	}

	public static bool? ParseBool(string v)
	{
		if (string.Equals(v?.Trim(), "True", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (string.Equals(v?.Trim(), "False", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		return null;
	}

	public static void ApplyPsOutput(DefenderSnapshot s, string output)
	{
		if (s == null)
		{
			return;
		}
		if (s.Mp == null)
		{
			s.Mp = new DefenderMpStatus();
		}
		foreach (KeyValuePair<string, string> item in ParseKeyValues(output))
		{
			string value = item.Value;
			switch (item.Key.ToUpperInvariant())
			{
			case "AM":
				s.Mp.AMServiceEnabled = ParseBool(value);
				break;
			case "RTP":
				s.Mp.RealTimeProtectionEnabled = ParseBool(value);
				break;
			case "TAMPER":
				s.Mp.IsTamperProtected = ParseBool(value);
				break;
			case "AV":
				s.Mp.AntivirusEnabled = ParseBool(value);
				break;
			case "MODE":
				s.Mp.AMRunningMode = value;
				break;
			case "DRM":
				s.Mp.DisableRealtimeMonitoringPref = ParseBool(value);
				break;
			case "MPERR":
				s.Mp.Error = value;
				break;
			case "EXP":
				if (value.Length > 0 && !value.StartsWith("N/A", StringComparison.OrdinalIgnoreCase))
				{
					s.ExclusionPaths.Add(value);
				}
				break;
			case "EXPR":
				if (value.Length > 0 && !value.StartsWith("N/A", StringComparison.OrdinalIgnoreCase))
				{
					s.ExclusionProcesses.Add(value);
				}
				break;
			case "SECUI":
				s.SecHealthUiInstalled = ParseBool(value);
				break;
			case "DOMAIN":
				s.DomainJoined = ParseBool(value) == true;
				break;
			case "AVP":
			{
				string[] array = value.Split(new char[1] { '|' }, 3);
				if (array.Length >= 2 && int.TryParse(array[0], out var result))
				{
					s.AvProducts.Add(new DefenderAvProduct
					{
						State = result,
						Name = array[1],
						Path = ((array.Length > 2) ? array[2] : "")
					});
				}
				break;
			}
			}
		}
	}

	public static List<CompareRow> Compare(IList<Check> before, IList<Check> after)
	{
		if (before == null)
		{
			before = new List<Check>();
		}
		if (after == null)
		{
			after = new List<Check>();
		}
		List<CompareRow> list = new List<CompareRow>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (Check b in before)
		{
			if (hashSet.Add(b.Id))
			{
				Check? check = after.FirstOrDefault((Check x) => string.Equals(x.Id, b.Id, StringComparison.OrdinalIgnoreCase));
				Level? after2 = check?.Level;
				(string, string) afterDetail = check?.Detail ?? ("Đã hết (không còn dòng này)", "Gone (no longer present)");
				if (check == null && b.Level == Level.Bad)
				{
					after2 = Level.Ok;
				}
				list.Add(new CompareRow
				{
					Id = b.Id,
					Label = b.Label,
					Before = b.Level,
					After = after2,
					AfterDetail = afterDetail
				});
			}
		}
		foreach (Check item in after)
		{
			if (hashSet.Add(item.Id))
			{
				list.Add(new CompareRow
				{
					Id = item.Id,
					Label = item.Label,
					Before = null,
					After = item.Level,
					AfterDetail = item.Detail
				});
			}
		}
		return list;
	}
}
