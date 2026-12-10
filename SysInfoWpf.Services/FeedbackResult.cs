namespace SysInfoWpf.Services;

public sealed class FeedbackResult
{
	public bool Ok { get; set; }

	public int Id { get; set; }

	public string Error { get; set; } = "";
}
