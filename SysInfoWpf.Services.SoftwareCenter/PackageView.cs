namespace SysInfoWpf.Services.SoftwareCenter;

public sealed class PackageView
{
	public SoftwarePackage Package;

	public SoftwareVersion Chosen;

	public string CatalogVersion = "";

	public Availability Availability;

	public SoftwareInstallError InstallerSays;

	public SoftwareDetectResult Detect = new SoftwareDetectResult();

	public bool IsInstalled
	{
		get
		{
			SoftwareInstallState state = Detect.State;
			if (state == SoftwareInstallState.Installed || state == SoftwareInstallState.NewerThanCatalog)
			{
				return true;
			}
			return false;
		}
	}

	public bool CanQueue
	{
		get
		{
			if (Chosen != null && Availability == Availability.Installable)
			{
				return !IsInstalled;
			}
			return false;
		}
	}
}
