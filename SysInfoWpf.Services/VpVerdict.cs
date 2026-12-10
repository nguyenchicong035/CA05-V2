namespace SysInfoWpf.Services;

public sealed class VpVerdict
{
	public VpLockKind Kind;

	public string Title = "";

	public string Reason = "";

	public string DownloadUrl = "";

	public int DaysOffline;

	public int LeaseDays;

	public static readonly VpVerdict Open = new VpVerdict();

	public bool Locked => Kind != VpLockKind.None;
}
