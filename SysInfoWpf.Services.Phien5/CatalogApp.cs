using System;
using System.Collections.Generic;
using SysInfoWpf.Services.SoftwareCenter;
using SysInfoWpf.Services.SoftwareCenter.Install;

namespace SysInfoWpf.Services.Phien5;

internal sealed record CatalogApp
{
	public string Id { get; init; }

	public string Name { get; init; }

	public string CategoryVi { get; init; }

	public string CategoryEn { get; init; }

	public string Site { get; init; } = "";

	public string NameVi { get; init; } = "";

	public string CategoryKey { get; init; } = "";

	public string IconUrl { get; init; } = "";

	public long Revision { get; init; }

	public long ExpiresAt { get; init; }

	public string ApprovedVersion { get; init; } = "";

	public string ApprovedArchitecture { get; init; } = "";

	public string ApprovedScope { get; init; } = "";

	public bool Interactive { get; init; }

	public SoftwareVersion Detection { get; init; }

	public SoftwarePackage DirectPackage { get; init; }

	public SoftwareVersion DirectVersion { get; init; }

	public SoftwareVersion ApprovedWinget { get; init; }

	public bool Store
	{
		get
		{
			SoftwareVersion approvedWinget = ApprovedWinget;
			if (approvedWinget == null)
			{
				return false;
			}
			return approvedWinget.Type == InstallerType.MsStore;
		}
	}

	public InstallSourceKind Source
	{
		get
		{
			if (DirectVersion == null)
			{
				if (!Store)
				{
					if (ApprovedVersion.Length <= 0)
					{
						return InstallSourceKind.None;
					}
					return InstallSourceKind.Winget;
				}
				return InstallSourceKind.Store;
			}
			return InstallSourceKind.Direct;
		}
	}

	public SoftwarePackage ApprovedWingetPackage { get; init; }

	public InstallBlocker Blocker { get; init; }

	public bool Featured { get; init; }

	public IReadOnlyList<string> HwVendor { get; init; } = Array.Empty<string>();

	public PostInstallSpec PostInstall { get; init; }

	public int MinOsBuild { get; init; }

	public string Arches { get; init; } = "";

	public CatalogApp NextVersion { get; init; }
}
