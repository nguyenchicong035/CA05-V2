namespace SysInfoWpf.Services.Office;

public interface IOfficeDetector
{
	InstalledOffice Detect();

	OfficeLicenseState ReadLicenseState();
}
