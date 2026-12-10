using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SysInfoWpf.Services.Phien5;
using SysInfoWpf.Services.Profiles;
using SysInfoWpf.Services.SoftwareCenter;
using SysInfoWpf.Services.SoftwareCenter.Install;
using SysInfoWpf.Services.SoftwareCenter.Inventory;

namespace SysInfoWpf.Services;

internal static class AppCenterService
{
	internal sealed record VersionFallback(string Gone, string Installed)
	{
		public (string Vi, string En) Note => WingetLogic.VersionFallbackNote(Gone, Installed);
	}

	internal static IProcRunner Runner = new RealProcRunner();

	private const int QuickMs = 120000;

	private const int ActionMs = 2700000;

	private static readonly object BootstrapGate = new object();

	public const string EnsureArg = "--ensure-winget";

	private static readonly HttpClient ManifestHttp = new HttpClient(new SocketsHttpHandler
	{
		AllowAutoRedirect = false,
		ConnectTimeout = TimeSpan.FromSeconds(15L)
	});

	private static string Exe => WingetLocator.Find();

	private static ProcResult Run(string[] args, int ms)
	{
		return Runner.Run(Exe, args, ms);
	}

	public static bool IsAvailable(out string version)
	{
		ProcResult procResult = Run(new string[1] { "--version" }, 10000);
		version = (procResult.Out ?? "").Trim();
		return WingetLogic.IsWingetVersion(procResult);
	}

	public static bool TryRegister()
	{
		return WingetLogic.RegisterAppInstaller(AppxNative.RegisterByFamilyName, InstallAppRuntime);
	}

	private static bool InstallAppRuntime(string version)
	{
		try
		{
			bool flag = RuntimeInformation.OSArchitecture == Architecture.Arm64;
			string text = Path.Combine(AdminWorkDir.Under("appruntime"), Guid.NewGuid().ToString("N").Substring(0, 12));
			if (!AdminWorkDir.Ensure(Path.GetDirectoryName(text)) || !AdminWorkDir.CreateFresh(text))
			{
				return false;
			}
			try
			{
				string text2 = Path.Combine(text, $"windowsappruntimeinstall-{version}-{(flag ? "arm64" : "x64")}.exe");
				using (CancellationTokenSource cancellationTokenSource = new CancellationTokenSource(TimeSpan.FromMinutes(10L)))
				{
					using HttpClient httpClient = new HttpClient
					{
						Timeout = TimeSpan.FromMinutes(10L)
					};
					using HttpResponseMessage httpResponseMessage = httpClient.GetAsync(WingetLogic.AppRuntimeInstallerUrl(version, flag), HttpCompletionOption.ResponseHeadersRead, cancellationTokenSource.Token).GetAwaiter().GetResult();
					if (!httpResponseMessage.IsSuccessStatusCode)
					{
						return false;
					}
					using Stream stream = httpResponseMessage.Content.ReadAsStream(cancellationTokenSource.Token);
					using FileStream destination = File.Create(text2);
					stream.CopyToAsync(destination, cancellationTokenSource.Token).GetAwaiter().GetResult();
				}
				using (new FileStream(text2, FileMode.Open, FileAccess.Read, FileShare.Read))
				{
					if (!IsMicrosoftSigned(text2))
					{
						return false;
					}
					return Runner.Run(text2, new string[1] { "--quiet" }, 600000).Ok;
				}
			}
			finally
			{
				try
				{
					Directory.Delete(text, recursive: true);
				}
				catch (Exception ex)
				{
					Diag.Silent("AppCenter.AppRuntimeDir", ex);
				}
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("AppCenter.AppRuntime", ex2);
			return false;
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

	public static string TryBootstrap()
	{
		lock (BootstrapGate)
		{
			try
			{
				string text = WingetLogic.BootstrapArch(RuntimeInformation.OSArchitecture, Environment.OSVersion.Version.Build);
				if (text == null)
				{
					return L("Windows này quá cũ hoặc không hỗ trợ App Installer.", "This Windows version is too old or does not support App Installer.");
				}
				string text2 = Path.Combine(AdminWorkDir.Under("appinstaller"), "1.29.380");
				if (!AdminWorkDir.Ensure(text2))
				{
					return L("Không tạo được thư mục an toàn để tải App Installer.", "Could not create a safe folder to download App Installer.");
				}
				string text3 = Path.Combine(text2, "Microsoft.DesktopAppInstaller_8wekyb3d8bbwe.msixbundle");
				string text4 = Path.Combine(text2, "DesktopAppInstaller_Dependencies.zip");
				if (!DownloadPinned("https://github.com/microsoft/winget-cli/releases/download/v1.29.380/Microsoft.DesktopAppInstaller_8wekyb3d8bbwe.msixbundle", text3, "65dea9c01ce08ee7b763366b27c0e651f97db857c11ca9b9c301826c10092f2e") || !DownloadPinned("https://github.com/microsoft/winget-cli/releases/download/v1.29.380/DesktopAppInstaller_Dependencies.zip", text4, "ba875afe9d190f61218985ac0292a99d1db710bf93e13c68944ca9d89f0d82d1"))
				{
					return L("Không tải được App Installer từ Microsoft (lỗi mạng hoặc tệp không khớp mã băm).", "Could not download App Installer from Microsoft (network error or file hash mismatch).");
				}
				List<string> list = new List<string>();
				string text5 = Path.Combine(text2, text);
				Directory.CreateDirectory(text5);
				using (ZipArchive zipArchive = ZipFile.OpenRead(text4))
				{
					foreach (string item in WingetLogic.BootstrapDependencyEntries(zipArchive.Entries.Select((ZipArchiveEntry e) => e.FullName), text))
					{
						string text6 = Path.Combine(text5, Path.GetFileName(item));
						zipArchive.GetEntry(item).ExtractToFile(text6, overwrite: true);
						list.Add(text6);
					}
				}
				if (list.Count == 0 || !IsMicrosoftSigned(text3) || !list.All(IsMicrosoftSigned))
				{
					return L("Tệp App Installer tải về không có chữ ký Microsoft hợp lệ, đã dừng để an toàn.", "The downloaded App Installer files lack a valid Microsoft signature; stopped for safety.");
				}
				if (!AppxNative.AddPackage(text3, list, 600000, out var error))
				{
					Diag.Log("AppCenter", "Warn", "bootstrap add: " + error);
					return L("Windows không cài được App Installer: " + error.Trim(), "Windows could not install App Installer: " + error.Trim());
				}
				return "";
			}
			catch (Exception ex)
			{
				Diag.Silent("AppCenter.bootstrap", ex);
				return L("Không cài được App Installer: " + ex.Message, "Could not install App Installer: " + ex.Message);
			}
		}
	}

	public static bool EnsureWinget()
	{
		try
		{
			if (WingetLocator.Find().Length > 0)
			{
				return true;
			}
			try
			{
				TryRegister();
			}
			catch (Exception ex)
			{
				Diag.Silent("AppCenter.ensure.reg", ex);
			}
			if (WingetLocator.Find().Length > 0)
			{
				return true;
			}
			string text = TryBootstrap();
			if (text.Length > 0)
			{
				Diag.Log("AppCenter", "Warn", "ensure-winget: " + text);
			}
			return WingetLocator.Find().Length > 0;
		}
		catch (Exception ex2)
		{
			Diag.Silent("AppCenter.ensure", ex2);
			return false;
		}
	}

	private static bool DownloadPinned(string url, string file, string sha256)
	{
		if (File.Exists(file) && WingetLogic.ShaMatches(Sha256Of(file), sha256))
		{
			return true;
		}
		string text = file + ".part";
		using (CancellationTokenSource cancellationTokenSource = new CancellationTokenSource(TimeSpan.FromMinutes(30L)))
		{
			using HttpClient httpClient = new HttpClient
			{
				Timeout = TimeSpan.FromMinutes(30L)
			};
			using HttpResponseMessage httpResponseMessage = httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationTokenSource.Token).GetAwaiter().GetResult();
			if (!httpResponseMessage.IsSuccessStatusCode)
			{
				return false;
			}
			using Stream stream = httpResponseMessage.Content.ReadAsStream(cancellationTokenSource.Token);
			using FileStream destination = File.Create(text);
			stream.CopyToAsync(destination, cancellationTokenSource.Token).GetAwaiter().GetResult();
		}
		if (!WingetLogic.ShaMatches(Sha256Of(text), sha256))
		{
			try
			{
				File.Delete(text);
			}
			catch (IOException)
			{
			}
			return false;
		}
		File.Move(text, file, overwrite: true);
		return true;
	}

	private static string Sha256Of(string path)
	{
		using FileStream source = File.OpenRead(path);
		return Convert.ToHexString(SHA256.HashData(source));
	}

	private static bool IsMicrosoftSigned(string path)
	{
		try
		{
			if (!UpdateSignature.IsTrustedFile(path))
			{
				return false;
			}
			using X509Certificate x509Certificate = X509Certificate.CreateFromSignedFile(path);
			return SymptomEngine.IsMicrosoftSubject(x509Certificate.Subject);
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static (List<WingetRow> Rows, ProcResult Result) Search(string query)
	{
		ProcResult procResult = Run(WingetLogic.SearchArgs(query), 120000);
		return (Rows: WingetLogic.ParseTable(procResult.Out, WingetTableKind.Search), Result: procResult);
	}

	public static (List<WingetRow> Rows, ProcResult Result) Installed()
	{
		ProcResult procResult = Run(WingetLogic.ListArgs(), 120000);
		return (Rows: WingetLogic.ParseTable(procResult.Out, WingetTableKind.List), Result: procResult);
	}

	public static (List<WingetRow> Rows, ProcResult Result, bool FromCache) InstalledCached()
	{
		string path = Path.Combine(AppPaths.Local, "software", "winget_list.json");
		string text = UninstallFingerprint.Compute();
		long num = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		InstalledListCache.Entry entry = InstalledListCache.Load(path);
		if (InstalledListCache.CanReuse(entry, text, num, InstalledListCache.MaxAge))
		{
			return (Rows: WingetLogic.ParseTable(entry.Out, WingetTableKind.List), Result: new ProcResult
			{
				Started = true,
				ExitCode = 0,
				Out = entry.Out
			}, FromCache: true);
		}
		var (item, procResult) = Installed();
		if (procResult.Ok && text.Length > 0)
		{
			InstalledListCache.Save(path, new InstalledListCache.Entry
			{
				Fingerprint = text,
				AtUnix = num,
				Out = procResult.Out
			});
		}
		return (Rows: item, Result: procResult, FromCache: false);
	}

	public static (List<WingetRow> Rows, ProcResult Result) InstalledOne(string id)
	{
		ProcResult procResult = Run(WingetLogic.ListOneArgs(id), 120000);
		return (Rows: WingetLogic.ParseTable(procResult.Out, WingetTableKind.List), Result: procResult);
	}

	public static (List<WingetRow> Rows, ProcResult Result) Upgrades()
	{
		ProcResult procResult = Run(WingetLogic.UpgradeListArgs(), 120000);
		return (Rows: WingetLogic.ParseTable(procResult.Out, WingetTableKind.Upgrade), Result: procResult);
	}

	public static (WingetShowInfo Info, ProcResult Result) Show(string id, string version = "")
	{
		ProcResult procResult = Run(WingetLogic.ShowArgs(id, version), 120000);
		return (Info: WingetLogic.ParseShow(procResult.Out), Result: procResult);
	}

	public static (ProcResult Result, bool Verified) Act(WingetAction action, string id, bool fromWingetSource, bool userAcceptedAgreements)
	{
		ProcResult item = Run(WingetLogic.ActionArgs(action, id, fromWingetSource, userAcceptedAgreements), 2700000);
		List<WingetRow> listAfter = WingetLogic.ParseTable(Run(WingetLogic.ListOneArgs(id), 120000).Out, WingetTableKind.List);
		return (Result: item, Verified: WingetLogic.VerifyAfter(action, id, listAfter));
	}

	public static (ProcResult Result, bool Verified) AutoAct(WingetAction action, string id, Action<WingetProgress> onProgress, string approvedVersion = "", string approvedArchitecture = "", bool interactive = false, bool userAccepted = false, bool force = false, string locale = "")
	{
		var (item, wingetVerify, _) = AutoActEx(action, id, onProgress, approvedVersion, approvedArchitecture, interactive, userAccepted, force, locale);
		return (Result: item, Verified: wingetVerify == WingetVerify.Verified);
	}

	public static (ProcResult Result, WingetVerify Verify, VersionFallback Fallback) AutoActEx(WingetAction action, string id, Action<WingetProgress> onProgress, string approvedVersion = "", string approvedArchitecture = "", bool interactive = false, bool userAccepted = false, bool force = false, string locale = "", string catalogScope = "", CancellationToken ct = default(CancellationToken), bool store = false)
	{
		if (approvedVersion == null)
		{
			approvedVersion = "";
		}
		if (locale == null)
		{
			locale = "";
		}
		if (store && !userAccepted)
		{
			return (Result: ProcResult.NotStarted("store: terms not accepted"), Verify: WingetVerify.NotFound, Fallback: null);
		}
		if (store)
		{
			approvedVersion = "";
			locale = "";
			catalogScope = "";
		}
		string text = (store ? "" : WingetLogic.ScopeFor(action, catalogScope, ElevationService.IsElevated));
		bool flag = WingetLogic.ScopeFor(catalogScope, elevated: false).Length == 0;
		string[] last = null;
		ProcResult procResult = Once(locale, text);
		if ((locale.Length > 0 || (flag && text.Length > 0)) && procResult.Started && !procResult.TimedOut && procResult.ExitCode == -1978335216 && !ct.IsCancellationRequested)
		{
			procResult = Once("", flag ? "" : text);
		}
		if (WingetLogic.IsSystemNotSupported(procResult, ct.IsCancellationRequested) && !store)
		{
			if (flag && text.Length > 0)
			{
				procResult = Once(locale, "");
			}
			if (WingetLogic.IsSystemNotSupported(procResult, ct.IsCancellationRequested))
			{
				ProcResult procResult2 = procResult;
				procResult = Exec(WingetLogic.WithInstallerType(last, "exe"));
				if (procResult.Started && procResult.ExitCode == -1978335216)
				{
					procResult = procResult2;
				}
			}
		}
		bool unpinned = false;
		if (WingetLogic.ShouldRetryWithoutVersion(last, procResult, ct.IsCancellationRequested))
		{
			Diag.Log("AppCenter", "Warn", id + " " + approvedVersion + " khong con tren winget (0x" + procResult.ExitCode.ToString("X8") + ") => thu ban moi nhat");
			procResult = Exec(WingetLogic.WithoutVersion(last));
			unpinned = true;
		}
		if (ct.IsCancellationRequested)
		{
			return (Result: procResult, Verify: WingetVerify.NotFound, Fallback: null);
		}
		string seenVersion = "";
		WingetVerify wingetVerify = Check();
		if (wingetVerify != WingetVerify.Verified && procResult.Started && !procResult.TimedOut && procResult.ExitCode == 0 && !ct.WaitHandle.WaitOne(4000))
		{
			wingetVerify = Check();
		}
		return (Result: procResult, Verify: wingetVerify, Fallback: (unpinned && wingetVerify == WingetVerify.Verified) ? new VersionFallback(approvedVersion, seenVersion) : null);
		WingetVerify Check()
		{
			List<WingetRow> list = WingetLogic.ParseTable(Run(WingetLogic.ListOneArgs(id), 120000).Out, WingetTableKind.List);
			seenVersion = list.FirstOrDefault((WingetRow x) => WingetLogic.SameId(x.Id, id))?.Version ?? "";
			if (!((approvedVersion.Length == 0) | unpinned))
			{
				return WingetLogic.VerifyInstalled(id, approvedVersion, list);
			}
			if (!WingetLogic.VerifyAfter(action, id, list))
			{
				return WingetVerify.NotFound;
			}
			return WingetVerify.Verified;
		}
		ProcResult Exec(string[] args)
		{
			last = args;
			WingetProgressParser parser = new WingetProgressParser();
			ProcResult procResult3 = PseudoConsoleRunner.Run(Exe, args, 2700000, (string s) =>
			{
				if (parser.Feed(s))
				{
					onProgress?.Invoke(parser.Current);
				}
			}, ct);
			if (!procResult3.Started && !ct.IsCancellationRequested)
			{
				return RunCancellable(args, 2700000, ct);
			}
			return procResult3;
		}
		ProcResult Once(string loc, string sc)
		{
			WingetAction action2 = action;
			bool store2 = store;
			string[] args;
			if (store)
			{
				args = StoreInstall.Args(action == WingetAction.Upgrade, id);
			}
			else
			{
				args = ((approvedVersion.Length == 0) ? WingetLogic.AutoArgs(action, id, force, loc, approvedArchitecture, userAccepted, sc) : WingetLogic.ApprovedArgs(action, id, approvedVersion, approvedArchitecture, interactive, userAccepted, force, loc, sc));
			}
			return Exec(WingetLogic.WithIncludePinned(action2, store2, args));
		}
	}

	private static ProcResult RunCancellable(string[] args, int ms, CancellationToken ct)
	{
		if (!(Runner is RealProcRunner) || !ct.CanBeCanceled)
		{
			return Run(args, ms);
		}
		try
		{
			ProcessStartInfo processStartInfo = new ProcessStartInfo
			{
				FileName = Exe,
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				StandardOutputEncoding = Encoding.UTF8,
				StandardErrorEncoding = Encoding.UTF8
			};
			foreach (string item in args)
			{
				processStartInfo.ArgumentList.Add(item);
			}
			using Process process = Process.Start(processStartInfo);
			if (process == null)
			{
				return ProcResult.NotStarted("Process.Start = null");
			}
			Task<string> task = process.StandardOutput.ReadToEndAsync();
			Task<string> task2 = process.StandardError.ReadToEndAsync();
			long num = Environment.TickCount64 + Math.Max(0, ms);
			bool flag = false;
			bool flag2 = false;
			long num2;
			do
			{
				num2 = num - Environment.TickCount64;
				if (process.WaitForExit((int)Math.Clamp(num2, 0L, 250L)))
				{
					flag = true;
					break;
				}
				if (ct.IsCancellationRequested)
				{
					flag2 = true;
					break;
				}
			}
			while (num2 > 0);
			if (!flag)
			{
				try
				{
					process.Kill(entireProcessTree: true);
				}
				catch (Exception ex)
				{
					Diag.Silent("AppCenter.RunCancellable.Kill", ex);
				}
				try
				{
					process.WaitForExit(2000);
				}
				catch (Exception)
				{
				}
			}
			string text = "";
			string text2 = "";
			try
			{
				if (task.Wait(3000))
				{
					text = task.Result ?? "";
				}
			}
			catch (Exception)
			{
			}
			try
			{
				if (task2.Wait(3000))
				{
					text2 = task2.Result ?? "";
				}
			}
			catch (Exception)
			{
			}
			int exitCode;
			if (flag)
			{
				exitCode = process.ExitCode;
			}
			else
			{
				exitCode = (flag2 ? 1223 : (-1));
			}
			return new ProcResult
			{
				Started = true,
				TimedOut = (!flag && !flag2),
				ExitCode = exitCode,
				Out = text,
				Err = (flag2 ? "cancelled" : text2)
			};
		}
		catch (Exception ex5)
		{
			return ProcResult.NotStarted(ex5.Message);
		}
	}

	public static async Task<WingetRouteDecision> PinnedRouteAsync(SoftwarePackage pkg, SoftwareVersion approvedWinget, bool upgrade, CancellationToken ct)
	{
		_ = 1;
		try
		{
			string[] roots = new string[2]
			{
				SoftwareInstallService.CacheRoot,
				TechnicianSettings.Load().SharedRootOrNull()
			};
			bool wingetAvailable = await Task.Run(() => IsAvailable(out var _), ct).ConfigureAwait(continueOnCapturedContext: false);
			WingetRouteDecision wingetRouteDecision = await WingetRoute.PlanAsync(ManifestHttp, pkg, approvedWinget, roots, upgrade, ct, wingetAvailable).ConfigureAwait(continueOnCapturedContext: false);
			Diag.Log("WingetPinned", "Info", (approvedWinget?.WingetId ?? "?") + " " + approvedWinget?.Version + " => " + wingetRouteDecision.Kind.ToString() + " " + wingetRouteDecision.Code);
			return wingetRouteDecision;
		}
		catch (Exception ex) when (!(ex is OperationCanceledException) || !ct.IsCancellationRequested)
		{
			Diag.Log("WingetPinned", "Warn", "route " + approvedWinget?.WingetId, ex);
			return new WingetRouteDecision
			{
				Kind = WingetRouteKind.WingetCli,
				Code = "route-error"
			};
		}
	}
}
