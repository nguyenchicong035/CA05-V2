namespace SysInfoWpf.Services.SoftwareCenter.Health;

public enum AvailabilityError
{
	None,
	Off,
	AdminDisabled,
	BadEnvelope,
	UnknownKid,
	RevokedKid,
	BadSignature,
	BadPayload,
	ForbiddenField,
	NotYetValid,
	Expired,
	TtlTooLong,
	Replay,
	CatalogMismatch,
	TooMany
}
