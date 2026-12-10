namespace SysInfoWpf.Services;

public sealed class GpuAiAdapterInfo
{
	public uint DxgiIndex;

	public string Name = "";

	public uint VendorId;

	public uint DeviceId;

	public uint SubSysId;

	public uint Revision;

	public ulong DedicatedVramBytes;

	public ulong DedicatedSystemBytes;

	public ulong SharedSystemBytes;

	public long Luid;

	public bool IsDiscrete;

	public bool HasDedicatedAiCores;

	public GpuAiSupportTier InitialTier;

	public string AiEngineName = "";

	public string AiSupportSummary = "";

	public string DriverVersion = "";

	public uint KmdModel;

	public double VramGb => (double)DedicatedVramBytes / 1073741824.0;

	public double SharedGb => (double)SharedSystemBytes / 1073741824.0;

	public double TotalAiMemGb => (double)(DedicatedVramBytes + SharedSystemBytes) / 1073741824.0;

	public string RoleText
	{
		get
		{
			if (!IsDiscrete)
			{
				return "Card tích hợp (iGPU)";
			}
			return "Card rời (dGPU)";
		}
	}

	public string DisplayTitle => Name + "  [" + RoleText + "]";
}
