namespace SysInfoWpf;

public struct GpuMemoryUsage
{
	public long AdapterLuid;

	public ulong DedicatedUsedBytes;

	public ulong SharedUsedBytes;
}
