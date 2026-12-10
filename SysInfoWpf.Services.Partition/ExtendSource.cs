namespace SysInfoWpf.Services.Partition;

public sealed class ExtendSource
{
	public string Label = "";

	public int PartitionNumber;

	public long GapOffset = -1L;

	public long Max;

	public long SourceSize;

	public override string ToString()
	{
		return Label;
	}
}
