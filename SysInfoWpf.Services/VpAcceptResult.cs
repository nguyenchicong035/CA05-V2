namespace SysInfoWpf.Services;

public enum VpAcceptResult
{
	Accepted,
	NoState,
	BadSignature,
	CannotVerify,
	BadDocument,
	OlderSeq,
	Replayed
}
