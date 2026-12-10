namespace SysInfoWpf.Services;

public sealed class FeedbackCaptcha
{
	public string Token { get; set; } = "";

	public byte[] Image { get; set; }

	public string Question { get; set; } = "";
}
