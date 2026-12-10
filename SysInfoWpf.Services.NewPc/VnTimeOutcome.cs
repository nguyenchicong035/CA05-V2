namespace SysInfoWpf.Services.NewPc;

public readonly record struct VnTimeOutcome(NewPcState State, string Vi, string En, bool TimeZoneOk, string TzMethod, double? DriftBefore, double? DriftAfter, string Source);
