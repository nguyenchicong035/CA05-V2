namespace SysInfoWpf.Services;

public sealed class DxAdapter
{
	public string Description = "";

	public long Luid;

	public bool Graphics;

	public bool Compute;

	public bool Ml;

	public bool Hardware;

	public bool Integrated;

	public ulong DedicatedMemory;

	public ulong DriverVersion;

	public ulong DedicatedSystemMemory;

	public ulong SharedSystemMemory;

	public uint KmdModel;

	public int VendorId;

	public int DeviceId;

	public int Revision;

	public bool IsNpu
	{
		get
		{
			if (Ml && !Graphics)
			{
				return !Compute;
			}
			return false;
		}
	}
}
