using System.Collections.Generic;

namespace SysInfoWpf.Services.SoftwareCenter;

public sealed class SoftwareInventory
{
	public bool ReadOk;

	public string ReadError = "";

	public bool Partial;

	public List<UninstallEntry> Uninstall = new List<UninstallEntry>();

	public List<VcRuntimeEntry> VcRuntimes = new List<VcRuntimeEntry>();
}
