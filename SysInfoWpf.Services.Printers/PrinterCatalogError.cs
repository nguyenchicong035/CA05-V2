namespace SysInfoWpf.Services.Printers;

public enum PrinterCatalogError
{
	None,
	NoKey,
	BadEnvelope,
	BadSignature,
	BadPayload,
	UnsupportedSchema,
	NotYetValid,
	Expired,
	ValidityTooLong,
	Rollback,
	NoCatalog
}
