using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace SysInfoWpf.Services;

public static class DefenderService
{
	public enum Tier
	{
		Admin,
		System,
		TrustedInstaller
	}

	private const string ReadScript = "$ErrorActionPreference='SilentlyContinue'\ntry { $s = Get-MpComputerStatus -ErrorAction Stop; 'AM=' + $s.AMServiceEnabled; 'RTP=' + $s.RealTimeProtectionEnabled; 'TAMPER=' + $s.IsTamperProtected; 'MODE=' + $s.AMRunningMode; 'AV=' + $s.AntivirusEnabled } catch { 'MPERR=' + ($_.Exception.Message -replace '[\\r\\n]+',' ') }\ntry { $p = Get-MpPreference -ErrorAction Stop; 'DRM=' + $p.DisableRealtimeMonitoring; foreach ($x in @($p.ExclusionPath)) { if ($x) { 'EXP=' + $x } }; foreach ($x in @($p.ExclusionProcess)) { if ($x) { 'EXPR=' + $x } } } catch { }\ntry { $a = @(Get-AppxPackage -AllUsers -Name Microsoft.SecHealthUI -ErrorAction Stop); 'SECUI=' + ($a.Count -gt 0) } catch { }\ntry { foreach ($v in Get-CimInstance -Namespace root/SecurityCenter2 -ClassName AntiVirusProduct -ErrorAction Stop) { 'AVP=' + $v.productState + '|' + $v.displayName + '|' + $v.pathToSignedReportingExe } } catch { }\ntry { 'DOMAIN=' + (Get-CimInstance Win32_ComputerSystem -ErrorAction Stop).PartOfDomain } catch { }\n";

	private static RegistryKey Hklm => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);

	private static string ProgramFiles64
	{
		get
		{
			string environmentVariable = Environment.GetEnvironmentVariable("ProgramW6432");
			if (environmentVariable == null || environmentVariable.Length <= 0)
			{
				return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
			}
			return environmentVariable;
		}
	}

	private static string PlatformDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows Defender", "Platform");

	private static string FollowupFlag => Path.Combine(AppPaths.Local, "defender_followup.flag");

	public static bool FollowupPending
	{
		get
		{
			try
			{
				return File.Exists(FollowupFlag) && (DateTime.Now - File.GetLastWriteTime(FollowupFlag)).TotalDays < 7.0;
			}
			catch (Exception)
			{
				return false;
			}
		}
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static Task<DefenderSnapshot> ReadSnapshotAsync()
	{
		return Task.Run(async () =>
		{
			DefenderSnapshot s = new DefenderSnapshot();
			try
			{
				ReadPolicies(s);
			}
			catch (Exception ex)
			{
				Diag.Silent("Defender.Policies", ex);
			}
			try
			{
				ReadLocal(s);
			}
			catch (Exception ex2)
			{
				Diag.Silent("Defender.Local", ex2);
			}
			try
			{
				ReadServices(s);
			}
			catch (Exception ex3)
			{
				Diag.Silent("Defender.Services", ex3);
			}
			try
			{
				ReadIfeo(s);
			}
			catch (Exception ex4)
			{
				Diag.Silent("Defender.Ifeo", ex4);
			}
			try
			{
				ReadFiles(s);
			}
			catch (Exception ex5)
			{
				Diag.Silent("Defender.Files", ex5);
			}
			try
			{
				s.MdmEnrolled = ReadMdm();
			}
			catch (Exception ex6)
			{
				Diag.Silent("Defender.Mdm", ex6);
			}
			try
			{
				Tuple<int, string, string> tuple = await RunPsAsync("$ErrorActionPreference='SilentlyContinue'\ntry { $s = Get-MpComputerStatus -ErrorAction Stop; 'AM=' + $s.AMServiceEnabled; 'RTP=' + $s.RealTimeProtectionEnabled; 'TAMPER=' + $s.IsTamperProtected; 'MODE=' + $s.AMRunningMode; 'AV=' + $s.AntivirusEnabled } catch { 'MPERR=' + ($_.Exception.Message -replace '[\\r\\n]+',' ') }\ntry { $p = Get-MpPreference -ErrorAction Stop; 'DRM=' + $p.DisableRealtimeMonitoring; foreach ($x in @($p.ExclusionPath)) { if ($x) { 'EXP=' + $x } }; foreach ($x in @($p.ExclusionProcess)) { if ($x) { 'EXPR=' + $x } } } catch { }\ntry { $a = @(Get-AppxPackage -AllUsers -Name Microsoft.SecHealthUI -ErrorAction Stop); 'SECUI=' + ($a.Count -gt 0) } catch { }\ntry { foreach ($v in Get-CimInstance -Namespace root/SecurityCenter2 -ClassName AntiVirusProduct -ErrorAction Stop) { 'AVP=' + $v.productState + '|' + $v.displayName + '|' + $v.pathToSignedReportingExe } } catch { }\ntry { 'DOMAIN=' + (Get-CimInstance Win32_ComputerSystem -ErrorAction Stop).PartOfDomain } catch { }\n", 90000);
				DefenderLogic.ApplyPsOutput(s, tuple.Item2);
				if (!s.Mp.AMServiceEnabled.HasValue && string.IsNullOrWhiteSpace(s.Mp.Error) && !string.IsNullOrWhiteSpace(tuple.Item3))
				{
					s.Mp.Error = FirstLine(tuple.Item3);
				}
			}
			catch (Exception ex7)
			{
				Diag.Silent("Defender.Ps", ex7);
				s.Mp.Error = Diag.Reason(ex7);
			}
			return s;
		});
	}

	private static void ReadPolicies(DefenderSnapshot s)
	{
		using RegistryKey registryKey = Hklm.OpenSubKey("SOFTWARE\\Policies\\Microsoft");
		if (registryKey == null)
		{
			return;
		}
		string[] array = new string[2] { "Windows Defender", "Windows Defender Security Center" };
		foreach (string text in array)
		{
			using RegistryKey registryKey2 = registryKey.OpenSubKey(text);
			if (registryKey2 != null)
			{
				WalkPolicy(registryKey2, text, s, 0);
			}
		}
	}

	private static void WalkPolicy(RegistryKey k, string rel, DefenderSnapshot s, int depth)
	{
		if (depth > 6)
		{
			return;
		}
		bool flag = rel.IndexOf("\\Exclusions\\", StringComparison.OrdinalIgnoreCase) >= 0;
		string[] valueNames = k.GetValueNames();
		foreach (string text in valueNames)
		{
			if (flag)
			{
				if (text.Length > 0)
				{
					s.PolicyExclusions.Add((rel, text));
				}
			}
			else
			{
				if (text.Length == 0)
				{
					continue;
				}
				try
				{
					RegistryValueKind valueKind = k.GetValueKind(text);
					if (valueKind == RegistryValueKind.DWord || valueKind == RegistryValueKind.QWord)
					{
						s.PolicyValues[rel + "\\" + text] = Convert.ToInt64(k.GetValue(text));
					}
				}
				catch (Exception)
				{
				}
			}
		}
		valueNames = k.GetSubKeyNames();
		foreach (string text2 in valueNames)
		{
			if (string.Equals(text2, "Policy Manager", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			try
			{
				using RegistryKey registryKey = k.OpenSubKey(text2);
				if (registryKey != null)
				{
					WalkPolicy(registryKey, rel + "\\" + text2, s, depth + 1);
				}
			}
			catch (Exception)
			{
			}
		}
	}

	private static void ReadLocal(DefenderSnapshot s)
	{
		string[] array = new string[3] { "DisableAntiSpyware", "DisableAntiVirus", "Real-Time Protection\\DisableRealtimeMonitoring" };
		foreach (string text in array)
		{
			long? num = ReadDword("SOFTWARE\\Microsoft\\Windows Defender" + (text.Contains('\\') ? ("\\" + text.Substring(0, text.LastIndexOf('\\'))) : ""), text.Substring(text.LastIndexOf('\\') + 1));
			if (num.HasValue)
			{
				s.LocalValues[text] = num.Value;
			}
		}
	}

	private static void ReadServices(DefenderSnapshot s)
	{
		DefenderLogic.ServiceDef[] services = DefenderLogic.Services;
		foreach (DefenderLogic.ServiceDef serviceDef in services)
		{
			using RegistryKey registryKey = Hklm.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\" + serviceDef.Name);
			if (registryKey == null)
			{
				s.ServiceStart[serviceDef.Name] = null;
				continue;
			}
			object obj = null;
			try
			{
				obj = registryKey.GetValue("Start");
			}
			catch (Exception)
			{
			}
			s.ServiceStart[serviceDef.Name] = ((obj is int num) ? num : (-1));
		}
	}

	private static void ReadIfeo(DefenderSnapshot s)
	{
		string[] array = new string[2] { "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Image File Execution Options", "SOFTWARE\\WOW6432Node\\Microsoft\\Windows NT\\CurrentVersion\\Image File Execution Options" };
		foreach (string text in array)
		{
			string[] ifeoExes = DefenderLogic.IfeoExes;
			foreach (string text2 in ifeoExes)
			{
				string text3 = text + "\\" + text2;
				using RegistryKey registryKey = Hklm.OpenSubKey(text3);
				string text4 = registryKey?.GetValue("Debugger") as string;
				if (!string.IsNullOrWhiteSpace(text4))
				{
					s.IfeoDebuggers.Add((text2, text3, text4));
				}
			}
		}
	}

	private static void ReadFiles(DefenderSnapshot s)
	{
		try
		{
			s.MsMpEngExists = File.Exists(Path.Combine(ProgramFiles64, "Windows Defender", "MsMpEng.exe"));
		}
		catch (Exception)
		{
		}
		try
		{
			s.PlatformDirExists = Directory.Exists(PlatformDir);
			if (s.PlatformDirExists == true)
			{
				List<string> list = (from d in Directory.GetDirectories(PlatformDir)
					where File.Exists(Path.Combine(d, "MsMpEng.exe"))
					select d).Select(Path.GetFileName).ToList();
				List<string> list2 = list.Where((string n) => n.Length > 0 && char.IsDigit(n[0])).ToList();
				s.PlatformVersions.AddRange((list2.Count > 0) ? list2 : list);
			}
		}
		catch (UnauthorizedAccessException)
		{
			s.PlatformDirExists = null;
		}
		catch (Exception)
		{
			s.PlatformDirExists = null;
		}
	}

	private static bool ReadMdm()
	{
		using RegistryKey registryKey = Hklm.OpenSubKey("SOFTWARE\\Microsoft\\Enrollments");
		if (registryKey == null)
		{
			return false;
		}
		string[] subKeyNames = registryKey.GetSubKeyNames();
		foreach (string name in subKeyNames)
		{
			using RegistryKey registryKey2 = registryKey.OpenSubKey(name);
			if (registryKey2 != null)
			{
				long? enrollmentState = ((registryKey2.GetValue("EnrollmentState") is int num) ? new long?(num) : ((long?)null));
				if (DefenderLogic.IsMdmEnrollment(registryKey2.GetValue("ProviderID") as string, enrollmentState))
				{
					return true;
				}
			}
		}
		return false;
	}

	private static long? ReadDword(string key, string value)
	{
		try
		{
			using RegistryKey registryKey = Hklm.OpenSubKey(key);
			object obj = registryKey?.GetValue(value);
			long? result;
			if (obj is int num)
			{
				result = num;
			}
			else
			{
				result = ((obj is long value2) ? new long?(value2) : ((long?)null));
			}
			return result;
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static bool ValueExists(string key, string value)
	{
		try
		{
			using RegistryKey registryKey = Hklm.OpenSubKey(key);
			return registryKey != null && registryKey.GetValueNames().Contains(value, StringComparer.OrdinalIgnoreCase);
		}
		catch (Exception)
		{
			return true;
		}
	}

	private static bool OpSatisfied(DefenderLogic.RegOp op)
	{
		if (!op.Delete)
		{
			return op.IsSatisfied(ReadDword(op.Key, op.Value));
		}
		return !ValueExists(op.Key, op.Value);
	}

	public static void SetFollowupPending(bool on)
	{
		try
		{
			if (on)
			{
				Directory.CreateDirectory(AppPaths.Local);
				File.WriteAllText(FollowupFlag, DateTime.Now.ToString("o"));
			}
			else if (File.Exists(FollowupFlag))
			{
				File.Delete(FollowupFlag);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Defender.Flag", ex);
		}
	}

	public static async Task<(string Dir, string Log)> BackupAsync(DefenderSnapshot s, IEnumerable<DefenderLogic.RegOp> ops)
	{
		StringBuilder sb = new StringBuilder();
		string dir = Path.Combine(AppPaths.Local, "DefenderBackup", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
		try
		{
			Directory.CreateDirectory(dir);
		}
		catch (Exception ex)
		{
			return (Dir: null, Log: L("✗ Không tạo được thư mục sao lưu: ", "✗ Could not create the backup folder: ") + Diag.Reason(ex));
		}
		List<string> list = new List<string> { "SOFTWARE\\Policies\\Microsoft\\Windows Defender", "SOFTWARE\\Policies\\Microsoft\\Windows Defender Security Center" };
		list.AddRange((ops ?? Enumerable.Empty<DefenderLogic.RegOp>()).Select((DefenderLogic.RegOp o) => o.Key));
		int n = 0;
		int ok = 0;
		foreach (string item in list.Distinct(StringComparer.OrdinalIgnoreCase))
		{
			using (RegistryKey registryKey = Hklm.OpenSubKey(item))
			{
				if (registryKey == null)
				{
					continue;
				}
			}
			n++;
			string file = Path.Combine(dir, $"{n:00}_{SafeName(item)}.reg");
			if ((await RunExeAsync(Path.Combine(Environment.SystemDirectory, "reg.exe"), $"export \"HKLM\\{item}\" \"{file}\" /y /reg:64", 30000)).Item1 == 0 && File.Exists(file))
			{
				ok++;
			}
		}
		try
		{
			List<string> list2 = DefenderLogic.AllExclusions(s).ToList();
			if (list2.Count > 0)
			{
				File.WriteAllLines(Path.Combine(dir, "exclusions.txt"), list2, Encoding.UTF8);
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("Defender.BackupExcl", ex2);
		}
		sb.AppendLine(L($"✓ Đã sao lưu {ok}/{n} khoá registry: {dir}", $"✓ Backed up {ok}/{n} registry keys: {dir}"));
		return (Dir: dir, Log: sb.ToString());
	}

	private static string SafeName(string key)
	{
		return new string((from ch in key.Substring(key.LastIndexOf('\\') + 1)
			select (!char.IsLetterOrDigit(ch) && ch != '.' && ch != '-') ? '_' : ch).ToArray());
	}

	public static async Task<(List<DefenderLogic.RegOp> Failed, string Log)> ApplyRegOpsAsync(IList<DefenderLogic.RegOp> ops, IProgress<string> progress = null)
	{
		StringBuilder sb = new StringBuilder();
		List<DefenderLogic.RegOp> pending = (ops ?? new List<DefenderLogic.RegOp>()).Where((DefenderLogic.RegOp o) => !OpSatisfied(o)).ToList();
		if (pending.Count == 0)
		{
			return (Failed: pending, Log: "");
		}
		progress?.Report(L("Ghi registry bằng quyền Admin…", "Writing the registry as Admin…"));
		foreach (DefenderLogic.RegOp item in pending)
		{
			try
			{
				using RegistryKey registryKey = Hklm.OpenSubKey(item.Key, writable: true);
				if (registryKey != null)
				{
					if (item.Delete)
					{
						registryKey.DeleteValue(item.Value, throwOnMissingValue: false);
					}
					else
					{
						registryKey.SetValue(item.Value, item.Dword, RegistryValueKind.DWord);
					}
				}
			}
			catch (Exception)
			{
			}
		}
		pending = pending.Where((DefenderLogic.RegOp o) => !OpSatisfied(o)).ToList();
		sb.AppendLine(L($"• Quyền Admin: còn {pending.Count} mục chưa ghi được", $"• Admin rights: {pending.Count} items still not written"));
		Tier[] array = new Tier[2]
		{
			Tier.System,
			Tier.TrustedInstaller
		};
		foreach (Tier tier in array)
		{
			if (pending.Count == 0)
			{
				break;
			}
			progress?.Report((tier == Tier.System) ? L("Ghi registry bằng tác vụ lịch SYSTEM…", "Writing the registry via a SYSTEM scheduled task…") : L("Ghi registry bằng tác vụ lịch TrustedInstaller…", "Writing the registry via a TrustedInstaller scheduled task…"));
			string innerScript = "$ErrorActionPreference='Continue'\n" + string.Join("\n", pending.Select((DefenderLogic.RegOp o) => "& " + o.ToRegExe() + " | Out-Null"));
			(bool, string) tuple = await RunAsTaskAsync(tier, innerScript);
			pending = pending.Where((DefenderLogic.RegOp o) => !OpSatisfied(o)).ToList();
			sb.AppendLine((tier == Tier.System) ? L($"• Tác vụ SYSTEM ({tuple.Item2}): còn {pending.Count} mục", $"• SYSTEM task ({tuple.Item2}): {pending.Count} items left") : L($"• Tác vụ TrustedInstaller ({tuple.Item2}): còn {pending.Count} mục", $"• TrustedInstaller task ({tuple.Item2}): {pending.Count} items left"));
		}
		foreach (DefenderLogic.RegOp item2 in pending)
		{
			sb.AppendLine(L("✗ Chưa ghi được: HKLM\\" + item2.Key + " › " + item2.Value, "✗ Not written: HKLM\\" + item2.Key + " › " + item2.Value));
		}
		return (Failed: pending, Log: sb.ToString());
	}

	private static async Task<(bool Ok, string Message)> RunAsTaskAsync(Tier tier, string innerScript)
	{
		string text = Convert.ToBase64String(Encoding.Unicode.GetBytes(innerScript));
		string text2 = ((tier == Tier.System) ? "NT AUTHORITY\\SYSTEM" : "NT SERVICE\\TrustedInstaller");
		string text3 = "CA05_DefenderOn_" + Guid.NewGuid().ToString("N").Substring(0, 12);
		List<KeyValuePair<string, string>> source = DefenderLogic.ParseKeyValues((await RunPsAsync(((tier == Tier.TrustedInstaller) ? "Start-Service TrustedInstaller -ErrorAction SilentlyContinue\n" : "") + "$n = '" + text3 + "'\n$exe = Join-Path $env:SystemRoot 'System32\\WindowsPowerShell\\v1.0\\powershell.exe'\n$a = New-ScheduledTaskAction -Execute $exe -Argument '-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + text + "'\n$p = New-ScheduledTaskPrincipal -UserId '" + text2 + "' -LogonType ServiceAccount -RunLevel Highest\ntry {\n  Register-ScheduledTask -TaskName $n -Action $a -Principal $p -Force -ErrorAction Stop | Out-Null\n  Start-ScheduledTask -TaskName $n -ErrorAction Stop\n  $i = 0\n  do { Start-Sleep -Milliseconds 500; $i++; $info = Get-ScheduledTaskInfo -TaskName $n; $st = (Get-ScheduledTask -TaskName $n).State }\n  while ($i -lt 240 -and ($st -eq 'Running' -or $info.LastTaskResult -eq 267011 -or $info.LastTaskResult -eq 267009))\n  'RESULT=' + $info.LastTaskResult\n} catch { 'ERR=' + ($_.Exception.Message -replace '[\\r\\n]+',' ') }\nfinally { Unregister-ScheduledTask -TaskName $n -Confirm:$false -ErrorAction SilentlyContinue }\n", 180000)).Item2);
		string value = source.LastOrDefault((KeyValuePair<string, string> x) => x.Key == "ERR").Value;
		string value2 = source.LastOrDefault((KeyValuePair<string, string> x) => x.Key == "RESULT").Value;
		if (!string.IsNullOrEmpty(value))
		{
			return (Ok: false, Message: L("lỗi: ", "error: ") + value);
		}
		if (value2 == "0")
		{
			return (Ok: true, Message: L("chạy xong", "finished"));
		}
		return (Ok: false, Message: (value2 == null) ? L("không chạy được", "did not run") : L("mã " + value2, "code " + value2));
	}

	public static async Task<string> RemovePreferenceExclusionsAsync(DefenderSnapshot s)
	{
		var (list, list2) = DefenderLogic.PreferenceExclusionsToRemove(s);
		if (list.Count == 0 && list2.Count == 0)
		{
			return "";
		}
		StringBuilder sb = new StringBuilder();
		foreach (KeyValuePair<string, string> item in DefenderLogic.ParseKeyValues((await RunPsAsync(string.Join("\n", list.Select((string p) => $"try {{ Remove-MpPreference -ExclusionPath {DefenderLogic.PsQuote(p)} -ErrorAction Stop; 'OK=' + {DefenderLogic.PsQuote(p)} }} catch {{ 'FAIL=' + {DefenderLogic.PsQuote(p)} }}").Concat(list2.Select((string p) => $"try {{ Remove-MpPreference -ExclusionProcess {DefenderLogic.PsQuote(p)} -ErrorAction Stop; 'OK=' + {DefenderLogic.PsQuote(p)} }} catch {{ 'FAIL=' + {DefenderLogic.PsQuote(p)} }}"))), 60000)).Item2))
		{
			sb.AppendLine((item.Key == "OK") ? L("✓ Đã gỡ loại trừ: " + item.Value, "✓ Exclusion removed: " + item.Value) : L("✗ Chưa gỡ được loại trừ (dịch vụ Defender chưa chạy?): " + item.Value, "✗ Could not remove exclusion (Defender service not running?): " + item.Value));
		}
		return sb.ToString();
	}

	public static async Task<string> StartServicesAsync()
	{
		Tuple<int, string, string> tuple = await RunPsAsync("foreach ($n in 'WinDefend','WdNisSvc','SecurityHealthService','wscsvc') { try { Start-Service -Name $n -ErrorAction Stop; 'OK=' + $n } catch { 'FAIL=' + $n + ': ' + ($_.Exception.Message -replace '[\\r\\n]+',' ') } }\nStart-Sleep -Seconds 4", 90000);
		StringBuilder stringBuilder = new StringBuilder();
		foreach (KeyValuePair<string, string> item in DefenderLogic.ParseKeyValues(tuple.Item2))
		{
			stringBuilder.AppendLine((item.Key == "OK") ? L("✓ Dịch vụ " + item.Value + " đang chạy", "✓ Service " + item.Value + " is running") : L("✗ Chưa khởi động được " + item.Value, "✗ Could not start " + item.Value));
		}
		return stringBuilder.ToString();
	}

	public static async Task<(bool Ok, string Log)> ReRegisterSecurityAppAsync()
	{
		List<KeyValuePair<string, string>> source = DefenderLogic.ParseKeyValues((await RunPsAsync("$m = @()\ntry { $m += @(Get-AppxPackage -AllUsers -Name Microsoft.SecHealthUI -ErrorAction Stop | ForEach-Object { Join-Path $_.InstallLocation 'AppxManifest.xml' }) } catch { }\n$m += @(Get-ChildItem -Path (Join-Path $env:SystemRoot 'SystemApps') -Filter 'Microsoft.Windows.SecHealthUI*' -Directory -ErrorAction SilentlyContinue | ForEach-Object { Join-Path $_.FullName 'AppxManifest.xml' })\n$m += @(Get-ChildItem -Path (Join-Path $env:ProgramFiles 'WindowsApps') -Filter 'Microsoft.SecHealthUI_*' -Directory -ErrorAction SilentlyContinue | ForEach-Object { Join-Path $_.FullName 'AppxManifest.xml' })\n$m = @($m | Where-Object { $_ -and (Test-Path $_) } | Select-Object -Unique)\nif ($m.Count -eq 0) { 'NONE=1' }\nforeach ($x in $m) { try { Add-AppxPackage -Register $x -DisableDevelopmentMode -ErrorAction Stop; 'OK=' + $x } catch { 'FAIL=' + ($_.Exception.Message -replace '[\\r\\n]+',' ') } }", 180000)).Item2);
		if (source.Any((KeyValuePair<string, string> x) => x.Key == "NONE"))
		{
			return (Ok: false, Log: L("✗ Ứng dụng Bảo mật Windows đã bị gỡ hẳn, không còn gói để đăng ký lại — chạy Windows Update hoặc cài đè Windows.", "✗ The Windows Security app was removed completely; no package left to re-register — run Windows Update or do an in-place upgrade."));
		}
		bool flag = source.Any((KeyValuePair<string, string> x) => x.Key == "OK");
		return (Ok: flag, Log: flag ? L("✓ Đã đăng ký lại ứng dụng Bảo mật Windows", "✓ Windows Security app re-registered") : (L("✗ Đăng ký lại ứng dụng Bảo mật Windows không thành công: ", "✗ Re-registering the Windows Security app failed: ") + source.FirstOrDefault((KeyValuePair<string, string> x) => x.Key == "FAIL").Value));
	}

	public static async Task<(bool Ok, string Log)> UpdatePlatformAsync()
	{
		string text = Path.Combine(ProgramFiles64, "Windows Defender", "MpCmdRun.exe");
		if (File.Exists(text) && (await RunExeAsync(text, "-SignatureUpdate", 600000)).Item1 == 0)
		{
			return (Ok: true, Log: L("✓ Đã cập nhật nền tảng / mẫu nhận diện (MpCmdRun -SignatureUpdate)", "✓ Platform / signatures updated (MpCmdRun -SignatureUpdate)"));
		}
		bool flag = DefenderLogic.ParseKeyValues((await RunPsAsync("Update-MpSignature -UpdateSource MicrosoftUpdateServer -ErrorAction Stop; 'OK=1'", 600000)).Item2).Any((KeyValuePair<string, string> x) => x.Key == "OK");
		return (Ok: flag, Log: flag ? L("✓ Đã cập nhật mẫu nhận diện (Update-MpSignature)", "✓ Signatures updated (Update-MpSignature)") : L("✗ Chưa cập nhật được nền tảng Defender — mở Windows Update và cài mọi bản cập nhật (gồm Microsoft Defender Antivirus).", "✗ Could not update the Defender platform — open Windows Update and install every update (including Microsoft Defender Antivirus)."));
	}

	public static async Task<string> EnableRealtimeAsync()
	{
		Dictionary<string, string> dictionary = DefenderLogic.ParseKeyValues((await RunPsAsync("try { Set-MpPreference -DisableRealtimeMonitoring $false -ErrorAction Stop; 'RTP=OK' } catch { 'RTP=FAIL' }\ntry { Update-MpSignature -ErrorAction Stop; 'SIG=OK' } catch { 'SIG=FAIL' }", 600000)).Item2).ToDictionary((KeyValuePair<string, string> x) => x.Key, (KeyValuePair<string, string> x) => x.Value, StringComparer.OrdinalIgnoreCase);
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine((dictionary.TryGetValue("RTP", out var value) && value == "OK") ? L("✓ Set-MpPreference -DisableRealtimeMonitoring $false", "✓ Set-MpPreference -DisableRealtimeMonitoring $false") : L("✗ Chưa bật được bảo vệ thời gian thực (Set-MpPreference lỗi)", "✗ Could not turn on real-time protection (Set-MpPreference failed)"));
		stringBuilder.AppendLine((dictionary.TryGetValue("SIG", out var value2) && value2 == "OK") ? L("✓ Đã cập nhật mẫu nhận diện", "✓ Signatures updated") : L("⚠ Chưa cập nhật được mẫu nhận diện (cần mạng)", "⚠ Could not update signatures (needs internet)"));
		try
		{
			Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -WindowStyle Hidden -Command \"Start-MpScan -ScanType QuickScan\"")
			{
				UseShellExecute = false,
				CreateNoWindow = true
			})?.Dispose();
			stringBuilder.AppendLine(L("✓ Đã bắt đầu quét nhanh (chạy nền)", "✓ Quick scan started (in the background)"));
		}
		catch (Exception ex)
		{
			Diag.Silent("Defender.Scan", ex);
		}
		return stringBuilder.ToString();
	}

	public static bool Restart()
	{
		try
		{
			Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 5 /c \"CA05\"")
			{
				UseShellExecute = false,
				CreateNoWindow = true
			})?.Dispose();
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("Defender.Restart", ex);
			return false;
		}
	}

	private static string FirstLine(string s)
	{
		return (from x in (s ?? "").Replace("\r", "").Split('\n')
			select x.Trim()).FirstOrDefault((string x) => x.Length > 0) ?? "";
	}

	private static Task<Tuple<int, string, string>> RunPsAsync(string script, int timeoutMs)
	{
		string text = Convert.ToBase64String(Encoding.Unicode.GetBytes("[Console]::OutputEncoding=[Text.Encoding]::UTF8\n" + script));
		string text2 = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
		return RunExeAsync(File.Exists(text2) ? text2 : "powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + text, timeoutMs, Encoding.UTF8);
	}

	private static Task<Tuple<int, string, string>> RunExeAsync(string exe, string args, int timeoutMs, Encoding enc = null)
	{
		return Task.Run(() =>
		{
			try
			{
				using Process process = Process.Start(new ProcessStartInfo(exe, args)
				{
					UseShellExecute = false,
					CreateNoWindow = true,
					RedirectStandardOutput = true,
					RedirectStandardError = true,
					StandardOutputEncoding = (enc ?? ProcUtil.OemEncoding()),
					StandardErrorEncoding = (enc ?? ProcUtil.OemEncoding())
				});
				if (process == null)
				{
					return Tuple.Create(-1, "", "");
				}
				string text = ProcUtil.Read(process, timeoutMs, out var stderr);
				int item = -2;
				try
				{
					item = (process.HasExited ? process.ExitCode : (-2));
				}
				catch (Exception)
				{
				}
				return Tuple.Create(item, text ?? "", stderr ?? "");
			}
			catch (Exception ex2)
			{
				return Tuple.Create(-3, "", ex2.Message);
			}
		});
	}
}
