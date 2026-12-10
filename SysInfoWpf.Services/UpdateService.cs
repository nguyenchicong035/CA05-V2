using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using SysInfoWpf.Services.SettingsFile;

namespace SysInfoWpf.Services;

public sealed class UpdateService
{
	private const long MaxDownloadBytes = 524288000L;

	private const long MaxExtractBytes = 1073741824L;

	private const int MaxZipEntries = 20000;

	private const int IdleTimeoutMs = 60000;

	private const int SilentRetryMs = 300000;

	private static readonly HttpClient Http = CreateClient();

	private static readonly SemaphoreSlim PackageGate = new SemaphoreSlim(1, 1);

	private static volatile RemoteUpdateInfo _pending;

	private static string _lastKey;

	private static readonly object StateLock = new object();

	private static int _silentBusy;

	private static long _silentNextTry;

	public const string GitHubRepo = "nguyenchicong035/CA05-V2";

	private const string GitHubReleasesUrl = "https://api.github.com/repos/nguyenchicong035/CA05-V2/releases?per_page=20";

	private const string GitHubAssemblyInfoUrl = "https://raw.githubusercontent.com/nguyenchicong035/CA05-V2/main/Properties/AssemblyInfo.cs";

	private static int _ghBusy;

	private static long _ghLastTick;

	public const string PostUpdateArg = "--post-update";

	private static readonly SecurityIdentifier AdminsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);

	private static readonly SecurityIdentifier SystemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);

	private static readonly SecurityIdentifier TrustedInstallerSid = new SecurityIdentifier("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464");

	private static readonly Lazy<SecurityIdentifier> UnsplitAdminUser = new Lazy<SecurityIdentifier>(LoadUnsplitAdminUser);

	public IProgress<string> Status { get; set; }

	public static RemoteUpdateInfo PendingUpdate => _pending;

	public static bool HasPendingUpdate => _pending != null;

	private static string QaDataDir
	{
		get
		{
			if (!Path.IsPathRooted(AppPaths.Common))
			{
				return Path.Combine(ProgramDataDir(), "CA05");
			}
			return AppPaths.Common;
		}
	}

	private static string UpdateRoot => Path.Combine(QaDataDir, "update");

	public static string PackagePath => Path.Combine(UpdateRoot, "package.tmp");

	private static string OkFlagPath => Path.Combine(UpdateRoot, "update.ok");

	private static string SwapLogPath => Path.Combine(UpdateRoot, "swap.log");

	private static string LegacyPackagePath => Path.Combine(Path.GetTempPath(), "HNQA_LapTest_update.tmp");

	private static string LegacyExtractedExePath => Path.Combine(Path.GetTempPath(), "HNQA_LapTest_update.exe.new");

	private static string LegacyOkFlagPath => Path.Combine(Path.GetTempPath(), "HNQA_LapTest_update.ok");

	private static string LegacySwapScriptPath => Path.Combine(Path.GetTempPath(), "HNQA_LapTest_swap.ps1");

	private static string LegacySetupPathPrefix => Path.Combine(Path.GetTempPath(), "HNQA_LapTest_setup");

	public static event Action<RemoteUpdateInfo> UpdateAvailable;

	public static event Action UpdateWithdrawn;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private void Say(string vi, string en)
	{
		Status?.Report(L(vi, en));
	}

	private static string Mb(long b)
	{
		return ((double)b / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture);
	}

	private static HttpClient CreateClient()
	{
		return new HttpClient(new SocketsHttpHandler
		{
			AllowAutoRedirect = true,
			MaxAutomaticRedirections = 3,
			PooledConnectionLifetime = TimeSpan.FromMinutes(5L),
			PooledConnectionIdleTimeout = TimeSpan.FromSeconds(60L),
			MaxConnectionsPerServer = 4
		})
		{
			Timeout = TimeSpan.FromSeconds(15L),
			DefaultRequestHeaders = 
			{
				UserAgent = 
				{
					new ProductInfoHeaderValue("CA05-MoRong", AppTelemetryService.AppVersion())
				}
			}
		};
	}

	public static void OnRemoteUpdate(RemoteUpdateInfo u)
	{
		try
		{
			if (!IsActionable(u))
			{
				bool flag;
				lock (StateLock)
				{
					flag = _lastKey != null;
					_lastKey = null;
					_pending = null;
				}
				if (flag)
				{
					RaiseWithdrawn();
				}
				return;
			}
			InlineArray9<object> buffer = default;
			buffer[0] = u.LatestVersion;
			buffer[1] = u.DownloadUrl;
			buffer[2] = u.Sha256;
			buffer[3] = u.CheckSha256;
			buffer[4] = u.PackageType;
			buffer[5] = u.Mandatory;
			buffer[6] = u.SilentDownload;
			buffer[7] = u.MinRequiredVersion;
			buffer[8] = u.Changelog;
			string text = string.Join("|", (ReadOnlySpan<object?>)buffer);
			bool flag2;
			lock (StateLock)
			{
				flag2 = !string.Equals(_lastKey, text, StringComparison.Ordinal);
				_lastKey = text;
				_pending = u;
			}
			if (flag2)
			{
				RaiseAvailable(u);
			}
			if (u.SilentDownload && !IsBrowserLink(u) && (u.Mandatory || AppSettings.AutoCheckUpdates))
			{
				StartSilentDownload(u);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Update.OnRemoteUpdate", ex);
		}
	}

	private static void RaiseAvailable(RemoteUpdateInfo u)
	{
		Action<RemoteUpdateInfo> updateAvailable = UpdateAvailable;
		if (updateAvailable == null)
		{
			return;
		}
		Delegate[] invocationList = updateAvailable.GetInvocationList();
		foreach (Delegate obj in invocationList)
		{
			try
			{
				((Action<RemoteUpdateInfo>)obj)(u);
			}
			catch (Exception ex)
			{
				Diag.Log("Update", "Warn", "Xử lý sự kiện UpdateAvailable lỗi: " + Diag.Reason(ex), ex);
			}
		}
	}

	private static void RaiseWithdrawn()
	{
		Action updateWithdrawn = UpdateWithdrawn;
		if (updateWithdrawn == null)
		{
			return;
		}
		Delegate[] invocationList = updateWithdrawn.GetInvocationList();
		foreach (Delegate obj in invocationList)
		{
			try
			{
				((Action)obj)();
			}
			catch (Exception ex)
			{
				Diag.Log("Update", "Warn", "Xử lý sự kiện UpdateWithdrawn lỗi: " + Diag.Reason(ex), ex);
			}
		}
	}

	public static bool IsActionable(RemoteUpdateInfo u)
	{
		if (u == null || !u.HasUpdate || string.IsNullOrWhiteSpace(u.DownloadUrl))
		{
			return false;
		}
		if (AppTelemetryService.HttpUrl(u.DownloadUrl) == null)
		{
			return false;
		}
		if (IsBrowserLink(u))
		{
			if (!UpdateInstallLogic.IsTrustedBrowserLink(u.DownloadUrl))
			{
				return false;
			}
		}
		else
		{
			string text = NormalizeSha(u.Sha256);
			if (!IsHttpsUrl(u.DownloadUrl) || text.Length != 64 || !IsHex(text))
			{
				return false;
			}
		}
		if (TryParseVersion(u.LatestVersion, out var v) && TryParseVersion(AppTelemetryService.AppVersion(), out var v2))
		{
			return Normalize(v) > Normalize(v2);
		}
		return false;
	}

	private static bool IsBrowserLink(RemoteUpdateInfo u)
	{
		return string.Equals(u?.PackageType, "browser_link", StringComparison.OrdinalIgnoreCase);
	}

	private static string NormalizeSha(string s)
	{
		return (s ?? "").Trim().Replace(" ", "");
	}

	private static bool TryParseVersion(string s, out Version v)
	{
		v = null;
		if (string.IsNullOrWhiteSpace(s))
		{
			return false;
		}
		Match match = Regex.Match(s.Trim(), "^[vV]?(\\d+(?:\\.\\d+){1,3})");
		if (!match.Success)
		{
			return false;
		}
		return Version.TryParse(match.Groups[1].Value, out v);
	}

	public static async Task CheckGitHubInBackground(CancellationToken ct = default)
	{
		try
		{
			long tick = Environment.TickCount64;
			long prev = Interlocked.Read(in _ghLastTick);
			if (prev != 0 && tick - prev < 300000)
			{
				return;
			}
			await CheckGitHubAsync(force: false, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception ex)
		{
			Diag.Silent("Update.CheckGitHubBg", ex);
		}
	}

	public static async Task<(bool Ok, RemoteUpdateInfo Info, string Error)> CheckGitHubAsync(bool force = false, CancellationToken ct = default)
	{
		if (Interlocked.Exchange(ref _ghBusy, 1) != 0)
		{
			return (false, AppTelemetryService.Current?.Update, L("Đang kiểm tra cập nhật...", "Already checking for updates..."));
		}
		try
		{
			Interlocked.Exchange(ref _ghLastTick, Environment.TickCount64);
			if (!TryParseVersion(AppTelemetryService.AppVersion(), out var curVer))
			{
				curVer = new Version(3, 0, 2);
			}
			Version curNorm = Normalize(curVer);

			Version bestRelVer = null;
			string bestTag = null;
			string bestHtmlUrl = null;
			string bestBody = null;
			string bestAssetUrl = null;
			string bestAssetName = null;
			string bestShaAssetUrl = null;
			string bestDigestSha = null;
			string err = null;
			bool gotAny = false;

			try
			{
				using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, GitHubReleasesUrl);
				req.Headers.Accept.ParseAdd("application/vnd.github+json");
				using HttpResponseMessage resp = await Http.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
				if (resp.IsSuccessStatusCode)
				{
					gotAny = true;
					string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
					using JsonDocument doc = JsonDocument.Parse(json);
					if (doc.RootElement.ValueKind == JsonValueKind.Array)
					{
						foreach (JsonElement rel in doc.RootElement.EnumerateArray())
						{
							if (rel.TryGetProperty("draft", out var d) && d.ValueKind == JsonValueKind.True)
							{
								continue;
							}
							if (rel.TryGetProperty("prerelease", out var pr) && pr.ValueKind == JsonValueKind.True)
							{
								continue;
							}
							string tag = rel.TryGetProperty("tag_name", out var tn) ? tn.GetString() : "";
							if (!TryParseVersion(tag, out var rv))
							{
								continue;
							}
							Version rvNorm = Normalize(rv);
							if (bestRelVer != null && rvNorm <= bestRelVer)
							{
								continue;
							}
							bestRelVer = rvNorm;
							bestTag = tag.Trim().TrimStart('v', 'V');
							bestHtmlUrl = rel.TryGetProperty("html_url", out var hu) ? hu.GetString() : "";
							bestBody = rel.TryGetProperty("body", out var bd) ? bd.GetString() : "";
							bestAssetUrl = null;
							bestAssetName = null;
							bestShaAssetUrl = null;
							bestDigestSha = null;
							if (rel.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
							{
								string fallbackAssetUrl = null;
								string fallbackAssetName = null;
								string fallbackDigest = null;
								Dictionary<string, string> shaFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
								foreach (JsonElement asset in assets.EnumerateArray())
								{
									string aname = asset.TryGetProperty("name", out var nm) ? (nm.GetString() ?? "") : "";
									string aurl = asset.TryGetProperty("browser_download_url", out var du) ? (du.GetString() ?? "") : "";
									if (string.IsNullOrEmpty(aname) || string.IsNullOrEmpty(aurl))
									{
										continue;
									}
									if (aname.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase) || aname.EndsWith(".sha256.txt", StringComparison.OrdinalIgnoreCase))
									{
										shaFiles[aname] = aurl;
										continue;
									}
									if (aname.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || aname.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
									{
										string adig = "";
										if (asset.TryGetProperty("digest", out var dg) && dg.ValueKind == JsonValueKind.String)
										{
											string rawDg = dg.GetString() ?? "";
											if (rawDg.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
											{
												adig = rawDg.Substring(7).Trim();
											}
										}
										bool preferred = aname.Contains("CA05", StringComparison.OrdinalIgnoreCase);
										if (preferred && bestAssetUrl == null)
										{
											bestAssetUrl = aurl;
											bestAssetName = aname;
											bestDigestSha = adig;
										}
										else if (fallbackAssetUrl == null)
										{
											fallbackAssetUrl = aurl;
											fallbackAssetName = aname;
											fallbackDigest = adig;
										}
									}
								}
								if (bestAssetUrl == null)
								{
									bestAssetUrl = fallbackAssetUrl;
									bestAssetName = fallbackAssetName;
									bestDigestSha = fallbackDigest;
								}
								if (!string.IsNullOrEmpty(bestAssetName))
								{
									if (shaFiles.TryGetValue(bestAssetName + ".sha256", out var su) || shaFiles.TryGetValue(bestAssetName + ".sha256.txt", out su))
									{
										bestShaAssetUrl = su;
									}
								}
							}
						}
					}
				}
				else
				{
					err = "GitHub HTTP " + (int)resp.StatusCode;
				}
			}
			catch (Exception ex)
			{
				err = Diag.Reason(ex);
			}

			Version mainVer = null;
			string mainVerStr = null;
			try
			{
				using HttpRequestMessage reqRaw = new HttpRequestMessage(HttpMethod.Get, GitHubAssemblyInfoUrl);
				using HttpResponseMessage respRaw = await Http.SendAsync(reqRaw, ct).ConfigureAwait(continueOnCapturedContext: false);
				if (respRaw.IsSuccessStatusCode)
				{
					gotAny = true;
					string rawText = await respRaw.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
					Match mInfo = Regex.Match(rawText, @"AssemblyInformationalVersion\(""([^""]+)""\)");
					if (!mInfo.Success)
					{
						mInfo = Regex.Match(rawText, @"AssemblyVersion\(""([^""]+)""\)");
					}
					if (mInfo.Success && TryParseVersion(mInfo.Groups[1].Value, out var mv))
					{
						mainVer = Normalize(mv);
						mainVerStr = mInfo.Groups[1].Value.Trim().TrimStart('v', 'V');
					}
				}
			}
			catch (Exception ex)
			{
				if (err == null)
				{
					err = Diag.Reason(ex);
				}
			}

			if (!gotAny)
			{
				return (false, AppTelemetryService.Current?.Update, err ?? L("Không kết nối được GitHub.", "Could not reach GitHub."));
			}

			RemoteUpdateInfo info = new RemoteUpdateInfo();
			bool relNewer = bestRelVer != null && bestRelVer > curNorm;
			bool mainNewer = mainVer != null && mainVer > curNorm;

			if (relNewer && (mainVer == null || bestRelVer >= mainVer))
			{
				string sha256 = "";
				if (!string.IsNullOrEmpty(bestDigestSha) && NormalizeSha(bestDigestSha).Length == 64 && IsHex(NormalizeSha(bestDigestSha)))
				{
					sha256 = NormalizeSha(bestDigestSha);
				}
				if (sha256.Length == 0 && !string.IsNullOrEmpty(bestBody))
				{
					Match sm = Regex.Match(bestBody, @"SHA-?256\s*[:=]\s*([0-9a-fA-F]{64})");
					if (sm.Success)
					{
						sha256 = sm.Groups[1].Value.ToLowerInvariant();
					}
				}
				if (sha256.Length == 0 && !string.IsNullOrEmpty(bestShaAssetUrl))
				{
					try
					{
						string shaText = await Http.GetStringAsync(bestShaAssetUrl, ct).ConfigureAwait(continueOnCapturedContext: false);
						Match sm2 = Regex.Match(shaText ?? "", @"\b([0-9a-fA-F]{64})\b");
						if (sm2.Success)
						{
							sha256 = sm2.Groups[1].Value.ToLowerInvariant();
						}
					}
					catch (Exception ex)
					{
						Diag.Silent("Update.FetchSha", ex);
					}
				}

				info.HasUpdate = true;
				info.LatestVersion = bestTag;
				info.Changelog = string.IsNullOrWhiteSpace(bestBody)
					? L("Phiên bản mới v" + bestTag + " trên GitHub (" + GitHubRepo + ").", "New release v" + bestTag + " on GitHub (" + GitHubRepo + ").")
					: bestBody.Trim();

				if (!string.IsNullOrEmpty(bestAssetUrl) && sha256.Length == 64)
				{
					bool isSetup = bestAssetName != null && bestAssetName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && bestAssetName.Contains("setup", StringComparison.OrdinalIgnoreCase);
					info.PackageType = isSetup ? "installer_run" : "portable_swap";
					info.DownloadUrl = bestAssetUrl;
					info.Sha256 = sha256;
					info.CheckSha256 = true;
					info.SilentDownload = false;
				}
				else
				{
					info.PackageType = "browser_link";
					info.DownloadUrl = string.IsNullOrEmpty(bestHtmlUrl) ? ("https://github.com/" + GitHubRepo + "/releases") : bestHtmlUrl;
					info.CheckSha256 = false;
				}
			}
			else if (mainNewer)
			{
				info.HasUpdate = true;
				info.LatestVersion = mainVerStr;
				info.PackageType = "browser_link";
				info.DownloadUrl = "https://github.com/" + GitHubRepo + "/releases";
				info.CheckSha256 = false;
				info.Changelog = L("Đã phát hiện phiên bản mới v" + mainVerStr + " trên kho GitHub " + GitHubRepo + ".", "New version v" + mainVerStr + " detected on GitHub repository " + GitHubRepo + ".");
			}
			else
			{
				string shownVer = AppTelemetryService.AppVersion();
				if (bestRelVer != null && bestRelVer >= curNorm)
				{
					shownVer = bestTag;
				}
				else if (mainVer != null && mainVer >= curNorm)
				{
					shownVer = mainVerStr;
				}
				info.HasUpdate = false;
				info.LatestVersion = shownVer;
				info.Changelog = !string.IsNullOrWhiteSpace(bestBody)
					? bestBody.Trim()
					: L("Đang đồng bộ từ kho GitHub: https://github.com/" + GitHubRepo, "Synced with GitHub repository: https://github.com/" + GitHubRepo);
			}

			AppTelemetryService.PublishGitHubUpdate(info);
			return (true, info, null);
		}
		catch (Exception ex)
		{
			Diag.Silent("Update.CheckGitHub", ex);
			return (false, AppTelemetryService.Current?.Update, Diag.Reason(ex));
		}
		finally
		{
			Interlocked.Exchange(ref _ghBusy, 0);
		}
	}

	private static Version Normalize(Version v)
	{
		return new Version(Math.Max(0, v.Major), Math.Max(0, v.Minor), Math.Max(0, v.Build), Math.Max(0, v.Revision));
	}

	private static void StartSilentDownload(RemoteUpdateInfo u)
	{
		if (Environment.TickCount64 < Interlocked.Read(in _silentNextTry) || Interlocked.Exchange(ref _silentBusy, 1) != 0)
		{
			return;
		}
		Task.Run(async () =>
		{
			try
			{
				string text = await new UpdateService().EnsurePackageAsync(u, null, CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
				if (text == null)
				{
					Interlocked.Exchange(ref _silentNextTry, Environment.TickCount64 + 300000);
				}
				else
				{
					Diag.Log("Update", "Info", "Tải ngầm xong bản " + u.LatestVersion + ": " + text);
				}
			}
			catch (Exception ex)
			{
				Interlocked.Exchange(ref _silentNextTry, Environment.TickCount64 + 300000);
				Diag.Silent("Update.SilentDownload", ex);
			}
			finally
			{
				Interlocked.Exchange(ref _silentBusy, 0);
			}
		});
	}

	private static string ProgramDataDir()
	{
		string text = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
		if (string.IsNullOrEmpty(text))
		{
			text = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\", "ProgramData");
		}
		return text;
	}

	public static void ConfirmPostUpdate()
	{
		try
		{
			if (Directory.Exists(UpdateRoot))
			{
				File.WriteAllText(OkFlagPath, "ok", Encoding.ASCII);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Update.ConfirmPostUpdate", ex);
		}
		try
		{
			File.WriteAllText(LegacyOkFlagPath, "ok", Encoding.ASCII);
		}
		catch (Exception ex2)
		{
			Diag.Silent("Update.ConfirmPostUpdate.Legacy", ex2);
		}
	}

	public static void CleanupOldBackup(bool afterUpdate)
	{
		bool flag = false;
		try
		{
			flag = PackageGate.Wait(0);
			if (!flag)
			{
				return;
			}
			DateTime dateTime = ProcessStartUtc();
			DateTime dateTime2 = (afterUpdate ? dateTime : DateTime.UtcNow.AddHours(-1.0));
			if (dateTime2 > dateTime)
			{
				dateTime2 = dateTime;
			}
			string updateRoot = UpdateRoot;
			if (Directory.Exists(updateRoot) && IsTrustedContainer(QaDataDir) && IsTrustedContainer(updateRoot))
			{
				string[] directories = Directory.GetDirectories(updateRoot);
				foreach (string path in directories)
				{
					try
					{
						if (Directory.GetCreationTimeUtc(path) < dateTime2)
						{
							Directory.Delete(path, recursive: true);
						}
					}
					catch (Exception ex)
					{
						Diag.Silent("Update.CleanupStage", ex);
					}
				}
				try
				{
					FileInfo fileInfo = new FileInfo(SwapLogPath);
					if (fileInfo.Exists && fileInfo.Length > 1048576)
					{
						fileInfo.Delete();
					}
				}
				catch (Exception ex2)
				{
					Diag.Silent("Update.CleanupLog", ex2);
				}
				if (afterUpdate)
				{
					DeleteIfOlder(PackagePath, dateTime);
					DeleteIfOlder(PackagePath + ".part", dateTime);
					DeleteQuiet(OkFlagPath);
				}
			}
			if (afterUpdate)
			{
				string processPath = Environment.ProcessPath;
				if (!string.IsNullOrEmpty(processPath))
				{
					DeleteQuiet(processPath + ".bak");
				}
				DeleteQuiet(LegacyPackagePath);
				DeleteQuiet(LegacyPackagePath + ".part");
				DeleteQuiet(LegacyExtractedExePath);
				DeleteQuiet(LegacyOkFlagPath);
				DeleteQuiet(LegacySwapScriptPath);
				DeleteQuiet(LegacySetupPathPrefix + ".exe");
				DeleteQuiet(LegacySetupPathPrefix + ".msi");
			}
		}
		catch (Exception ex3)
		{
			Diag.Silent("Update.CleanupOldBackup", ex3);
		}
		finally
		{
			if (flag)
			{
				try
				{
					PackageGate.Release();
				}
				catch (Exception ex4)
				{
					Diag.Silent("UpdateService.Catch", ex4);
				}
			}
		}
	}

	private static DateTime ProcessStartUtc()
	{
		DateTime result;
		try
		{
			using Process process = Process.GetCurrentProcess();
			result = process.StartTime;
			result = result.ToUniversalTime();
		}
		catch (Exception ex)
		{
			Diag.Silent("Update.ProcessStart", ex);
			result = DateTime.MinValue;
		}
		return result;
	}

	private static void DeleteIfOlder(string path, DateTime utc)
	{
		try
		{
			if (File.Exists(path) && File.GetLastWriteTimeUtc(path) < utc)
			{
				File.Delete(path);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Update.DeleteIfOlder", ex);
		}
	}

	internal static DirectorySecurity AdminOnlySecurity()
	{
		DirectorySecurity directorySecurity = new DirectorySecurity();
		directorySecurity.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
		directorySecurity.SetOwner(AdminsSid);
		SecurityIdentifier[] array = new SecurityIdentifier[2] { AdminsSid, SystemSid };
		foreach (SecurityIdentifier identity in array)
		{
			directorySecurity.AddAccessRule(new FileSystemAccessRule(identity, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
		}
		return directorySecurity;
	}

	private static bool IsTrustedSid(SecurityIdentifier sid)
	{
		if (sid != null)
		{
			if (!sid.Equals(AdminsSid) && !sid.Equals(SystemSid) && !sid.Equals(TrustedInstallerSid))
			{
				return sid.Equals(UnsplitAdminUser.Value);
			}
			return true;
		}
		return false;
	}

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool OpenProcessToken(nint process, uint access, out nint token);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool GetTokenInformation(nint token, int infoClass, out int info, int length, out int returned);

	[DllImport("kernel32.dll")]
	private static extern nint GetCurrentProcess();

	[DllImport("kernel32.dll")]
	private static extern bool CloseHandle(nint h);

	private static SecurityIdentifier LoadUnsplitAdminUser()
	{
		nint token = IntPtr.Zero;
		try
		{
			if (!ElevationService.IsElevated)
			{
				return null;
			}
			if (!OpenProcessToken(GetCurrentProcess(), 8u, out token))
			{
				return null;
			}
			if (!GetTokenInformation(token, 18, out var info, 4, out var _) || info != 1)
			{
				return null;
			}
			using WindowsIdentity windowsIdentity = WindowsIdentity.GetCurrent();
			return windowsIdentity.User;
		}
		catch (Exception ex)
		{
			Diag.Silent("Update.TokenElevationType", ex);
			return null;
		}
		finally
		{
			if (token != IntPtr.Zero)
			{
				CloseHandle(token);
			}
		}
	}

	internal static bool IsTrustedContainer(string path, bool noCreate = false)
	{
		try
		{
			DirectoryInfo directoryInfo = new DirectoryInfo(path);
			if (!directoryInfo.Exists || (directoryInfo.Attributes & FileAttributes.ReparsePoint) != 0)
			{
				return false;
			}
			DirectorySecurity accessControl = directoryInfo.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
			if (!IsTrustedSid(accessControl.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier))
			{
				return false;
			}
			foreach (FileSystemAccessRule accessRule in accessControl.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)))
			{
				if (accessRule.AccessControlType == AccessControlType.Allow && (accessRule.PropagationFlags & PropagationFlags.InheritOnly) == 0 && !IsTrustedSid(accessRule.IdentityReference as SecurityIdentifier) && ((uint)accessRule.FileSystemRights & (uint)(0x100D0040 | (noCreate ? 6 : 0))) != 0)
				{
					return false;
				}
			}
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("Update.IsTrustedContainer", ex);
			return false;
		}
	}

	private static string EnsureUpdateRoot()
	{
		try
		{
			if (!ElevationService.IsElevated)
			{
				Diag.Log("Update", "Info", "Chưa chạy quyền Admin - bỏ qua chuẩn bị thư mục cập nhật.");
				return null;
			}
			string qaDataDir = QaDataDir;
			Directory.CreateDirectory(qaDataDir);
			if (!IsTrustedContainer(qaDataDir))
			{
				Diag.Log("Update", "Warn", "Thư mục " + qaDataDir + " không an toàn (liên kết, hoặc tài khoản thường có quyền xóa / đổi tên) - hủy cập nhật.");
				return null;
			}
			string updateRoot = UpdateRoot;
			DirectoryInfo directoryInfo = new DirectoryInfo(updateRoot);
			if (directoryInfo.Exists)
			{
				if ((directoryInfo.Attributes & FileAttributes.ReparsePoint) != 0)
				{
					Diag.Log("Update", "Warn", "Thư mục " + updateRoot + " là liên kết (junction / symlink) - hủy cập nhật.");
					return null;
				}
				directoryInfo.SetAccessControl(AdminOnlySecurity());
			}
			else
			{
				AdminOnlySecurity().CreateDirectory(updateRoot);
			}
			if (!IsTrustedContainer(updateRoot))
			{
				Diag.Log("Update", "Warn", "Không khóa được quyền thư mục " + updateRoot + " - hủy cập nhật.");
				return null;
			}
			return updateRoot;
		}
		catch (Exception ex)
		{
			Diag.Log("Update", "Warn", "Không tạo được thư mục cập nhật được bảo vệ: " + Diag.Reason(ex), ex);
			return null;
		}
	}

	private static string CreateStagingDir()
	{
		string text = EnsureUpdateRoot();
		if (text == null)
		{
			return null;
		}
		string text2 = Path.Combine(text, Guid.NewGuid().ToString("N"));
		if (Directory.Exists(text2))
		{
			return null;
		}
		AdminOnlySecurity().CreateDirectory(text2);
		return text2;
	}

	private static bool IsHttpsUrl(string url)
	{
		if (Uri.TryCreate(url, UriKind.Absolute, out Uri result) && result.Scheme == Uri.UriSchemeHttps)
		{
			return !string.IsNullOrEmpty(result.Host);
		}
		return false;
	}

	public async Task<string> EnsurePackageAsync(RemoteUpdateInfo u, IProgress<int> progress, CancellationToken ct)
	{
		try
		{
			await PackageGate.WaitAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OperationCanceledException)
		{
			return null;
		}
		try
		{
			return await EnsurePackageCoreAsync(u, progress, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		finally
		{
			try
			{
				PackageGate.Release();
			}
			catch (Exception ex2)
			{
				Diag.Silent("UpdateService.Catch", ex2);
			}
		}
	}

	private async Task<string> EnsurePackageCoreAsync(RemoteUpdateInfo u, IProgress<int> progress, CancellationToken ct)
	{
		string part = null;
		try
		{
			if (!IsActionable(u) || IsBrowserLink(u))
			{
				Diag.Log("Update", "Info", "Bản cập nhật không đủ điều kiện tải (không mới hơn bản đang chạy, hoặc thiếu HTTPS / SHA-256) - bỏ qua.");
				return null;
			}
			string expected = NormalizeSha(u.Sha256);
			if (expected.Length != 64 || !IsHex(expected))
			{
				Diag.Log("Update", "Warn", "Thiếu hoặc sai định dạng SHA-256 - từ chối tải để an toàn.");
				return null;
			}
			if (!IsHttpsUrl(u.DownloadUrl))
			{
				Diag.Log("Update", "Warn", "Link tải không hợp lệ (cần HTTPS) - từ chối tải.");
				return null;
			}
			if (EnsureUpdateRoot() == null)
			{
				return null;
			}
			string tmp = PackagePath;
			if (File.Exists(tmp))
			{
				Say("Đã có bản tải sẵn - đang kiểm tra mã SHA-256...", "Update already downloaded - checking SHA-256...");
				if (string.Equals(HashFile(tmp), expected, StringComparison.OrdinalIgnoreCase))
				{
					progress?.Report(100);
					return tmp;
				}
			}
			part = tmp + ".part";
			Say("Đang kết nối máy chủ tải bản cập nhật...", "Connecting to the update server...");
			string actual;
			using (HttpResponseMessage resp = await Http.GetAsync(u.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(continueOnCapturedContext: false))
			{
				if (!resp.IsSuccessStatusCode)
				{
					Diag.Log("Update", "Warn", "Tải cập nhật thất bại, mã " + (int)resp.StatusCode);
					return null;
				}
				if (resp.RequestMessage?.RequestUri == null || !IsHttpsUrl(resp.RequestMessage.RequestUri.AbsoluteUri))
				{
					Diag.Log("Update", "Warn", "Link tải bị chuyển hướng tới địa chỉ không an toàn, hủy.");
					return null;
				}
				long? total = resp.Content.Headers.ContentLength;
				if (total.HasValue && total.Value > 524288000)
				{
					Diag.Log("Update", "Warn", "File cập nhật quá lớn, hủy.");
					return null;
				}
				using SHA256 sha = SHA256.Create();
				using Stream src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
				using FileStream dst = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
				using CancellationTokenSource idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
				byte[] buf = new byte[81920];
				long done = 0L;
				int lastPct = -1;
				Stopwatch clock = Stopwatch.StartNew();
				long lastSay = -1000L;
				while (true)
				{
					idle.CancelAfter(60000);
					int num = await src.ReadAsync(buf, 0, buf.Length, idle.Token).ConfigureAwait(continueOnCapturedContext: false);
					if (num <= 0)
					{
						break;
					}
					done += num;
					if (done > 524288000)
					{
						Diag.Log("Update", "Warn", "File cập nhật vượt giới hạn dung lượng, hủy.");
						dst.Close();
						DeleteQuiet(part);
						part = null;
						return null;
					}
					sha.TransformBlock(buf, 0, num, null, 0);
					await dst.WriteAsync(buf, 0, num, ct).ConfigureAwait(continueOnCapturedContext: false);
					if (progress != null && total.HasValue && total.Value > 0)
					{
						int num2 = (int)(done * 100 / total.Value);
						if (num2 != lastPct)
						{
							lastPct = num2;
							progress.Report(Math.Min(99, num2));
						}
					}
					if (Status != null && clock.ElapsedMilliseconds - lastSay >= 500)
					{
						lastSay = clock.ElapsedMilliseconds;
						double totalSeconds = clock.Elapsed.TotalSeconds;
						double num3 = ((totalSeconds > 0.5) ? ((double)done / totalSeconds) : 0.0);
						string value = ((num3 > 0.0) ? Mb((long)num3) : "");
						if (total.HasValue && total.Value > 0)
						{
							int value2 = (int)(done * 100 / total.Value);
							int value3 = ((num3 > 0.0) ? ((int)((double)(total.Value - done) / num3)) : 0);
							Say((num3 > 0.0) ? $"Đang tải bản cập nhật: {value2}% - {Mb(done)} / {Mb(total.Value)} MB - {value} MB/giây - còn khoảng {value3} giây" : $"Đang tải bản cập nhật: {value2}% - {Mb(done)} / {Mb(total.Value)} MB", (num3 > 0.0) ? $"Downloading update: {value2}% - {Mb(done)} / {Mb(total.Value)} MB - {value} MB/s - about {value3} s left" : $"Downloading update: {value2}% - {Mb(done)} / {Mb(total.Value)} MB");
						}
						else
						{
							Say("Đang tải bản cập nhật: " + Mb(done) + " MB", "Downloading update: " + Mb(done) + " MB");
						}
					}
				}
				sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
				actual = Convert.ToHexString(sha.Hash);
				await dst.FlushAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
			{
				DeleteQuiet(part);
				part = null;
				Diag.Log("Update", "Warn", "SHA-256 file cập nhật KHÔNG khớp - đã xóa file và hủy cập nhật.");
				return null;
			}
			File.Move(part, tmp, overwrite: true);
			part = null;
			Diag.Log("Update", "Info", "Đã tải và xác thực SHA-256 gói cập nhật: " + tmp);
			progress?.Report(100);
			return tmp;
		}
		catch (OperationCanceledException)
		{
			return null;
		}
		catch (Exception ex2)
		{
			Diag.Log("Update", "Warn", "Tải cập nhật lỗi: " + Diag.Reason(ex2), ex2);
			return null;
		}
		finally
		{
			if (part != null)
			{
				DeleteQuiet(part);
			}
		}
	}

	private static string HashFile(string path)
	{
		try
		{
			using SHA256 sHA = SHA256.Create();
			using FileStream inputStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920);
			return Convert.ToHexString(sHA.ComputeHash(inputStream));
		}
		catch (Exception ex)
		{
			Diag.Silent("Update.HashFile", ex);
			return "";
		}
	}

	public async Task<bool> ApplyAsync(RemoteUpdateInfo u, IProgress<int> progress, CancellationToken ct)
	{
		try
		{
			if (!IsActionable(u))
			{
				Diag.Log("Update", "Warn", "Bản cập nhật không đủ điều kiện cài (không mới hơn bản đang chạy, hoặc thiếu HTTPS / SHA-256) - bỏ qua.");
				return false;
			}
			string type = (u.PackageType ?? "portable_swap").ToLowerInvariant();
			if (type == "browser_link")
			{
				return AppTelemetryService.OpenUrl(u.DownloadUrl);
			}
			SettingsFileApp.BackupBeforeUpdate();
			return await Task.Run(() => ApplyPackageAsync(u, type, progress, ct)).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception ex)
		{
			Diag.Log("Update", "Warn", "Áp dụng cập nhật lỗi: " + Diag.Reason(ex), ex);
			return false;
		}
	}

	private async Task<bool> ApplyPackageAsync(RemoteUpdateInfo u, string type, IProgress<int> progress, CancellationToken ct)
	{
		string stage = null;
		bool launched = false;
		try
		{
			try
			{
				await PackageGate.WaitAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException)
			{
				return false;
			}
			string text2;
			try
			{
				string text = await EnsurePackageCoreAsync(u, progress, ct).ConfigureAwait(continueOnCapturedContext: false);
				if (text == null)
				{
					return false;
				}
				Say("Đang chuẩn bị file cài đặt...", "Preparing the update files...");
				stage = CreateStagingDir();
				if (stage == null)
				{
					Diag.Log("Update", "Warn", "Không tạo được thư mục tạm được bảo vệ - hủy cập nhật.");
					return false;
				}
				text2 = Path.Combine(stage, "package.bin");
				File.Copy(text, text2, overwrite: false);
			}
			finally
			{
				try
				{
					PackageGate.Release();
				}
				catch (Exception ex2)
				{
					Diag.Silent("UpdateService.Catch", ex2);
				}
			}
			Say("Đang xác thực mã SHA-256 và chữ ký số...", "Verifying SHA-256 and digital signature...");
			if (!string.Equals(HashFile(text2), NormalizeSha(u.Sha256), StringComparison.OrdinalIgnoreCase))
			{
				Diag.Log("Update", "Warn", "SHA-256 bản sao gói cập nhật KHÔNG khớp - hủy cập nhật.");
				return false;
			}
			string text3 = UpdateInstallLogic.ResolvePackageType(type, IsZip(text2), UpdateInstallLogic.IsInnoInstallerFile(text2));
			if (text3 != type)
			{
				Diag.Log("Update", "Info", $"Gói thực tế là {text3} (máy chủ ghi {type}) - cài theo nội dung gói.");
			}
			launched = ((text3 == "installer_run") ? RunInstaller(text2, stage, u.LatestVersion) : StartPortableSwap(text2, stage, u.LatestVersion));
			return launched;
		}
		catch (Exception ex3)
		{
			Diag.Log("Update", "Warn", "Áp dụng cập nhật lỗi: " + Diag.Reason(ex3), ex3);
			return false;
		}
		finally
		{
			if (!launched && stage != null)
			{
				DeleteDirQuiet(stage);
			}
		}
	}

	public static void SyncInstalledVersion()
	{
		try
		{
			string text = AppTelemetryService.AppVersion();
			string directoryName = Path.GetDirectoryName(Environment.ProcessPath ?? "");
			RegistryView[] array = new RegistryView[2]
			{
				RegistryView.Registry64,
				RegistryView.Registry32
			};
			foreach (RegistryView view in array)
			{
				using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
				using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\{39CA872A-B3E3-43B9-AD9A-DB3991C5D31B}_is1", writable: false);
				if (registryKey2 == null)
				{
					continue;
				}
				string installLocation = registryKey2.GetValue("InstallLocation") as string;
				string text2 = registryKey2.GetValue("DisplayVersion") as string;
				if (UpdateInstallLogic.NeedsVersionSync(installLocation, directoryName, text2, text))
				{
					using RegistryKey registryKey3 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\{39CA872A-B3E3-43B9-AD9A-DB3991C5D31B}_is1", writable: true);
					registryKey3?.SetValue("DisplayVersion", text, RegistryValueKind.String);
					Diag.Log("Update", "Info", "Đã sửa số phiên bản trong Windows: " + text2 + " -> " + text);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Update.SyncInstalledVersion", ex);
		}
	}

	private bool PackageVersionGate(string pkgVer, string latest)
	{
		string text = AppTelemetryService.AppVersion();
		if (UpdateInstallLogic.PackageVersionOk(pkgVer, latest, text))
		{
			return true;
		}
		Diag.Log("Update", "Error", $"TỪ CHỐI gói cập nhật: phiên bản trong gói {pkgVer ?? "?"} khác bản máy chủ báo {latest} hoặc không mới hơn {text}.");
		Say($"Đã hủy cập nhật: gói tải về là bản {pkgVer ?? "?"}, không khớp bản {latest} hoặc không mới hơn bản đang chạy {text}.", $"Update cancelled: the downloaded package is version {pkgVer ?? "?"}, which does not match {latest} or is not newer than the running version {text}.");
		return false;
	}

	private static string FileVer(string path)
	{
		try
		{
			FileVersionInfo versionInfo = FileVersionInfo.GetVersionInfo(path);
			if (versionInfo.FileMajorPart != 0 || versionInfo.FileMinorPart != 0 || versionInfo.FileBuildPart != 0 || versionInfo.FilePrivatePart != 0)
			{
				return $"{versionInfo.FileMajorPart}.{versionInfo.FileMinorPart}.{versionInfo.FileBuildPart}.{versionInfo.FilePrivatePart}";
			}
			return null;
		}
		catch (Exception ex)
		{
			Diag.Silent("Update.FileVer", ex);
			return null;
		}
	}

	[DllImport("msi.dll", CharSet = CharSet.Unicode)]
	private static extern uint MsiOpenDatabaseW(string path, nint persist, out nint db);

	[DllImport("msi.dll", CharSet = CharSet.Unicode)]
	private static extern uint MsiDatabaseOpenViewW(nint db, string query, out nint view);

	[DllImport("msi.dll")]
	private static extern uint MsiViewExecute(nint view, nint rec);

	[DllImport("msi.dll")]
	private static extern uint MsiViewFetch(nint view, out nint rec);

	[DllImport("msi.dll", CharSet = CharSet.Unicode)]
	private static extern uint MsiRecordGetStringW(nint rec, uint field, StringBuilder buf, ref uint len);

	[DllImport("msi.dll")]
	private static extern uint MsiCloseHandle(nint h);

	private static string MsiProductVersion(string path)
	{
		nint db = IntPtr.Zero;
		nint view = IntPtr.Zero;
		nint rec = IntPtr.Zero;
		try
		{
			if (MsiOpenDatabaseW(path, IntPtr.Zero, out db) != 0)
			{
				return null;
			}
			if (MsiDatabaseOpenViewW(db, "SELECT `Value` FROM `Property` WHERE `Property`='ProductVersion'", out view) != 0 || MsiViewExecute(view, IntPtr.Zero) != 0)
			{
				return null;
			}
			if (MsiViewFetch(view, out rec) != 0)
			{
				return null;
			}
			StringBuilder stringBuilder = new StringBuilder(64);
			uint len = 64u;
			return (MsiRecordGetStringW(rec, 1u, stringBuilder, ref len) == 0) ? stringBuilder.ToString() : null;
		}
		catch (Exception ex)
		{
			Diag.Silent("Update.MsiProductVersion", ex);
			return null;
		}
		finally
		{
			nint[] array = new nint[3] { rec, view, db };
			foreach (nint num in array)
			{
				if (num != IntPtr.Zero)
				{
					MsiCloseHandle(num);
				}
			}
		}
	}

	private bool RunInstaller(string staged, string stage, string latest)
	{
		try
		{
			string text;
			if (LooksLikeExe(staged))
			{
				text = ".exe";
			}
			else
			{
				text = (UpdateSignature.IsMsiFile(staged) ? ".msi" : null);
			}
			if (text == null)
			{
				Diag.Log("Update", "Warn", "Gói cài đặt không phải file .exe / .msi hợp lệ - hủy.");
				return false;
			}
			string text2 = Path.Combine(stage, "CA05_setup" + text);
			File.Move(staged, text2);
			if (!UpdateSignature.IsAllowed(text2, out var reason))
			{
				Diag.Log("Update", "Error", "TỪ CHỐI bộ cài cập nhật: " + reason + " - có thể máy chủ cập nhật đã bị can thiệp.");
				return false;
			}
			if (!PackageVersionGate((text == ".msi") ? MsiProductVersion(text2) : FileVer(text2), latest))
			{
				return false;
			}
			ProcessStartInfo processStartInfo = ((text == ".msi") ? new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe"), UpdateInstallLogic.InstallerArgs(msi: true, text2)) : new ProcessStartInfo(text2, UpdateInstallLogic.InstallerArgs(msi: false)));
			processStartInfo.UseShellExecute = true;
			processStartInfo.WorkingDirectory = stage;
			Process.Start(processStartInfo);
			return true;
		}
		catch (Exception ex)
		{
			Diag.Log("Update", "Warn", "Không chạy được bộ cài: " + Diag.Reason(ex), ex);
			return false;
		}
	}

	private static bool LooksLikeExe(string path)
	{
		try
		{
			using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
			if (fileStream.Length < 4096)
			{
				return false;
			}
			return fileStream.ReadByte() == 77 && fileStream.ReadByte() == 90;
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static bool IsZip(string path)
	{
		try
		{
			using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
			return fileStream.ReadByte() == 80 && fileStream.ReadByte() == 75;
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static bool ExtractZipSafe(string zipPath, string destDir)
	{
		try
		{
			string text = Path.GetFullPath(destDir).TrimEnd('\\') + "\\";
			long num = 0L;
			byte[] array = new byte[81920];
			using (ZipArchive zipArchive = ZipFile.OpenRead(zipPath))
			{
				if (zipArchive.Entries.Count > 20000)
				{
					Diag.Log("Update", "Warn", "Gói .zip có quá nhiều file - hủy.");
					return false;
				}
				foreach (ZipArchiveEntry entry in zipArchive.Entries)
				{
					string text2 = entry.FullName ?? "";
					if (text2.IndexOf(':') >= 0)
					{
						Diag.Log("Update", "Warn", "Gói .zip chứa đường dẫn không hợp lệ: " + text2);
						return false;
					}
					string fullPath = Path.GetFullPath(Path.Combine(text, text2));
					if (!fullPath.StartsWith(text, StringComparison.OrdinalIgnoreCase) && !string.Equals(fullPath + "\\", text, StringComparison.OrdinalIgnoreCase))
					{
						Diag.Log("Update", "Warn", "Gói .zip chứa đường dẫn ra ngoài thư mục giải nén: " + text2);
						return false;
					}
					if (text2.EndsWith("/", StringComparison.Ordinal) || text2.EndsWith("\\", StringComparison.Ordinal))
					{
						Directory.CreateDirectory(fullPath);
						continue;
					}
					Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
					using Stream stream = entry.Open();
					using FileStream fileStream = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920);
					long num2 = 0L;
					int num3;
					while ((num3 = stream.Read(array, 0, array.Length)) > 0)
					{
						num2 += num3;
						num += num3;
						if (num2 > entry.Length || num > 1073741824)
						{
							Diag.Log("Update", "Warn", "Gói .zip giải nén vượt dung lượng khai báo / giới hạn - hủy.");
							return false;
						}
						fileStream.Write(array, 0, num3);
					}
				}
			}
			return true;
		}
		catch (Exception ex)
		{
			Diag.Log("Update", "Warn", "Giải nén gói cập nhật lỗi: " + Diag.Reason(ex), ex);
			return false;
		}
	}

	private static string FindEntryExe(string dir, string currentExeName)
	{
		List<string> list = new List<string>();
		string[] array = new string[3] { currentExeName, "CA05.exe", "HNQA_LapTest.exe" };
		foreach (string n in array)
		{
			if (!string.IsNullOrEmpty(n) && !list.Exists((string x) => string.Equals(x, n, StringComparison.OrdinalIgnoreCase)))
			{
				list.Add(n);
			}
		}
		string[] files = Directory.GetFiles(dir, "*.exe", SearchOption.AllDirectories);
		foreach (string item in list)
		{
			string text = null;
			int num = int.MaxValue;
			array = files;
			foreach (string text2 in array)
			{
				if (!string.Equals(Path.GetFileName(text2), item, StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				int num2 = 0;
				string text3 = text2;
				for (int num3 = 0; num3 < text3.Length; num3++)
				{
					if (text3[num3] == '\\')
					{
						num2++;
					}
				}
				if (num2 < num)
				{
					text = text2;
					num = num2;
				}
			}
			if (text != null)
			{
				return text;
			}
		}
		return null;
	}

	private static List<string> OwnProgramFiles(string pkgRoot, HashSet<string> names)
	{
		List<string> list = new List<string>();
		foreach (string item in Directory.EnumerateFiles(pkgRoot, "*", SearchOption.AllDirectories))
		{
			if (names.Contains(Path.GetFileName(item)))
			{
				list.Add(item);
			}
		}
		return list;
	}

	private static bool CanWriteDirectory(string dir)
	{
		try
		{
			string path = Path.Combine(dir, ".hnqa_write_test_" + Environment.ProcessId + ".tmp");
			File.WriteAllText(path, "x");
			File.Delete(path);
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static string Q(string s)
	{
		StringBuilder stringBuilder = new StringBuilder("'");
		string text = s ?? "";
		foreach (char c in text)
		{
			stringBuilder.Append(c);
			if (c == '\'' || c == '‘' || c == '’' || c == '‚' || c == '‛')
			{
				stringBuilder.Append(c);
			}
		}
		return stringBuilder.Append('\'').ToString();
	}

	private static string SystemPowerShell()
	{
		try
		{
			string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
			if (File.Exists(text))
			{
				return text;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("UpdateService.Catch", ex);
		}
		return null;
	}

	private bool StartPortableSwap(string staged, string stage, string ver)
	{
		try
		{
			string processPath = Environment.ProcessPath;
			if (string.IsNullOrEmpty(processPath) || !File.Exists(processPath))
			{
				return false;
			}
			string directoryName = Path.GetDirectoryName(processPath);
			if (string.IsNullOrEmpty(directoryName) || !CanWriteDirectory(directoryName))
			{
				Diag.Log("Update", "Warn", "Không ghi được vào thư mục chứa ứng dụng (cần quyền ghi) - hủy cập nhật để giữ nguyên bản hiện tại.");
				return false;
			}
			string fileName = Path.GetFileName(processPath);
			string text = Path.Combine(stage, "pkg");
			Directory.CreateDirectory(text);
			string text2;
			if (IsZip(staged))
			{
				if (!ExtractZipSafe(staged, text))
				{
					return false;
				}
				DeleteQuiet(staged);
				text2 = FindEntryExe(text, fileName);
				if (text2 == null)
				{
					Diag.Log("Update", "Warn", "Gói .zip không chứa " + fileName + " / CA05.exe / HNQA_LapTest.exe - hủy (không chọn đại một file .exe khác).");
					return false;
				}
			}
			else
			{
				text2 = Path.Combine(text, fileName);
				File.Move(staged, text2);
			}
			if (!LooksLikeExe(text2))
			{
				Diag.Log("Update", "Warn", "Gói cập nhật không phải file chương trình hợp lệ (.exe) - hủy.");
				return false;
			}
			string directoryName2 = Path.GetDirectoryName(text2);
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "CA05.exe", "CA05.dll", "HNQA_LapTest.exe", fileName };
			if (!UpdateSignature.AreAllowed(OwnProgramFiles(directoryName2, hashSet), out var reason))
			{
				Diag.Log("Update", "Error", "TỪ CHỐI gói cập nhật: " + reason + " - có thể máy chủ cập nhật đã bị can thiệp.");
				return false;
			}
			if (!UpdateSignature.AreOtherPackageFilesAllowed(directoryName2, directoryName, hashSet, out reason))
			{
				Diag.Log("Update", "Error", "TỪ CHỐI gói cập nhật: " + reason + " - có thể máy chủ cập nhật đã bị can thiệp.");
				return false;
			}
			string text3 = FileVer(text2);
			string path = Path.Combine(directoryName2, "CA05.dll");
			if (text3 == null && File.Exists(path))
			{
				text3 = FileVer(path);
			}
			if (!PackageVersionGate(text3, ver))
			{
				return false;
			}
			string text4 = SystemPowerShell();
			if (text4 == null)
			{
				Diag.Log("Update", "Warn", "Không thấy powershell.exe của hệ thống - hủy cập nhật.");
				return false;
			}
			int processId = Environment.ProcessId;
			DeleteQuiet(OkFlagPath);
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.AppendLine("$ErrorActionPreference = 'Continue'");
			stringBuilder.AppendLine("$target = " + Q(processPath));
			stringBuilder.AppendLine("$appDir = " + Q(directoryName));
			stringBuilder.AppendLine("$src = " + Q(directoryName2));
			stringBuilder.AppendLine("$entry = " + Q(Path.GetFileName(text2)));
			stringBuilder.AppendLine("$bakDir = " + Q(Path.Combine(stage, "backup")));
			stringBuilder.AppendLine("$ok = " + Q(OkFlagPath));
			stringBuilder.AppendLine("$log = " + Q(SwapLogPath));
			stringBuilder.AppendLine("$targetRel = [System.IO.Path]::GetFileName($target)");
			stringBuilder.AppendLine("$moved = New-Object System.Collections.ArrayList");
			stringBuilder.AppendLine("$added = New-Object System.Collections.ArrayList");
			stringBuilder.AppendLine("function Log($m) { try { Add-Content -LiteralPath $log -Value ((Get-Date -Format s) + ' ' + $m) } catch {} }");
			string text5 = (string.IsNullOrWhiteSpace(ver) ? "" : (" " + ver.Trim()));
			stringBuilder.AppendLine("$ui = $null; $lb = $null");
			stringBuilder.AppendLine("function Ui($m) { if ($ui) { try { $lb.Text = $m; $ui.Refresh(); [System.Windows.Forms.Application]::DoEvents() } catch {} } }");
			stringBuilder.AppendLine("function UiClose { if ($ui) { try { $ui.Close(); $ui.Dispose() } catch {}; $script:ui = $null } }");
			stringBuilder.AppendLine("function UiOpen {");
			stringBuilder.AppendLine("  try {");
			stringBuilder.AppendLine("    Add-Type -AssemblyName System.Windows.Forms, System.Drawing");
			stringBuilder.AppendLine("    $f = New-Object System.Windows.Forms.Form");
			stringBuilder.AppendLine("    $f.Text = " + Q(L("CA05 - Đang cập nhật" + text5, "CA05 - Updating" + text5)));
			stringBuilder.AppendLine("    $f.ClientSize = New-Object System.Drawing.Size(480, 130); $f.StartPosition = 'CenterScreen'; $f.FormBorderStyle = 'FixedDialog'");
			stringBuilder.AppendLine("    $f.ControlBox = $false; $f.TopMost = $true; $f.ShowInTaskbar = $true; $f.Font = New-Object System.Drawing.Font('Segoe UI', 10)");
			stringBuilder.AppendLine("    $t = New-Object System.Windows.Forms.Label; $t.SetBounds(18, 14, 444, 26); $t.Font = New-Object System.Drawing.Font('Segoe UI', 12, [System.Drawing.FontStyle]::Bold)");
			stringBuilder.AppendLine("    $t.Text = " + Q(L("Đang cập nhật CA05 lên bản" + text5, "Updating CA05 to version" + text5)) + "; $f.Controls.Add($t)");
			stringBuilder.AppendLine("    $l = New-Object System.Windows.Forms.Label; $l.SetBounds(18, 44, 444, 40); $f.Controls.Add($l)");
			stringBuilder.AppendLine("    $pb = New-Object System.Windows.Forms.ProgressBar; $pb.SetBounds(18, 92, 444, 18); $pb.Style = 'Marquee'; $pb.MarqueeAnimationSpeed = 30; $f.Controls.Add($pb)");
			stringBuilder.AppendLine("    $script:lb = $l; $script:ui = $f; $f.Show(); [System.Windows.Forms.Application]::DoEvents()");
			stringBuilder.AppendLine("  } catch { $script:ui = $null }");
			stringBuilder.AppendLine("}");
			stringBuilder.AppendLine("function Rollback {");
			stringBuilder.AppendLine("  Ui " + Q(L("Bản mới chưa chạy được - đang trả lại bản cũ...", "The new version did not start - restoring the previous version...")));
			stringBuilder.AppendLine("  Log 'ROLLBACK'");
			stringBuilder.AppendLine("  for ($i = $added.Count - 1; $i -ge 0; $i--) {");
			stringBuilder.AppendLine("    try { [System.IO.File]::Delete([System.IO.Path]::Combine($appDir, $added[$i])) } catch { Log $_.Exception.Message }");
			stringBuilder.AppendLine("  }");
			stringBuilder.AppendLine("  for ($i = $moved.Count - 1; $i -ge 0; $i--) {");
			stringBuilder.AppendLine("    try {");
			stringBuilder.AppendLine("      $d = [System.IO.Path]::Combine($appDir, $moved[$i])");
			stringBuilder.AppendLine("      [System.IO.File]::Delete($d)");
			stringBuilder.AppendLine("      [System.IO.File]::Move([System.IO.Path]::Combine($bakDir, $moved[$i]), $d)");
			stringBuilder.AppendLine("    } catch { Log $_.Exception.Message }");
			stringBuilder.AppendLine("  }");
			stringBuilder.AppendLine("  UiClose");
			stringBuilder.AppendLine("  try { Start-Process -FilePath $target } catch { Log $_.Exception.Message }");
			stringBuilder.AppendLine("}");
			stringBuilder.AppendLine("Log 'start swap'");
			stringBuilder.AppendLine("try { Wait-Process -Id " + processId + " -Timeout 60 -ErrorAction SilentlyContinue } catch {}");
			stringBuilder.AppendLine("if (Get-Process -Id " + processId + " -ErrorAction SilentlyContinue) { Log 'app still running, abort'; exit 5 }");
			stringBuilder.AppendLine("UiOpen");
			stringBuilder.AppendLine("Ui " + Q(L("Đang thay file chương trình. Vui lòng chờ, đừng mở lại phần mềm - phần mềm sẽ tự mở khi xong.", "Replacing the program file. Please wait and do not reopen the app - it will start again by itself.")));
			stringBuilder.AppendLine("Start-Sleep -Milliseconds 500");
			stringBuilder.AppendLine("$srcFull = [System.IO.Path]::GetFullPath($src).TrimEnd('\\')");
			stringBuilder.AppendLine("$plan = New-Object System.Collections.ArrayList");
			stringBuilder.AppendLine("foreach ($f in @(Get-ChildItem -LiteralPath $srcFull -Recurse -File -Force)) {");
			stringBuilder.AppendLine("  $rel = $f.FullName.Substring($srcFull.Length).TrimStart('\\')");
			stringBuilder.AppendLine("  if ($rel -ieq $entry) { $dest = $targetRel }");
			stringBuilder.AppendLine("  elseif ($rel -ieq $targetRel) { continue }");
			stringBuilder.AppendLine("  else { $dest = $rel }");
			stringBuilder.AppendLine("  [void]$plan.Add([pscustomobject]@{ Src = $f.FullName; Rel = $dest })");
			stringBuilder.AppendLine("}");
			stringBuilder.AppendLine("if ($plan.Count -eq 0) { Log 'empty package'; UiClose; try { Start-Process -FilePath $target } catch {}; exit 6 }");
			stringBuilder.AppendLine("$fail = $false");
			stringBuilder.AppendLine("foreach ($it in $plan) {");
			stringBuilder.AppendLine("  $d = [System.IO.Path]::Combine($appDir, $it.Rel)");
			stringBuilder.AppendLine("  if ([System.IO.File]::Exists($d)) {");
			stringBuilder.AppendLine("    $b = [System.IO.Path]::Combine($bakDir, $it.Rel)");
			stringBuilder.AppendLine("    $mv = $false");
			stringBuilder.AppendLine("    for ($i = 0; $i -lt 30 -and -not $mv; $i++) {");
			stringBuilder.AppendLine("      try { [void][System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($b)); [System.IO.File]::Move($d, $b); $mv = $true } catch { Start-Sleep -Milliseconds 500 }");
			stringBuilder.AppendLine("    }");
			stringBuilder.AppendLine("    if (-not $mv) { Log ('cannot move ' + $it.Rel); $fail = $true; break }");
			stringBuilder.AppendLine("    [void]$moved.Add($it.Rel)");
			stringBuilder.AppendLine("  } else { [void]$added.Add($it.Rel) }");
			stringBuilder.AppendLine("  try {");
			stringBuilder.AppendLine("    [void][System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($d))");
			stringBuilder.AppendLine("    [System.IO.File]::Copy($it.Src, $d, $true)");
			stringBuilder.AppendLine("  } catch { Log $_.Exception.Message; $fail = $true; break }");
			stringBuilder.AppendLine("}");
			stringBuilder.AppendLine("if ($fail) { Rollback; exit 2 }");
			stringBuilder.AppendLine("if (-not [System.IO.File]::Exists($target)) { Rollback; exit 3 }");
			stringBuilder.AppendLine("Ui " + Q(L("Đã thay file xong - đang mở bản mới...", "Files replaced - starting the new version...")));
			stringBuilder.AppendLine("$p = $null");
			stringBuilder.AppendLine("try { $p = Start-Process -FilePath $target -ArgumentList '--post-update' -PassThru } catch { Log $_.Exception.Message; Rollback; exit 4 }");
			stringBuilder.AppendLine("$good = $false");
			stringBuilder.AppendLine("for ($i = 0; $i -lt 50; $i++) {");
			stringBuilder.AppendLine("  if (Test-Path -LiteralPath $ok) { $good = $true; break }");
			stringBuilder.AppendLine("  if ($p -and $p.HasExited) { break }");
			stringBuilder.AppendLine("  Ui " + Q(L("Đã thay file xong - đang mở bản mới...", "Files replaced - starting the new version...")));
			stringBuilder.AppendLine("  Start-Sleep -Milliseconds 500");
			stringBuilder.AppendLine("}");
			stringBuilder.AppendLine("if ($good) {");
			stringBuilder.AppendLine("  Log 'update OK'");
			stringBuilder.AppendLine("  UiClose");
			stringBuilder.AppendLine("  try { Remove-Item -LiteralPath $ok -Force } catch {}");
			stringBuilder.AppendLine("} else {");
			stringBuilder.AppendLine("  try { if ($p -and -not $p.HasExited) { $p.Kill(); $p.WaitForExit(5000) | Out-Null } } catch {}");
			stringBuilder.AppendLine("  Rollback");
			stringBuilder.AppendLine("}");
			string text6 = Path.Combine(stage, "swap_" + Guid.NewGuid().ToString("N") + ".ps1");
			File.WriteAllText(text6, stringBuilder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
			ProcessStartInfo processStartInfo = new ProcessStartInfo(text4, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + text6 + "\"");
			processStartInfo.UseShellExecute = false;
			processStartInfo.CreateNoWindow = true;
			processStartInfo.WindowStyle = ProcessWindowStyle.Hidden;
			processStartInfo.WorkingDirectory = directoryName;
			processStartInfo.Environment["PSModulePath"] = Path.Combine(Path.GetDirectoryName(text4), "Modules");
			using (Process process = Process.Start(processStartInfo))
			{
				if (process == null)
				{
					return false;
				}
			}
			Diag.Log("Update", "Info", "Đã chạy script swap, ứng dụng sẽ thoát để thay file.");
			return true;
		}
		catch (Exception ex)
		{
			Diag.Log("Update", "Warn", "Không chạy được script swap: " + Diag.Reason(ex), ex);
			return false;
		}
	}

	private static bool IsHex(string s)
	{
		for (int i = 0; i < s.Length; i++)
		{
			if (!Uri.IsHexDigit(s[i]))
			{
				return false;
			}
		}
		return true;
	}

	private static void DeleteQuiet(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
		catch (Exception ex)
		{
			Diag.Log("Update", "Warn", "Không xóa được file tạm cập nhật: " + Diag.Reason(ex), ex);
		}
	}

	private static void DeleteDirQuiet(string dir)
	{
		try
		{
			if (Directory.Exists(dir))
			{
				Directory.Delete(dir, recursive: true);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Update.DeleteDir", ex);
		}
	}
}
