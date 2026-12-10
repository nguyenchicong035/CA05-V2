namespace SysInfoWpf.Services.Uninstall;

internal readonly record struct RunResult(RunStop Stop, int ExitCode, string Detail = "");
