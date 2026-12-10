namespace SysInfoWpf.Services.Phien5;

internal readonly record struct WingetProgress(WingetPhase Phase, double? Percent, long BytesDone, long BytesTotal);
