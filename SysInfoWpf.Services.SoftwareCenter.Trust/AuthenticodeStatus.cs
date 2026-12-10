namespace SysInfoWpf.Services.SoftwareCenter.Trust;

public static class AuthenticodeStatus
{
	public const int TrustENoSignature = -2146762496;

	public const int TrustESubjectFormUnknown = -2146762749;

	public const int TrustEProviderUnknown = -2146762751;

	public const int CertERevoked = -2146762484;

	public const int TrustEExplicitDistrust = -2146762479;

	public static SignatureFailure Classify(int hresult)
	{
		switch (hresult)
		{
		case 0:
			return SignatureFailure.None;
		case -2146762751:
		case -2146762749:
		case -2146762496:
			return SignatureFailure.NoSignature;
		case -2146762484:
		case -2146762479:
			return SignatureFailure.Revoked;
		default:
			return SignatureFailure.ChainError;
		}
	}
}
