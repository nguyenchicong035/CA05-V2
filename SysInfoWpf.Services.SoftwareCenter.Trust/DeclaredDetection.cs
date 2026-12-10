using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.SoftwareCenter.Trust;

public static class DeclaredDetection
{
	public static bool ArpNameMatches(string registryName, string wanted)
	{
		string text = (registryName ?? "").Trim();
		string text2 = (wanted ?? "").Trim();
		if (text2.Length == 0)
		{
			return true;
		}
		if (text.StartsWith(text2, StringComparison.OrdinalIgnoreCase))
		{
			if (text.Length != text2.Length && char.IsLetterOrDigit(text[text2.Length]))
			{
				return !char.IsLetterOrDigit(text2[text2.Length - 1]);
			}
			return true;
		}
		return false;
	}

	public static ProbeAnswer PickAppx(IEnumerable<(string Name, string Version)> packages, string packageName)
	{
		if (packages == null)
		{
			return ProbeAnswer.Unreadable;
		}
		string text = null;
		foreach (var (text2, text3) in packages)
		{
			if (string.Equals((text2 ?? "").Trim(), (packageName ?? "").Trim(), StringComparison.OrdinalIgnoreCase) && (text == null || SoftwareCenterPlanner.CompareVersion(text3 ?? "", text) > 0))
			{
				text = text3 ?? "";
			}
		}
		if (text != null)
		{
			return ProbeAnswer.At(text);
		}
		return ProbeAnswer.NotFound;
	}

	private static int Rank(DetectionType t)
	{
		return t switch
		{
			DetectionType.Arp => 0, 
			DetectionType.Unins => 1, 
			DetectionType.MsiUpgradeCode => 2, 
			DetectionType.Appx => 3, 
			DetectionType.Squirrel => 4, 
			_ => 5, 
		};
	}

	public static SoftwareDetectResult Evaluate(IReadOnlyList<DetectionSignal> signals, string catalogVersion, IDeclaredDetectionProbe probe)
	{
		SoftwareDetectResult softwareDetectResult = new SoftwareDetectResult();
		if (signals == null || signals.Count == 0 || probe == null)
		{
			softwareDetectResult.TechLine = "no declared detection";
			return softwareDetectResult;
		}
		bool flag = true;
		foreach (DetectionSignal item in signals.OrderBy((DetectionSignal x) => Rank(x.Type)))
		{
			ProbeAnswer probeAnswer;
			try
			{
				probeAnswer = (item.Type switch
				{
					DetectionType.Arp => probe.Arp(item.DisplayName, item.Publisher, item.Key), 
					DetectionType.Unins => probe.InnoUninstall(item.AppId), 
					DetectionType.MsiUpgradeCode => probe.MsiUpgradeCode(item.UpgradeCode), 
					DetectionType.Squirrel => probe.Squirrel(item.Folder), 
					DetectionType.Appx => probe.Appx(item.PackageName), 
					_ => probe.File(item.Root, item.Path), 
				}) ?? ProbeAnswer.Unreadable;
			}
			catch (Exception)
			{
				probeAnswer = ProbeAnswer.Unreadable;
			}
			if (!probeAnswer.ReadOk)
			{
				flag = false;
			}
			else if (probeAnswer.Found)
			{
				softwareDetectResult.MatchedBy = "declared:" + item.Type;
				softwareDetectResult.InstalledVersion = probeAnswer.Version;
				softwareDetectResult.MatchedName = probeAnswer.Name ?? "";
				softwareDetectResult.PerUser = probeAnswer.PerUser || item.Type == DetectionType.Squirrel || (item.Type == DetectionType.File && string.Equals(item.Root, "localappdata", StringComparison.OrdinalIgnoreCase));
				if (item.MinVersion.Length > 0 && probeAnswer.Version.Length > 0 && SoftwareCenterPlanner.CompareVersion(probeAnswer.Version, item.MinVersion) < 0)
				{
					softwareDetectResult.State = SoftwareInstallState.UpdateAvailable;
				}
				else if (probeAnswer.Version.Length == 0 || string.IsNullOrEmpty(catalogVersion))
				{
					softwareDetectResult.State = SoftwareInstallState.Installed;
				}
				else
				{
					int num = SoftwareCenterPlanner.CompareVersion(probeAnswer.Version, catalogVersion);
					ref SoftwareInstallState state = ref softwareDetectResult.State;
					SoftwareInstallState softwareInstallState;
					if (num < 0)
					{
						softwareInstallState = SoftwareInstallState.UpdateAvailable;
					}
					else
					{
						softwareInstallState = ((num > 0) ? SoftwareInstallState.NewerThanCatalog : SoftwareInstallState.Installed);
					}
					state = softwareInstallState;
				}
				return softwareDetectResult;
			}
		}
		softwareDetectResult.State = (flag ? SoftwareInstallState.NotInstalled : SoftwareInstallState.Unknown);
		softwareDetectResult.TechLine = (flag ? "declared: not found" : "declared: some sources unreadable");
		return softwareDetectResult;
	}
}
