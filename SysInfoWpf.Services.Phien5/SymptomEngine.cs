using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SysInfoWpf.Services.Phien5;

internal static class SymptomEngine
{
	public static readonly string[] WuServices = new string[3] { "wuauserv", "bits", "cryptsvc" };

	public const string StoreRemovePolicyKey = "SOFTWARE\\Policies\\Microsoft\\WindowsStore";

	public const string SearchKey = "HKLM\\SOFTWARE\\Microsoft\\Windows Search";

	public const string VcX64Url = "https://aka.ms/vs/17/release/vc_redist.x64.exe";

	public const string VcX86Url = "https://aka.ms/vs/17/release/vc_redist.x86.exe";

	public const string DxWebUrl = "https://download.microsoft.com/download/1/7/1/1718CCC4-6315-4D8E-9543-8E28A4E18C4C/dxwebsetup.exe";

	public static readonly string[] DirectXFiles = new string[6] { "d3dx9_43.dll", "d3dx10_43.dll", "d3dx11_43.dll", "d3dcompiler_43.dll", "xinput1_3.dll", "xaudio2_7.dll" };

	private static readonly HashSet<string> AllowedHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "aka.ms", "download.microsoft.com", "download.visualstudio.microsoft.com" };

	public const string StoreProbeScript = "$p = Get-AppxPackage -Name Microsoft.WindowsStore | Select-Object -First 1; if ($p) { 'VER=' + $p.Version; 'STATUS=' + $p.Status; 'LOC=' + $p.InstallLocation } else { 'NONE' }";

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static bool IsAllowedInstallerUrl(string url)
	{
		if (Uri.TryCreate(url, UriKind.Absolute, out Uri result) && result.Scheme == Uri.UriSchemeHttps)
		{
			return AllowedHosts.Contains(result.Host);
		}
		return false;
	}

	public static bool IsMicrosoftSubject(string subject)
	{
		if (string.IsNullOrWhiteSpace(subject))
		{
			return false;
		}
		List<string> source = (from p in subject.Split(',')
			select p.Trim()).ToList();
		bool flag = source.Any((string p) => string.Equals(p, "O=Microsoft Corporation", StringComparison.Ordinal));
		bool flag2 = source.Any((string p) => p.StartsWith("CN=Microsoft", StringComparison.Ordinal));
		return flag & flag2;
	}

	public static (bool Ok, bool Reboot) InstallerExit(int code)
	{
		switch (code)
		{
		default:
			return (Ok: false, Reboot: false);
		case 1638:
			return (Ok: true, Reboot: false);
		case 1641:
		case 3010:
			return (Ok: true, Reboot: true);
		case 0:
			return (Ok: true, Reboot: false);
		}
	}

	public static string BackupName(string name, DateTime now)
	{
		return $"{name}.qa98-{now:yyyyMMdd-HHmmss}";
	}

	public static string PsQuote(string s)
	{
		return PsQuoting.Quote(s);
	}

	public static RepairGate WuGate(WuLockInfo w, bool isAdmin)
	{
		if (w == null || !w.ReadOk)
		{
			return RepairGate.WuLockUnknown;
		}
		if (w.Blocked || w.HardPartial || w.HardBackup || w.GuardEnabled)
		{
			return RepairGate.WuLockedByQa98;
		}
		if (w.SoftPaused || w.SoftBackup)
		{
			return RepairGate.WuPausedByQa98;
		}
		if (w.WuauservDisabled || w.BitsDisabled)
		{
			return RepairGate.WuServiceDisabled;
		}
		if (!isAdmin)
		{
			return RepairGate.NotAdmin;
		}
		return RepairGate.Ok;
	}

	public static string GateMessage(RepairGate g)
	{
		return g switch
		{
			RepairGate.Ok => "", 
			RepairGate.NothingToDo => L("Không thấy lỗi cần sửa.", "Nothing to fix."), 
			RepairGate.NotAdmin => L("Cần chạy CA05 bằng quyền Administrator.", "Run CA05 as Administrator."), 
			RepairGate.ServiceMissing => L("Dịch vụ không có trên máy này (tính năng đã bị gỡ khỏi Windows).", "The service is not on this PC (the feature was removed from Windows)."), 
			RepairGate.WuLockedByQa98 => L("CA05 đang khoá Windows Update. Hãy mở khoá ở trang Windows Update của CA05 trước; mục này không đổi chính sách hay quyền.", "CA05 is blocking Windows Update. Unblock it on the CA05 Windows Update page first; this item does not change policies or permissions."), 
			RepairGate.WuPausedByQa98 => L("CA05 đang tạm dừng Windows Update. Hãy bỏ tạm dừng ở trang Windows Update của CA05 trước.", "CA05 has paused Windows Update. Resume it on the CA05 Windows Update page first."), 
			RepairGate.WuServiceDisabled => L("Dịch vụ Windows Update / BITS đang bị tắt. Hãy mở lại ở trang Windows Update của CA05; mục này không đổi kiểu khởi động dịch vụ.", "The Windows Update / BITS service is disabled. Re-enable it on the CA05 Windows Update page; this item does not change service startup types."), 
			RepairGate.WuLockUnknown => L("Không đọc được trạng thái khoá Windows Update nên không đặt lại. Hãy xem trang Windows Update của CA05.", "Could not read the Windows Update block state, so nothing was reset. Check the CA05 Windows Update page."), 
			RepairGate.StorePolicyBlocked => L("Microsoft Store đang bị chính sách chặn (có thể do chế độ khoá Windows Update của CA05). Đặt lại Store không gỡ được chặn này; hãy xem trang Windows Update.", "Microsoft Store is blocked by policy (possibly by CA05's Windows Update block mode). Resetting the Store will not lift it; check the Windows Update page."), 
			RepairGate.StoreMissing => L("Không thấy gói Microsoft Store cho tài khoản này; CA05 không tự cài lại Store.", "The Microsoft Store package is not found for this account; CA05 does not reinstall the Store."), 
			RepairGate.StoreUnknown => L("Không đọc được trạng thái gói Microsoft Store (PowerShell lỗi).", "Could not read the Microsoft Store package state (PowerShell failed)."), 
			_ => "", 
		};
	}

	private static string StartName(int t)
	{
		return t switch
		{
			2 => L("Tự động", "Automatic"), 
			3 => L("Thủ công", "Manual"), 
			4 => L("Tắt", "Disabled"), 
			_ => L("không rõ", "unknown"), 
		};
	}

	private static string SvcLine(string name, SvcInfo s)
	{
		if (s.Exists)
		{
			if (!s.Running)
			{
				return L(name + ": đã dừng (" + StartName(s.StartType) + ")", name + ": stopped (" + StartName(s.StartType) + ")");
			}
			return L(name + ": đang chạy (" + StartName(s.StartType) + ")", name + ": running (" + StartName(s.StartType) + ")");
		}
		return L(name + ": không có", name + ": not found");
	}

	private static string Sys32(ISymptomHost h)
	{
		return Path.Combine(h.WindowsDir, "System32");
	}

	private static string SysWow(ISymptomHost h)
	{
		return Path.Combine(h.WindowsDir, "SysWOW64");
	}

	private static string Exe(ISymptomHost h, string name)
	{
		return Path.Combine(Sys32(h), name);
	}

	public static RepairPlan Diagnose(Symptom kind, ISymptomHost h)
	{
		return kind switch
		{
			Symptom.WindowsUpdate => DiagnoseWu(h), 
			Symptom.WindowsSearch => DiagnoseSearch(h), 
			Symptom.MicrosoftStore => DiagnoseStore(h), 
			_ => DiagnoseRuntimes(h), 
		};
	}

	private static RepairPlan DiagnoseWu(ISymptomHost h)
	{
		RepairPlan repairPlan = new RepairPlan
		{
			Kind = Symptom.WindowsUpdate
		};
		string[] wuServices = WuServices;
		foreach (string name in wuServices)
		{
			repairPlan.Findings.Add(SvcLine(name, h.Service(name)));
		}
		string text = Path.Combine(h.WindowsDir, "SoftwareDistribution");
		string text2 = Path.Combine(Sys32(h), "catroot2");
		repairPlan.Findings.Add(h.DirectoryExists(text) ? L("Có thư mục " + text, "Folder " + text + " exists") : L("Không có thư mục " + text, "Folder " + text + " not found"));
		repairPlan.Findings.Add(h.DirectoryExists(text2) ? L("Có thư mục " + text2, "Folder " + text2 + " exists") : L("Không có thư mục " + text2, "Folder " + text2 + " not found"));
		repairPlan.Gate = WuGate(h.ReadWuLock(), h.IsAdmin);
		if (repairPlan.Gate == RepairGate.Ok && WuServices.Any((string s) => !h.Service(s).Exists))
		{
			repairPlan.Gate = RepairGate.ServiceMissing;
		}
		repairPlan.Steps.Add(L("Dừng dịch vụ wuauserv, bits, cryptsvc", "Stop the wuauserv, bits and cryptsvc services"));
		repairPlan.Steps.Add(L("Đổi tên SoftwareDistribution và catroot2 thành bản sao .qa98-<giờ> (không xoá; Windows tự tạo lại)", "Rename SoftwareDistribution and catroot2 to a .qa98-<time> copy (nothing deleted; Windows recreates them)"));
		repairPlan.Steps.Add(L("Khởi động lại cryptsvc, bits, wuauserv", "Start cryptsvc, bits and wuauserv again"));
		repairPlan.Steps.Add(L("Không đổi chính sách, quyền (ACL) hay kiểu khởi động dịch vụ", "No policy, permission (ACL) or service startup type changes"));
		return repairPlan;
	}

	private static RepairPlan DiagnoseSearch(ISymptomHost h)
	{
		RepairPlan repairPlan = new RepairPlan
		{
			Kind = Symptom.WindowsSearch
		};
		SvcInfo svcInfo = h.Service("WSearch");
		repairPlan.Findings.Add(SvcLine("WSearch", svcInfo));
		repairPlan.SearchDisabled = svcInfo.Disabled;
		repairPlan.SearchRunning = svcInfo.Running;
		if (!svcInfo.Exists)
		{
			repairPlan.Gate = RepairGate.ServiceMissing;
		}
		else if (!h.IsAdmin)
		{
			repairPlan.Gate = RepairGate.NotAdmin;
		}
		if (svcInfo.Disabled)
		{
			repairPlan.Steps.Add(L("Đặt dịch vụ WSearch về Tự động (khởi động trễ) như mặc định Windows", "Set the WSearch service back to Automatic (delayed start), the Windows default"));
		}
		repairPlan.Steps.Add(L("Dừng dịch vụ WSearch", "Stop the WSearch service"));
		repairPlan.Steps.Add(L("Đặt SetupCompletedSuccessfully = 0 để Windows dựng lại chỉ mục (cách Microsoft hướng dẫn)", "Set SetupCompletedSuccessfully = 0 so Windows rebuilds the index (Microsoft's documented method)"));
		repairPlan.Steps.Add(L("Khởi động lại WSearch; chỉ mục dựng lại chạy nền, có thể mất một lúc", "Start WSearch again; the index rebuilds in the background and may take a while"));
		return repairPlan;
	}

	public static (bool Found, string Version, string Status, string Location) ParseStoreProbe(string output)
	{
		string item = "";
		string item2 = "";
		string text = "";
		bool flag = false;
		string[] array = (output ?? "").Replace("\r", "").Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text2 = array[i].Trim();
			if (text2 == "NONE")
			{
				flag = true;
			}
			else if (text2.StartsWith("VER=", StringComparison.Ordinal))
			{
				item = text2.Substring(4);
			}
			else if (text2.StartsWith("STATUS=", StringComparison.Ordinal))
			{
				item2 = text2.Substring(7);
			}
			else if (text2.StartsWith("LOC=", StringComparison.Ordinal))
			{
				text = text2.Substring(4);
			}
		}
		return (Found: !flag && text.Length > 0, Version: item, Status: item2, Location: text);
	}

	private static string[] PsArgs(string script)
	{
		return new string[6] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", script };
	}

	private static string PowerShell(ISymptomHost h)
	{
		return Path.Combine(Sys32(h), "WindowsPowerShell", "v1.0", "powershell.exe");
	}

	private static RepairPlan DiagnoseStore(ISymptomHost h)
	{
		RepairPlan repairPlan = new RepairPlan
		{
			Kind = Symptom.MicrosoftStore
		};
		ProcResult procResult = h.Runner.Run(PowerShell(h), PsArgs("$p = Get-AppxPackage -Name Microsoft.WindowsStore | Select-Object -First 1; if ($p) { 'VER=' + $p.Version; 'STATUS=' + $p.Status; 'LOC=' + $p.InstallLocation } else { 'NONE' }"), 60000);
		(bool, string, string, string) tuple = ParseStoreProbe(procResult.Out);
		bool flag = procResult.Started && (procResult.Out ?? "").Contains("NONE");
		if (tuple.Item1)
		{
			repairPlan.StoreInstallLocation = tuple.Item4;
			repairPlan.StoreStatus = tuple.Item3;
			repairPlan.Findings.Add(L("Microsoft Store " + tuple.Item2 + ": trạng thái " + tuple.Item3, "Microsoft Store " + tuple.Item2 + ": status " + tuple.Item3));
		}
		WuLockInfo wuLockInfo = h.ReadWuLock();
		bool flag2 = h.ReadHklmDword("SOFTWARE\\Policies\\Microsoft\\WindowsStore", "RemoveWindowsStore", view32: false) == 1;
		if (flag2)
		{
			repairPlan.Findings.Add(L("Chính sách RemoveWindowsStore = 1", "Policy RemoveWindowsStore = 1"));
		}
		if (flag2 || (wuLockInfo != null && wuLockInfo.ReadOk && !wuLockInfo.StoreAllowed))
		{
			repairPlan.Gate = RepairGate.StorePolicyBlocked;
		}
		else if (!tuple.Item1)
		{
			repairPlan.Gate = (flag ? RepairGate.StoreMissing : RepairGate.StoreUnknown);
		}
		repairPlan.Steps.Add(L("Chạy wsreset (xoá bộ nhớ đệm Store; Store sẽ tự mở ra)", "Run wsreset (clears the Store cache; the Store opens by itself)"));
		repairPlan.Steps.Add(L("Đăng ký lại gói Microsoft Store cho tài khoản đang chạy CA05", "Re-register the Microsoft Store package for the account running CA05"));
		return repairPlan;
	}

	public static List<RedistItem> FindMissingRuntimes(ISymptomHost h)
	{
		List<RedistItem> list = new List<RedistItem>();
		string s32 = Sys32(h);
		string text = SysWow(h);
		if (h.Is64BitOs)
		{
			bool flag = h.ReadHklmDword("SOFTWARE\\Microsoft\\VisualStudio\\14.0\\VC\\Runtimes\\X64", "Installed", view32: false) == 1;
			List<string> list2 = new string[3] { "vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll" }.Where((string f) => !h.FileExists(Path.Combine(s32, f))).ToList();
			if (!flag && list2.Count > 0)
			{
				RedistItem redistItem = new RedistItem
				{
					Key = "vc-x64",
					Name = "Microsoft Visual C++ 2015–2022 Redistributable (x64)",
					Url = "https://aka.ms/vs/17/release/vc_redist.x64.exe",
					FileName = "vc_redist.x64.exe",
					Args = new string[2] { "/install", "/norestart" }
				};
				redistItem.MissingFiles.AddRange(list2);
				list.Add(redistItem);
			}
		}
		string dir = (h.Is64BitOs ? text : s32);
		bool flag2 = h.ReadHklmDword("SOFTWARE\\Microsoft\\VisualStudio\\14.0\\VC\\Runtimes\\X86", "Installed", view32: true) == 1;
		List<string> list3 = new string[2] { "vcruntime140.dll", "msvcp140.dll" }.Where((string f) => !h.FileExists(Path.Combine(dir, f))).ToList();
		if (!flag2 && list3.Count > 0)
		{
			RedistItem redistItem2 = new RedistItem
			{
				Key = "vc-x86",
				Name = "Microsoft Visual C++ 2015–2022 Redistributable (x86)",
				Url = "https://aka.ms/vs/17/release/vc_redist.x86.exe",
				FileName = "vc_redist.x86.exe",
				Args = new string[2] { "/install", "/norestart" }
			};
			redistItem2.MissingFiles.AddRange(list3);
			list.Add(redistItem2);
		}
		List<string> list4 = ((!h.Is64BitOs) ? new string[1] { s32 } : new string[2] { s32, text }).SelectMany((string d) => from f in DirectXFiles
			where !h.FileExists(Path.Combine(d, f))
			select Path.Combine(d, f)).ToList();
		if (list4.Count > 0)
		{
			RedistItem redistItem3 = new RedistItem
			{
				Key = "dx-jun2010",
				Name = "DirectX End-User Runtime (June 2010)",
				Url = "https://download.microsoft.com/download/1/7/1/1718CCC4-6315-4D8E-9543-8E28A4E18C4C/dxwebsetup.exe",
				FileName = "dxwebsetup.exe"
			};
			redistItem3.MissingFiles.AddRange(list4);
			list.Add(redistItem3);
		}
		return list;
	}

	private static RepairPlan DiagnoseRuntimes(ISymptomHost h)
	{
		RepairPlan repairPlan = new RepairPlan
		{
			Kind = Symptom.Runtimes
		};
		repairPlan.Missing.AddRange(FindMissingRuntimes(h));
		if (repairPlan.Missing.Count == 0)
		{
			repairPlan.Findings.Add(L("Đủ VC++ 2015–2022 và DirectX June 2010.", "VC++ 2015–2022 and DirectX June 2010 are present."));
			repairPlan.Gate = RepairGate.NothingToDo;
			return repairPlan;
		}
		foreach (RedistItem item in repairPlan.Missing)
		{
			repairPlan.Findings.Add(L("Thiếu " + item.Name + ": " + string.Join(", ", item.MissingFiles.Select(Path.GetFileName).Distinct()), "Missing " + item.Name + ": " + string.Join(", ", item.MissingFiles.Select(Path.GetFileName).Distinct())));
			repairPlan.Steps.Add(L($"Tải {item.FileName} từ {item.Url}, kiểm chữ ký Microsoft, rồi mở trình cài (bạn tự đồng ý điều khoản của Microsoft)", $"Download {item.FileName} from {item.Url}, check the Microsoft signature, then open the installer (you accept Microsoft's terms yourself)"));
		}
		return repairPlan;
	}

	public static RepairReport Execute(RepairPlan plan, ISymptomHost h, Action<string> progress = null)
	{
		RepairReport rep = new RepairReport();
		RepairPlan repairPlan = Diagnose(plan.Kind, h);
		if (!repairPlan.CanRun)
		{
			Log(GateMessage(repairPlan.Gate));
			rep.After = repairPlan;
			return rep;
		}
		rep.Ran = true;
		switch (plan.Kind)
		{
		case Symptom.WindowsUpdate:
			RunWu(h, rep, Log);
			break;
		case Symptom.WindowsSearch:
			RunSearch(repairPlan, h, Log);
			break;
		case Symptom.MicrosoftStore:
			RunStore(repairPlan, h, Log);
			break;
		default:
			RunRuntimes(repairPlan, h, rep, Log);
			break;
		}
		rep.After = Diagnose(plan.Kind, h);
		rep.Verified = Verify(plan.Kind, rep.After, h);
		Log(rep.Verified ? L("Xác minh: đã ổn.", "Verified: OK.") : L("Xác minh: chưa ổn, xem các dòng trên.", "Verification: not OK yet, see the lines above."));
		return rep;
		void Log(string s)
		{
			rep.Log.Add(s);
			progress?.Invoke(s);
		}
	}

	private static bool NetStop(ISymptomHost h, string svc, Action<string> log)
	{
		ProcResult procResult = h.Runner.Run(Exe(h, "net.exe"), new string[3] { "stop", svc, "/y" }, 90000);
		bool flag = !h.Service(svc).Running;
		log(flag ? L("Đã dừng " + svc, "Stopped " + svc) : L($"Không dừng được {svc} (mã {procResult.ExitCode})", $"Could not stop {svc} (code {procResult.ExitCode})"));
		return flag;
	}

	private static bool NetStart(ISymptomHost h, string svc, Action<string> log)
	{
		ProcResult procResult = h.Runner.Run(Exe(h, "net.exe"), new string[2] { "start", svc }, 90000);
		bool running = h.Service(svc).Running;
		log(running ? L("Đã chạy " + svc, "Started " + svc) : L($"Không chạy được {svc} (mã {procResult.ExitCode})", $"Could not start {svc} (code {procResult.ExitCode})"));
		return running;
	}

	private static void RunWu(ISymptomHost h, RepairReport rep, Action<string> log)
	{
		bool flag = true;
		string[] wuServices = WuServices;
		foreach (string svc in wuServices)
		{
			flag &= NetStop(h, svc, log);
		}
		if (flag)
		{
			DateTime now = h.Now;
			wuServices = new string[2]
			{
				Path.Combine(h.WindowsDir, "SoftwareDistribution"),
				Path.Combine(Sys32(h), "catroot2")
			};
			foreach (string text in wuServices)
			{
				if (!h.DirectoryExists(text))
				{
					log(L("Bỏ qua " + text + ": không có", "Skipped " + text + ": not found"));
					continue;
				}
				string text2 = BackupName(Path.GetFileName(text), now);
				if (h.Rename(text, text2, out var error))
				{
					log(L("Đã đổi tên " + text + " → " + text2, "Renamed " + text + " → " + text2));
					continue;
				}
				log(L("Không đổi tên được " + text + ": " + error, "Could not rename " + text + ": " + error));
				break;
			}
		}
		else
		{
			log(L("Dịch vụ chưa dừng hẳn nên không đổi tên thư mục.", "Services did not stop, so no folders were renamed."));
		}
		foreach (string item in WuServices.Reverse())
		{
			NetStart(h, item, log);
		}
	}

	private static void RunSearch(RepairPlan p, ISymptomHost h, Action<string> log)
	{
		if (p.SearchDisabled)
		{
			ProcResult procResult = h.Runner.Run(Exe(h, "sc.exe"), new string[4] { "config", "WSearch", "start=", "delayed-auto" }, 30000);
			log(procResult.Ok ? L("Đã đặt WSearch về Tự động (khởi động trễ)", "Set WSearch to Automatic (delayed start)") : L($"Không đổi được kiểu khởi động WSearch (mã {procResult.ExitCode})", $"Could not change WSearch startup type (code {procResult.ExitCode})"));
		}
		if (h.Service("WSearch").Running)
		{
			NetStop(h, "WSearch", log);
		}
		ProcResult procResult2 = h.Runner.Run(Exe(h, "reg.exe"), new string[10] { "add", "HKLM\\SOFTWARE\\Microsoft\\Windows Search", "/v", "SetupCompletedSuccessfully", "/t", "REG_DWORD", "/d", "0", "/f", "/reg:64" }, 30000);
		log(procResult2.Ok ? L("Đã đặt SetupCompletedSuccessfully = 0", "Set SetupCompletedSuccessfully = 0") : L($"Không ghi được SetupCompletedSuccessfully (mã {procResult2.ExitCode})", $"Could not write SetupCompletedSuccessfully (code {procResult2.ExitCode})"));
		NetStart(h, "WSearch", log);
	}

	private static void RunStore(RepairPlan p, ISymptomHost h, Action<string> log)
	{
		ProcResult procResult = h.Runner.Run(Exe(h, "WSReset.exe"), Array.Empty<string>(), 180000);
		log(procResult.Ok ? L("Đã chạy wsreset", "Ran wsreset") : L($"wsreset lỗi (mã {procResult.ExitCode})", $"wsreset failed (code {procResult.ExitCode})"));
		string s = Path.Combine(p.StoreInstallLocation, "AppxManifest.xml");
		ProcResult procResult2 = h.Runner.Run(PowerShell(h), PsArgs("Add-AppxPackage -DisableDevelopmentMode -Register " + PsQuote(s)), 180000);
		log(procResult2.Ok ? L("Đã đăng ký lại gói Microsoft Store", "Re-registered the Microsoft Store package") : L($"Đăng ký lại Store lỗi (mã {procResult2.ExitCode}) {WingetLogic.Tail(procResult2.Err, 2)}", $"Store re-register failed (code {procResult2.ExitCode}) {WingetLogic.Tail(procResult2.Err, 2)}"));
	}

	private static void RunRuntimes(RepairPlan p, ISymptomHost h, RepairReport rep, Action<string> log)
	{
		foreach (RedistItem item in p.Missing)
		{
			string text = Path.Combine(h.TempDir, item.FileName);
			if (!IsAllowedInstallerUrl(item.Url))
			{
				log(L("Từ chối " + item.Url + ": không phải máy chủ Microsoft", "Refused " + item.Url + ": not a Microsoft server"));
				continue;
			}
			log(L("Đang tải " + item.FileName + "…", "Downloading " + item.FileName + "…"));
			DownloadResult downloadResult = h.Download(item.Url, text);
			if (!downloadResult.Ok)
			{
				log(L("Tải " + item.FileName + " lỗi: " + downloadResult.Error, "Download of " + item.FileName + " failed: " + downloadResult.Error));
				continue;
			}
			if (!IsAllowedInstallerUrl(downloadResult.FinalUrl))
			{
				log(L("Từ chối " + item.FileName + ": bị chuyển tới " + downloadResult.FinalUrl, "Refused " + item.FileName + ": redirected to " + downloadResult.FinalUrl));
				h.TryDelete(text);
				continue;
			}
			SignatureInfo signatureInfo = h.Signature(text);
			if (!signatureInfo.Trusted || !IsMicrosoftSubject(signatureInfo.Subject))
			{
				log(L($"Từ chối {item.FileName}: chữ ký không phải Microsoft hợp lệ ({signatureInfo.Subject})", $"Refused {item.FileName}: not a valid Microsoft signature ({signatureInfo.Subject})"));
				h.TryDelete(text);
				continue;
			}
			log(L("Chữ ký hợp lệ: " + signatureInfo.Subject + ". Đang mở trình cài…", "Valid signature: " + signatureInfo.Subject + ". Opening the installer…"));
			ProcResult procResult = h.Runner.Run(text, item.Args, 1800000, hidden: false);
			bool flag;
			bool flag2;
			if (procResult.Started && !procResult.TimedOut)
			{
				(flag, flag2) = InstallerExit(procResult.ExitCode);
			}
			else
			{
				flag = false;
				flag2 = false;
			}
			rep.RebootNeeded |= flag2;
			Action<string> action = log;
			string obj;
			if (flag)
			{
				obj = (flag2 ? L("Cài xong " + item.Name + ", cần khởi động lại máy", "Installed " + item.Name + "; restart required") : L("Cài xong " + item.Name, "Installed " + item.Name));
			}
			else
			{
				obj = ((procResult.ExitCode == 1602) ? L("Bạn đã huỷ cài " + item.Name, "You cancelled the " + item.Name + " setup") : L($"Cài {item.Name} lỗi (mã {procResult.ExitCode})", $"{item.Name} setup failed (code {procResult.ExitCode})"));
			}
			action(obj);
			h.TryDelete(text);
		}
	}

	public static bool Verify(Symptom kind, RepairPlan after, ISymptomHost h)
	{
		return kind switch
		{
			Symptom.WindowsUpdate => WuServices.All((string s) =>
			{
				SvcInfo svcInfo = h.Service(s);
				return svcInfo.Exists && !svcInfo.Disabled;
			}) && h.Service("cryptsvc").Running && h.Service("bits").Running, 
			Symptom.WindowsSearch => h.Service("WSearch").Running, 
			Symptom.MicrosoftStore => string.Equals(after.StoreStatus, "Ok", StringComparison.OrdinalIgnoreCase), 
			_ => after.Missing.Count == 0, 
		};
	}
}
