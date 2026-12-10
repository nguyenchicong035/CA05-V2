namespace SysInfoWpf.Services.Uninstall;

internal readonly record struct ProcInfo(int Pid, int ParentPid, string Image);
