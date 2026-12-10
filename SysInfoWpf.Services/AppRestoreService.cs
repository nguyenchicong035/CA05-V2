using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Media;

namespace SysInfoWpf.Services;

public static class AppRestoreService
{
	public static List<AppRestoreEntry> Catalog()
	{
		return new List<AppRestoreEntry>
		{
			E("Máy tính (Calculator)", "Microsoft.WindowsCalculator", "9WZDNCRFHVN5"),
			E("Ảnh (Photos)", "Microsoft.Windows.Photos", "9WZDNCRFJBH4"),
			E("Microsoft Store", "Microsoft.WindowsStore", "9WZDNCRFJBMP"),
			E("Paint", "Microsoft.Paint", "9PCFS5B6T72H"),
			E("Notepad", "Microsoft.WindowsNotepad", "9MSMLRH6LZF3"),
			E("Công cụ cắt ảnh (Snipping Tool)", "Microsoft.ScreenSketch", "9MZ95KL8MR0L"),
			E("Máy ảnh (Camera)", "Microsoft.WindowsCamera", "9WZDNCRFJBBG"),
			E("Đồng hồ & Báo thức", "Microsoft.WindowsAlarms", "9WZDNCRFJ3PR"),
			E("Ghi âm (Sound Recorder)", "Microsoft.WindowsSoundRecorder", "9WZDNCRFHWKN"),
			E("Media Player", "Microsoft.ZuneMusic", "9WZDNCRFJ3PT"),
			E("Sticky Notes", "Microsoft.MicrosoftStickyNotes", "9NBLGGH4QGHW"),
			E("Windows Terminal", "Microsoft.WindowsTerminal", "9N0DX20HK701"),
			E("Trình cài ứng dụng (winget)", "Microsoft.DesktopAppInstaller", "9NBLGGH4NNS1"),
			E("Thời tiết (Weather)", "Microsoft.BingWeather", "9WZDNCRFJ3Q2"),
			E("Xbox", "Microsoft.GamingApp", "9MV0B5HZVK9Z"),
			E("Liên kết điện thoại (Phone Link)", "Microsoft.YourPhone", "9NMPJ99VJBWV")
		};
	}

	private static AppRestoreEntry E(string n, string pkg, string id)
	{
		return new AppRestoreEntry
		{
			Name = n,
			PackageName = pkg,
			StoreId = id
		};
	}

	public static async Task<bool> CheckAsync(IList<AppRestoreEntry> items)
	{
		Dictionary<string, string> map = await Task.Run(() => QueryInstalled(items.Select((AppRestoreEntry i) => i.PackageName)));
		if (map == null)
		{
			foreach (AppRestoreEntry item in items)
			{
				item.Checked = false;
				item.Message = (LanguageManager.IsEnglish ? "Could not check" : "Không kiểm tra được");
			}
			return false;
		}
		foreach (AppRestoreEntry it in items)
		{
			bool flag = (it.Installed = map.TryGetValue(it.PackageName, out var value));
			it.Message = null;
			it.Checked = true;
			if (flag && it.AppIcon == null)
			{
				string l = value;
				ImageSource imageSource = await Task.Run(() => AppIconResolver.FromAppx(l));
				if (imageSource != null)
				{
					it.AppIcon = imageSource;
				}
			}
		}
		return true;
	}

	private static Dictionary<string, string> QueryInstalled(IEnumerable<string> names)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		try
		{
			string text = string.Join(",", names.Select((string n) => "'" + n.Replace("'", "") + "'"));
			string ps = "$n=@(" + text + "); $r=@(Get-AppxPackage -ErrorAction Stop | Where-Object { $n -contains $_.Name } | Select-Object Name,InstallLocation); ConvertTo-Json -InputObject $r -Compress";
			string text2 = RunCapture("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Encode(ps), 60000);
			if (string.IsNullOrWhiteSpace(text2))
			{
				return null;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(text2.Trim());
			IEnumerable<JsonElement> enumerable2;
			if (jsonDocument.RootElement.ValueKind != JsonValueKind.Array)
			{
				IEnumerable<JsonElement> enumerable = new JsonElement[1] { jsonDocument.RootElement };
				enumerable2 = enumerable;
			}
			else
			{
				IEnumerable<JsonElement> enumerable = jsonDocument.RootElement.EnumerateArray();
				enumerable2 = enumerable;
			}
			foreach (JsonElement item in enumerable2)
			{
				string text3 = (item.TryGetProperty("Name", out var value) ? value.GetString() : null);
				string value2 = ((item.TryGetProperty("InstallLocation", out var value3) && value3.ValueKind == JsonValueKind.String) ? value3.GetString() : "");
				if (!string.IsNullOrEmpty(text3))
				{
					dictionary[text3] = value2;
				}
			}
			return dictionary;
		}
		catch (Exception ex)
		{
			Diag.Log("AppRestore", "Warn", "Đọc danh sách gói Appx lỗi: " + Diag.Reason(ex), ex);
			return null;
		}
	}

	public static async Task<AppRestoreStep> RestoreAsync(AppRestoreEntry it, IProgress<string> log)
	{
		it.Busy = true;
		try
		{
			it.Message = "Tìm gói còn trên máy…";
			bool flag = await Task.Run(() => RegisterLocal(it.PackageName));
			if (flag)
			{
				log?.Report("✓ " + it.Name + ": đăng ký lại từ gói có sẵn trên máy (không cần mạng).");
			}
			else if (string.Equals(it.PackageName, "Microsoft.WindowsStore", StringComparison.OrdinalIgnoreCase))
			{
				it.Message = "Đang cài lại Microsoft Store (wsreset -i)…";
				flag = await Task.Run(() => BloatwareService.RunProcess("wsreset.exe", "-i", 240000, null));
				log?.Report(flag ? ("✓ " + it.Name + ": đã yêu cầu Windows cài lại Store (có thể mất 1–3 phút, xuất hiện trong Start).") : ("✕ " + it.Name + ": wsreset -i thất bại."));
			}
			else
			{
				it.Message = "Đang tải bản chính chủ từ Microsoft Store…";
				flag = await Task.Run(() => BloatwareService.RunProcess("winget.exe", "install --id " + it.StoreId + " --source msstore --exact --accept-package-agreements --accept-source-agreements --silent", 420000, null));
				if (flag)
				{
					log?.Report("✓ " + it.Name + ": đã tải & cài qua winget (Microsoft Store).");
				}
			}
			if (flag)
			{
				return AppRestoreStep.Requested;
			}
			log?.Report("→ " + it.Name + ": không cài tự động được — mở trang Microsoft Store để bạn bấm Tải.");
			try
			{
				Process.Start(new ProcessStartInfo("ms-windows-store://pdp/?ProductId=" + it.StoreId)
				{
					UseShellExecute = true
				});
				it.Message = "Đã mở Microsoft Store — bấm Tải/Nhận";
				return AppRestoreStep.StoreOpened;
			}
			catch (Exception ex)
			{
				Diag.Log("AppRestore", "Warn", "Mở Microsoft Store lỗi: " + Diag.Reason(ex), ex);
				it.Message = (LanguageManager.IsEnglish ? "Could not open Microsoft Store" : "Không mở được Microsoft Store");
				return AppRestoreStep.StoreFailed;
			}
		}
		finally
		{
			it.Busy = false;
		}
	}

	private static bool RegisterLocal(string pkg)
	{
		string text = pkg.Replace("'", "");
		string ps = "$ErrorActionPreference='Stop';$p = Get-AppxPackage -AllUsers -Name '" + text + "' -ErrorAction SilentlyContinue | Sort-Object Version -Descending | Select-Object -First 1;$m = $null; if ($p -and $p.InstallLocation) { $m = Join-Path $p.InstallLocation 'AppxManifest.xml' };if (-not $m -or -not (Test-Path $m)) {  $v = Get-AppxProvisionedPackage -Online | Where-Object { $_.DisplayName -eq '" + text + "' } | Select-Object -First 1;  if ($v -and $v.InstallLocation) { $m = [Environment]::ExpandEnvironmentVariables($v.InstallLocation) } };if ($m -and (Test-Path $m)) { Add-AppxPackage -DisableDevelopmentMode -Register $m;   if (Get-AppxPackage -Name '" + text + "') { exit 0 } }; exit 1";
		return BloatwareService.RunProcess("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Encode(ps), 120000, null);
	}

	private static string Encode(string ps)
	{
		return Convert.ToBase64String(Encoding.Unicode.GetBytes(ps));
	}

	private static string RunCapture(string file, string args, int timeoutMs)
	{
		try
		{
			using Process process = Process.Start(new ProcessStartInfo(file, args)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				StandardOutputEncoding = Encoding.UTF8
			});
			if (process == null)
			{
				return null;
			}
			StringBuilder sb = new StringBuilder();
			process.OutputDataReceived += (object _, DataReceivedEventArgs e) =>
			{
				if (e.Data != null)
				{
					lock (sb)
					{
						sb.AppendLine(e.Data);
					}
				}
			};
			process.ErrorDataReceived += (object _, DataReceivedEventArgs __) =>
			{
			};
			process.BeginOutputReadLine();
			process.BeginErrorReadLine();
			if (!process.WaitForExit(timeoutMs))
			{
				try
				{
					process.Kill();
				}
				catch
				{
				}
				return null;
			}
			process.WaitForExit();
			lock (sb)
			{
				return sb.ToString();
			}
		}
		catch
		{
			return null;
		}
	}
}
