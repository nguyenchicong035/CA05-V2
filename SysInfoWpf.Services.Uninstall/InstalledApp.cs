using System;

namespace SysInfoWpf.Services.Uninstall;

internal sealed class InstalledApp
{
	public string Name = "";

	public string Publisher = "";

	public string Version = "";

	public string InstallDir = "";

	public string Exe = "";

	public string UninstallCmd = "";

	public string QuietCmd = "";

	public string KeyName = "";

	public long SizeBytes;

	public DateTime? InstallDate;

	public DateTime? LastUsed;

	public bool Store;

	public bool SystemComp;

	public bool Runtime;

	public bool Bloat;

	public bool BloatRecommended;

	public bool Silent;

	public bool Broken;

	public bool NoRemove;

	public bool SharedUninstaller;

	public bool Av;

	public object Entry;

	public object Bloatware;

	public object Icon;

	public bool Selected;

	public string RunState = "";

	public bool RunOk;

	public string Key => (Store ? "s:" : "w:") + ((KeyName.Length > 0) ? KeyName : Name);
}
