namespace SysInfoWpf.Services.Partition;

public sealed class LostPartition
{
	public long Offset;

	public long Size;

	public string FileSystem = "";

	public string Evidence = "";

	public bool Strong;

	public string Source = "Boot sector";

	public string OverlapWith = "";
}
