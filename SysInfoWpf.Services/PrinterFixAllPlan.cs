using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services;

public static class PrinterFixAllPlan
{
	public enum StepId
	{
		SpoolerService,
		QueueState,
		StuckJobs,
		SpoolFolder,
		Mscms,
		CanonCapt,
		ShareRpc,
		LanSharing,
		GuestSmb,
		Discovery,
		GhostShares,
		CsrCache,
		DriverIsolation,
		GhostPorts,
		UnusedDrivers,
		DefaultPrinter,
		RestartSpooler,
		Troubleshooter
	}

	public enum Outcome
	{
		Done,
		Skipped,
		Failed
	}

	public sealed class Facts
	{
		public bool SpoolerRunning = true;

		public bool SpoolerAutomatic = true;

		public bool RpcRunning = true;

		public int PausedOrOffline;

		public int StuckJobs;

		public bool SpoolFolderOk = true;

		public bool HasCanonCapt;

		public bool UsesSharing;

		public bool ShareRpcAlreadySet;

		public bool AnyNetworkPrinter;

		public int DiscoveryServicesDown;

		public int GhostShares;

		public int GhostPorts;

		public int UnusedDrivers;

		public int RealPrinters;

		public bool HasDefault = true;

		public bool WindowsManagesDefault;

		public bool MscmsMissing;

		public int LanServicesDown;

		public bool FirewallSharingOff;

		public bool GuestSmbNeeded;

		public int CsrServers;

		public bool IsolationPolicyOff;

		public int SpoolerCrashes;
	}

	public sealed class Step
	{
		public StepId Id;

		public bool Needed;

		public bool Risky;

		public string Title = "";

		public string Why = "";

		public string Risk = "";
	}

	public sealed class StepResult
	{
		public Step Step;

		public Outcome Outcome;

		public string Detail = "";
	}

	public sealed class QueueCandidate
	{
		public string Name = "";

		public bool IsVirtual;

		public bool IsNetwork;

		public bool WorkOffline;

		public bool IsPaused;

		public int StatusFlags;
	}

	public sealed class UndoEntry
	{
		public string Kind = "";

		public string Target = "";

		public string Old = "";
	}

	public enum ScanFix
	{
		StartService,
		EnableDevice,
		RestartDevice,
		InstallDriver,
		NetworkRepair,
		Manual
	}

	public sealed class ScanService
	{
		public string Name = "";

		public bool Running = true;

		public string StartMode = "Auto";
	}

	public sealed class ScanDevice
	{
		public string Name = "";

		public string PnpId = "";

		public int ErrorCode;

		public bool Network;

		public bool Disconnected;
	}

	public sealed class ScannerFacts
	{
		public ScanService Wia = new ScanService
		{
			Name = "stisvc"
		};

		public List<ScanService> Dependencies = new List<ScanService>();

		public List<ScanDevice> Devices = new List<ScanDevice>();
	}

	public sealed class ScanAction
	{
		public ScanFix Fix;

		public string Target = "";

		public string Name = "";

		public bool SetAutomatic;

		public string OldStartMode = "";

		public string Why = "";
	}

	private static readonly StepId[] WantRestart = new StepId[6]
	{
		StepId.QueueState,
		StepId.StuckJobs,
		StepId.CanonCapt,
		StepId.ShareRpc,
		StepId.CsrCache,
		StepId.DriverIsolation
	};

	public const string UndoService = "service";

	public const string UndoShareRpc = "sharerpc";

	public const string UndoLegacyDefault = "legacydefault";

	public const string UndoDefault = "default";

	public const string UndoRegFile = "regfile";

	public const string UndoCaptQueue = "captqueue";

	public const string UndoGuestSmb = "guestsmb";

	public const string UndoIsolationPolicy = "isolationpolicy";

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static string Title(StepId id)
	{
		return id switch
		{
			StepId.SpoolerService => L("Dịch vụ in (Print Spooler)", "Print service (Print Spooler)"), 
			StepId.QueueState => L("Máy in Tạm dừng / Offline", "Paused / Offline printers"), 
			StepId.StuckJobs => L("Tài liệu in bị kẹt", "Stuck print jobs"), 
			StepId.SpoolFolder => L("Thư mục spool và quyền ghi", "Spool folder and permissions"), 
			StepId.CanonCapt => L("Canon LBP báo Communication error", "Canon LBP Communication error"), 
			StepId.ShareRpc => L("Lỗi máy in chia sẻ 0x0000011b / 0x00000709 / 0x0000007c / 0x00000bcb", "Shared printer errors 0x0000011b / 0x00000709 / 0x0000007c / 0x00000bcb"), 
			StepId.DriverIsolation => L("Cô lập driver in bị tắt (Spooler sập theo driver)", "Printer driver isolation turned off (driver crashes the Spooler)"), 
			StepId.Mscms => L("Thiếu mscms.dll trong thư mục driver in (lỗi 0x7e)", "Missing mscms.dll in the printer driver folder (error 0x7e)"), 
			StepId.LanSharing => L("Dịch vụ chia sẻ LAN + tường lửa (lỗi 0x6d9 / 0x40)", "LAN sharing services + firewall (errors 0x6d9 / 0x40)"), 
			StepId.GuestSmb => L("Chia sẻ không mật khẩu bị Windows 11 24H2 chặn", "Guest sharing blocked by Windows 11 24H2"), 
			StepId.CsrCache => L("Cache máy in chia sẻ (CSR) làm sập Spooler", "Shared-printer cache (CSR) crashing the Spooler"), 
			StepId.Discovery => L("Dịch vụ tìm máy in mạng", "Network printer discovery services"), 
			StepId.GhostShares => L("Máy in chia sẻ “ma”", "Ghost shared printers"), 
			StepId.GhostPorts => L("Cổng máy in “ma”", "Ghost printer ports"), 
			StepId.UnusedDrivers => L("Driver máy in không còn dùng", "Unused printer drivers"), 
			StepId.DefaultPrinter => L("Máy in mặc định", "Default printer"), 
			StepId.RestartSpooler => L("Khởi động lại dịch vụ in", "Restart the print service"), 
			_ => L("Trình khắc phục sự cố của Windows", "Windows troubleshooter"), 
		};
	}

	private static Step S(StepId id, bool needed, string why, string skip, string risk = null)
	{
		return new Step
		{
			Id = id,
			Needed = needed,
			Risky = (risk != null),
			Title = Title(id),
			Why = (needed ? why : skip),
			Risk = (risk ?? "")
		};
	}

	public static List<Step> Build(Facts f)
	{
		f = f ?? new Facts();
		string text = L("đang ổn", "already fine");
		bool needed = f.UsesSharing && !f.ShareRpcAlreadySet;
		bool needed2 = f.RealPrinters > 0 && (!f.HasDefault || (f.WindowsManagesDefault && f.RealPrinters > 1));
		return new List<Step>
		{
			S(StepId.SpoolerService, !f.SpoolerRunning || !f.SpoolerAutomatic || !f.RpcRunning, L("Bật dịch vụ RPC + Print Spooler, đặt tự chạy cùng Windows", "Start RPC + Print Spooler and set them to start with Windows"), text),
			S(StepId.QueueState, f.PausedOrOffline > 0, L($"Đưa {f.PausedOrOffline} máy in về trạng thái sẵn sàng", $"Bring {f.PausedOrOffline} printers back to ready"), L("không máy in nào Tạm dừng / Offline", "no printer is paused / offline")),
			S(StepId.StuckJobs, f.StuckJobs > 0, L($"Hủy {f.StuckJobs} tài liệu kẹt", $"Cancel {f.StuckJobs} stuck documents"), L("không có tài liệu kẹt", "no stuck documents"), L("KHÔNG hoàn tác được: tài liệu bị hủy phải in lại.", "CANNOT be undone: cancelled documents must be printed again.")),
			S(StepId.SpoolFolder, !f.SpoolFolderOk, L("Đặt lại thư mục spool và quyền SYSTEM / Administrators", "Reset the spool folder and SYSTEM / Administrators permissions"), text),
			S(StepId.Mscms, f.MscmsMissing, L("Chép mscms.dll của Windows vào thư mục driver in (không ghi đè)", "Copy Windows mscms.dll into the printer driver folder (no overwrite)"), text),
			S(StepId.CanonCapt, f.HasCanonCapt, L("Trỏ máy Canon LBP về đúng cổng USB, tắt in 2 chiều; sai cổng thì sao lưu rồi xóa danh sách cổng USB cũ (Usbportlist), xóa + tạo lại hàng đợi Canon trên cổng đang cắm", "Point the Canon LBP to the right USB port, turn off bidirectional printing; on a wrong port, back up and clear the old USB port list (Usbportlist), then remove + re-create the Canon queue on the plugged-in port"), L("không có máy Canon LBP (CAPT)", "no Canon LBP (CAPT) printer"), L("Hàng đợi tạo lại giữ tên, chia sẻ, mặc định nhưng mất thiết lập in riêng (khổ giấy…). Usbportlist và cổng cũ được ghi vào sổ hoàn tác.", "The re-created queue keeps its name, sharing and default status but loses custom print settings (paper size…). Usbportlist and the old port are saved in the undo record.")),
			S(StepId.ShareRpc, needed, L("Chỉnh 4 khóa RPC / Point and Print theo hướng dẫn Microsoft", "Set the 4 RPC / Point and Print values per Microsoft guidance"), f.UsesSharing ? L("các khóa đã đúng", "values already set") : L("máy này không dùng máy in chia sẻ", "this PC does not use shared printers"), L("Nới bảo mật RPC in và cho máy khách tự cài driver máy in chia sẻ: chỉ dùng trong mạng nội bộ tin cậy. Có hoàn tác.", "Relaxes print RPC security and lets clients install shared printer drivers: trusted local networks only. Can be undone.")),
			S(StepId.LanSharing, f.UsesSharing && (f.LanServicesDown > 0 || f.FirewallSharingOff), L("Bật Workstation / Server / Windows Firewall, mở luật tường lửa Chia sẻ tệp & máy in (hồ sơ Riêng tư / Miền)", "Start Workstation / Server / Windows Firewall, enable File and Printer Sharing firewall rules (Private / Domain profiles)"), f.UsesSharing ? text : L("máy này không dùng máy in chia sẻ", "this PC does not use shared printers")),
			S(StepId.GuestSmb, f.UsesSharing && f.GuestSmbNeeded, L("Cho đăng nhập khách SMB và bỏ bắt buộc ký SMB", "Allow SMB guest logons and turn off required SMB signing"), f.UsesSharing ? L("không cần (đã cho phép hoặc không phải Windows 11 24H2+)", "not needed (already allowed or not Windows 11 24H2+)") : L("máy này không dùng máy in chia sẻ", "this PC does not use shared printers"), L("Nới bảo mật SMB để mở chia sẻ không mật khẩu: chỉ dùng trong mạng nội bộ tin cậy. Cần khởi động lại máy. Có hoàn tác.", "Relaxes SMB security to open password-less shares: trusted local networks only. Needs a restart. Can be undone.")),
			S(StepId.Discovery, f.AnyNetworkPrinter && f.DiscoveryServicesDown > 0, L($"Bật {f.DiscoveryServicesDown} dịch vụ tìm thiết bị (Function Discovery / SSDP / UPnP)", $"Turn on {f.DiscoveryServicesDown} discovery services (Function Discovery / SSDP / UPnP)"), f.AnyNetworkPrinter ? text : L("không có máy in mạng", "no network printer")),
			S(StepId.GhostShares, f.GhostShares > 0, L($"Gỡ {f.GhostShares} kết nối máy in chia sẻ đã mất", $"Remove {f.GhostShares} dead shared-printer connections"), L("không có máy in “ma”", "no ghost printers"), L("Gỡ kết nối không còn hiện trong Windows. Có sao lưu registry, hoàn tác được.", "Removes connections Windows no longer lists. The registry is backed up; can be undone.")),
			S(StepId.CsrCache, f.CsrServers > 0, L($"Xóa cache {f.CsrServers} máy chủ in chia sẻ (Client Side Rendering) — Windows tự tạo lại", $"Clear the cache of {f.CsrServers} shared print servers (Client Side Rendering) — Windows rebuilds it"), L("Spooler không sập hoặc không có cache", "the Spooler is not crashing or there is no cache"), L("Có sao lưu registry, hoàn tác được. Máy in chia sẻ có thể cần nối lại.", "The registry is backed up; can be undone. Shared printers may need reconnecting.")),
			S(StepId.DriverIsolation, f.IsolationPolicyOff && f.SpoolerCrashes > 0, L("Bỏ chính sách tắt cô lập driver (PrintDriverIsolationExecutionPolicy = 0) để driver lỗi chạy riêng, không kéo sập Spooler", "Remove the policy that turns off driver isolation (PrintDriverIsolationExecutionPolicy = 0) so a faulty driver runs on its own instead of crashing the Spooler"), f.IsolationPolicyOff ? L("Spooler không sập nên giữ nguyên chính sách", "the Spooler is not crashing, so the policy is kept") : text, L("Driver in cũ cần chạy chung trong Spooler có thể in khác đi. Giá trị cũ được ghi vào sổ hoàn tác.", "Old printer drivers that need to run inside the Spooler may print differently. The old value is saved in the undo record.")),
			S(StepId.GhostPorts, f.GhostPorts > 0, L($"Xóa {f.GhostPorts} cổng TCP/IP không máy in nào dùng", $"Delete {f.GhostPorts} TCP/IP ports no printer uses"), L("không có cổng thừa", "no leftover ports"), L("Chỉ xóa cổng không máy in nào dùng. Có sao lưu registry, hoàn tác được.", "Only deletes ports no printer uses. The registry is backed up; can be undone.")),
			S(StepId.UnusedDrivers, f.UnusedDrivers > 0, L($"Gỡ {f.UnusedDrivers} driver không máy in nào dùng", $"Remove {f.UnusedDrivers} drivers no printer uses"), L("không có driver thừa", "no leftover drivers"), L("KHÔNG hoàn tác được: cần lại thì cài lại driver của hãng.", "CANNOT be undone: reinstall the vendor driver if you need it again.")),
			S(StepId.DefaultPrinter, needed2, f.HasDefault ? L("Tắt “Windows quản lý máy in mặc định” để máy in mặc định không tự đổi", "Turn off “Let Windows manage my default printer” so the default stops changing") : L("Đặt một máy in thật làm mặc định", "Set a real printer as default"), (f.RealPrinters == 0) ? L("không có máy in thật", "no real printer") : text),
			S(StepId.RestartSpooler, needed: false, "", L("không bước nào cần khởi động lại", "no step needed a restart")),
			S(StepId.Troubleshooter, needed: false, "", L("không có bước nào lỗi", "no step failed"))
		};
	}

	public static List<Step> RiskySteps(IEnumerable<Step> plan)
	{
		return plan.Where((Step s) => s.Needed && s.Risky).ToList();
	}

	public static string ConsentText(IEnumerable<Step> plan)
	{
		return string.Join("\n\n", from s in RiskySteps(plan)
			select "• " + s.Title + ": " + s.Why + ".\n   ⚠ " + s.Risk);
	}

	public static async Task<List<StepResult>> RunAsync(IEnumerable<Step> plan, bool riskyAgreed, Func<StepId, Task<Tuple<bool, string>>> exec, Action<Step> onStart = null, Action<StepResult> onDone = null, IEnumerable<StepResult> prior = null, CancellationToken ct = default(CancellationToken))
	{
		List<StepResult> all = new List<StepResult>(prior ?? Enumerable.Empty<StepResult>());
		List<StepResult> mine = new List<StepResult>();
		foreach (Step item in plan)
		{
			StepResult r = new StepResult
			{
				Step = item
			};
			bool flag;
			if (item.Id == StepId.RestartSpooler)
			{
				flag = all.Any((StepResult x) => x.Outcome == Outcome.Done && WantRestart.Contains(x.Step.Id, null));
			}
			else
			{
				flag = ((item.Id == StepId.Troubleshooter) ? all.Any((StepResult x) => x.Outcome == Outcome.Failed) : item.Needed);
			}
			if (ct.IsCancellationRequested)
			{
				r.Outcome = Outcome.Skipped;
				r.Detail = L("đã hủy", "cancelled");
			}
			else if (!flag)
			{
				r.Outcome = Outcome.Skipped;
				r.Detail = item.Why;
			}
			else if (item.Risky && !riskyAgreed)
			{
				r.Outcome = Outcome.Skipped;
				r.Detail = L("bạn chưa đồng ý bước này", "you did not agree to this step");
			}
			else
			{
				onStart?.Invoke(item);
				try
				{
					Tuple<bool, string> tuple = await exec(item.Id);
					r.Outcome = ((!tuple.Item1) ? Outcome.Failed : Outcome.Done);
					r.Detail = tuple.Item2 ?? "";
				}
				catch (Exception ex)
				{
					r.Outcome = Outcome.Failed;
					r.Detail = ex.Message;
				}
			}
			all.Add(r);
			mine.Add(r);
			onDone?.Invoke(r);
		}
		return mine;
	}

	public static string Line(StepResult r)
	{
		string text;
		if (r.Outcome != Outcome.Done)
		{
			text = ((r.Outcome == Outcome.Failed) ? L("✗ Lỗi", "✗ Failed") : L("– Bỏ qua", "– Skipped"));
		}
		else
		{
			text = L("✓ Xong", "✓ Done");
		}
		string text2 = (r.Detail ?? "").Trim();
		string text3 = text;
		string title = r.Step.Title;
		string? text4;
		if (text2.Length != 0)
		{
			text4 = ((r.Outcome == Outcome.Skipped) ? (" (" + text2 + ")") : ("\n   " + text2.Replace("\n", "\n   ")));
		}
		else
		{
			text4 = "";
		}
		return text3 + " · " + title + text4;
	}

	public static string Summary(IReadOnlyCollection<StepResult> rs)
	{
		int num = Enumerable.Count(rs, (StepResult r) => r.Outcome == Outcome.Done);
		int num2 = Enumerable.Count(rs, (StepResult r) => r.Outcome == Outcome.Failed);
		int value = rs.Count - num - num2;
		return L($"Xong {num} · Bỏ qua {value} · Lỗi {num2}", $"Done {num} · Skipped {value} · Failed {num2}");
	}

	public static List<string> GhostPorts(IEnumerable<string> ports, IEnumerable<string> printerPortValues)
	{
		HashSet<string> used = new HashSet<string>(from v in (printerPortValues ?? Enumerable.Empty<string>()).SelectMany((string v) => (v ?? "").Split(','))
			select v.Trim() into v
			where v.Length > 0
			select v, StringComparer.OrdinalIgnoreCase);
		if (used.Count == 0)
		{
			return new List<string>();
		}
		return (ports ?? Enumerable.Empty<string>()).Where((string p) => !string.IsNullOrWhiteSpace(p) && !used.Contains(p.Trim())).ToList();
	}

	public static bool IsRemovableDriver(string name)
	{
		name = (name ?? "").Trim();
		if (name.Length == 0)
		{
			return false;
		}
		return !new string[6] { "Microsoft", "Remote Desktop", "Universal Print", "Generic", "Send to OneNote", "OneNote" }.Any((string p) => name.StartsWith(p, StringComparison.OrdinalIgnoreCase));
	}

	public static List<string> RemovableDrivers(IEnumerable<string> names)
	{
		return (names ?? Enumerable.Empty<string>()).Where(IsRemovableDriver).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static bool DiscoveryServiceBroken(bool running, string startMode)
	{
		string text = (startMode ?? "").Trim();
		if (text.Equals("Disabled", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (running)
		{
			return false;
		}
		if (!text.Equals("Auto", StringComparison.OrdinalIgnoreCase))
		{
			return text.Equals("Automatic", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static string DiscoveryTargetMode(string service, string startMode)
	{
		string text = (startMode ?? "").Trim();
		if (text.Length == 0 || text.Equals("NotFound", StringComparison.OrdinalIgnoreCase) || text.StartsWith("Unknown", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		if (string.Equals(service, "upnphost", StringComparison.OrdinalIgnoreCase))
		{
			if (!text.Equals("Disabled", StringComparison.OrdinalIgnoreCase))
			{
				return null;
			}
			return "Manual";
		}
		if (!text.Equals("Auto", StringComparison.OrdinalIgnoreCase) && !text.Equals("Automatic", StringComparison.OrdinalIgnoreCase))
		{
			return "Automatic";
		}
		return null;
	}

	public static string PickFallbackDefault(IEnumerable<QueueCandidate> queues)
	{
		List<QueueCandidate> source = (queues ?? Enumerable.Empty<QueueCandidate>()).Where((QueueCandidate q) => q != null && !string.IsNullOrWhiteSpace(q.Name) && !q.IsVirtual && !q.WorkOffline && !q.IsPaused && (q.StatusFlags & 0x81) == 0).ToList();
		string text = source.Where((QueueCandidate q) => !q.IsNetwork).OrderBy((QueueCandidate q) => q.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault()?.Name;
		if (text == null)
		{
			QueueCandidate? queueCandidate = source.Where((QueueCandidate q) => q.IsNetwork).OrderBy((QueueCandidate q) => q.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
			if (queueCandidate == null)
			{
				return null;
			}
			text = queueCandidate.Name;
		}
		return text;
	}

	public static string PickUserHiveSid(string currentSid, string interactiveSid)
	{
		string text = (interactiveSid ?? "").Trim();
		if (!text.StartsWith("S-1-5-21-", StringComparison.OrdinalIgnoreCase) && !text.StartsWith("S-1-12-1-", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		if (!string.Equals(text, (currentSid ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
		{
			return text;
		}
		return null;
	}

	public static string BeforeAfterLine(string printer, IEnumerable<string> before, IEnumerable<string> after)
	{
		List<string> list = (before ?? Enumerable.Empty<string>()).Where((string x) => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
		List<string> list2 = (after ?? Enumerable.Empty<string>()).Where((string x) => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
		string value;
		if (list2.Count != 0)
		{
			value = ((list2.Count < list.Count) ? "◐" : "✗");
		}
		else
		{
			value = "✓";
		}
		return $"{value} {printer}: {S(list)} → {S(list2)}";
		static string S(List<string> l)
		{
			if (l.Count != 0)
			{
				return string.Join("; ", l);
			}
			return L("không lỗi", "no problems");
		}
	}

	public static string KeepFailedUndo(IList<UndoEntry> parsed, IList<bool> ok)
	{
		List<UndoEntry> list = new List<UndoEntry>();
		for (int i = 0; i < (parsed?.Count ?? 0); i++)
		{
			if (ok == null || i >= ok.Count || !ok[i])
			{
				list.Add(parsed[i]);
			}
		}
		list.Reverse();
		return SerializeUndo(list);
	}

	public static string SerializeUndo(IEnumerable<UndoEntry> entries)
	{
		return string.Join("\n", entries.Select((UndoEntry e) => C(e.Kind) + "\t" + C(e.Target) + "\t" + C(e.Old)));
		static string C(string s)
		{
			return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
		}
	}

	public static string MergeUndo(string oldText, IEnumerable<UndoEntry> add)
	{
		List<string> list = (from l in (oldText ?? "").Split('\n')
			select l.TrimEnd('\r') into l
			where l.Length > 0
			select l).ToList();
		foreach (string item in from l in SerializeUndo(add).Split('\n')
			where l.Length > 0
			select l)
		{
			string key = item.Substring(0, item.LastIndexOf('\t') + 1);
			if (!list.Any((string x) => x.StartsWith(key, StringComparison.OrdinalIgnoreCase)))
			{
				list.Add(item);
			}
		}
		return string.Join("\n", list);
	}

	public static List<UndoEntry> ParseUndo(string text)
	{
		string[] known = new string[8] { "service", "sharerpc", "legacydefault", "default", "regfile", "captqueue", "guestsmb", "isolationpolicy" };
		List<UndoEntry> list = (from l in (text ?? "").Split('\n')
			select l.TrimEnd('\r').Split('\t') into p
			where p.Length == 3 && known.Contains(p[0])
			select new UndoEntry
			{
				Kind = p[0],
				Target = p[1],
				Old = p[2]
			}).ToList();
		list.Reverse();
		return list;
	}

	private static bool IsAuto(string m)
	{
		if (!string.Equals((m ?? "").Trim(), "Auto", StringComparison.OrdinalIgnoreCase))
		{
			return string.Equals((m ?? "").Trim(), "Automatic", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	private static bool IsDisabled(string m)
	{
		return string.Equals((m ?? "").Trim(), "Disabled", StringComparison.OrdinalIgnoreCase);
	}

	private static bool KnownMode(string m)
	{
		m = (m ?? "").Trim();
		if (m.Length > 0 && !m.Equals("NotFound", StringComparison.OrdinalIgnoreCase))
		{
			return !m.StartsWith("Unknown", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static bool NotPresentCode(int c)
	{
		if (c != 24)
		{
			return c == 45;
		}
		return true;
	}

	public static bool IsNetworkScannerId(string pnpId)
	{
		string text = (pnpId ?? "").Trim();
		if (!text.StartsWith("SWD\\DAF", StringComparison.OrdinalIgnoreCase) && text.IndexOf("WSD", StringComparison.OrdinalIgnoreCase) < 0)
		{
			return text.IndexOf("ESCL", StringComparison.OrdinalIgnoreCase) >= 0;
		}
		return true;
	}

	public static List<ScanAction> BuildScanner(ScannerFacts f)
	{
		List<ScanAction> l = new List<ScanAction>();
		List<ScanDevice> list = (f?.Devices ?? new List<ScanDevice>()).Where((ScanDevice d) => d != null).ToList();
		if (list.Count == 0)
		{
			return l;
		}
		foreach (ScanService item in f.Dependencies ?? new List<ScanService>())
		{
			Svc(item, autoWhenStopped: false);
		}
		Svc(f.Wia, autoWhenStopped: true);
		foreach (ScanDevice item2 in list)
		{
			string text = (string.IsNullOrWhiteSpace(item2.Name) ? item2.PnpId : item2.Name);
			if (item2.Disconnected || NotPresentCode(item2.ErrorCode))
			{
				if (item2.Network)
				{
					l.Add(new ScanAction
					{
						Fix = ScanFix.NetworkRepair,
						Target = item2.PnpId,
						Name = text,
						Why = L("Máy scan mạng " + text + " mất kết nối — bật máy, kiểm tra cùng mạng rồi bấm “Cài máy in tự động” để ghép lại qua Windows (WSD)", "Network scanner " + text + " lost its connection — turn it on, check it is on the same network, then click “Install Printers Automatically” to pair it again via Windows (WSD)")
					});
				}
			}
			else if (item2.ErrorCode != 0)
			{
				if (item2.ErrorCode == 28)
				{
					l.Add(new ScanAction
					{
						Fix = ScanFix.InstallDriver,
						Target = item2.PnpId,
						Name = text,
						Why = L(text + ": thiếu driver (mã 28) → cài driver", text + ": missing driver (code 28) → install the driver")
					});
				}
				else if (string.IsNullOrWhiteSpace(item2.PnpId))
				{
					l.Add(new ScanAction
					{
						Fix = ScanFix.Manual,
						Name = text,
						Why = L($"{text}: máy scan lỗi (mã {item2.ErrorCode}) — mở Device Manager kiểm tra", $"{text}: scanner error (code {item2.ErrorCode}) — check it in Device Manager")
					});
				}
				else
				{
					l.Add((item2.ErrorCode == 22) ? new ScanAction
					{
						Fix = ScanFix.EnableDevice,
						Target = item2.PnpId,
						Name = text,
						Why = L(text + ": thiết bị bị tắt (mã 22) → bật lại", text + ": device is disabled (code 22) → enable it")
					} : new ScanAction
					{
						Fix = ScanFix.RestartDevice,
						Target = item2.PnpId,
						Name = text,
						Why = L($"{text}: thiết bị lỗi (mã {item2.ErrorCode}) → khởi động lại thiết bị", $"{text}: device error (code {item2.ErrorCode}) → restart the device")
					});
				}
			}
		}
		return l;
		void Svc(ScanService s, bool autoWhenStopped)
		{
			if (s != null && !string.IsNullOrWhiteSpace(s.Name) && KnownMode(s.StartMode))
			{
				bool flag = IsDisabled(s.StartMode);
				if (!s.Running || flag)
				{
					bool flag2 = flag || (autoWhenStopped && !IsAuto(s.StartMode));
					l.Add(new ScanAction
					{
						Fix = ScanFix.StartService,
						Target = s.Name,
						Name = s.Name,
						SetAutomatic = flag2,
						OldStartMode = (flag2 ? s.StartMode.Trim() : ""),
						Why = (flag ? L("Dịch vụ " + s.Name + " bị Disabled → đặt Automatic rồi chạy", "Service " + s.Name + " is Disabled → set to Automatic and start") : (flag2 ? L("Dịch vụ " + s.Name + " đang dừng → đặt Automatic rồi chạy", "Service " + s.Name + " is stopped → set to Automatic and start") : L("Dịch vụ " + s.Name + " đang dừng → chạy", "Service " + s.Name + " is stopped → start it")))
					});
				}
			}
		}
	}

	public static List<ScanDevice> ParseDisconnectedNetworkScanners(string output)
	{
		List<ScanDevice> list = new List<ScanDevice>();
		string[] array = (output ?? "").Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string[] array2 = array[i].TrimEnd('\r').Split('\t');
			if (array2.Length >= 3 && IsNetworkScannerId(array2[0]))
			{
				string text = array2[2].Trim();
				if (text.Length != 0 && !text.Equals("OK", StringComparison.OrdinalIgnoreCase) && !text.Equals("Error", StringComparison.OrdinalIgnoreCase) && !text.Equals("Degraded", StringComparison.OrdinalIgnoreCase))
				{
					list.Add(new ScanDevice
					{
						PnpId = array2[0].Trim(),
						Name = array2[1].Trim(),
						Network = true,
						Disconnected = true
					});
				}
			}
		}
		return list;
	}

	public static string ScStartArg(string wmiStartMode)
	{
		return (wmiStartMode ?? "").Trim().ToLowerInvariant() switch
		{
			"auto" => "auto", 
			"manual" => "demand", 
			"disabled" => "disabled", 
			_ => null, 
		};
	}
}
