using SysInfoWpf.Services.SoftwareCenter.Trust;

namespace SysInfoWpf.Services.SoftwareCenter.Install;

public sealed class SignatureCheck
{
	public bool Trusted;

	public string Subject = "";

	public SignatureFailure Failure;

	public string Thumbprint = "";
}
