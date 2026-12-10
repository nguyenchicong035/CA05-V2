using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace SysInfoWpf.Services;

public static class StartupExtraService
{
	private sealed class TaskRow
	{
		public string P { get; set; }

		public string N { get; set; }

		public string S { get; set; }

		public string E { get; set; }
	}

	private const string RunOnceKey = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\RunOnce";

	private const string RunOnceKey32 = "SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\RunOnce";

	public const string LogonTasksScript = "$ErrorActionPreference='Stop'; try { $t = @(Get-ScheduledTask | Where-Object { @($_.Triggers | Where-Object { $_.CimClass.CimClassName -match 'Logon|Boot' }).Count -gt 0 } | ForEach-Object { [pscustomobject]@{ P = $_.TaskPath; N = $_.TaskName; S = \"$($_.State)\"; E = (@($_.Actions | ForEach-Object { \"$($_.Execute) $($_.Arguments)\".Trim() }) -join '; ') } }); ConvertTo-Json -InputObject $t -Compress -Depth 3 } catch { exit 2 }";

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static List<string> ReadRunOnce()
	{
		List<string> lines = new List<string>();
		Read(RegistryHive.CurrentUser, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\RunOnce", "HKCU");
		Read(RegistryHive.LocalMachine, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\RunOnce", "HKLM");
		Read(RegistryHive.LocalMachine, "SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\RunOnce", "HKLM (32-bit)");
		return lines;
		void Read(RegistryHive hive, string path, string label)
		{
			try
			{
				using RegistryKey registryKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
				using RegistryKey registryKey2 = registryKey.OpenSubKey(path, writable: false);
				if (registryKey2 != null)
				{
					string[] valueNames = registryKey2.GetValueNames();
					foreach (string text in valueNames)
					{
						lines.Add($"{label} · {((text.Length == 0) ? "(Default)" : text)}: {registryKey2.GetValue(text, "", RegistryValueOptions.DoNotExpandEnvironmentNames)}");
					}
				}
			}
			catch (Exception ex)
			{
				lines.Add(L(label + ": không đọc được (" + ex.Message + ")", label + ": could not read (" + ex.Message + ")"));
			}
		}
	}

	public static List<string> ParseLogonTasks(int exitCode, string json)
	{
		if (exitCode != 0 || string.IsNullOrWhiteSpace(json))
		{
			return null;
		}
		try
		{
			return (from r in JsonSerializer.Deserialize<List<TaskRow>>(json.Trim()) ?? new List<TaskRow>()
				where r != null
				orderby (r.P ?? "").StartsWith("\\Microsoft\\", StringComparison.OrdinalIgnoreCase) ? 1 : 0, r.P, r.N
				select $"[{r.S}] {r.P}{r.N}" + (string.IsNullOrWhiteSpace(r.E) ? "" : ("  →  " + r.E))).ToList();
		}
		catch
		{
			return null;
		}
	}

	public static Task<string> BuildReportAsync()
	{
		return Task.Run(() =>
		{
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.AppendLine(L("RunOnce (chạy 1 lần ở lần đăng nhập tới):", "RunOnce (runs once at the next sign-in):"));
			List<string> list = ReadRunOnce();
			if (list.Count == 0)
			{
				stringBuilder.AppendLine(L("  (trống)", "  (empty)"));
			}
			foreach (string item in list)
			{
				stringBuilder.AppendLine("  " + item);
			}
			stringBuilder.AppendLine();
			stringBuilder.AppendLine(L("Tác vụ Task Scheduler chạy lúc đăng nhập / khởi động:", "Task Scheduler tasks that run at sign-in / startup:"));
			List<string> list2 = ParseLogonTasks(RunPs("$ErrorActionPreference='Stop'; try { $t = @(Get-ScheduledTask | Where-Object { @($_.Triggers | Where-Object { $_.CimClass.CimClassName -match 'Logon|Boot' }).Count -gt 0 } | ForEach-Object { [pscustomobject]@{ P = $_.TaskPath; N = $_.TaskName; S = \"$($_.State)\"; E = (@($_.Actions | ForEach-Object { \"$($_.Execute) $($_.Arguments)\".Trim() }) -join '; ') } }); ConvertTo-Json -InputObject $t -Compress -Depth 3 } catch { exit 2 }", 30000, out var output), output);
			if (list2 == null)
			{
				stringBuilder.AppendLine(L("  ? Không đọc được danh sách tác vụ (lỗi hoặc hết giờ) — chưa xác minh.", "  ? Could not read the task list (error or timeout) — not verified."));
			}
			else if (list2.Count == 0)
			{
				stringBuilder.AppendLine(L("  (không có)", "  (none)"));
			}
			else
			{
				foreach (string item2 in list2.Take(80))
				{
					stringBuilder.AppendLine("  " + item2);
				}
				if (list2.Count > 80)
				{
					stringBuilder.AppendLine(L($"  ... và {list2.Count - 80} tác vụ khác", $"  ... and {list2.Count - 80} more tasks"));
				}
			}
			stringBuilder.AppendLine();
			stringBuilder.AppendLine(L("Chỉ xem — muốn đổi, dùng Task Scheduler (taskschd.msc) hoặc Registry Editor.", "View only — to change these, use Task Scheduler (taskschd.msc) or Registry Editor."));
			return stringBuilder.ToString().TrimEnd();
		});
	}

	private static int RunPs(string script, int timeoutMs, out string output)
	{
		output = "";
		try
		{
			using Process process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"), "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)))
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				StandardOutputEncoding = Encoding.UTF8
			});
			Task<string> task = process.StandardOutput.ReadToEndAsync();
			process.StandardError.ReadToEndAsync();
			if (!process.WaitForExit(timeoutMs))
			{
				try
				{
					process.Kill(entireProcessTree: true);
				}
				catch
				{
				}
				return -1;
			}
			output = task.Result;
			return process.ExitCode;
		}
		catch
		{
			return -1;
		}
	}
}
