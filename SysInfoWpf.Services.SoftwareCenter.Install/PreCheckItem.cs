namespace SysInfoWpf.Services.SoftwareCenter.Install;

public sealed record PreCheckItem(string Name, InstallerType Type, long SizeBytes, bool MachineWide, bool Installed);
