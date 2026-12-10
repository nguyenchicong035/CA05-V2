namespace SysInfoWpf;

internal sealed class PnpDisplayDevice
{
	public string InstanceId = string.Empty;

	public string Caption = string.Empty;

	public string PnpClass = string.Empty;

	public string Service = string.Empty;

	public int ErrorCode;

	public uint VendorId;

	public uint DeviceId;

	public uint SubSysId;

	public uint Revision;

	public bool IsDriverMissing;

	public string ResolvedName = string.Empty;

	public bool NameFromPnp;
}
