namespace SysInfoWpf.Services;

public sealed class WindowsLicenseInfo
{
	public string BiosProductKey { get; set; } = "";

	public string ActivationStatus { get; set; } = "Đang kiểm tra...";

	public string LicenseChannel { get; set; } = "";

	public bool HasBiosKey
	{
		get
		{
			if (!string.IsNullOrWhiteSpace(BiosProductKey))
			{
				return BiosProductKey.Length >= 20;
			}
			return false;
		}
	}

	public string BiosProductKeyMasked => SecretRedactor.MaskProductKey(BiosProductKey);

	public RepairParsers.WinLicenseState State { get; set; } = RepairParsers.WinLicenseState.Unknown;

	public bool Permanent { get; set; }

	public bool IsPermanentlyActivated
	{
		get
		{
			if (State == RepairParsers.WinLicenseState.Licensed)
			{
				return Permanent;
			}
			return false;
		}
	}
}
