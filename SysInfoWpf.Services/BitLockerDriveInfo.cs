namespace SysInfoWpf.Services;

public sealed class BitLockerDriveInfo
{
	public string DriveLetter { get; set; } = "C:";

	public string ProtectionStatus { get; set; } = "Đang kiểm tra...";

	public string EncryptionMethod { get; set; } = "";

	public string RecoveryKey { get; set; } = "";

	public bool IsEncrypted { get; set; }

	public bool HasRecoveryKey
	{
		get
		{
			if (!string.IsNullOrWhiteSpace(RecoveryKey))
			{
				return RecoveryKey.Length >= 48;
			}
			return false;
		}
	}
}
