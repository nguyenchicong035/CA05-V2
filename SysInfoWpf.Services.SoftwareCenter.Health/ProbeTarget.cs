using System.Collections.Generic;

namespace SysInfoWpf.Services.SoftwareCenter.Health;

public sealed class ProbeTarget
{
	public string Key = "";

	public string WingetId = "";

	public string Slug = "";

	public string Version = "";

	public InstallerType Type;

	public string Url = "";

	public string Sha256 = "";

	public long SizeBytes;

	public CpuArch Arch;

	public string ManifestId = "";

	public bool Featured;

	public List<string> Fallbacks = new List<string>();

	public bool IsWinget => Type == InstallerType.Winget;
}
