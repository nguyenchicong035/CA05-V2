namespace SysInfoWpf.Services;

public sealed class RemoteNotice
{
	public bool IsActive { get; set; }

	public string Level { get; set; }

	public string Text { get; set; }

	public int Id { get; set; }

	public string ActionUrl { get; set; }

	public long Stamp { get; set; }

	public int AutoDismissSeconds { get; set; }
}
