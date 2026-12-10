using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.SoftwareCenter.Install;

public static class WingetRoute
{
	private static readonly Regex Hex64 = new Regex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant);

	public const string CacheOnlyHost = "winget-pinned.invalid";

	public static WingetRouteDecision Decide(SoftwarePackage pkg, SoftwareVersion signed, WingetManifest manifest, InstallerKind cachedKind, bool upgrade, bool wingetAvailable = false)
	{
		if (pkg == null || signed == null || signed.Type != InstallerType.Winget)
		{
			return Cli("not-winget");
		}
		string sha = (signed.Sha256 ?? "").Trim().ToLowerInvariant();
		if (!Hex64.IsMatch(sha))
		{
			return Cli("no-signed-hash");
		}
		if (manifest == null)
		{
			manifest = WingetManifest.Of(WingetManifestState.Unavailable);
		}
		string version = signed.Version;
		bool flag = HasFullPin(signed);
		if (manifest.State == WingetManifestState.Ok)
		{
			WingetInstaller wingetInstaller = (from i in manifest.Installers
				where i.Sha256 == sha
				orderby ArchOrder(i.Architecture, signed.Arch), (signed.Scope.Length <= 0 || !(i.Scope == signed.Scope)) ? 1 : 0
				select i).FirstOrDefault();
			if ((wingetInstaller == null) & flag)
			{
				return PinDirect(pkg, signed, cachedKind, upgrade, wingetAllowed: false, "pinned-manifest-drift");
			}
			if (wingetInstaller == null)
			{
				return Block("hash-mismatch", "Bản " + version + " trên winget không khớp mã băm SHA-256 đã duyệt — CA05 không cài (không chuyển sang bản mới nhất). Báo quản trị danh mục kiểm tra.", "Version " + version + " on winget does not match the approved SHA-256 hash — CA05 will not install it (no fallback to the latest version). Ask the catalog admin to check.");
			}
			(InstallerType, InstallerKind)? tuple = WingetManifestSource.Map(wingetInstaller.InstallerType);
			if (tuple.HasValue)
			{
				(InstallerType, InstallerKind) valueOrDefault = tuple.GetValueOrDefault();
				if (string.IsNullOrWhiteSpace(signed.SignerSubject))
				{
					return Cli("no-signed-signer", matched: true);
				}
				WingetRouteDecision wingetRouteDecision = Direct(pkg, signed, valueOrDefault.Item1, valueOrDefault.Item2, wingetInstaller.Url, upgrade, wingetAllowed: true, "manifest", flag);
				ApplySwitches(wingetRouteDecision.Pinned, wingetInstaller);
				return wingetRouteDecision;
			}
			return Cli("type-unsupported:" + wingetInstaller.InstallerType, matched: true);
		}
		bool flag2 = (((uint)(cachedKind - 2) <= 2u || cachedKind == InstallerKind.Burn) ? true : false);
		InstallerKind installerKind = (flag2 ? cachedKind : (SignedSources(signed).Any((FallbackSource s) => s.Status != SourceStatus.Broken && Ext(s.Url) == ".msi") ? InstallerKind.Msi : InstallerKind.None));
		bool flag3 = manifest.State == WingetManifestState.NotFound;
		bool flag4 = signed.Fallbacks.Any((FallbackSource f) => f.Status != SourceStatus.Broken && SoftwareCatalogParser.HostAllowed(f.Url, f.AllowedHosts));
		if ((!flag3 & wingetAvailable & flag4) && !string.IsNullOrWhiteSpace(signed.SignerSubject))
		{
			if (flag)
			{
				return PinDirect(pkg, signed, cachedKind, upgrade, wingetAllowed: true, "pinned-offline-signed-fallback");
			}
			InstallerKind installerKind2 = ((installerKind != InstallerKind.None) ? installerKind : (signed.Fallbacks.Any((FallbackSource f) => f.Status != SourceStatus.Broken && Ext(f.Url) == ".msi") ? InstallerKind.Msi : InstallerKind.None));
			return Direct(pkg, signed, (installerKind2 == InstallerKind.Msi) ? InstallerType.Msi : InstallerType.ExeInteractive, installerKind2, null, upgrade, wingetAllowed: true, "offline-signed-fallback");
		}
		if (!flag3 & wingetAvailable)
		{
			return Cli(flag ? "pinned-offline-no-switches" : "offline-no-switches");
		}
		if (flag)
		{
			return PinDirect(pkg, signed, cachedKind, upgrade, !flag3, flag3 ? "pinned-removed" : "pinned-offline");
		}
		if (installerKind == InstallerKind.None || string.IsNullOrWhiteSpace(signed.SignerSubject))
		{
			return Cli(flag3 ? "removed-no-source" : "manifest-unavailable");
		}
		InstallerType type = ((installerKind == InstallerKind.Msi) ? InstallerType.Msi : InstallerType.ExeInteractive);
		return Direct(pkg, signed, type, installerKind, null, upgrade, !flag3, flag3 ? "removed" : "offline");
	}

	public static bool FallBackToWinget(WingetRouteDecision d, SoftwareInstallError? err)
	{
		bool flag = d != null && d.Kind == WingetRouteKind.DirectPinned && d.WingetAllowed;
		if (flag)
		{
			bool flag2;
			switch (err)
			{
			case SoftwareInstallError.NoInternet:
			case SoftwareInstallError.SourceUnavailable:
			case SoftwareInstallError.HostNotAllowed:
			case SoftwareInstallError.NotAnInstaller:
			case SoftwareInstallError.DownloadTimedOut:
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			flag = flag2;
		}
		return flag;
	}

	public static async Task<WingetRouteDecision> PlanAsync(HttpClient http, SoftwarePackage pkg, SoftwareVersion signed, IEnumerable<string> cacheRoots, bool upgrade, CancellationToken ct, bool wingetAvailable = false)
	{
		if (pkg == null || signed == null || signed.Type != InstallerType.Winget || !Hex64.IsMatch((signed.Sha256 ?? "").Trim().ToLowerInvariant()))
		{
			return Decide(pkg, signed, null, InstallerKind.None, upgrade, wingetAvailable);
		}
		WingetManifest wingetManifest = await WingetManifestSource.FetchAsync(http, signed.WingetId, signed.Version, ct).ConfigureAwait(continueOnCapturedContext: false);
		InstallerKind cachedKind = ((wingetManifest.State != WingetManifestState.Ok) ? CachedKind(cacheRoots, signed.Sha256) : InstallerKind.None);
		return Decide(pkg, signed, wingetManifest, cachedKind, upgrade, wingetAvailable);
	}

	public static InstallerKind CachedKind(IEnumerable<string> roots, string sha256)
	{
		foreach (string item in (roots ?? Enumerable.Empty<string>()).Where((string r) => !string.IsNullOrEmpty(r)))
		{
			try
			{
				string text = InstallerCache.PathFor(item, sha256, ".msi");
				if (text != null && File.Exists(text))
				{
					return InstallerKind.Msi;
				}
				string text2 = InstallerCache.PathFor(item, sha256, ".exe");
				if (text2 != null && File.Exists(text2))
				{
					InstallerKind installerKind = SoftwareInstallEngine.DetectExeKind(text2) switch
					{
						SoftwareInstallEngine.ExeKind.Inno => InstallerKind.Inno, 
						SoftwareInstallEngine.ExeKind.Nsis => InstallerKind.Nsis, 
						SoftwareInstallEngine.ExeKind.Burn => InstallerKind.Burn, 
						_ => InstallerKind.None, 
					};
					if (installerKind != InstallerKind.None)
					{
						return installerKind;
					}
				}
			}
			catch (Exception)
			{
			}
		}
		return InstallerKind.None;
	}

	private static WingetRouteDecision Cli(string code, bool matched = false)
	{
		return new WingetRouteDecision
		{
			Kind = WingetRouteKind.WingetCli,
			Code = code + (matched ? " (manifest hash matches signed hash)" : "")
		};
	}

	private static WingetRouteDecision Block(string code, string vi, string en)
	{
		return new WingetRouteDecision
		{
			Kind = WingetRouteKind.Blocked,
			Code = code,
			Vi = vi,
			En = en
		};
	}

	private static int ArchOrder(string wingetArch, CpuArch approved)
	{
		CpuArch cpuArch = SoftwareCatalogParser.ParseArch(wingetArch);
		if (cpuArch != approved)
		{
			if (cpuArch != CpuArch.Neutral)
			{
				return 2;
			}
			return 1;
		}
		return 0;
	}

	private static string Ext(string url)
	{
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri result))
		{
			return "";
		}
		return Path.GetExtension(result.AbsolutePath).ToLowerInvariant();
	}

	private static IEnumerable<FallbackSource> SignedSources(SoftwareVersion v)
	{
		if (SoftwareCatalogParser.IsHttps(v.Url))
		{
			yield return new FallbackSource
			{
				Url = v.Url,
				AllowedHosts = v.AllowedHosts,
				Status = v.Status
			};
		}
		foreach (FallbackSource fallback in v.Fallbacks)
		{
			yield return fallback;
		}
	}

	private static bool HasFullPin(SoftwareVersion v)
	{
		if (v.Status != SourceStatus.Broken && SoftwareCatalogParser.IsHttps(v.Url) && v.AllowedHosts.Count > 0 && SoftwareCatalogParser.HostAllowed(v.Url, v.AllowedHosts) && !string.IsNullOrWhiteSpace(v.SignerSubject))
		{
			return Hex64.IsMatch((v.Sha256 ?? "").Trim().ToLowerInvariant());
		}
		return false;
	}

	private static WingetRouteDecision PinDirect(SoftwarePackage pkg, SoftwareVersion s, InstallerKind cachedKind, bool upgrade, bool wingetAllowed, string code)
	{
		bool flag = Ext(s.Url) == ".msi" || cachedKind == InstallerKind.Msi;
		InstallerKind installerKind;
		if (flag)
		{
			installerKind = InstallerKind.Msi;
		}
		else
		{
			bool flag2 = (((uint)(cachedKind - 3) <= 1u || cachedKind == InstallerKind.Burn) ? true : false);
			installerKind = (flag2 ? cachedKind : InstallerKind.None);
		}
		InstallerKind kind = installerKind;
		return Direct(pkg, s, flag ? InstallerType.Msi : InstallerType.ExeInteractive, kind, null, upgrade, wingetAllowed, code, pinFirst: true);
	}

	internal static void ApplySwitches(SoftwareVersion v, WingetInstaller pick)
	{
		if (v != null && pick != null)
		{
			bool msi = v.Type == InstallerType.Msi;
			v.WingetSilent = WingetManifestSource.SafeSwitchTokens(pick.Silent, msi) ?? new List<string>();
			v.WingetSilentWithProgress = WingetManifestSource.SafeSwitchTokens(pick.SilentWithProgress, msi) ?? new List<string>();
			v.WingetCustom = WingetManifestSource.SafeSwitchTokens(pick.Custom, msi) ?? new List<string>();
		}
	}

	private static WingetRouteDecision Direct(SoftwarePackage pkg, SoftwareVersion s, InstallerType type, InstallerKind kind, string manifestUrl, bool upgrade, bool wingetAllowed, string code, bool pinFirst = false)
	{
		List<FallbackSource> sources = new List<FallbackSource>();
		if (pinFirst && s.Status != SourceStatus.Broken)
		{
			sources.Add(new FallbackSource
			{
				Url = s.Url,
				AllowedHosts = s.AllowedHosts,
				Status = s.Status
			});
		}
		if (SoftwareCatalogParser.IsHttps(manifestUrl))
		{
			List<string> allowedHosts = ((s.AllowedHosts.Count > 0) ? s.AllowedHosts : new List<string> { new Uri(manifestUrl).IdnHost.TrimEnd('.') });
			sources.Add(new FallbackSource
			{
				Url = manifestUrl,
				AllowedHosts = allowedHosts,
				Status = SourceStatus.Healthy
			});
		}
		sources.AddRange(from f in SignedSources(s)
			where f.Status != SourceStatus.Broken && type != InstallerType.Msi == (Ext(f.Url) != ".msi") && !sources.Any((FallbackSource x) => string.Equals(x.Url, f.Url, StringComparison.Ordinal))
			select f);
		string text = ((type == InstallerType.Msi) ? ".msi" : ".exe");
		FallbackSource fallbackSource = ((sources.Count > 0) ? sources[0] : new FallbackSource
		{
			Url = "https://winget-pinned.invalid/setup" + text,
			AllowedHosts = new List<string> { "winget-pinned.invalid" },
			Status = SourceStatus.Broken
		});
		SoftwareVersion pinned = new SoftwareVersion
		{
			Version = s.Version,
			MinClientVersion = s.MinClientVersion,
			Arch = s.Arch,
			ArchRaw = s.ArchRaw,
			Type = type,
			TypeRaw = "WINGET_PINNED",
			Kind = kind,
			KindRaw = "",
			Url = fallbackSource.Url,
			AllowedHosts = fallbackSource.AllowedHosts,
			Status = fallbackSource.Status,
			Fallbacks = sources.Skip(1).ToList(),
			Sha256 = s.Sha256.Trim().ToLowerInvariant(),
			Size = s.Size,
			SignerSubject = s.SignerSubject,
			SignerThumbprint = s.SignerThumbprint,
			WingetId = s.WingetId,
			Scope = s.Scope,
			Detect = s.Detect,
			Detection = s.Detection,
			PerMachine = (upgrade ? ((bool?)null) : ((s.Scope == "machine") ? new bool?(true) : ((s.Scope == "user") ? new bool?(false) : ((bool?)null))))
		};
		return new WingetRouteDecision
		{
			Kind = WingetRouteKind.DirectPinned,
			Code = code,
			Pinned = pinned,
			Package = pkg,
			WingetAllowed = wingetAllowed
		};
	}
}
