namespace SysInfoWpf.Services;

public sealed class DuplicateScanProgress
{
	public string CurrentStatus { get; set; }

	public long FilesScanned { get; set; }

	public int GroupsFound { get; set; }

	public long PotentialWasteBytes { get; set; }
}
