namespace SysInfoWpf.Services.Phien5;

internal sealed class WuLockInfo
{
	public bool ReadOk { get; init; }

	public bool Blocked { get; init; }

	public bool HardPartial { get; init; }

	public bool SoftPaused { get; init; }

	public bool HardBackup { get; init; }

	public bool SoftBackup { get; init; }

	public bool GuardEnabled { get; init; }

	public bool WuauservDisabled { get; init; }

	public bool BitsDisabled { get; init; }

	public bool StoreAllowed { get; init; } = true;
}
