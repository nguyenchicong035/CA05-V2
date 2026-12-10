namespace SysInfoWpf.Services.NewPc;

public sealed record NewPcRuntime(string WingetId, string Vi, string En, bool Default, bool NvidiaOnly = false, string Group = "media");
