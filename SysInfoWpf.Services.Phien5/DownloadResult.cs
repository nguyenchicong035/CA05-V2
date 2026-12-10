namespace SysInfoWpf.Services.Phien5;

internal sealed class DownloadResult
{
	public bool Ok { get; init; }

	public string FinalUrl { get; init; } = "";

	public string Error { get; init; } = "";
}
