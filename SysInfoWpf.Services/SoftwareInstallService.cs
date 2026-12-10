using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using SysInfoWpf.Services.Prefs;
using SysInfoWpf.Services.Profiles;
using SysInfoWpf.Services.SoftwareCenter;
using SysInfoWpf.Services.SoftwareCenter.Install;

namespace SysInfoWpf.Services;

public sealed class SoftwareInstallService : ISoftwareInstaller
{
	private static readonly HttpMessageHandler Handler = new SocketsHttpHandler
	{
		AllowAutoRedirect = false,
		AutomaticDecompression = DecompressionMethods.None,
		ConnectTimeout = TimeSpan.FromSeconds(30L),
		PooledConnectionLifetime = TimeSpan.FromMinutes(5L)
	};

	private readonly SoftwareInstallEngine _engine = new SoftwareInstallEngine(new WindowsInstallHost(), Handler)
	{
		CacheRoot = CacheRoot,
		CacheLimitBytes = AppSettings.InstallCacheLimitBytes,
		Environment = new WindowsInstallEnvironment()
	};

	public static string CacheRoot => Path.Combine(AppPaths.Local, "software", "cache");

	public static bool KeepInstallers
	{
		get
		{
			try
			{
				return UserPrefs.Current.Get("hub.keep_installers", fallback: false);
			}
			catch (Exception)
			{
				return false;
			}
		}
		set
		{
			try
			{
				UserPrefs.Current.Set("hub.keep_installers", value);
			}
			catch (Exception ex)
			{
				Diag.Silent("SoftwareInstall.KeepPref", ex);
			}
		}
	}

	public SoftwareInstallError CanInstall(SoftwarePackage package, SoftwareVersion version)
	{
		return _engine.CanInstall(package, version);
	}

	public async Task<SoftwareInstallResult> InstallAsync(SoftwareInstallRequest request, IProgress<SoftwareInstallProgress> progress, CancellationToken ct)
	{
		TechnicianSettings technicianSettings = TechnicianSettings.Load();
		bool keepInstallers = KeepInstallers;
		_engine.SharedCacheRoot = technicianSettings.SharedRootOrNull();
		_engine.SharedCacheWrite = technicianSettings.SharedCacheWrite | keepInstallers;
		_engine.SharedCacheLimitBytes = technicianSettings.SharedCacheLimitBytes;
		_engine.CleanupAfterInstall = !keepInstallers || _engine.SharedCacheRoot != null;
		_engine.CacheLimitBytes = AppSettings.InstallCacheLimitBytes;
		_engine.MaxBytesPerSecond = (long)Math.Max(0, AppSettings.InstallBandwidthKBps) * 1024L;
		_engine.AdminDirs = (ElevationService.IsElevated ? new (Func<string, bool>, Func<string, bool>)?((AdminWorkDir.Ensure, AdminWorkDir.CreateFresh)) : (((Func<string, bool>, Func<string, bool>)?)null));
		SoftwareInstallResult softwareInstallResult = await _engine.InstallAsync(request, progress, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (softwareInstallResult != null && softwareInstallResult.Error == SoftwareInstallError.None && softwareInstallResult.InstalledPath.Length > 0 && request.Package?.Slug == "evkey")
		{
			EvKeySetup.Outcome outcome = EvKeySetup.Install(softwareInstallResult.InstalledPath, SoftwareCenterService.MachineArch, request.Package.PostInstall, request.Version?.Version, EvKeySetup.RealEnv());
			softwareInstallResult.MessageVi = outcome.Vi;
			softwareInstallResult.MessageEn = outcome.En;
			if (outcome.Ok)
			{
				softwareInstallResult.InstalledPath = outcome.Dir;
			}
			else
			{
				softwareInstallResult.Error = SoftwareInstallError.InstallerFailed;
			}
		}
		else if (softwareInstallResult != null && softwareInstallResult.Error == SoftwareInstallError.None && softwareInstallResult.InstalledPath.Length > 0)
		{
			PortableSetup.Outcome outcome2 = PortableSetup.Install(softwareInstallResult.InstalledPath, request.Package, SoftwareCenterService.MachineArch, PortableSetup.RealEnv(EvKeySetup.CreateShortcutReal), request.Version);
			softwareInstallResult.MessageVi = outcome2.Vi;
			softwareInstallResult.MessageEn = outcome2.En;
			if (outcome2.Ok)
			{
				softwareInstallResult.InstalledPath = outcome2.Dir;
			}
			else
			{
				softwareInstallResult.Error = SoftwareInstallError.InstallerFailed;
			}
		}
		return softwareInstallResult;
	}
}
