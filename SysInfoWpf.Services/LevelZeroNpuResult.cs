using System.Collections.Generic;

namespace SysInfoWpf.Services;

public sealed class LevelZeroNpuResult
{
	public string LoaderPath = "";

	public string LoaderVersion = "";

	public bool Ok;

	public string Error = "";

	public List<string> Log = new List<string>();

	public string DeviceName = "";

	public string ApiVersion = "";

	public uint DeviceType;

	public uint VendorId;

	public uint DeviceId;

	public uint Flags;

	public uint CoreClockRaw;

	public uint NumSlices;

	public uint SubslicesPerSlice;

	public uint EusPerSubslice;

	public uint ThreadsPerEu;

	public uint SimdWidth;

	public uint MaxHwContexts;

	public ulong MaxMemAllocSize;

	public uint DriverVersionRaw;

	public int MemoryCount;

	public ulong MemoryTotalBytes;

	public string MemoryName = "";

	public string QueueGroups = "";

	public double InitMs;

	public int LatencySamples;

	public int LatencyTimeouts;

	public double LatencyMeanUs;

	public double LatencyMedianUs;

	public double LatencyP95Us;

	public double LatencyMinUs;

	public double LatencyMaxUs;

	public double CommandRateOps;

	public double CopyMb;

	public double CopyH2DGbs;

	public double CopyD2HGbs;

	public bool CopyVerified;

	public string CopyNote = "";

	public bool CopyOk
	{
		get
		{
			if (CopyH2DGbs > 0.0)
			{
				return CopyVerified;
			}
			return false;
		}
	}

	public uint TotalEus => NumSlices * SubslicesPerSlice * EusPerSubslice;
}
