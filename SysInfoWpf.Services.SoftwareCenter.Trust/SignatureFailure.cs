namespace SysInfoWpf.Services.SoftwareCenter.Trust;

public enum SignatureFailure
{
	None,
	NoSignature,
	Revoked,
	ChainError
}
