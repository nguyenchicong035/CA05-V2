namespace SysInfoWpf.Services.SoftwareCenter;

public enum CatalogTrustError
{
	None,
	NoKey,
	BadEnvelope,
	BadSignature,
	CryptoFailed,
	BadPayload,
	UnsupportedSchema,
	NotYetValid,
	Expired,
	ValidityTooLong,
	Rollback
}
