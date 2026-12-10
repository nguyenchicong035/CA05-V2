using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.Office;

public static class OfficeWizardLogic
{
	public enum QuickInstall
	{
		Disabled,
		Review,
		AskTerms,
		Install
	}

	public const int StepCount = 3;

	public static int Index(OfficeWizardStep s)
	{
		if (s < OfficeWizardStep.Running)
		{
			return (int)s;
		}
		return 2;
	}

	public static bool CanContinue(OfficeProduct p, int selectedApps)
	{
		if (p != null && p.Method == OfficeInstallMethod.Odt)
		{
			return selectedApps > 0;
		}
		return false;
	}

	public static bool VolumeOk(OfficeProduct p, bool volumeConfirmed)
	{
		if (p != null)
		{
			return !p.IsVolume | volumeConfirmed;
		}
		return false;
	}

	public static bool CanStart(OfficeProduct p, int selectedApps, bool volumeConfirmed, bool agreed)
	{
		return (CanContinue(p, selectedApps) && VolumeOk(p, volumeConfirmed)) & agreed;
	}

	public static QuickInstall QuickPath(OfficeProduct p, int selectedApps, bool termsAccepted)
	{
		if (CanContinue(p, selectedApps))
		{
			if (!p.IsVolume)
			{
				if (!termsAccepted)
				{
					return QuickInstall.AskTerms;
				}
				return QuickInstall.Install;
			}
			return QuickInstall.Review;
		}
		return QuickInstall.Disabled;
	}

	public static bool CanBack(OfficeWizardStep s)
	{
		return s == OfficeWizardStep.Review;
	}

	public static long DownloadEstimateBytes(int languages, int addOns)
	{
		return (long)((3.0 + 0.7 * (double)Math.Max(0, languages - 1) + 0.7 * (double)Math.Max(0, addOns)) * 1024.0 * 1024.0 * 1024.0);
	}

	public static OfficeInstallRequest BuildRequest(OfficeProduct p, IReadOnlyList<OfficeApp> apps, string language, OfficeArch arch, string workDir, bool keepCache, bool volumeConfirmed, string channel, IReadOnlyList<string> addOns, bool downloadOnly)
	{
		OfficeInstallRequest officeInstallRequest = new OfficeInstallRequest();
		officeInstallRequest.Product = p;
		officeInstallRequest.Apps = apps ?? Array.Empty<OfficeApp>();
		officeInstallRequest.Languages = new string[1] { language };
		officeInstallRequest.Arch = arch;
		officeInstallRequest.WorkDir = (workDir ?? "").Trim();
		officeInstallRequest.KeepCache = keepCache;
		officeInstallRequest.VolumeLicenseConfirmed = (p?.IsVolume ?? false) & volumeConfirmed;
		officeInstallRequest.Channel = (OfficeConfigXml.CanPickChannel(p) ? (channel ?? "") : "");
		officeInstallRequest.AddOns = addOns ?? Array.Empty<string>();
		officeInstallRequest.DownloadOnly = downloadOnly;
		return officeInstallRequest;
	}

	public static OfficeProduct DefaultProduct(IEnumerable<OfficeProduct> all, string savedKey)
	{
		List<OfficeProduct> source = (all ?? Enumerable.Empty<OfficeProduct>()).ToList();
		return source.FirstOrDefault((OfficeProduct p) => savedKey != null && p.Key == savedKey) ?? source.FirstOrDefault((OfficeProduct p) => p.Method == OfficeInstallMethod.Odt) ?? source.FirstOrDefault();
	}

	public static IReadOnlyList<OfficeApp> RestoreApps(OfficeProduct p, IEnumerable<string> saved)
	{
		if (p == null || p.Method != OfficeInstallMethod.Odt)
		{
			return Array.Empty<OfficeApp>();
		}
		List<OfficeApp> list = (from s in saved ?? Enumerable.Empty<string>()
			select (!Enum.TryParse<OfficeApp>(s, out var result)) ? ((OfficeApp?)null) : new OfficeApp?(result) into a
			where a.HasValue && p.Apps.Contains(a.Value)
			select a.Value).Distinct().ToList();
		if (list.Count <= 0)
		{
			return p.Apps.ToList();
		}
		return list;
	}

	public static IReadOnlyList<OfficeApp> AppsAfterSwitch(OfficeProduct p, IEnumerable<OfficeApp> off)
	{
		if (p == null || p.Method != OfficeInstallMethod.Odt)
		{
			return Array.Empty<OfficeApp>();
		}
		HashSet<OfficeApp> no = new HashSet<OfficeApp>(off ?? Enumerable.Empty<OfficeApp>());
		List<OfficeApp> list = p.Apps.Where((OfficeApp a) => !no.Contains(a)).ToList();
		if (list.Count <= 0)
		{
			return p.Apps.ToList();
		}
		return list;
	}

	public static string RestoreChannel(OfficeProduct p, string saved)
	{
		if (!OfficeConfigXml.CanPickChannel(p) || saved == null || !OfficeConfigXml.DeployChannels.Contains(saved))
		{
			return "";
		}
		return saved;
	}

	public static IReadOnlyList<string> RestoreAddOns(OfficeProduct p, IEnumerable<string> saved)
	{
		return (saved ?? Enumerable.Empty<string>()).Where((string k) => OfficeCatalog.AddOns.Contains(k) && OfficeCatalog.AddOnProductId(k, p) != null).Distinct().ToList();
	}
}
