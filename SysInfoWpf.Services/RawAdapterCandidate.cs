namespace SysInfoWpf.Services;

public readonly struct RawAdapterCandidate(long luid, uint vendorId, uint deviceId, bool dx12Ready)
{
	public readonly long Luid = luid;

	public readonly uint VendorId = vendorId;

	public readonly uint DeviceId = deviceId;

	public readonly bool Dx12Ready = dx12Ready;
}
