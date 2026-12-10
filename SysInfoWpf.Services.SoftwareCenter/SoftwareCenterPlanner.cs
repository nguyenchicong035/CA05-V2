using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.SoftwareCenter;

public static class SoftwareCenterPlanner
{
	public static bool IsAutoAction(PackageAction a)
	{
		if (a != PackageAction.ApprovedDirectDownload && a != PackageAction.ApprovedInteractiveInstall)
		{
			return a == PackageAction.ApprovedUnattendedInstall;
		}
		return true;
	}

	public static HashSet<string> ApprovedWingetIds(SoftwareCatalog catalog)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (SoftwarePackage item in catalog?.Packages ?? new List<SoftwarePackage>())
		{
			if (!IsAutoAction(item.Action) || item.Module.Length > 0)
			{
				continue;
			}
			foreach (SoftwareVersion version in item.Versions)
			{
				if (version.Type == InstallerType.Winget && version.Invalid.Length == 0 && SoftwareCatalogParser.IsSafeWingetId(version.WingetId))
				{
					hashSet.Add(version.WingetId);
				}
			}
		}
		return hashSet;
	}

	public static int ArchRank(CpuArch pkg, CpuArch machine)
	{
		if (pkg == machine)
		{
			return 0;
		}
		if (pkg == CpuArch.Neutral)
		{
			return 1;
		}
		switch (machine)
		{
		case CpuArch.X64:
			if (pkg != CpuArch.X86)
			{
				break;
			}
			return 2;
		case CpuArch.Arm64:
			switch (pkg)
			{
			case CpuArch.X64:
				return 2;
			case CpuArch.X86:
				return 3;
			}
			break;
		}
		return -1;
	}

	public static int CompareVersion(string a, string b)
	{
		long[] array = P(a);
		long[] array2 = P(b);
		for (int i = 0; i < Math.Max(array.Length, array2.Length); i++)
		{
			long num = ((i < array.Length) ? array[i] : 0);
			long num2 = ((i < array2.Length) ? array2[i] : 0);
			if (num != num2)
			{
				if (num >= num2)
				{
					return 1;
				}
				return -1;
			}
		}
		return 0;
		static long[] P(string s)
		{
			return (from x in (s ?? "").Split(new char[5] { '.', '-', '_', ' ', '+' }, StringSplitOptions.RemoveEmptyEntries)
				select (!long.TryParse(new string(x.TakeWhile(char.IsDigit).ToArray()), out var result)) ? 0 : result).ToArray();
		}
	}

	public static SoftwareVersion Pick(SoftwarePackage p, CpuArch machine)
	{
		return p.Versions.Where((SoftwareVersion v) => v.Invalid.Length == 0 && ArchRank(v.Arch, machine) >= 0).OrderByDescending((SoftwareVersion v) => v, Comparer<SoftwareVersion>.Create((SoftwareVersion l, SoftwareVersion r) => CompareVersion(l.Version, r.Version))).ThenBy((SoftwareVersion v) => ArchRank(v.Arch, machine))
			.FirstOrDefault();
	}

	public static bool HasLiveSource(SoftwareVersion v)
	{
		InstallerType type = v.Type;
		bool flag = ((type == InstallerType.Winget || type == InstallerType.MsStore) ? true : false);
		if (!flag && v.Status == SourceStatus.Broken)
		{
			return v.Fallbacks.Any((FallbackSource f) => f.Status != SourceStatus.Broken);
		}
		return true;
	}

	public static PackageView Evaluate(SoftwarePackage p, CpuArch machine, ISoftwareDetector detector, ISoftwareInstaller installer)
	{
		PackageView packageView = new PackageView
		{
			Package = p
		};
		if (p.Action == PackageAction.Blocked)
		{
			packageView.Availability = Availability.Hidden;
			return packageView;
		}
		if (p.Module.Length > 0)
		{
			packageView.Availability = Availability.Module;
			return packageView;
		}
		SoftwareVersion softwareVersion = Pick(p, machine);
		packageView.CatalogVersion = softwareVersion?.Version ?? "";
		try
		{
			packageView.Detect = detector?.Detect(p, softwareVersion ?? p.Versions.FirstOrDefault()) ?? new SoftwareDetectResult();
		}
		catch (Exception ex)
		{
			packageView.Detect = new SoftwareDetectResult
			{
				TechLine = ex.Message
			};
		}
		if (!IsAutoAction(p.Action))
		{
			packageView.Availability = ((p.Action != PackageAction.Unknown) ? Availability.OfficialPageOnly : Availability.NeedsClientUpdate);
			return packageView;
		}
		if (softwareVersion == null)
		{
			ref Availability availability = ref packageView.Availability;
			Availability availability2;
			if (p.Versions.Any((SoftwareVersion v) => v.Invalid.Length == 0))
			{
				availability2 = Availability.WrongArch;
			}
			else
			{
				availability2 = (p.Versions.Any((SoftwareVersion v) => v.Invalid == "NEEDS_CLIENT_UPDATE") ? Availability.NeedsClientUpdate : Availability.NoValidVersion);
			}
			availability = availability2;
			return packageView;
		}
		if (!HasLiveSource(softwareVersion))
		{
			packageView.Availability = Availability.SourceUnavailable;
			return packageView;
		}
		SoftwareInstallError softwareInstallError;
		try
		{
			softwareInstallError = installer?.CanInstall(p, softwareVersion) ?? SoftwareInstallError.NeedsClientUpdate;
		}
		catch (Exception)
		{
			softwareInstallError = SoftwareInstallError.Unknown;
		}
		packageView.InstallerSays = softwareInstallError;
		PackageView packageView2 = packageView;
		packageView2.Availability = softwareInstallError switch
		{
			SoftwareInstallError.None => Availability.Installable, 
			SoftwareInstallError.NotAllowedByAction => Availability.OfficialPageOnly, 
			SoftwareInstallError.NeedsClientUpdate => Availability.NeedsClientUpdate, 
			SoftwareInstallError.WrongArchitecture => Availability.WrongArch, 
			SoftwareInstallError.SourceUnavailable => Availability.SourceUnavailable, 
			_ => Availability.NoValidVersion, 
		};
		if (packageView.Availability == Availability.Installable)
		{
			packageView.Chosen = softwareVersion;
		}
		return packageView;
	}
}
