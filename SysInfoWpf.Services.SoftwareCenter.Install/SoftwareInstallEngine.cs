using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SysInfoWpf.Services.Phien5;
using SysInfoWpf.Services.SoftwareCenter.Trust;

namespace SysInfoWpf.Services.SoftwareCenter.Install;

public sealed class SoftwareInstallEngine : ISoftwareInstaller
{
	private sealed class WatchCtx
	{
		public string LogPath = "";

		public bool UsesMsi;

		public long Size;

		public IProgress<SoftwareInstallProgress> Progress;

		public bool Silent;

		public bool HasLog;
	}

	public enum ExeKind
	{
		Unknown,
		Inno,
		Nsis,
		Burn,
		InstallShield,
		AdvancedInstaller,
		Squirrel,
		BitRock,
		Dup
	}

	private struct DownloadOutcome
	{
		public SoftwareInstallError Error;

		public string FinalUrl;

		public bool Network;

		public Exception Disk;

		public string DnsHost;
	}

	private sealed class DiskWriteException : Exception
	{
		public DiskWriteException(Exception inner)
			: base(inner.Message, inner)
		{
		}
	}

	public const int MaxRedirects = 5;

	public const long MaxDownloadBytes = 4294967296L;

	public const long MaxZipTotalBytes = 4294967296L;

	public const int MaxZipEntries = 20000;

	public const long MaxZipRatio = 200L;

	public static readonly TimeSpan IoTimeout = TimeSpan.FromSeconds(60L);

	public static readonly TimeSpan DefaultInstallerTimeout = TimeSpan.FromMinutes(15L);

	public static readonly TimeSpan MinDownloadTimeout = TimeSpan.FromMinutes(10L);

	public static readonly TimeSpan MaxDownloadTimeout = TimeSpan.FromMinutes(60L);

	private const long MinDownloadBytesPerSecond = 51200L;

	public static readonly TimeSpan StaleWorkDirAge = TimeSpan.FromHours(24);

	public static readonly (string Vi, string En) MsiStuckText = (Vi: "Windows Installer vẫn kẹt sau khi dừng trình cài trước — nên khởi động lại máy rồi cài lại gói này", En: "Windows Installer is still stuck after the previous installer was stopped — restart the PC, then install this package again");

	public const int ExitUserCancelled = 1602;

	public const int ExitRebootInitiated = 1641;

	public const int ExitRebootRequired = 3010;

	public const int ExitCancelled = 1223;

	public const int ExitNewerInstalled = 1638;

	private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new ConcurrentDictionary<string, SemaphoreSlim>(StringComparer.OrdinalIgnoreCase);

	private readonly ISoftwareInstallHost _host;

	private readonly HttpClient _http;

	public const string UserAgent = "CA05-Installer/1";

	private static readonly Regex VcRedistName = new Regex("^(?:vc_redist\\.(x64|x86|arm64)|vcredist_(x64|x86))\\.exe$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public const int MaxBusyRetries = 2;

	private static readonly byte[] InnoMark1 = Encoding.ASCII.GetBytes("JR.Inno.Setup");

	private static readonly byte[] InnoMark2 = Encoding.ASCII.GetBytes("Inno Setup Setup Data");

	private static readonly byte[] BurnMark = Encoding.ASCII.GetBytes(".wixburn");

	private static readonly byte[] IsMark = Encoding.ASCII.GetBytes("InstallShield");

	private static readonly byte[] AiMark = Encoding.ASCII.GetBytes("Advanced Installer");

	private static readonly byte[] SqMark = Encoding.ASCII.GetBytes("SquirrelSetup");

	private static readonly byte[] BrMark = Encoding.ASCII.GetBytes("BitRock InstallBuilder");

	private static readonly byte[] NsisMark1 = Encoding.ASCII.GetBytes("Nullsoft.NSIS.exehead");

	private static readonly byte[] NsisMark2 = Encoding.ASCII.GetBytes("NullsoftInst");

	public string CacheRoot { get; set; }

	public long CacheLimitBytes { get; set; } = 10737418240L;

	public string SharedCacheRoot { get; set; }

	public bool SharedCacheWrite { get; set; }

	public long SharedCacheLimitBytes { get; set; }

	public bool CleanupAfterInstall { get; set; }

	public Func<int, TimeSpan> NetRetryDelay { get; set; } = DownloadRetry.Delay;

	public long MaxBytesPerSecond { get; set; }

	public (Func<string, bool> Ensure, Func<string, bool> Fresh)? AdminDirs { get; set; }

	private bool RequireAdminOnlyDirs => AdminDirs.HasValue;

	public TimeSpan InstallerTimeout { get; set; } = DefaultInstallerTimeout;

	public IInstallEnvironment Environment { get; set; }

	public TimeSpan WatchInterval { get; set; } = TimeSpan.FromSeconds(5L);

	public TimeSpan? StallAfter { get; set; }

	public TimeSpan GiveUpAfter { get; set; } = InstallWatchdog.DefaultGiveUp;

	public TimeSpan WatchedHardCap { get; set; } = TimeSpan.FromMinutes(90L);

	public TimeSpan MsiWaitMax { get; set; } = TimeSpan.FromMinutes(10L);

	public Func<DateTime> Clock { get; set; } = () => DateTime.UtcNow;

	public bool MsiStuck { get; set; }

	public Func<int, TimeSpan> BusyRetryDelay { get; set; } = (int n) => TimeSpan.FromSeconds(15 << n);

	public TimeSpan? DownloadTimeoutOverride { get; set; }

	public SoftwareInstallEngine(ISoftwareInstallHost host, HttpMessageHandler handler)
	{
		_host = host ?? throw new ArgumentNullException("host");
		_http = new HttpClient(handler ?? throw new ArgumentNullException("handler"), disposeHandler: false)
		{
			Timeout = Timeout.InfiniteTimeSpan
		};
		_http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "CA05-Installer/1");
	}

	public SoftwareInstallError CanInstall(SoftwarePackage package, SoftwareVersion version)
	{
		if (package == null || version == null)
		{
			return SoftwareInstallError.NotAllowedByAction;
		}
		if (package.InstallFrozen)
		{
			return SoftwareInstallError.CatalogNotFresh;
		}
		if (version.Invalid == "BLOCKED_BY_FRESHNESS")
		{
			return SoftwareInstallError.KillSwitchBlocked;
		}
		if (package.Module.Length > 0 || IsThirdPartyRedistBundle(package))
		{
			return SoftwareInstallError.NotAllowedByAction;
		}
		if (package.Action != PackageAction.ApprovedDirectDownload && package.Action != PackageAction.ApprovedInteractiveInstall && package.Action != PackageAction.ApprovedUnattendedInstall)
		{
			return SoftwareInstallError.NotAllowedByAction;
		}
		InstallerType type = version.Type;
		bool flag = ((type == InstallerType.Unknown || type == InstallerType.Msix || type == InstallerType.MsStore) ? true : false);
		if (flag || version.Invalid == "NEEDS_CLIENT_UPDATE")
		{
			return SoftwareInstallError.NeedsClientUpdate;
		}
		if (version.Invalid.Length > 0)
		{
			return SoftwareInstallError.NotAllowedByAction;
		}
		if (version.Type == InstallerType.Winget)
		{
			if (!SoftwareCatalogParser.IsSafeWingetId(version.WingetId))
			{
				return SoftwareInstallError.NotAllowedByAction;
			}
		}
		else
		{
			if (!SoftwareCatalogParser.HostAllowed(version.Url, version.AllowedHosts))
			{
				return SoftwareInstallError.HostNotAllowed;
			}
			if (!Regex.IsMatch(version.Sha256 ?? "", "^[0-9a-fA-F]{64}$"))
			{
				return SoftwareInstallError.NotAllowedByAction;
			}
			if (NeedsSigner(version.Type) && string.IsNullOrWhiteSpace(version.SignerSubject))
			{
				return SoftwareInstallError.NotAllowedByAction;
			}
		}
		if (!ArchOk(_host.MachineArch, version.Arch))
		{
			return SoftwareInstallError.WrongArchitecture;
		}
		if (version.Type == InstallerType.Winget && string.IsNullOrEmpty(_host.FindWinget()))
		{
			return SoftwareInstallError.WingetMissing;
		}
		return SoftwareInstallError.None;
	}

	public static bool ArchOk(CpuArch machine, CpuArch pkg)
	{
		if (pkg == CpuArch.Neutral)
		{
			return true;
		}
		switch (machine)
		{
		case CpuArch.X86:
			return pkg == CpuArch.X86;
		case CpuArch.X64:
			if (pkg != CpuArch.X86)
			{
				return pkg == CpuArch.X64;
			}
			return true;
		case CpuArch.Arm64:
			if (pkg != CpuArch.X86 && pkg != CpuArch.X64)
			{
				return pkg == CpuArch.Arm64;
			}
			return true;
		default:
			return false;
		}
	}

	private static bool NeedsSigner(InstallerType t)
	{
		if (t != InstallerType.Msi && t != InstallerType.ExeInteractive)
		{
			return t == InstallerType.WebInstaller;
		}
		return true;
	}

	public static bool IsThirdPartyRedistBundle(SoftwarePackage p)
	{
		string text = (p.Slug + " " + p.NameEn + " " + p.NameVi).ToLowerInvariant();
		bool num = text.Contains("all-in-one") || text.Contains("all in one") || text.Contains("allinone") || Regex.IsMatch(text, "(^|[^a-z])aio([^a-z]|$)");
		bool flag = text.Contains("redist") || text.Contains("runtime") || text.Contains("vcredist") || text.Contains("visual c++");
		return num & flag;
	}

	public static bool IsMicrosoftVcRedist(SoftwareVersion v, string verifiedSignerSubject)
	{
		if (v == null || v.Type != InstallerType.ExeInteractive)
		{
			return false;
		}
		if (!Uri.TryCreate(v.Url, UriKind.Absolute, out Uri result))
		{
			return false;
		}
		if (VcRedistName.IsMatch(Path.GetFileName(result.AbsolutePath)) && string.Equals(CommonName(verifiedSignerSubject), "Microsoft Corporation", StringComparison.Ordinal))
		{
			return SymptomEngine.IsMicrosoftSubject(verifiedSignerSubject);
		}
		return false;
	}

	public static bool SignerMatches(string actualSubject, string expected)
	{
		if (string.IsNullOrWhiteSpace(actualSubject) || string.IsNullOrWhiteSpace(expected))
		{
			return false;
		}
		if (!expected.Contains('='))
		{
			return string.Equals(CommonName(actualSubject), expected.Trim(), StringComparison.Ordinal);
		}
		List<KeyValuePair<string, string>> list = Rdns(actualSubject);
		List<KeyValuePair<string, string>> list2 = Rdns(expected);
		if (list.Count == list2.Count)
		{
			return list.Zip(list2, (KeyValuePair<string, string> x, KeyValuePair<string, string> y) => string.Equals(x.Key, y.Key, StringComparison.OrdinalIgnoreCase) && string.Equals(x.Value, y.Value, StringComparison.Ordinal)).All((bool b) => b);
		}
		return false;
	}

	public static string CommonName(string subject)
	{
		return Rdns(subject ?? "").FirstOrDefault((KeyValuePair<string, string> kv) => string.Equals(kv.Key, "CN", StringComparison.OrdinalIgnoreCase)).Value ?? "";
	}

	private static List<KeyValuePair<string, string>> Rdns(string dn)
	{
		List<KeyValuePair<string, string>> list = new List<KeyValuePair<string, string>>();
		StringBuilder cur = new StringBuilder();
		bool flag = false;
		foreach (char c in dn)
		{
			if (c == '"')
			{
				flag = !flag;
			}
			if (c == ',' && !flag)
			{
				Flush();
			}
			else
			{
				cur.Append(c);
			}
		}
		Flush();
		return list;
		void Flush()
		{
			string text = cur.ToString().Trim();
			cur.Clear();
			int num = text.IndexOf('=');
			if (num <= 0)
			{
				if (text.Length > 0)
				{
					list.Add(new KeyValuePair<string, string>("", text));
				}
			}
			else
			{
				string text2 = text.Substring(num + 1).Trim();
				if (text2.Length >= 2 && text2[0] == '"' && text2[text2.Length - 1] == '"')
				{
					text2 = text2.Substring(1, text2.Length - 2);
				}
				list.Add(new KeyValuePair<string, string>(text.Substring(0, num).Trim(), text2));
			}
		}
	}

	public async Task<SoftwareInstallResult> InstallAsync(SoftwareInstallRequest request, IProgress<SoftwareInstallProgress> progress, CancellationToken ct)
	{
		StringBuilder log = new StringBuilder();
		SoftwareInstallResult res = new SoftwareInstallResult();
		string dir = null;
		FileStream locked = null;
		SemaphoreSlim gate = null;
		bool keepDir = false;
		try
		{
			SoftwarePackage p = request?.Package;
			SoftwareVersion v = request?.Version;
			SoftwareInstallError softwareInstallError = CanInstall(p, v);
			if (softwareInstallError != SoftwareInstallError.None)
			{
				return Finish(res, softwareInstallError, log, progress, "can_install=" + softwareInstallError);
			}
			if (!request.UserConsented)
			{
				return Finish(res, SoftwareInstallError.NotAllowedByAction, log, progress, "no user consent");
			}
			bool downloadOnly = IsDownloadOnly(request);
			if (downloadOnly && v.Type == InstallerType.Winget)
			{
				return Finish(res, SoftwareInstallError.NotAllowedByAction, log, progress, "download-only: winget would run the installer");
			}
			if (request.PrefetchOnly && (v.Type == InstallerType.Winget || string.IsNullOrEmpty(CacheRoot)))
			{
				return Finish(res, SoftwareInstallError.None, log, null, "prefetch: n/a");
			}
			if (v.Type == InstallerType.Winget)
			{
				return await InstallWingetAsync(request, res, log, progress, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			if (!IsFullPath(request.WorkDir))
			{
				return Finish(res, SoftwareInstallError.Unknown, log, progress, "bad WorkDir");
			}
			bool zip = v.Type == InstallerType.ZipPortable;
			if (zip && !IsFullPath(request.PortableRoot))
			{
				return Finish(res, SoftwareInstallError.Unknown, log, progress, "bad PortableRoot");
			}
			if (HasReparsePointOnPath(request.WorkDir) || (zip && HasReparsePointOnPath(request.PortableRoot)))
			{
				return Finish(res, SoftwareInstallError.Unknown, log, progress, "reparse point on WorkDir/PortableRoot");
			}
			(Func<string, bool>, Func<string, bool>)? adminDirs = AdminDirs;
			if (adminDirs.HasValue)
			{
				(Func<string, bool>, Func<string, bool>) valueOrDefault = adminDirs.GetValueOrDefault();
				if (!valueOrDefault.Item1(request.WorkDir) || (zip && !valueOrDefault.Item1(request.PortableRoot)))
				{
					return Finish(res, SoftwareInstallError.Unknown, log, progress, "WorkDir/PortableRoot not admin-only");
				}
			}
			Report(progress, SoftwareInstallStage.Resolving, "Đang chuẩn bị tải", "Preparing download");
			dir = Path.Combine(request.WorkDir, "sc-" + Guid.NewGuid().ToString("N").Substring(0, 12));
			if (!RequireAdminOnlyDirs)
			{
				Directory.CreateDirectory(dir);
			}
			else if (!AdminDirs.Value.Fresh(dir))
			{
				dir = null;
				return Finish(res, SoftwareInstallError.Unknown, log, progress, "run dir not admin-only");
			}
			if (v.Size > 0)
			{
				long? num = _host.FreeBytes(dir);
				if (num.HasValue)
				{
					long valueOrDefault2 = num.GetValueOrDefault();
					if (valueOrDefault2 < v.Size + 67108864)
					{
						return Finish(res, SoftwareInstallError.LowDiskSpace, log, progress, $"free={valueOrDefault2} need={v.Size}");
					}
				}
			}
			string file = Path.Combine(dir, LocalFileName(v));
			string cached = InstallerCache.PathFor(CacheRoot, v.Sha256, Path.GetExtension(file));
			string part = InstallerCache.PartialFor(CacheRoot, v.Sha256);
			SignatureCheck sig = null;
			SemaphoreSlim g = ((cached == null) ? null : Gates.GetOrAdd(Path.GetFileName(cached), (string _) => new SemaphoreSlim(1, 1)));
			if (g != null)
			{
				await g.WaitAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
				gate = g;
			}
			if (request.PrefetchOnly && File.Exists(cached))
			{
				return Finish(res, SoftwareInstallError.None, log, null, "prefetch: already cached");
			}
			if (InstallerCache.TryCopyOut(cached, file))
			{
				Report(progress, SoftwareInstallStage.Verifying, "Đang kiểm tra mã băm và chữ ký số", "Verifying hash and digital signature");
				SoftwareInstallError softwareInstallError2 = VerifyLocked(file, v, log, out locked, out sig);
				if (softwareInstallError2 == SoftwareInstallError.None)
				{
					log.AppendLine("cache hit: " + Path.GetFileName(cached));
					res.UsedUrl = "cache:" + Path.GetFileName(cached);
					res.FromCache = true;
					InstallerCache.StoreShared(SharedCacheRoot, SharedCacheWrite, v.Sha256, Path.GetExtension(file), locked, SharedCacheLimitBytes);
				}
				else
				{
					log.AppendLine("cache rejected: " + softwareInstallError2);
					InstallerCache.Delete(cached);
					TryDelete(file);
				}
			}
			if (locked == null)
			{
				FileStream sl = null;
				SignatureCheck ss = null;
				if (InstallerCache.TryUseShared(SharedCacheRoot, v.Sha256, Path.GetExtension(file), file, SharedCacheWrite, (string f) => VerifyLocked(f, v, log, out sl, out ss) == SoftwareInstallError.None, (string value2) =>
				{
					log.AppendLine(value2);
				}))
				{
					locked = sl;
					sig = ss;
					res.UsedUrl = "shared-cache:" + Path.GetFileName(file);
					res.FromCache = true;
					InstallerCache.Store(cached, locked, CacheLimitBytes);
				}
			}
			List<(string Url, List<string> Hosts, bool Fallback)> sources = new List<(string, List<string>, bool)>();
			if (v.Status != SourceStatus.Broken)
			{
				sources.Add((v.Url, v.AllowedHosts, false));
			}
			foreach (FallbackSource fallback in v.Fallbacks)
			{
				if (fallback.Status != SourceStatus.Broken)
				{
					if (!SoftwareCatalogParser.HostAllowed(fallback.Url, fallback.AllowedHosts))
					{
						log.AppendLine("fallback skipped (host not allowed): " + fallback.Url);
					}
					else
					{
						sources.Add((fallback.Url, fallback.AllowedHosts, true));
					}
				}
			}
			SoftwareInstallError firstSecurity = SoftwareInstallError.None;
			SoftwareInstallError lastErr = SoftwareInstallError.None;
			bool allNetwork = sources.Count > 0;
			string dnsHost = null;
			int srcNo = 0;
			bool flag;
			foreach (var s in (locked == null) ? sources : new List<(string, List<string>, bool)>())
			{
				ct.ThrowIfCancellationRequested();
				srcNo++;
				log.AppendLine((s.Item3 ? "fallback: " : "source: ") + s.Item1 + $" (attempt {srcNo}/{sources.Count})");
				int attempt = 0;
				DownloadOutcome downloadOutcome;
				while (true)
				{
					long before = PartLength(part);
					downloadOutcome = await DownloadAsync(s.Item1, s.Item2, v.Size, file, part, progress, log, ct, v.ChunkSha256).ConfigureAwait(continueOnCapturedContext: false);
					bool networkDrop = downloadOutcome.Network && downloadOutcome.Disk == null && downloadOutcome.Error == SoftwareInstallError.SourceUnavailable;
					if (!DownloadRetry.ShouldRetry(attempt, networkDrop, PartLength(part) > before))
					{
						break;
					}
					TimeSpan delay = NetRetryDelay(attempt);
					StringBuilder stringBuilder = log;
					StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(30, 3, stringBuilder);
					handler.AppendLiteral("network drop: resume ");
					handler.AppendFormatted(attempt + 1);
					handler.AppendLiteral("/");
					handler.AppendFormatted(3);
					handler.AppendLiteral(" after ");
					handler.AppendFormatted(delay.TotalSeconds, "0");
					handler.AppendLiteral("s");
					stringBuilder.AppendLine(ref handler);
					Report(progress, SoftwareInstallStage.Downloading, $"Mất kết nối — tải tiếp sau {delay.TotalSeconds:0} giây", $"Connection lost — resuming in {delay.TotalSeconds:0} s");
					await Task.Delay(delay, ct).ConfigureAwait(continueOnCapturedContext: false);
					attempt++;
				}
				SoftwareInstallError softwareInstallError3 = downloadOutcome.Error;
				if (downloadOutcome.Disk != null)
				{
					TryDelete(file);
					res.MessageVi = "Không ghi được tệp tải về: " + UserErrorText.Describe(downloadOutcome.Disk, en: false);
					res.MessageEn = "Could not write the downloaded file: " + UserErrorText.Describe(downloadOutcome.Disk, en: true);
					return Finish(res, softwareInstallError3, log, progress, "disk write failed", res.MessageVi, res.MessageEn);
				}
				if (softwareInstallError3 == SoftwareInstallError.None)
				{
					Report(progress, SoftwareInstallStage.Verifying, "Đang kiểm tra mã băm và chữ ký số", "Verifying hash and digital signature");
					softwareInstallError3 = VerifyLocked(file, v, log, out locked, out sig);
					flag = ((softwareInstallError3 == SoftwareInstallError.BadSignature || (uint)(softwareInstallError3 - 23) <= 1u) ? true : false);
					if (flag && res.SignatureFailure != SignatureFailure.Revoked)
					{
						res.SignatureFailure = softwareInstallError3 switch
						{
							SoftwareInstallError.CertRevoked => SignatureFailure.Revoked, 
							SoftwareInstallError.Unsigned => SignatureFailure.NoSignature, 
							_ => SignatureFailure.ChainError, 
						};
					}
					if (softwareInstallError3 == SoftwareInstallError.None)
					{
						res.UsedUrl = downloadOutcome.FinalUrl;
						res.UsedFallback = s.Item3;
						InstallerCache.Store(cached, locked, CacheLimitBytes);
						InstallerCache.StoreShared(SharedCacheRoot, SharedCacheWrite, v.Sha256, Path.GetExtension(file), locked, SharedCacheLimitBytes);
						break;
					}
				}
				TryDelete(file);
				log.AppendLine($"source failed: {softwareInstallError3}" + ((srcNo < sources.Count) ? " -> next source" : ""));
				lastErr = softwareInstallError3;
				if (!downloadOutcome.Network)
				{
					allNetwork = false;
				}
				if (downloadOutcome.DnsHost != null && dnsHost == null)
				{
					dnsHost = downloadOutcome.DnsHost;
				}
				if (firstSecurity == SoftwareInstallError.None && IsSecurityError(softwareInstallError3))
				{
					firstSecurity = softwareInstallError3;
				}
			}
			if (locked == null)
			{
				SoftwareInstallError e;
				if (firstSecurity != SoftwareInstallError.None)
				{
					e = firstSecurity;
				}
				else if (lastErr == SoftwareInstallError.DownloadTimedOut)
				{
					e = SoftwareInstallError.DownloadTimedOut;
				}
				else
				{
					e = (allNetwork ? SoftwareInstallError.NoInternet : SoftwareInstallError.SourceUnavailable);
				}
				if (((dnsHost != null) & allNetwork) && firstSecurity == SoftwareInstallError.None)
				{
					(res.MessageVi, res.MessageEn) = DownloadNetError.Message(dnsHost);
					return Finish(res, e, log, progress, $"no usable source (tried {srcNo}, last={lastErr}, dns={dnsHost})", res.MessageVi, res.MessageEn);
				}
				return Finish(res, e, log, progress, $"no usable source (tried {srcNo}, last={lastErr})");
			}
			gate?.Release();
			gate = null;
			ct.ThrowIfCancellationRequested();
			if (request.PrefetchOnly)
			{
				return Finish(res, SoftwareInstallError.None, log, null, "prefetched");
			}
			if (downloadOnly)
			{
				locked.Dispose();
				locked = null;
				keepDir = true;
				res.DownloadedPath = dir;
				return Finish(res, SoftwareInstallError.None, log, progress, "download-only: " + file, "Đã tải và kiểm tra xong; tệp nằm ở " + dir, "Downloaded and verified; the file is in " + dir);
			}
			if (zip)
			{
				Report(progress, SoftwareInstallStage.Installing, "Đang giải nén ứng dụng portable", "Extracting portable app");
				SoftwareInstallError softwareInstallError4 = ExtractZip(locked, request.PortableRoot, p.Slug, log, out var installed);
				string text = ((softwareInstallError4 == SoftwareInstallError.None && p.Slug != "evkey") ? SafeSetupInside(installed, log) : null);
				if (text == null)
				{
					if (softwareInstallError4 == SoftwareInstallError.None)
					{
						res.InstalledPath = installed;
					}
					return AfterInstall(Finish(res, softwareInstallError4, log, progress, "zip=" + softwareInstallError4), cached, part, log);
				}
				string text2 = Path.Combine(dir, "zip-setup");
				MoveDir(installed, text2);
				file = Path.Combine(text2, Path.GetRelativePath(installed, text));
				v = v.AsInstaller(file.EndsWith(".msi", StringComparison.OrdinalIgnoreCase) ? InstallerType.Msi : InstallerType.ExeInteractive);
				log.AppendLine("zip: wraps installer " + Path.GetFileName(file));
			}
			else if (v.Type == InstallerType.ExeInteractive && IsFullPath(request.PortableRoot) && !HasReparsePointOnPath(request.PortableRoot) && !PortableDetect.CatalogSaysInstaller(v) && PortableDetect.IsPortableExe(file, v.Url))
			{
				Report(progress, SoftwareInstallStage.Installing, "Ứng dụng chạy thẳng — đang chép vào thư mục ứng dụng", "Portable app — copying to the apps folder");
				adminDirs = AdminDirs;
				if (adminDirs.HasValue && !adminDirs.GetValueOrDefault().Item1(request.PortableRoot))
				{
					return AfterInstall(Finish(res, SoftwareInstallError.Unknown, log, progress, "PortableRoot not admin-only"), cached, part, log);
				}
				SoftwareInstallError softwareInstallError5 = CopyPortableExe(locked, file, request.PortableRoot, p.Slug, log, out var installed2);
				if (softwareInstallError5 == SoftwareInstallError.None)
				{
					res.InstalledPath = installed2;
				}
				return AfterInstall(Finish(res, softwareInstallError5, log, progress, "portable-exe=" + softwareInstallError5), cached, part, log);
			}
			flag = v.Kind == InstallerKind.Dup;
			if (flag)
			{
				InstallerType type = v.Type;
				bool flag2 = ((type == InstallerType.ExeInteractive || type == InstallerType.WebInstaller) ? true : false);
				flag = flag2;
			}
			string dupLog = (flag ? DupLogNoSpaces(RequireAdminOnlyDirs ? Path.Combine(dir, Path.GetFileName(DupLogPath(p.Slug))) : DupLogPath(p.Slug)) : null);
			InstallCommand cmd = BuildCommand(v, (request.AcceptedTermsInApp && request.UserConsented) ? PackageAction.ApprovedUnattendedInstall : p.Action, file, dir, dupLog);
			log.AppendLine("run: " + cmd.Tool.ToString() + " " + string.Join(" ", cmd.Args));
			bool flag3 = v.UsesSilentArgs || cmd.Args.Contains("/qn") || (v.Kind == InstallerKind.Dup && cmd.Args.Contains("/s")) || cmd.Args.Contains("/VERYSILENT") || cmd.Args.Contains("/S") || cmd.Args.Contains("/quiet") || cmd.Args.Contains("/v/qn") || cmd.Args.Contains("--silent") || cmd.Args.Contains("unattended") || cmd.Args.Contains("/qb!") || cmd.Args.Contains("/SILENT") || cmd.Args.Contains("/passive") || cmd.Args.Contains("/v/qb");
			if (v.NeedsUserClick)
			{
				Report(progress, SoftwareInstallStage.WaitingForUser, "Trình cài cần bạn bấm 1 lần trong lúc cài — xem cửa sổ trình cài", "The installer needs one click from you — see the installer window");
			}
			else if (flag3)
			{
				Report(progress, SoftwareInstallStage.Installing, "Đang cài tự động — không cần bấm gì", "Installing automatically — no clicks needed");
			}
			else
			{
				Report(progress, SoftwareInstallStage.WaitingForUser, "Trình cài đã mở — làm theo hướng dẫn và tự đọc điều khoản trên cửa sổ trình cài", "Installer is open — follow its steps and review the license terms in the installer window");
			}
			ExeKind kind = ((cmd.Tool != InstallTool.Msiexec) ? TemplateKind(v.Kind, DetectExeKind(file)) : ExeKind.Unknown);
			if (cmd.Tool != InstallTool.Msiexec && (kind == ExeKind.Nsis || v.Kind == InstallerKind.Nsis))
			{
				log.AppendLine("installer-family=nsis");
			}
			bool usesMsi = InstallerLogArgs.UsesMsi(v.Type, kind);
			WatchCtx watch = null;
			if (Environment != null)
			{
				string[] array = (v.UsesSilentArgs ? Array.Empty<string>() : InstallerLogArgs.For(v.Type, kind, Path.Combine(dir, "install.log")));
				watch = new WatchCtx
				{
					LogPath = ((array.Length != 0) ? Path.Combine(dir, "install.log") : ""),
					UsesMsi = usesMsi,
					Size = v.Size,
					Progress = progress,
					Silent = (flag3 && !v.NeedsUserClick),
					HasLog = (array.Length != 0)
				};
				cmd.Args.AddRange(array);
				if (SafeEnv(() => Environment.RebootPending()))
				{
					var (detailVi, detailEn) = InstallWatchText.RebootPending;
					progress?.Report(new SoftwareInstallProgress
					{
						Stage = SoftwareInstallStage.Installing,
						DetailVi = detailVi,
						DetailEn = detailEn,
						Notice = InstallNotice.RebootPending
					});
					log.AppendLine("reboot pending before install");
				}
				if (usesMsi && MsiStuck)
				{
					if (SafeEnv(() => Environment.MsiBusy()))
					{
						(string Vi, string En) msiStuckText = MsiStuckText;
						string item = msiStuckText.Vi;
						string item2 = msiStuckText.En;
						res.MessageVi = item;
						res.MessageEn = item2;
						return Finish(res, SoftwareInstallError.InstallerFailed, log, progress, "skipped: windows installer still stuck after watchdog stop", item, item2);
					}
					MsiStuck = false;
				}
			}
			InstallRunOutcome installRunOutcome = await RunInstallerAsync(cmd, log, ct, watch).ConfigureAwait(continueOnCapturedContext: false);
			int num2 = cmd.Args.IndexOf("/S");
			if (cmd.Tool != InstallTool.Msiexec && installRunOutcome != null && !installRunOutcome.Cancelled && !installRunOutcome.TimedOut && !installRunOutcome.UacDeclined && InstallExitTable.ShouldRetryNsisAllUsers(kind, v.PerMachine, num2 >= 0, installRunOutcome.ExitCode, alreadyRetried: false))
			{
				log.AppendLine("exit 666660 (NsisMultiUser: invalid parameters): retry once with /S /allusers");
				try
				{
					Diag.Log("SoftwareInstall", "Info", "nsis 666660 => retry /S /allusers: " + p.Slug);
				}
				catch (Exception)
				{
				}
				cmd.Args.Insert(num2 + 1, "/allusers");
				installRunOutcome = await RunInstallerAsync(cmd, log, ct, watch).ConfigureAwait(continueOnCapturedContext: false);
				log.AppendLine("retry /allusers: exit=" + (installRunOutcome?.ExitCode?.ToString() ?? "-"));
			}
			if ((installRunOutcome?.Stalled ?? false) & usesMsi)
			{
				MsiStuck = true;
			}
			if ((watch?.HasLog ?? false) && (installRunOutcome == null || installRunOutcome.ExitCode != 0))
			{
				string value = SafeEnv(() => Environment.LogTail(watch.LogPath));
				if (!string.IsNullOrEmpty(value))
				{
					log.AppendLine("installer log tail:").AppendLine(value);
				}
			}
			return AfterInstall(FinishRun(res, installRunOutcome, IsMicrosoftVcRedist(v, sig?.Subject) | usesMsi, log, progress, kind == ExeKind.Dup), cached, part, log);
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			res.Error = SoftwareInstallError.UserCancelled;
			log.AppendLine("cancelled");
			res.TechLog = log.ToString();
			Report(progress, SoftwareInstallStage.Cancelled, "Đã hủy", "Cancelled");
			return res;
		}
		catch (Exception ex3)
		{
			return Finish(res, SoftwareInstallError.Unknown, log, progress, ex3.GetType().Name + ": " + ex3.Message);
		}
		finally
		{
			locked?.Dispose();
			gate?.Release();
			if (dir != null && !keepDir)
			{
				TryDeleteDir(dir);
			}
		}
	}

	private SoftwareInstallResult AfterInstall(SoftwareInstallResult r, string cached, string part, StringBuilder log)
	{
		bool flag = !CleanupAfterInstall || r == null;
		if (!flag)
		{
			SoftwareInstallError error = r.Error;
			bool flag2 = ((error == SoftwareInstallError.None || error == SoftwareInstallError.RebootRequired) ? true : false);
			flag = !flag2;
		}
		if (flag)
		{
			return r;
		}
		InstallerCache.Delete(cached);
		if (part != null)
		{
			InstallerCache.DropPartial(part);
		}
		log.AppendLine("cleanup: removed cached installer after install");
		r.TechLog = log.ToString();
		return r;
	}

	private static long PartLength(string part)
	{
		try
		{
			return (part != null && File.Exists(part)) ? new FileInfo(part).Length : 0;
		}
		catch (Exception)
		{
			return 0L;
		}
	}

	private async Task<SoftwareInstallResult> InstallWingetAsync(SoftwareInstallRequest req, SoftwareInstallResult res, StringBuilder log, IProgress<SoftwareInstallProgress> progress, CancellationToken ct)
	{
		string text = _host.FindWinget();
		if (string.IsNullOrEmpty(text))
		{
			return Finish(res, SoftwareInstallError.WingetMissing, log, progress, "winget missing");
		}
		ct.ThrowIfCancellationRequested();
		InstallCommand installCommand = BuildCommand(req.Version, req.Package.Action, text, IsFullPath(req.WorkDir) ? req.WorkDir : "");
		if (req.Version.NeedsUserClick)
		{
			installCommand.Args.Remove("--silent");
			installCommand.Args.Add("--interactive");
			Report(progress, SoftwareInstallStage.WaitingForUser, "Trình cài cần bạn bấm 1 lần trong lúc cài — xem cửa sổ trình cài", "The installer needs one click from you — see the installer window");
		}
		else
		{
			Report(progress, SoftwareInstallStage.WaitingForUser, "winget đang chạy — đọc và trả lời câu hỏi điều khoản trên cửa sổ winget", "winget is running — read and answer the license prompts in the winget window");
		}
		log.AppendLine("run: winget " + string.Join(" ", installCommand.Args));
		WatchCtx watch = null;
		string logPath = "";
		if (Environment != null)
		{
			logPath = (IsFullPath(req.WorkDir) ? Path.Combine(req.WorkDir, "winget-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".log") : "");
			if (logPath.Length > 0)
			{
				(Func<string, bool>, Func<string, bool>)? adminDirs = AdminDirs;
				if (adminDirs.HasValue && !adminDirs.GetValueOrDefault().Item1(req.WorkDir))
				{
					logPath = "";
				}
			}
			if (logPath.Length > 0)
			{
				Directory.CreateDirectory(req.WorkDir);
				installCommand.Args.AddRange(new string[2] { "--log", logPath });
			}
			watch = new WatchCtx
			{
				LogPath = logPath,
				Progress = progress,
				Silent = false,
				HasLog = (logPath.Length > 0)
			};
		}
		InstallRunOutcome installRunOutcome;
		try
		{
			installRunOutcome = await RunInstallerAsync(installCommand, log, ct, watch).ConfigureAwait(continueOnCapturedContext: false);
			if (logPath.Length > 0 && (installRunOutcome == null || installRunOutcome.ExitCode != 0))
			{
				string value = SafeEnv(() => Environment.LogTail(logPath));
				if (!string.IsNullOrEmpty(value))
				{
					log.AppendLine("winget log tail:").AppendLine(value);
				}
			}
		}
		finally
		{
			if (logPath.Length > 0)
			{
				try
				{
					File.Delete(logPath);
				}
				catch (Exception)
				{
				}
			}
		}
		res.UsedUrl = "winget:" + req.Version.WingetId;
		if (installRunOutcome != null && !installRunOutcome.UacDeclined && !installRunOutcome.TimedOut && !installRunOutcome.Cancelled)
		{
			int? exitCode = installRunOutcome.ExitCode;
			if (exitCode.HasValue)
			{
				int valueOrDefault = exitCode.GetValueOrDefault();
				switch (InstallExitTable.Classify(InstallerFamily.Winget, valueOrDefault))
				{
				case ExitClass.AlreadyCurrent:
					res.ExitCode = valueOrDefault;
					res.AlreadyNewer = true;
					return Finish(res, SoftwareInstallError.None, log, progress, $"exit={valueOrDefault} (winget: no applicable upgrade, already current)", "Máy đã có bản mới nhất — không cần cài", "The latest version is already installed — nothing to do");
				case ExitClass.SuccessReboot:
					res.ExitCode = valueOrDefault;
					res.RebootRequired = true;
					return Finish(res, SoftwareInstallError.RebootRequired, log, progress, $"exit={valueOrDefault} (winget: reboot required to finish)");
				case ExitClass.HashMismatch:
					res.ExitCode = valueOrDefault;
					return Finish(res, SoftwareInstallError.HashMismatch, log, progress, $"exit={valueOrDefault} (winget: installer hash mismatch)", "Mã băm tệp trình cài không khớp danh mục winget; đã dừng để an toàn", "The installer hash does not match the winget catalog; stopped for safety");
				}
			}
		}
		return FinishRun(res, installRunOutcome, newerOk: false, log, progress);
	}

	public static bool IsDownloadOnly(SoftwareInstallRequest r)
	{
		bool? flag = r?.Version?.DownloadOnly;
		if (!flag.HasValue)
		{
			if (r != null && r.Package?.Action == PackageAction.ApprovedDirectDownload)
			{
				return !r.AcceptedTermsInApp;
			}
			return false;
		}
		return flag == true;
	}

	private async Task<InstallRunOutcome> RunInstallerAsync(InstallCommand cmd, StringBuilder log, CancellationToken ct, WatchCtx watch = null)
	{
		int attempt = 0;
		InstallRunOutcome installRunOutcome;
		while (true)
		{
			if (watch?.UsesMsi ?? false)
			{
				await WaitMsiFreeAsync(watch.Progress, log, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			installRunOutcome = await RunInstallerOnceAsync(cmd, ct, watch).ConfigureAwait(continueOnCapturedContext: false);
			if (cmd.Tool == InstallTool.Winget)
			{
				break;
			}
			int? exitCode = installRunOutcome.ExitCode;
			if (!exitCode.HasValue)
			{
				break;
			}
			int valueOrDefault = exitCode.GetValueOrDefault();
			if (InstallExitTable.Classify(InstallerFamily.Other, valueOrDefault) != ExitClass.RetryBusy || attempt >= 2)
			{
				break;
			}
			TimeSpan delay = BusyRetryDelay(attempt);
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(51, 3, log);
			handler.AppendLiteral("exit 1618 (Windows Installer busy): retry ");
			handler.AppendFormatted(attempt + 1);
			handler.AppendLiteral("/");
			handler.AppendFormatted(2);
			handler.AppendLiteral(" after ");
			handler.AppendFormatted(delay.TotalSeconds, "0");
			handler.AppendLiteral("s");
			log.AppendLine(ref handler);
			await Task.Delay(delay, ct).ConfigureAwait(continueOnCapturedContext: false);
			attempt++;
		}
		return installRunOutcome;
	}

	private async Task<InstallRunOutcome> RunInstallerOnceAsync(InstallCommand cmd, CancellationToken ct, WatchCtx watch = null)
	{
		CancellationTokenSource cap = CancellationTokenSource.CreateLinkedTokenSource(ct);
		try
		{
			IInstallEnvironment env = ((watch != null) ? Environment : null);
			TimeSpan limit = ((env != null && WatchedHardCap > InstallerTimeout) ? WatchedHardCap : InstallerTimeout);
			cap.CancelAfter(limit);
			CancellationTokenSource stopMon = new CancellationTokenSource();
			try
			{
				int pid = 0;
				bool gaveUp = false;
				Task mon = Task.CompletedTask;
				if (env != null)
				{
					InstallWatchdog dog = new InstallWatchdog(Clock(), StallAfter ?? InstallWatchdog.StallFor(watch.Size), GiveUpAfter);
					Action<int> prevStarted = cmd.Started;
					cmd.Started = (int id) =>
					{
						Volatile.Write(ref pid, id);
						prevStarted?.Invoke(id);
					};
					mon = Task.Run(async () =>
					{
						string lastVi = null;
						bool warned = false;
						bool sigSeen = false;
						while (true)
						{
							try
							{
								await Task.Delay(WatchInterval, stopMon.Token).ConfigureAwait(continueOnCapturedContext: false);
							}
							catch (OperationCanceledException)
							{
								return;
							}
							int id = Volatile.Read(in pid);
							long logBytes = ((watch.LogPath.Length > 0) ? SafeEnv(() => env.LogBytes(watch.LogPath)) : 0);
							long num = ((id != 0) ? SafeEnv(() => env.ChildSignature(id)) : 0);
							sigSeen |= num != 0;
							DateTime now = Clock();
							WatchState watchState = dog.Observe(now, logBytes, num);
							if (watchState == WatchState.GiveUp && watch.Silent && (watch.HasLog | sigSeen))
							{
								break;
							}
							if (watchState == WatchState.GiveUp)
							{
								watchState = ((!dog.Snoozed(now)) ? WatchState.Stalled : WatchState.Active);
							}
							(string, string)? tuple = ((watch.LogPath.Length > 0) ? InstallerLogStep.Parse(SafeEnv(() => env.LogTail(watch.LogPath)) ?? "") : (((string, string)?)null));
							if (watchState == WatchState.Stalled)
							{
								int num2 = dog.IdleMinutes(now);
								var (detailVi, detailEn) = InstallWatchText.Stalled(num2);
								watch.Progress?.Report(new SoftwareInstallProgress
								{
									Stage = SoftwareInstallStage.Installing,
									DetailVi = detailVi,
									DetailEn = detailEn,
									Notice = InstallNotice.Stalled,
									StalledMinutes = num2,
									Watch = dog
								});
								warned = true;
							}
							else
							{
								if (tuple.HasValue)
								{
									(string, string) valueOrDefault = tuple.GetValueOrDefault();
									if ((valueOrDefault.Item1 != lastVi) | warned)
									{
										lastVi = valueOrDefault.Item1;
										warned = false;
										watch.Progress?.Report(new SoftwareInstallProgress
										{
											Stage = SoftwareInstallStage.Installing,
											DetailVi = valueOrDefault.Item1,
											DetailEn = valueOrDefault.Item2,
											Watch = dog
										});
										continue;
									}
								}
								if (warned)
								{
									warned = false;
									watch.Progress?.Report(new SoftwareInstallProgress
									{
										Stage = SoftwareInstallStage.Installing,
										DetailVi = "Đang cài…",
										DetailEn = "Installing…",
										Watch = dog
									});
								}
							}
						}
						gaveUp = true;
						cap.Cancel();
					});
				}
				InstallRunOutcome o;
				try
				{
					o = (await _host.RunAsync(cmd, cap.Token).ConfigureAwait(continueOnCapturedContext: false)) ?? new InstallRunOutcome
					{
						Error = "no outcome"
					};
				}
				finally
				{
					stopMon.Cancel();
					try
					{
						await mon.ConfigureAwait(continueOnCapturedContext: false);
					}
					catch (Exception)
					{
					}
				}
				if (o.Cancelled && !ct.IsCancellationRequested)
				{
					o = new InstallRunOutcome
					{
						ExitCode = o.ExitCode,
						Cancelled = true,
						TimedOut = true,
						Stalled = gaveUp,
						Cap = limit,
						Error = (o.Error + (gaveUp ? " watchdog" : " timeout")).Trim()
					};
				}
				return o;
			}
			finally
			{
				if (stopMon != null)
				{
					((IDisposable)stopMon).Dispose();
				}
			}
		}
		finally
		{
			if (cap != null)
			{
				((IDisposable)cap).Dispose();
			}
		}
	}

	private async Task WaitMsiFreeAsync(IProgress<SoftwareInstallProgress> progress, StringBuilder log, CancellationToken ct)
	{
		IInstallEnvironment env = Environment;
		if (env != null && SafeEnv(() => env.MsiBusy()))
		{
			var (detailVi, detailEn) = InstallWatchText.MsiBusy;
			progress?.Report(new SoftwareInstallProgress
			{
				Stage = SoftwareInstallStage.Installing,
				DetailVi = detailVi,
				DetailEn = detailEn,
				Notice = InstallNotice.MsiBusy
			});
			log.AppendLine("windows installer busy: waiting");
			DateTime until = Clock() + MsiWaitMax;
			while (SafeEnv(() => env.MsiBusy()) && Clock() < until)
			{
				await Task.Delay(WatchInterval, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			progress?.Report(InstallWatchText.MsiFreed());
		}
	}

	private static T SafeEnv<T>(Func<T> f)
	{
		try
		{
			return f();
		}
		catch (Exception)
		{
			return default;
		}
	}

	public static InstallCommand BuildCommand(SoftwareVersion v, PackageAction action, string file, string workDir, string dupLog = null)
	{
		InstallCommand installCommand = new InstallCommand
		{
			FilePath = file,
			WorkingDir = workDir
		};
		switch (v.Type)
		{
		case InstallerType.Msi:
			installCommand.Tool = InstallTool.Msiexec;
			installCommand.Args.Add("/i");
			installCommand.Args.Add(file);
			if (action == PackageAction.ApprovedUnattendedInstall)
			{
				IReadOnlyList<string> readOnlyList = WingetSilentFor(v);
				if (readOnlyList.Count > 0)
				{
					AddMissing(installCommand.Args, readOnlyList);
				}
				else
				{
					installCommand.Args.Add((v.Silent == SilentLevel.Progress) ? "/qb!" : "/qn");
				}
			}
			AddMissing(installCommand.Args, v.WingetCustom);
			AddMissing(installCommand.Args, new string[1] { "/norestart" });
			if (v.PerMachine == true)
			{
				installCommand.Args.Add("ALLUSERS=1");
			}
			else if (v.PerMachine == false)
			{
				installCommand.Args.AddRange(new string[2] { "ALLUSERS=2", "MSIINSTALLPERUSER=1" });
			}
			break;
		case InstallerType.ExeInteractive:
		case InstallerType.WebInstaller:
		{
			installCommand.Tool = InstallTool.Installer;
			if (v.UsesSilentArgs)
			{
				installCommand.Args.AddRange(v.SilentArgs);
				break;
			}
			ExeKind exeKind = TemplateKind(v.Kind, DetectExeKind(file));
			bool flag = action == PackageAction.ApprovedUnattendedInstall;
			bool flag2 = v.Silent == SilentLevel.Progress;
			if (exeKind == ExeKind.Inno)
			{
				if (flag)
				{
					installCommand.Args.AddRange(new string[4]
					{
						flag2 ? "/SILENT" : "/VERYSILENT",
						"/SUPPRESSMSGBOXES",
						"/SP-",
						"/CLOSEAPPLICATIONS"
					});
				}
				installCommand.Args.Add("/NORESTART");
				if (v.PerMachine == true)
				{
					installCommand.Args.Add("/ALLUSERS");
				}
				else if (v.PerMachine == false)
				{
					installCommand.Args.Add("/CURRENTUSER");
				}
			}
			else if ((exeKind == ExeKind.Nsis) & flag)
			{
				installCommand.Args.Add("/S");
				if (v.PerMachine == true)
				{
					installCommand.Args.Add("/allusers");
				}
				else if (v.PerMachine == false)
				{
					installCommand.Args.Add("/currentuser");
				}
			}
			else if (exeKind == ExeKind.Burn)
			{
				if (flag)
				{
					installCommand.Args.Add(flag2 ? "/passive" : "/quiet");
				}
				installCommand.Args.Add("/norestart");
			}
			else if ((exeKind == ExeKind.InstallShield) & flag)
			{
				installCommand.Args.AddRange(new string[2]
				{
					"/s",
					flag2 ? "/v/qb" : "/v/qn"
				});
			}
			else if ((exeKind == ExeKind.AdvancedInstaller) & flag)
			{
				installCommand.Args.AddRange(new string[3] { "/exenoui", "/qn", "/norestart" });
			}
			else if ((exeKind == ExeKind.Squirrel) & flag)
			{
				installCommand.Args.Add("--silent");
			}
			else if ((exeKind == ExeKind.BitRock) & flag)
			{
				installCommand.Args.AddRange(new string[2] { "--mode", "unattended" });
			}
			else if ((exeKind == ExeKind.Dup) & flag)
			{
				installCommand.Args.AddRange(DupArgs(dupLog));
			}
			if (flag && exeKind != ExeKind.Unknown)
			{
				AddMissing(installCommand.Args, WingetSilentFor(v));
			}
			AddMissing(installCommand.Args, v.WingetCustom);
			break;
		}
		case InstallerType.Winget:
		{
			if (!SoftwareCatalogParser.IsSafeWingetId(v.WingetId))
			{
				throw new InvalidOperationException("unsafe winget id");
			}
			installCommand.Tool = InstallTool.Winget;
			installCommand.Args.AddRange(new string[6] { "install", "--id", v.WingetId, "--exact", "--source", "winget" });
			installCommand.Args.Add("--silent");
			if (AppCatalog.IsPinnedVersion(v.Version))
			{
				installCommand.Args.AddRange(new string[2] { "--version", v.Version });
			}
			string text = v.Arch switch
			{
				CpuArch.X64 => "x64", 
				CpuArch.X86 => "x86", 
				CpuArch.Arm64 => "arm64", 
				_ => "", 
			};
			if (text.Length > 0)
			{
				installCommand.Args.AddRange(new string[2] { "--architecture", text });
			}
			break;
		}
		default:
			throw new InvalidOperationException("no adapter for " + v.Type);
		}
		return installCommand;
	}

	private static IReadOnlyList<string> WingetSilentFor(SoftwareVersion v)
	{
		List<string> list = v.WingetSilent ?? new List<string>();
		List<string> list2 = v.WingetSilentWithProgress ?? new List<string>();
		if (v.Silent != SilentLevel.Progress)
		{
			if (list.Count <= 0)
			{
				return list2;
			}
			return list;
		}
		if (list2.Count <= 0)
		{
			return list;
		}
		return list2;
	}

	private static void AddMissing(List<string> args, IEnumerable<string> toks)
	{
		if (toks == null)
		{
			return;
		}
		foreach (string tok in toks)
		{
			if (!string.IsNullOrEmpty(tok))
			{
				string k = KeyOf(tok);
				if (!args.Any((string a) => string.Equals(KeyOf(a ?? ""), k, StringComparison.OrdinalIgnoreCase)))
				{
					args.Add(tok);
				}
			}
		}
		static string KeyOf(string a)
		{
			int num = a.IndexOf('=');
			if (num <= 0)
			{
				return a;
			}
			return a.Substring(0, num + 1);
		}
	}

	public static string DupLogPath(string slug, string tempRoot = null)
	{
		string text = new string((slug ?? "").Where((char ch) =>
		{
			bool flag = char.IsAsciiLetterOrDigit(ch);
			if (!flag)
			{
				bool flag2 = ((ch == '-' || ch == '.' || ch == '_') ? true : false);
				flag = flag2;
			}
			return flag;
		}).ToArray()).Trim('.');
		if (text.Length > 64)
		{
			text = text.Substring(0, 64);
		}
		if (text.Length == 0)
		{
			text = "dup";
		}
		return Path.Combine(tempRoot ?? Path.GetTempPath(), "CA05", text + ".log");
	}

	public static List<string> DupArgs(string logPath)
	{
		List<string> list = new List<string> { "/s" };
		if (IsFullPath(logPath) && !logPath.Any((char ch) => char.IsWhiteSpace(ch) || ch == '"' || ch < ' '))
		{
			list.Add("/l=" + logPath);
		}
		return list;
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern uint GetShortPathNameW(string longPath, StringBuilder shortPath, uint size);

	private static string DupLogNoSpaces(string logPath)
	{
		try
		{
			string directoryName = Path.GetDirectoryName(logPath);
			Directory.CreateDirectory(directoryName);
			if (!logPath.Any(char.IsWhiteSpace))
			{
				return logPath;
			}
			StringBuilder stringBuilder = new StringBuilder(1024);
			uint shortPathNameW = GetShortPathNameW(directoryName, stringBuilder, (uint)stringBuilder.Capacity);
			return (shortPathNameW != 0 && shortPathNameW < stringBuilder.Capacity) ? Path.Combine(stringBuilder.ToString(), Path.GetFileName(logPath)) : logPath;
		}
		catch (Exception)
		{
			return logPath;
		}
	}

	public static ExeKind TemplateKind(InstallerKind declared, ExeKind sniffed)
	{
		ExeKind exeKind;
		switch (declared)
		{
		case InstallerKind.Dup:
			return ExeKind.Dup;
		case InstallerKind.None:
			exeKind = sniffed;
			break;
		case InstallerKind.Inno:
			exeKind = ExeKind.Inno;
			break;
		case InstallerKind.Nsis:
			exeKind = ExeKind.Nsis;
			break;
		case InstallerKind.Burn:
			exeKind = ExeKind.Burn;
			break;
		case InstallerKind.InstallShieldBasicMsi:
			exeKind = ExeKind.InstallShield;
			break;
		case InstallerKind.Squirrel:
			exeKind = ExeKind.Squirrel;
			break;
		default:
			exeKind = ExeKind.Unknown;
			break;
		}
		ExeKind exeKind2 = exeKind;
		if (declared == InstallerKind.None)
		{
			return exeKind2;
		}
		if (sniffed != ExeKind.Unknown && sniffed != exeKind2)
		{
			return ExeKind.Unknown;
		}
		return exeKind2;
	}

	public static ExeKind DetectExeKind(string file)
	{
		try
		{
			using FileStream fileStream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			byte[] array = new byte[(int)Math.Min(fileStream.Length, 16777216L)];
			int i;
			int num;
			for (i = 0; i < array.Length; i += num)
			{
				if ((num = fileStream.Read(array, i, array.Length - i)) <= 0)
				{
					break;
				}
			}
			Span<byte> span = array.AsSpan(0, i);
			if (((ReadOnlySpan<byte>)span).IndexOf((ReadOnlySpan<byte>)InnoMark1) >= 0 || ((ReadOnlySpan<byte>)span).IndexOf((ReadOnlySpan<byte>)InnoMark2) >= 0)
			{
				return ExeKind.Inno;
			}
			if (((ReadOnlySpan<byte>)span).IndexOf((ReadOnlySpan<byte>)NsisMark1) >= 0 || ((ReadOnlySpan<byte>)span).IndexOf((ReadOnlySpan<byte>)NsisMark2) >= 0)
			{
				return ExeKind.Nsis;
			}
			if (((ReadOnlySpan<byte>)span.Slice(0, Math.Min(i, 4096))).IndexOf((ReadOnlySpan<byte>)BurnMark) >= 0)
			{
				return ExeKind.Burn;
			}
			if (((ReadOnlySpan<byte>)span).IndexOf((ReadOnlySpan<byte>)AiMark) >= 0)
			{
				return ExeKind.AdvancedInstaller;
			}
			if (((ReadOnlySpan<byte>)span).IndexOf((ReadOnlySpan<byte>)IsMark) >= 0)
			{
				return ExeKind.InstallShield;
			}
			if (((ReadOnlySpan<byte>)span).IndexOf((ReadOnlySpan<byte>)SqMark) >= 0)
			{
				return ExeKind.Squirrel;
			}
			if (((ReadOnlySpan<byte>)span).IndexOf((ReadOnlySpan<byte>)BrMark) >= 0)
			{
				return ExeKind.BitRock;
			}
		}
		catch (Exception)
		{
		}
		return ExeKind.Unknown;
	}

	public static SoftwareInstallError MapExitCode(InstallRunOutcome o, bool microsoftVcRedist, out bool reboot, bool dup = false)
	{
		reboot = false;
		if (o == null)
		{
			return SoftwareInstallError.InstallerFailed;
		}
		if (o.UacDeclined)
		{
			return SoftwareInstallError.UacDeclined;
		}
		if (o.TimedOut)
		{
			return SoftwareInstallError.InstallerTimedOut;
		}
		if (o.Cancelled)
		{
			return SoftwareInstallError.UserCancelled;
		}
		if (!o.ExitCode.HasValue)
		{
			return SoftwareInstallError.InstallerFailed;
		}
		if (dup)
		{
			switch (InstallExitTable.Classify(InstallerFamily.Dup, o.ExitCode.Value))
			{
			case ExitClass.Success:
				return SoftwareInstallError.None;
			case ExitClass.SuccessReboot:
				reboot = true;
				return SoftwareInstallError.RebootRequired;
			default:
				return SoftwareInstallError.InstallerFailed;
			}
		}
		switch (o.ExitCode.Value)
		{
		case 0:
			return SoftwareInstallError.None;
		case 1641:
		case 3010:
			reboot = true;
			return SoftwareInstallError.RebootRequired;
		case 1602:
			return SoftwareInstallError.UserCancelled;
		case 1223:
			return SoftwareInstallError.UacDeclined;
		case 1638:
			if (!microsoftVcRedist)
			{
				return SoftwareInstallError.InstallerFailed;
			}
			return SoftwareInstallError.None;
		default:
			return SoftwareInstallError.InstallerFailed;
		}
	}

	private SoftwareInstallResult FinishRun(SoftwareInstallResult res, InstallRunOutcome o, bool newerOk, StringBuilder log, IProgress<SoftwareInstallProgress> progress, bool dup = false)
	{
		res.ExitCode = o?.ExitCode;
		SoftwareInstallError softwareInstallError = MapExitCode(o, newerOk && !dup, out var reboot, dup);
		res.RebootRequired = reboot;
		string text = ((o == null) ? "no outcome" : $"exit={o.ExitCode?.ToString() ?? "-"} uac_declined={o.UacDeclined} cancelled={o.Cancelled} timed_out={o.TimedOut} {o.Error}".Trim());
		if (newerOk && o != null && o.ExitCode == 1638)
		{
			text += " (1638: newer version already installed)";
		}
		string text2 = null;
		string text3 = null;
		if (newerOk && o != null && o.ExitCode == 1638)
		{
			res.AlreadyNewer = true;
			text2 = "Máy đã có bản mới hơn — không cần cài";
			text3 = "A newer version is already installed — nothing to do";
		}
		if (softwareInstallError == SoftwareInstallError.InstallerTimedOut && o.Stalled)
		{
			(string Vi, string En) tuple = InstallWatchText.GaveUp((int)Math.Round(GiveUpAfter.TotalMinutes));
			text2 = tuple.Vi;
			text3 = tuple.En;
			res.MessageVi = text2;
			res.MessageEn = text3;
		}
		else
		{
			switch (softwareInstallError)
			{
			case SoftwareInstallError.InstallerTimedOut:
			{
				int value = (int)Math.Round(((o.Cap > TimeSpan.Zero) ? o.Cap : InstallerTimeout).TotalMinutes);
				string text4 = $"Trình cài chạy quá {value} phút chưa xong; đã dừng trình cài";
				text3 = $"The installer ran longer than {value} minutes; it was stopped";
				text2 = text4;
				break;
			}
			case SoftwareInstallError.InstallerFailed:
			{
				int? num = o?.ExitCode;
				if (num.HasValue)
				{
					int valueOrDefault = num.GetValueOrDefault();
					text2 = InstallerExitText.Describe(valueOrDefault, english: false);
					text3 = InstallerExitText.Describe(valueOrDefault, english: true);
				}
				break;
			}
			}
		}
		return Finish(res, softwareInstallError, log, progress, text, text2, text3);
	}

	private static SoftwareInstallResult Finish(SoftwareInstallResult res, SoftwareInstallError e, StringBuilder log, IProgress<SoftwareInstallProgress> progress, string note, string vi = null, string en = null)
	{
		res.Error = e;
		if (!string.IsNullOrEmpty(note))
		{
			log.AppendLine(note);
		}
		res.TechLog = log.ToString();
		bool flag = e == SoftwareInstallError.None || e == SoftwareInstallError.RebootRequired;
		if (e == SoftwareInstallError.RebootRequired)
		{
			Report(progress, SoftwareInstallStage.Done, "Đã xong — cần khởi động lại máy để hoàn tất", "Done — restart required to finish");
		}
		else if (flag)
		{
			Report(progress, SoftwareInstallStage.Done, vi ?? "Đã xong", en ?? "Done");
		}
		else
		{
			Report(progress, (e == SoftwareInstallError.UserCancelled) ? SoftwareInstallStage.Cancelled : SoftwareInstallStage.Failed, vi ?? "Không cài được", en ?? "Install failed", e.ToString() + (string.IsNullOrEmpty(note) ? "" : (": " + note)));
		}
		return res;
	}

	private static bool IsSecurityError(SoftwareInstallError e)
	{
		if (e != SoftwareInstallError.HostNotAllowed && e != SoftwareInstallError.NotAnInstaller && e != SoftwareInstallError.SizeMismatch && e != SoftwareInstallError.HashMismatch && e != SoftwareInstallError.BadSignature && e != SoftwareInstallError.SignerMismatch && e != SoftwareInstallError.Unsigned)
		{
			return e == SoftwareInstallError.CertRevoked;
		}
		return true;
	}

	public static bool IsDiskFull(Exception ex)
	{
		bool flag = ex != null && (ex.HResult & -65536) == -2147024896;
		if (flag)
		{
			int num = ex.HResult & 0xFFFF;
			bool flag2 = ((num == 39 || num == 112) ? true : false);
			flag = flag2;
		}
		return flag;
	}

	private async Task<DownloadOutcome> DownloadAsync(string url, List<string> hosts, long expectedSize, string dest, string part, IProgress<SoftwareInstallProgress> progress, StringBuilder log, CancellationToken ct, IReadOnlyList<string> chunks = null)
	{
		long offset = 0L;
		InstallerCache.PartialMeta meta = null;
		if (part != null)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(part));
			if (File.Exists(part))
			{
				meta = InstallerCache.ReadMeta(part);
				offset = new FileInfo(part).Length;
				if (meta == null || (meta.ETag.Length <= 0 && meta.LastModified.Length <= 0) || offset <= 0 || (expectedSize > 0 && offset > expectedSize))
				{
					InstallerCache.DropPartial(part);
					offset = 0L;
					meta = null;
				}
				else
				{
					StringBuilder stringBuilder = log;
					StringBuilder stringBuilder2 = stringBuilder;
					StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(12, 1, stringBuilder);
					handler.AppendLiteral("resume from ");
					handler.AppendFormatted(offset);
					stringBuilder2.AppendLine(ref handler);
				}
			}
		}
		string target = part ?? dest;
		string cur = url;
		using (CancellationTokenSource whole = CancellationTokenSource.CreateLinkedTokenSource(ct))
		{
			whole.CancelAfter(DownloadTimeoutOverride ?? TotalDownloadTimeout(expectedSize));
			if (offset > 0 && ChunkHashes.Usable(chunks, expectedSize))
			{
				offset = await VerifyAndRepairChunksAsync(url, hosts, part, offset, chunks, meta, expectedSize, log, whole.Token, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			if (offset == 0L)
			{
				meta = null;
			}
			int hop = 0;
			while (true)
			{
				if (!SoftwareCatalogParser.HostAllowed(cur, hosts))
				{
					log.AppendLine("blocked url: " + cur);
					return Done(SoftwareInstallError.HostNotAllowed);
				}
				if (hop > 5)
				{
					break;
				}
				using (CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(whole.Token))
				{
					timeout.CancelAfter(IoTimeout);
					HttpResponseMessage httpResponseMessage;
					try
					{
						using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, cur);
						if (offset > 0)
						{
							req.Headers.Range = new RangeHeaderValue(offset, null);
							ApplyIfRange(req, meta);
						}
						httpResponseMessage = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(continueOnCapturedContext: false);
					}
					catch (HttpRequestException ex)
					{
						log.AppendLine("network: " + ex.Message);
						DownloadOutcome result = Done(SoftwareInstallError.SourceUnavailable, network: true);
						if (DownloadNetError.IsDnsFailure(ex))
						{
							result.DnsHost = DownloadNetError.HostOf(cur);
							log.AppendLine("dns: cannot resolve " + result.DnsHost);
						}
						return result;
					}
					catch (OperationCanceledException) when (!ct.IsCancellationRequested)
					{
						bool isCancellationRequested = whole.IsCancellationRequested;
						log.AppendLine((isCancellationRequested ? "download total timeout: " : "timeout: ") + cur);
						return Done(isCancellationRequested ? SoftwareInstallError.DownloadTimedOut : SoftwareInstallError.SourceUnavailable, network: true);
					}
					using (httpResponseMessage)
					{
						int statusCode = (int)httpResponseMessage.StatusCode;
						StringBuilder stringBuilder = log;
						StringBuilder stringBuilder3 = stringBuilder;
						StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(8, 2, stringBuilder);
						handler.AppendLiteral("GET ");
						handler.AppendFormatted(cur);
						handler.AppendLiteral(" -> ");
						handler.AppendFormatted(statusCode);
						stringBuilder3.AppendLine(ref handler);
						switch (statusCode)
						{
						case 301:
						case 302:
						case 303:
						case 307:
						case 308:
							if (httpResponseMessage.Headers.Location == null)
							{
								return Done(SoftwareInstallError.SourceUnavailable);
							}
							cur = new Uri(new Uri(cur), httpResponseMessage.Headers.Location).AbsoluteUri;
							goto end_IL_058c;
						case 416:
							if (offset <= 0)
							{
								break;
							}
							if (expectedSize > 0 && offset == expectedSize)
							{
								log.AppendLine("416: already complete, verifying");
								return Done(SoftwareInstallError.None);
							}
							log.AppendLine("416: restart from 0");
							InstallerCache.DropPartial(part);
							offset = 0L;
							meta = null;
							goto end_IL_058c;
						}
						if (!httpResponseMessage.IsSuccessStatusCode)
						{
							return Done(SoftwareInstallError.SourceUnavailable);
						}
						string text = httpResponseMessage.Content.Headers.ContentType?.MediaType ?? "";
						if (text.Equals("text/html", StringComparison.OrdinalIgnoreCase) || text.Equals("application/xhtml+xml", StringComparison.OrdinalIgnoreCase))
						{
							return Done(SoftwareInstallError.NotAnInstaller);
						}
						bool flag = offset > 0 && statusCode == 206;
						if (!flag)
						{
							goto IL_07f5;
						}
						ContentRangeHeaderValue? contentRange = httpResponseMessage.Content.Headers.ContentRange;
						if (contentRange != null && contentRange.From == offset)
						{
							goto IL_07f5;
						}
						log.AppendLine("206 with wrong Content-Range: restart from 0");
						InstallerCache.DropPartial(part);
						offset = 0L;
						meta = null;
						goto end_IL_058c;
						IL_07f5:
						if (!flag && offset > 0)
						{
							log.AppendLine("server ignored Range / file changed (200): restart from 0");
							offset = 0L;
						}
						long num = ((expectedSize > 0) ? expectedSize : 4294967296L);
						long? contentLength = httpResponseMessage.Content.Headers.ContentLength;
						long? num2 = (contentLength.HasValue ? new long?(contentLength.Value + (flag ? offset : 0)) : ((long?)null));
						if (num2 > num || (expectedSize > 0 && num2.HasValue && num2.Value != expectedSize))
						{
							stringBuilder = log;
							StringBuilder stringBuilder4 = stringBuilder;
							handler = new StringBuilder.AppendInterpolatedStringHandler(22, 2, stringBuilder);
							handler.AppendLiteral("size header=");
							handler.AppendFormatted(num2);
							handler.AppendLiteral(" expected=");
							handler.AppendFormatted(expectedSize);
							stringBuilder4.AppendLine(ref handler);
							return Done(SoftwareInstallError.SizeMismatch);
						}
						long? total = num2 ?? ((expectedSize > 0) ? new long?(expectedSize) : ((long?)null));
						if (part != null && !flag)
						{
							InstallerCache.WriteMeta(part, new InstallerCache.PartialMeta
							{
								ETag = (httpResponseMessage.Headers.ETag?.ToString() ?? ""),
								LastModified = (httpResponseMessage.Content.Headers.LastModified?.ToString("R") ?? ""),
								Length = num2.GetValueOrDefault()
							});
						}
						SoftwareInstallError softwareInstallError;
						try
						{
							softwareInstallError = await CopyBodyAsync(httpResponseMessage, target, flag ? offset : 0, part != null, num, total, progress, timeout, whole.Token, ct).ConfigureAwait(continueOnCapturedContext: false);
						}
						catch (DiskWriteException ex3)
						{
							log.AppendLine("disk write: " + ex3.InnerException.GetType().Name + ": " + ex3.Message);
							return new DownloadOutcome
							{
								Error = (IsDiskFull(ex3.InnerException) ? SoftwareInstallError.LowDiskSpace : SoftwareInstallError.Unknown),
								FinalUrl = cur,
								Disk = ex3.InnerException
							};
						}
						if (whole.IsCancellationRequested && !ct.IsCancellationRequested)
						{
							log.AppendLine("download total timeout: " + cur);
							softwareInstallError = SoftwareInstallError.DownloadTimedOut;
						}
						return Done(softwareInstallError, softwareInstallError == SoftwareInstallError.SourceUnavailable || softwareInstallError == SoftwareInstallError.DownloadTimedOut);
						end_IL_058c:;
					}
				}
				hop++;
			}
			log.AppendLine("too many redirects");
			return Done(SoftwareInstallError.SourceUnavailable);
		}
		DownloadOutcome Done(SoftwareInstallError e, bool network = false)
		{
			if (e == SoftwareInstallError.None && part != null)
			{
				File.Move(part, dest);
				InstallerCache.Delete(part + ".json");
			}
			else if (part != null && IsSecurityError(e))
			{
				InstallerCache.DropPartial(part);
			}
			return new DownloadOutcome
			{
				Error = e,
				FinalUrl = cur,
				Network = network
			};
		}
	}

	private async Task<long> VerifyAndRepairChunksAsync(string url, List<string> hosts, string part, long offset, IReadOnlyList<string> chunks, InstallerCache.PartialMeta meta, long expectedSize, StringBuilder log, CancellationToken whole, CancellationToken ct)
	{
		try
		{
			long num = offset / 4194304 * 4194304;
			if (num < offset)
			{
				using (FileStream fileStream = new FileStream(part, FileMode.Open, FileAccess.Write, FileShare.None))
				{
					fileStream.SetLength(num);
				}
				StringBuilder stringBuilder = log;
				StringBuilder stringBuilder2 = stringBuilder;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(21, 2, stringBuilder);
				handler.AppendLiteral("chunk: trim tail ");
				handler.AppendFormatted(offset);
				handler.AppendLiteral(" -> ");
				handler.AppendFormatted(num);
				stringBuilder2.AppendLine(ref handler);
				offset = num;
			}
			if (offset == 0L)
			{
				return 0L;
			}
			List<int> list = ChunkHashes.BadChunks(part, offset, chunks);
			foreach (int i in list)
			{
				StringBuilder stringBuilder = log;
				StringBuilder stringBuilder3 = stringBuilder;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(61, 1, stringBuilder);
				handler.AppendLiteral("chunk ");
				handler.AppendFormatted(i);
				handler.AppendLiteral(": hash mismatch on disk, re-downloading this chunk only");
				stringBuilder3.AppendLine(ref handler);
				if (!(await RepairChunkAsync(url, hosts, part, i, chunks[i], meta, expectedSize, log, whole, ct).ConfigureAwait(continueOnCapturedContext: false)))
				{
					stringBuilder = log;
					StringBuilder stringBuilder4 = stringBuilder;
					handler = new StringBuilder.AppendInterpolatedStringHandler(37, 1, stringBuilder);
					handler.AppendLiteral("chunk ");
					handler.AppendFormatted(i);
					handler.AppendLiteral(": repair failed, restart from 0");
					stringBuilder4.AppendLine(ref handler);
					return 0L;
				}
			}
			return offset;
		}
		catch (OperationCanceledException) when (!ct.IsCancellationRequested)
		{
			log.AppendLine("chunk repair timeout, restart from 0");
			return 0L;
		}
		catch (IOException ex2)
		{
			log.AppendLine("chunk check: " + ex2.Message + ", restart from 0");
			return 0L;
		}
		catch (HttpRequestException ex3)
		{
			log.AppendLine("chunk repair network: " + ex3.Message + ", restart from 0");
			return 0L;
		}
	}

	private async Task<bool> RepairChunkAsync(string url, List<string> hosts, string part, int index, string expected, InstallerCache.PartialMeta meta, long expectedSize, StringBuilder log, CancellationToken whole, CancellationToken ct)
	{
		long from = (long)index * 4194304L;
		long to = Math.Min(from + 4194304, expectedSize) - 1;
		int len = (int)(to - from + 1);
		string cur = url;
		int hop = 0;
		int num = default;
		while (true)
		{
			if (!SoftwareCatalogParser.HostAllowed(cur, hosts))
			{
				log.AppendLine("blocked url: " + cur);
				return false;
			}
			if (hop > 5)
			{
				break;
			}
			using (CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(whole))
			{
				timeout.CancelAfter(IoTimeout);
				using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, cur);
				req.Headers.Range = new RangeHeaderValue(from, to);
				ApplyIfRange(req, meta);
				using HttpResponseMessage resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(continueOnCapturedContext: false);
				int statusCode = (int)resp.StatusCode;
				StringBuilder stringBuilder = log;
				StringBuilder stringBuilder2 = stringBuilder;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(12, 4, stringBuilder);
				handler.AppendLiteral("GET ");
				handler.AppendFormatted(cur);
				handler.AppendLiteral(" [");
				handler.AppendFormatted(from);
				handler.AppendLiteral("-");
				handler.AppendFormatted(to);
				handler.AppendLiteral("] -> ");
				handler.AppendFormatted(statusCode);
				stringBuilder2.AppendLine(ref handler);
				if (statusCode != 301 && statusCode != 302 && statusCode != 303 && statusCode != 307 && statusCode != 308)
				{
					ContentRangeHeaderValue contentRange = resp.Content.Headers.ContentRange;
					if (statusCode != 206 || contentRange == null || contentRange.From != from || contentRange == null || contentRange.To != to)
					{
						return false;
					}
					byte[] buf = new byte[len];
					using (Stream s = await resp.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(continueOnCapturedContext: false))
					{
						int n = 0;
						bool flag;
						while (true)
						{
							flag = n < len;
							if (flag)
							{
								flag = (num = await s.ReadAsync(buf.AsMemory(n, len - n), timeout.Token).ConfigureAwait(continueOnCapturedContext: false)) > 0;
							}
							if (!flag)
							{
								break;
							}
							n += num;
							timeout.CancelAfter(IoTimeout);
						}
						flag = n != len;
						if (!flag)
						{
							flag = await s.ReadAsync(new byte[1].AsMemory(), timeout.Token).ConfigureAwait(continueOnCapturedContext: false) > 0;
						}
						if (flag)
						{
							return false;
						}
					}
					if (!string.Equals(ChunkHashes.Hash(buf), expected, StringComparison.Ordinal))
					{
						stringBuilder = log;
						StringBuilder stringBuilder3 = stringBuilder;
						handler = new StringBuilder.AppendInterpolatedStringHandler(51, 1, stringBuilder);
						handler.AppendLiteral("chunk ");
						handler.AppendFormatted(index);
						handler.AppendLiteral(": server bytes do not match signed chunk hash");
						stringBuilder3.AppendLine(ref handler);
						return false;
					}
					using (FileStream f = new FileStream(part, FileMode.Open, FileAccess.Write, FileShare.None))
					{
						f.Seek(from, SeekOrigin.Begin);
						await f.WriteAsync(buf, ct).ConfigureAwait(continueOnCapturedContext: false);
					}
					return true;
				}
				if (resp.Headers.Location == null)
				{
					return false;
				}
				cur = new Uri(new Uri(cur), resp.Headers.Location).AbsoluteUri;
			}
			hop++;
		}
		return false;
	}

	private static void ApplyIfRange(HttpRequestMessage req, InstallerCache.PartialMeta meta)
	{
		if (meta != null)
		{
			DateTimeOffset result;
			if (meta.ETag.Length > 0 && EntityTagHeaderValue.TryParse(meta.ETag, out EntityTagHeaderValue parsedValue) && !parsedValue.IsWeak)
			{
				req.Headers.IfRange = new RangeConditionHeaderValue(parsedValue);
			}
			else if (DateTimeOffset.TryParse(meta.LastModified, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out result))
			{
				req.Headers.IfRange = new RangeConditionHeaderValue(result);
			}
		}
	}

	public static TimeSpan TotalDownloadTimeout(long expectedSize)
	{
		if (expectedSize <= 0)
		{
			return MaxDownloadTimeout;
		}
		TimeSpan timeSpan = TimeSpan.FromSeconds((double)expectedSize / 51200.0);
		if (!(timeSpan < MinDownloadTimeout))
		{
			return timeSpan;
		}
		return MinDownloadTimeout;
	}

	private async Task<SoftwareInstallError> CopyBodyAsync(HttpResponseMessage resp, string dest, long start, bool overwrite, long cap, long? total, IProgress<SoftwareInstallProgress> progress, CancellationTokenSource timeout, CancellationToken writeCt, CancellationToken ct)
	{
		byte[] head = new byte[64];
		int headLen = 0;
		bool sniffed = start > 0;
		long done = start;
		long lastReport = -1L;
		try
		{
			using (Stream src = await resp.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(continueOnCapturedContext: false))
			{
				using FileStream dst = OpenDest(dest, start, overwrite);
				byte[] buf = new byte[81920];
				Stopwatch clock = Stopwatch.StartNew();
				long copied = 0L;
				while (true)
				{
					timeout.CancelAfter(IoTimeout);
					int n = await src.ReadAsync(buf.AsMemory(0, buf.Length), timeout.Token).ConfigureAwait(continueOnCapturedContext: false);
					if (n <= 0)
					{
						break;
					}
					if (!sniffed)
					{
						int num = Math.Min(n, head.Length - headLen);
						Array.Copy(buf, 0, head, headLen, num);
						headLen += num;
						if (headLen == head.Length)
						{
							sniffed = true;
							if (LooksLikeHtml(head, headLen))
							{
								return SoftwareInstallError.NotAnInstaller;
							}
						}
					}
					done += n;
					if (done > cap)
					{
						return SoftwareInstallError.SizeMismatch;
					}
					try
					{
						await dst.WriteAsync(buf.AsMemory(0, n), writeCt).ConfigureAwait(continueOnCapturedContext: false);
					}
					catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
					{
						throw new DiskWriteException(ex);
					}
					copied += n;
					long maxBytesPerSecond = MaxBytesPerSecond;
					if (maxBytesPerSecond > 0)
					{
						long num2 = copied * 1000 / maxBytesPerSecond - clock.ElapsedMilliseconds;
						if (num2 > 0)
						{
							await Task.Delay((int)Math.Min(num2, 2000L), ct).ConfigureAwait(continueOnCapturedContext: false);
						}
					}
					if (done - lastReport >= 262144)
					{
						lastReport = done;
						ReportBytes(progress, done, total);
					}
				}
			}
			if (!sniffed && LooksLikeHtml(head, headLen))
			{
				return SoftwareInstallError.NotAnInstaller;
			}
			if (total.HasValue && done != total.Value)
			{
				return SoftwareInstallError.SizeMismatch;
			}
			ReportBytes(progress, done, total);
			return SoftwareInstallError.None;
		}
		catch (OperationCanceledException) when (!ct.IsCancellationRequested)
		{
			return SoftwareInstallError.SourceUnavailable;
		}
		catch (HttpRequestException)
		{
			return SoftwareInstallError.SourceUnavailable;
		}
		catch (IOException) when (!ct.IsCancellationRequested)
		{
			return SoftwareInstallError.SourceUnavailable;
		}
	}

	private static FileStream OpenDest(string dest, long start, bool overwrite)
	{
		try
		{
			FileStream fileStream = new FileStream(dest, (start > 0) ? FileMode.Open : ((!overwrite) ? FileMode.CreateNew : FileMode.Create), FileAccess.Write, FileShare.None);
			if (start > 0)
			{
				fileStream.SetLength(start);
				fileStream.Seek(start, SeekOrigin.Begin);
			}
			return fileStream;
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
			throw new DiskWriteException(ex);
		}
	}

	public static bool LooksLikeHtml(byte[] b, int len)
	{
		int i = 0;
		if (len >= 3 && b[0] == 239 && b[1] == 187 && b[2] == 191)
		{
			i = 3;
		}
		for (; i < len && (b[i] == 32 || b[i] == 9 || b[i] == 13 || b[i] == 10); i++)
		{
		}
		string text = Encoding.ASCII.GetString(b, i, len - i).ToLowerInvariant();
		if (!text.StartsWith("<!doctype", StringComparison.Ordinal))
		{
			return text.StartsWith("<html", StringComparison.Ordinal);
		}
		return true;
	}

	private SoftwareInstallError VerifyLocked(string file, SoftwareVersion v, StringBuilder log, out FileStream locked, out SignatureCheck sig)
	{
		locked = null;
		sig = null;
		FileStream fileStream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
		try
		{
			if (v.Size > 0 && fileStream.Length != v.Size)
			{
				StringBuilder stringBuilder = log;
				StringBuilder stringBuilder2 = stringBuilder;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(15, 2, stringBuilder);
				handler.AppendLiteral("size=");
				handler.AppendFormatted(fileStream.Length);
				handler.AppendLiteral(" expected=");
				handler.AppendFormatted(v.Size);
				stringBuilder2.AppendLine(ref handler);
				fileStream.Dispose();
				return SoftwareInstallError.SizeMismatch;
			}
			string text = Convert.ToHexString(SHA256.HashData(fileStream)).ToLowerInvariant();
			fileStream.Position = 0L;
			if (!string.Equals(text, v.Sha256.Trim().ToLowerInvariant(), StringComparison.Ordinal))
			{
				log.AppendLine("sha256=" + text);
				fileStream.Dispose();
				return SoftwareInstallError.HashMismatch;
			}
			if (NeedsSigner(v.Type))
			{
				sig = _host.CheckSignature(file) ?? new SignatureCheck();
				StringBuilder stringBuilder = log;
				StringBuilder stringBuilder3 = stringBuilder;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(27, 2, stringBuilder);
				handler.AppendLiteral("signature trusted=");
				handler.AppendFormatted(sig.Trusted);
				handler.AppendLiteral(" subject=");
				handler.AppendFormatted(sig.Subject);
				stringBuilder3.AppendLine(ref handler);
				if (!sig.Trusted || sig.Failure != SignatureFailure.None)
				{
					log.AppendLine("signature failure: " + sig.Failure);
					fileStream.Dispose();
					return sig.Failure switch
					{
						SignatureFailure.NoSignature => SoftwareInstallError.Unsigned, 
						SignatureFailure.Revoked => SoftwareInstallError.CertRevoked, 
						_ => SoftwareInstallError.BadSignature, 
					};
				}
				if (!SignerMatches(sig.Subject, v.SignerSubject))
				{
					fileStream.Dispose();
					return SoftwareInstallError.SignerMismatch;
				}
				if (v.SignerThumbprint.Length > 0 && !string.Equals(v.SignerThumbprint, (sig.Thumbprint ?? "").Replace(" ", ""), StringComparison.OrdinalIgnoreCase))
				{
					log.AppendLine("thumbprint=" + sig.Thumbprint);
					fileStream.Dispose();
					return SoftwareInstallError.SignerMismatch;
				}
			}
			locked = fileStream;
			return SoftwareInstallError.None;
		}
		catch
		{
			fileStream.Dispose();
			throw;
		}
	}

	private SoftwareInstallError ExtractZip(Stream zipStream, string portableRoot, string slug, StringBuilder log, out string installed)
	{
		installed = "";
		if (!Regex.IsMatch(slug ?? "", "^[a-z0-9][a-z0-9._-]{0,63}$"))
		{
			return SoftwareInstallError.UnsafeArchive;
		}
		string fullPath = Path.GetFullPath(portableRoot);
		Directory.CreateDirectory(fullPath);
		string text = Path.Combine(fullPath, slug);
		string text2 = Path.Combine(fullPath, "." + slug + ".partial-" + Guid.NewGuid().ToString("N").Substring(0, 8));
		zipStream.Position = 0L;
		using ZipArchive zipArchive = new ZipArchive(zipStream, ZipArchiveMode.Read, leaveOpen: true);
		if (zipArchive.Entries.Count > 20000)
		{
			log.AppendLine("zip: too many entries");
			return SoftwareInstallError.UnsafeArchive;
		}
		long num = 0L;
		foreach (ZipArchiveEntry entry in zipArchive.Entries)
		{
			if (!SafeEntryTarget(text2, entry.FullName, out var _))
			{
				log.AppendLine("zip: unsafe entry " + entry.FullName);
				return SoftwareInstallError.UnsafeArchive;
			}
			num += entry.Length;
			if (num > 4294967296L)
			{
				log.AppendLine("zip: too large");
				return SoftwareInstallError.UnsafeArchive;
			}
			if (entry.Length > 1048576 && entry.Length > Math.Max(1L, entry.CompressedLength) * 200)
			{
				log.AppendLine("zip: ratio " + entry.FullName);
				return SoftwareInstallError.UnsafeArchive;
			}
		}
		long? num2 = _host.FreeBytes(fullPath);
		if (num2.HasValue)
		{
			long valueOrDefault = num2.GetValueOrDefault();
			if (valueOrDefault < num + 67108864)
			{
				return SoftwareInstallError.LowDiskSpace;
			}
		}
		Directory.CreateDirectory(text2);
		try
		{
			byte[] array = new byte[81920];
			foreach (ZipArchiveEntry entry2 in zipArchive.Entries)
			{
				SafeEntryTarget(text2, entry2.FullName, out var target2);
				if (entry2.FullName.EndsWith("/", StringComparison.Ordinal) || entry2.FullName.EndsWith("\\", StringComparison.Ordinal))
				{
					Directory.CreateDirectory(target2);
					continue;
				}
				Directory.CreateDirectory(Path.GetDirectoryName(target2));
				long num3 = 0L;
				using Stream stream = entry2.Open();
				using FileStream fileStream = new FileStream(target2, FileMode.CreateNew, FileAccess.Write, FileShare.None);
				int num4;
				while ((num4 = stream.Read(array, 0, array.Length)) > 0)
				{
					num3 += num4;
					if (num3 > entry2.Length)
					{
						log.AppendLine("zip: entry larger than declared " + entry2.FullName);
						return SoftwareInstallError.UnsafeArchive;
					}
					fileStream.Write(array, 0, num4);
				}
			}
			if (Directory.Exists(text))
			{
				TryDeleteDir(text);
			}
			if (Directory.Exists(text) || File.Exists(text))
			{
				log.AppendLine("zip: cannot clear old " + text);
				return SoftwareInstallError.InstallerFailed;
			}
			MoveWithRetry(text2, text);
			installed = text;
			log.AppendLine("zip: extracted to " + text);
			return SoftwareInstallError.None;
		}
		finally
		{
			TryDeleteDir(text2);
		}
	}

	private static string SafeSetupInside(string dir, StringBuilder log)
	{
		try
		{
			return PortableDetect.SetupInside(dir);
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
		{
			log.AppendLine("zip: classify failed " + ex.Message);
			return null;
		}
	}

	private SoftwareInstallError CopyPortableExe(FileStream locked, string file, string portableRoot, string slug, StringBuilder log, out string installed)
	{
		installed = "";
		if (!Regex.IsMatch(slug ?? "", "^[a-z0-9][a-z0-9._-]{0,63}$"))
		{
			return SoftwareInstallError.UnsafeArchive;
		}
		try
		{
			string text = Path.Combine(Path.GetFullPath(portableRoot), slug);
			if (Directory.Exists(text))
			{
				TryDeleteDir(text);
			}
			if (Directory.Exists(text) || File.Exists(text))
			{
				log.AppendLine("portable exe: cannot clear old " + text);
				return SoftwareInstallError.InstallerFailed;
			}
			if (!RequireAdminOnlyDirs)
			{
				Directory.CreateDirectory(text);
			}
			else if (!AdminDirs.Value.Fresh(text))
			{
				log.AppendLine("portable exe: dir not admin-only");
				return SoftwareInstallError.Unknown;
			}
			long? num = _host.FreeBytes(text);
			if (num.HasValue)
			{
				long valueOrDefault = num.GetValueOrDefault();
				if (valueOrDefault < locked.Length + 67108864)
				{
					return SoftwareInstallError.LowDiskSpace;
				}
			}
			locked.Position = 0L;
			using (FileStream destination = new FileStream(Path.Combine(text, Path.GetFileName(file)), FileMode.Create, FileAccess.Write, FileShare.None))
			{
				locked.CopyTo(destination);
			}
			installed = text;
			log.AppendLine("portable exe: copied to " + text);
			return SoftwareInstallError.None;
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
		{
			log.AppendLine("portable exe: " + ex.Message);
			return SoftwareInstallError.InstallerFailed;
		}
	}

	public static bool SafeEntryTarget(string baseDir, string name, out string target)
	{
		target = "";
		if (string.IsNullOrEmpty(name) || name.Length > 260 || name.IndexOf('\0') >= 0 || name.Contains(':'))
		{
			return false;
		}
		if (name[0] == '/' || name[0] == '\\' || Path.IsPathRooted(name))
		{
			return false;
		}
		if (name.Split('/', '\\').Any((string seg) => seg == ".."))
		{
			return false;
		}
		try
		{
			string text = Path.GetFullPath(baseDir).TrimEnd(new char[2]
			{
				Path.DirectorySeparatorChar,
				Path.AltDirectorySeparatorChar
			}) + Path.DirectorySeparatorChar;
			string fullPath = Path.GetFullPath(Path.Combine(text, name));
			if (!fullPath.StartsWith(text, StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
			target = fullPath;
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static string LocalFileName(SoftwareVersion v)
	{
		string text;
		if (v.Type == InstallerType.Msi)
		{
			text = ".msi";
		}
		else
		{
			text = ((v.Type == InstallerType.ZipPortable) ? ".zip" : ".exe");
		}
		string text2 = (Uri.TryCreate(v.Url, UriKind.Absolute, out Uri result) ? Path.GetFileName(result.AbsolutePath) : "");
		if (!Regex.IsMatch(text2, "^[A-Za-z0-9][A-Za-z0-9._-]{0,80}$") || !text2.EndsWith(text, StringComparison.OrdinalIgnoreCase))
		{
			return "setup" + text;
		}
		return text2;
	}

	private static bool HasReparsePointOnPath(string dir)
	{
		try
		{
			DirectoryInfo directoryInfo = new DirectoryInfo(Path.GetFullPath(dir));
			while (directoryInfo != null && directoryInfo.Parent != null)
			{
				if (directoryInfo.Exists && (directoryInfo.Attributes & FileAttributes.ReparsePoint) != 0)
				{
					return true;
				}
				directoryInfo = directoryInfo.Parent;
			}
			return false;
		}
		catch
		{
			return true;
		}
	}

	private static bool IsFullPath(string p)
	{
		if (!string.IsNullOrWhiteSpace(p))
		{
			return Path.IsPathFullyQualified(p);
		}
		return false;
	}

	private static void Report(IProgress<SoftwareInstallProgress> p, SoftwareInstallStage stage, string vi, string en, string tech = "", long? done = null, long? total = null)
	{
		p?.Report(new SoftwareInstallProgress
		{
			Stage = stage,
			DetailVi = vi,
			DetailEn = en,
			TechLine = (tech ?? ""),
			BytesDone = done,
			BytesTotal = total
		});
	}

	private static void ReportBytes(IProgress<SoftwareInstallProgress> p, long done, long? total)
	{
		Report(p, SoftwareInstallStage.Downloading, "Đang tải từ nguồn chính thức", "Downloading from the official source", "", done, total);
	}

	public static int CleanupStaleWorkDirs(string workRoot, TimeSpan? maxAge = null)
	{
		int num = 0;
		try
		{
			if (!IsFullPath(workRoot) || !Directory.Exists(workRoot))
			{
				return 0;
			}
			DateTime cutoff = DateTime.UtcNow - (maxAge ?? StaleWorkDirAge);
			foreach (DirectoryInfo item in new DirectoryInfo(workRoot).EnumerateDirectories())
			{
				if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
				{
					continue;
				}
				if (item.Name.StartsWith("sc-", StringComparison.OrdinalIgnoreCase))
				{
					if (Old(item) && TryDeleteDirOk(item.FullName))
					{
						num++;
					}
					continue;
				}
				foreach (DirectoryInfo item2 in item.EnumerateDirectories("sc-*"))
				{
					if (Old(item2) && TryDeleteDirOk(item2.FullName))
					{
						num++;
					}
				}
				item.Refresh();
				if (item.LastWriteTimeUtc < cutoff && !item.EnumerateFileSystemInfos().Any() && TryDeleteDirOk(item.FullName))
				{
					num++;
				}
			}
			bool Old(DirectoryInfo d)
			{
				if ((d.Attributes & FileAttributes.ReparsePoint) == 0)
				{
					return d.LastWriteTimeUtc < cutoff;
				}
				return false;
			}
		}
		catch (Exception)
		{
		}
		return num;
	}

	internal static void MoveDir(string src, string dst)
	{
		if (string.Equals(Path.GetPathRoot(Path.GetFullPath(src)), Path.GetPathRoot(Path.GetFullPath(dst)), StringComparison.OrdinalIgnoreCase))
		{
			MoveWithRetry(src, dst);
			return;
		}
		try
		{
			string[] directories = Directory.GetDirectories(src, "*", SearchOption.AllDirectories);
			foreach (string path in directories)
			{
				Directory.CreateDirectory(Path.Combine(dst, Path.GetRelativePath(src, path)));
			}
			Directory.CreateDirectory(dst);
			directories = Directory.GetFiles(src, "*", SearchOption.AllDirectories);
			foreach (string text in directories)
			{
				File.Copy(text, Path.Combine(dst, Path.GetRelativePath(src, text)), overwrite: false);
			}
		}
		finally
		{
			TryDeleteDir(src);
		}
	}

	internal static void MoveWithRetry(string src, string dst)
	{
		int num = 0;
		while (true)
		{
			try
			{
				Directory.Move(src, dst);
				break;
			}
			catch (Exception ex) when (num < 10 && (ex is UnauthorizedAccessException || ex is IOException) && Directory.Exists(src) && !Directory.Exists(dst))
			{
				Thread.Sleep(200);
			}
			num++;
		}
	}

	private static bool TryDeleteDirOk(string d)
	{
		try
		{
			Directory.Delete(d, recursive: true);
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static void TryDelete(string f)
	{
		try
		{
			if (File.Exists(f))
			{
				File.Delete(f);
			}
		}
		catch
		{
		}
	}

	private static void TryDeleteDir(string d)
	{
		try
		{
			if (Directory.Exists(d))
			{
				Directory.Delete(d, recursive: true);
			}
		}
		catch
		{
		}
	}
}
