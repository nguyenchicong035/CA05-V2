namespace SysInfoWpf.Services.Partition;

public sealed class GeometryUpdateResult
{
	public bool LayoutChanged;

	public bool BootChanged;

	public bool BackupBootChanged;

	public bool NeedsFsExtend;

	public string FileSystem = "";

	public string Note = "";

	public long LockMs;

	public long TotalMs;
}
