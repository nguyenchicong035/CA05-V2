using System.Collections.Generic;

namespace SysInfoWpf.Services.SoftwareCenter;

public sealed class SoftwarePackage
{
	public string Slug = "";

	public string NameVi = "";

	public string NameEn = "";

	public string Publisher = "";

	public string Category = "";

	public string DescriptionVi = "";

	public string DescriptionEn = "";

	public string OfficialUrl = "";

	public string LicenseUrl = "";

	public string WingetId = "";

	public string IconUrl = "";

	public int MinOsBuild;

	public LicenseLabel License;

	public PackageAction Action;

	public string ActionRaw = "";

	public bool Popular;

	public bool Featured;

	public string Module = "";

	public PostInstallSpec PostInstall;

	public List<SoftwareVersion> Versions = new List<SoftwareVersion>();

	public PackageLifecycle Lifecycle;

	public string LifecycleNote = "";

	public bool InstallFrozen;

	public List<string> HwVendor = new List<string>();

	public BuyLink Buy;
}
