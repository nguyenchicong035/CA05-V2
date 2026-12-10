using System.Collections.Generic;

namespace SysInfoWpf.Services;

public sealed class FirewallStatusInfo
{
	public bool ServiceRunning;

	public string ServiceState = "";

	public Dictionary<int, bool> FirewallEnabled = new Dictionary<int, bool>();

	public Dictionary<int, int> DefaultOutbound = new Dictionary<int, int>();

	public int CurrentProfiles;

	public bool WhitelistActive;

	public bool BackupExists;

	public string Error;
}
