namespace SysInfoWpf.Services.Office;

public enum OfficeLicenseState
{
	NotInstalled,
	NotSignedIn,
	NeedsActivation,
	ActivatedPerMicrosoft,
	Unknown,
	Error
}
