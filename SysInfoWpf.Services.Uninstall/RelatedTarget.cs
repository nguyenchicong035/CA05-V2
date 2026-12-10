namespace SysInfoWpf.Services.Uninstall;

internal sealed record RelatedTarget(RelatedKind Kind, string Name, string Path, int Pid = 0);
