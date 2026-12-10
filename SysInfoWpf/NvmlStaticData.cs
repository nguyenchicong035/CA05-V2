namespace SysInfoWpf;

public sealed class NvmlStaticData
{
	public string Name;

	public string DriverVersion;

	public string Vbios;

	public uint? CudaCores;

	public int? CcMajor;

	public int? CcMinor;

	public uint? ArchCode;

	public uint? BusWidthBits;

	public uint? MaxGraphicsMhz;

	public uint? MaxMemoryMhz;

	public ulong? MemoryTotalBytes;

	public uint? PcieMaxGen;

	public uint? PcieMaxWidth;

	public uint? PcieCurGen;

	public uint? PcieCurWidth;

	public double? PowerDefaultWatts;

	public double? PowerMinWatts;

	public double? PowerMaxWatts;

	public string Error;

	public bool HasAnyData
	{
		get
		{
			if (!CudaCores.HasValue && !CcMajor.HasValue && !ArchCode.HasValue && !BusWidthBits.HasValue && !MaxGraphicsMhz.HasValue && !MaxMemoryMhz.HasValue && !MemoryTotalBytes.HasValue && !PcieMaxGen.HasValue && !PowerMaxWatts.HasValue && !PowerDefaultWatts.HasValue && string.IsNullOrEmpty(Vbios))
			{
				return !string.IsNullOrEmpty(Name);
			}
			return true;
		}
	}
}
