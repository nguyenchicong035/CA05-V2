namespace SysInfoWpf.Services;

public sealed class DefenderMpStatus
{
	public bool? AMServiceEnabled;

	public bool? RealTimeProtectionEnabled;

	public bool? IsTamperProtected;

	public bool? AntivirusEnabled;

	public string AMRunningMode = "";

	public bool? DisableRealtimeMonitoringPref;

	public string Error = "";
}
