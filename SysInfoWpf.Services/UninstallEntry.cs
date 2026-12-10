using System;
using Microsoft.Win32;
using SysInfoWpf.Services.Uninstall;

namespace SysInfoWpf.Services;

internal sealed class UninstallEntry
{
	public string Name = "";

	public string Publisher = "";

	public string Version = "";

	public string Location = "";

	public string Uninstall = "";

	public string Quiet = "";

	public string KeyName = "";

	public string DisplayIcon = "";

	public string InstallDate = "";

	public string ParentKey = "";

	public string ReleaseType = "";

	public long SizeKb;

	public int SystemComponent;

	public bool NoRemove;

	public RegistryHive Hive;

	public RegistryView View;

	public DateTime? KeyWritten;

	public string MsiGuid => UninstallLogic.MsiGuidOf(KeyName, Uninstall);
}
