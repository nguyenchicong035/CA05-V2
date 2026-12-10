using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using SysInfoWpf.Services.SoftwareCenter;
using SysInfoWpf.Services.SoftwareCenter.Install;
using SysInfoWpf.Services.SoftwareCenter.Trust;

namespace SysInfoWpf.Services.Uninstall;

internal static class AvCleanService
{
	private static List<AvTool> _tools;

	private static DateTime _toolsAt;

	public static string WorkDir => Path.Combine(AppPaths.Common, "avclean");

	private static string StatePath => Path.Combine(WorkDir, "state.json");

	public static DateTime BootUtc => DateTime.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64);

	public static bool NormalBoot
	{
		get
		{
			try
			{
				return GetSystemMetrics(67) == 0;
			}
			catch (Exception)
			{
				return true;
			}
		}
	}

	private static string SecureWorkDir()
	{
		return SecureDirs.Ensure("avclean") ?? throw new UnauthorizedAccessException("Unsafe avclean work folder.");
	}

	public static List<AvTool> Tools()
	{
		if (_tools != null && DateTime.UtcNow - _toolsAt < TimeSpan.FromMinutes(5L))
		{
			return _tools;
		}
		List<AvTool> tools = new List<AvTool>();
		try
		{
			CatalogLoadResult catalogLoadResult = SoftwareCenterService.LoadCachedCatalog();
			if (catalogLoadResult != null && catalogLoadResult.Trust?.Ok == true)
			{
				string text = File.ReadAllText(Path.Combine(AppPaths.Local, "software", "catalog.envelope")).Trim();
				int num = text.IndexOf('.');
				string text2 = ((num > 0) ? text.Substring(0, num) : text).Replace('-', '+').Replace('_', '/');
				text2 = text2.PadRight(text2.Length + (4 - text2.Length % 4) % 4, '=');
				byte[] array = Convert.FromBase64String(text2);
				if (string.IsNullOrEmpty(catalogLoadResult.Trust.PayloadSha256) || string.Equals(SignedBlob.Sha256Hex(array), catalogLoadResult.Trust.PayloadSha256, StringComparison.OrdinalIgnoreCase))
				{
					tools = AvCatalog.Parse(Encoding.UTF8.GetString(array));
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AvClean.Tools", ex);
		}
		_toolsAt = DateTime.UtcNow;
		return _tools = tools;
	}

	public static List<(string Name, string Exe)> WscProducts()
	{
		List<(string, string)> list = new List<(string, string)>();
		try
		{
			using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("root\\SecurityCenter2", "SELECT displayName, pathToSignedProductExe FROM AntiVirusProduct")
			{
				Options = 
				{
					Timeout = TimeSpan.FromSeconds(30L)
				}
			};
			foreach (ManagementObject item in managementObjectSearcher.Get())
			{
				using (item)
				{
					string text = (item["displayName"] as string) ?? "";
					string text2 = Environment.ExpandEnvironmentVariables((item["pathToSignedProductExe"] as string) ?? "");
					if (text.Length > 0 && !AvCleanLogic.IsDefender(text, text2))
					{
						list.Add((text, text2));
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AvClean.Wsc", ex);
		}
		return list;
	}

	public static AvCleanState LoadState()
	{
		try
		{
			return (SecureDirs.Ensure("avclean") != null && File.Exists(StatePath)) ? AvCleanState.FromJson(File.ReadAllText(StatePath)) : null;
		}
		catch (Exception ex)
		{
			Diag.Silent("AvClean.LoadState", ex);
			return null;
		}
	}

	public static void SaveState(AvCleanState s)
	{
		try
		{
			SecureWorkDir();
			s.BootUtc = BootUtc;
			s.SavedUtc = DateTime.UtcNow;
			File.WriteAllText(StatePath, s.ToJson());
		}
		catch (Exception ex)
		{
			Diag.Log("Uninstall", "Warn", "av state save", ex);
		}
	}

	public static void ClearState()
	{
		try
		{
			File.Delete(StatePath);
		}
		catch (Exception ex)
		{
			Diag.Silent("AvClean.ClearState", ex);
		}
	}

	public static async Task<(ToolVerdict Verdict, string Path, string Error)> DownloadAsync(AvTool t, IProgress<int> pct, CancellationToken ct)
	{
		string text = Path.Combine(WorkDir, t.Slug);
		string file = Path.Combine(text, "tool_" + t.Slug + ".exe");
		try
		{
			SecureWorkDir();
			Directory.CreateDirectory(text);
			long cap = ((t.Size > 0) ? t.Size : 314572800);
			using (HttpClient http = new HttpClient(new HttpClientHandler
			{
				AllowAutoRedirect = true
			})
			{
				Timeout = TimeSpan.FromMinutes(15L)
			})
			{
				http.DefaultRequestHeaders.UserAgent.ParseAdd("CA05-AvClean/1");
				using HttpResponseMessage resp = await http.GetAsync(t.ToolUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(continueOnCapturedContext: false);
				if (resp.RequestMessage?.RequestUri?.Scheme != Uri.UriSchemeHttps)
				{
					throw new HttpRequestException("not https");
				}
				resp.EnsureSuccessStatusCode();
				using Stream src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
				using FileStream dst = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None);
				byte[] buf = new byte[81920];
				long total = 0L;
				long len = resp.Content.Headers.ContentLength ?? t.Size;
				int num;
				while ((num = await src.ReadAsync(buf, ct).ConfigureAwait(continueOnCapturedContext: false)) > 0)
				{
					total += num;
					if (total > cap + 1)
					{
						throw new InvalidDataException("too large");
					}
					await dst.WriteAsync(buf.AsMemory(0, num), ct).ConfigureAwait(continueOnCapturedContext: false);
					if (len > 0)
					{
						pct?.Report((int)(total * 100 / len));
					}
				}
			}
			string text2;
			using (FileStream source = File.OpenRead(file))
			{
				text2 = Convert.ToHexString(SHA256.HashData(source)).ToLowerInvariant();
			}
			SignatureCheck signatureCheck = new WindowsInstallHost().CheckSignature(file);
			ToolVerdict toolVerdict = AvCleanLogic.Verify(t, new FileInfo(file).Length, text2, signatureCheck.Trusted, signatureCheck.Subject);
			Diag.Log("Uninstall", (toolVerdict == ToolVerdict.Ok) ? "Info" : "Warn", $"av tool {t.Slug}: {toolVerdict} sha={text2} signer={signatureCheck.Subject}");
			if (toolVerdict != ToolVerdict.Ok)
			{
				try
				{
					File.Delete(file);
				}
				catch (Exception)
				{
				}
				return (Verdict: toolVerdict, Path: "", Error: "");
			}
			return (Verdict: toolVerdict, Path: file, Error: "");
		}
		catch (OperationCanceledException)
		{
			try
			{
				File.Delete(file);
			}
			catch (Exception)
			{
			}
			throw;
		}
		catch (Exception ex4)
		{
			Diag.Log("Uninstall", "Warn", "av tool download " + t.Slug, ex4);
			try
			{
				File.Delete(file);
			}
			catch (Exception)
			{
			}
			return (Verdict: ToolVerdict.ShaMismatch, Path: "", Error: Diag.UserReason(ex4));
		}
	}

	public static bool StillValid(AvTool t, string path)
	{
		try
		{
			if (string.IsNullOrEmpty(path) || SecureDirs.Ensure("avclean") == null || !File.Exists(path) || !LeftoverRules.Inside(path, WorkDir))
			{
				return false;
			}
			string sha;
			using (FileStream source = File.OpenRead(path))
			{
				sha = Convert.ToHexString(SHA256.HashData(source)).ToLowerInvariant();
			}
			SignatureCheck signatureCheck = new WindowsInstallHost().CheckSignature(path);
			return AvCleanLogic.Verify(t, new FileInfo(path).Length, sha, signatureCheck.Trusted, signatureCheck.Subject) == ToolVerdict.Ok;
		}
		catch (Exception ex)
		{
			Diag.Silent("AvClean.StillValid", ex);
			return false;
		}
	}

	public static (bool WscStill, int Services, int Drivers, bool Folder, bool Key) Residue(AvCleanState s)
	{
		bool item = WscProducts().Any(((string Name, string Exe) p) => AvCleanLogic.IsAv(p.Name, "", new string[1] { s.Name }, Array.Empty<AvTool>()) || (AvCleanLogic.ToolFor(p.Name, Tools())?.Slug == s.Slug && s.Slug.Length > 0));
		List<DeepService> source = DeepSystem.ReadSystem(firewall: false).Services.Where((DeepService x) => s.Services.Contains(x.Name, StringComparer.OrdinalIgnoreCase) || DeepMatch.InAny(DeepMatch.ImageOf(x.Image, Environment.GetFolderPath(Environment.SpecialFolder.Windows)), s.Dirs)).ToList();
		bool item2 = s.Dirs.Any((string d) =>
		{
			try
			{
				return Directory.Exists(d);
			}
			catch (Exception)
			{
				return false;
			}
		});
		bool item3 = false;
		if (s.KeyName.Length > 0)
		{
			try
			{
				var (hKey, view) = RealDeepReg.Map(s.KeyRoot);
				using RegistryKey registryKey = RegistryKey.OpenBaseKey(hKey, view);
				using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\" + s.KeyName, writable: false);
				item3 = registryKey2 != null;
			}
			catch (Exception)
			{
			}
		}
		return (WscStill: item, Services: Enumerable.Count(source, (DeepService x) => !x.Driver), Drivers: Enumerable.Count(source, (DeepService x) => x.Driver), Folder: item2, Key: item3);
	}

	[DllImport("user32.dll")]
	private static extern int GetSystemMetrics(int i);

	private static (int Code, string Out) RunSys(string exe, string args, int ms = 60000)
	{
		try
		{
			using Process process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, exe), args)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			});
			if (process == null)
			{
				return (Code: -1, Out: "");
			}
			Task<string> task = process.StandardOutput.ReadToEndAsync();
			process.StandardError.ReadToEndAsync();
			if (!process.WaitForExit(ms))
			{
				try
				{
					process.Kill(entireProcessTree: true);
				}
				catch (Exception ex)
				{
					Diag.Silent("AvClean.RunSysKill", ex);
				}
				return (Code: -1, Out: "");
			}
			return (Code: process.ExitCode, Out: task.Wait(5000) ? task.Result : "");
		}
		catch (Exception ex2)
		{
			Diag.Log("Uninstall", "Warn", "run " + exe, ex2);
			return (Code: -1, Out: "");
		}
	}

	public static bool BitLockerOn()
	{
		try
		{
			using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("root\\CIMV2\\Security\\MicrosoftVolumeEncryption", "SELECT DriveLetter, ProtectionStatus FROM Win32_EncryptableVolume");
			foreach (ManagementObject item in managementObjectSearcher.Get())
			{
				using (item)
				{
					if (string.Equals(item["DriveLetter"] as string, Path.GetPathRoot(Environment.SystemDirectory)?.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) && Convert.ToInt32(item["ProtectionStatus"] ?? ((object)0)) == 1)
					{
						return true;
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AvClean.BitLocker", ex);
		}
		return false;
	}

	public static (string Vi, string En) ArmSafeMode(AvTool t, string toolPath, AvCleanState state)
	{
		string text = Path.Combine(WorkDir, "safemode_run.cmd");
		string systemDirectory = Environment.SystemDirectory;
		string drive = Path.GetPathRoot(systemDirectory)?.TrimEnd('\\') ?? "C:";
		foreach (SafeModeAction item in SafeModeLogic.Plan(BitLockerOn()))
		{
			switch (item)
			{
			case SafeModeAction.WriteScript:
				SecureWorkDir();
				File.WriteAllText(text, SafeModeLogic.Script(toolPath, t.Args), Encoding.ASCII);
				break;
			case SafeModeAction.RunOnceMain:
			case SafeModeAction.RunOnceBackup:
			{
				(string, string) tuple = SafeModeLogic.RunOnce(text, Path.Combine(systemDirectory, "cmd.exe"), Path.Combine(systemDirectory, "bcdedit.exe"))[(item != SafeModeAction.RunOnceMain) ? 1 : 0];
				using (RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
				{
					using RegistryKey registryKey2 = registryKey.CreateSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\RunOnce", writable: true);
					registryKey2.SetValue(tuple.Item1, tuple.Item2, RegistryValueKind.String);
				}
				break;
			}
			case SafeModeAction.SuspendBitLocker:
				if (RunSys("manage-bde.exe", SafeModeLogic.BitLockerArgs(drive)).Code != 0)
				{
					Undo();
					return (Vi: "Không tạm dừng được BitLocker — không vào Safe Mode", En: "Could not suspend BitLocker — not entering Safe Mode");
				}
				break;
			case SafeModeAction.SetSafeBoot:
				state.Stage = AvStage.SafeModeArmed;
				state.ToolPath = toolPath;
				SaveState(state);
				if (RunSys("bcdedit.exe", "/set {current} safeboot minimal").Code != 0)
				{
					Undo();
					state.Stage = AvStage.SafeModeCleared;
					SaveState(state);
					return (Vi: "Không đặt được chế độ Safe Mode (bcdedit)", En: "Could not set Safe Mode (bcdedit)");
				}
				break;
			}
		}
		Diag.Log("Uninstall", "Info", "av safemode armed " + t.Slug);
		return (Vi: "", En: "");
		static void Undo()
		{
			try
			{
				using RegistryKey registryKey3 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
				using RegistryKey registryKey4 = registryKey3.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\RunOnce", writable: true);
				registryKey4?.DeleteValue("*CA05AvClean", throwOnMissingValue: false);
				registryKey4?.DeleteValue("*CA05SafeBootOff", throwOnMissingValue: false);
			}
			catch (Exception ex)
			{
				Diag.Silent("AvClean.UndoRunOnce", ex);
			}
		}
	}

	public static void OnAppStart()
	{
		try
		{
			AvCleanState avCleanState = LoadState();
			if (avCleanState == null || !SafeModeLogic.ShouldClearOnStart(avCleanState.Stage, NormalBoot))
			{
				return;
			}
			int item = RunSys("bcdedit.exe", "/deletevalue {current} safeboot").Code;
			Diag.Log("Uninstall", "Info", "av safeboot clear on start: " + item);
			try
			{
				using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
				using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\RunOnce", writable: true);
				registryKey2?.DeleteValue("*CA05AvClean", throwOnMissingValue: false);
				registryKey2?.DeleteValue("*CA05SafeBootOff", throwOnMissingValue: false);
			}
			catch (Exception ex)
			{
				Diag.Silent("AvClean.StartRunOnce", ex);
			}
			if (item == 0 || ElevationService.IsElevated)
			{
				avCleanState.Stage = AvStage.SafeModeCleared;
				SaveState(avCleanState);
			}
		}
		catch (Exception ex2)
		{
			Diag.Log("Uninstall", "Warn", "av start guard", ex2);
		}
	}

	public static DefenderState Defender()
	{
		try
		{
			using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("root\\Microsoft\\Windows\\Defender", "SELECT AMRunningMode, RealTimeProtectionEnabled FROM MSFT_MpComputerStatus")
			{
				Options = 
				{
					Timeout = TimeSpan.FromSeconds(30L)
				}
			};
			using ManagementObjectCollection.ManagementObjectEnumerator managementObjectEnumerator = managementObjectSearcher.Get().GetEnumerator();
			if (managementObjectEnumerator.MoveNext())
			{
				ManagementObject managementObject = (ManagementObject)managementObjectEnumerator.Current;
				using (managementObject)
				{
					return DefenderLogic.Evaluate(managementObject["AMRunningMode"] as string, managementObject["RealTimeProtectionEnabled"] as bool?);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AvClean.Defender", ex);
		}
		return DefenderState.Unknown;
	}

	public static void OpenWindowsSecurity()
	{
		try
		{
			Process.Start(new ProcessStartInfo("windowsdefender://threat")
			{
				UseShellExecute = true
			})?.Dispose();
		}
		catch (Exception ex)
		{
			Diag.Silent("AvClean.OpenWinSec", ex);
		}
	}

	public static bool OpenAv(string exe)
	{
		try
		{
			if (string.IsNullOrEmpty(exe) || !File.Exists(exe))
			{
				return false;
			}
			Process.Start(new ProcessStartInfo(exe)
			{
				UseShellExecute = true
			})?.Dispose();
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("AvClean.OpenAv", ex);
			return false;
		}
	}

	public static bool Restart()
	{
		return RunSys("shutdown.exe", "/r /t 5 /c \"CA05\"", 10000).Code == 0;
	}
}
