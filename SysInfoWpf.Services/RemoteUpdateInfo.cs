namespace SysInfoWpf.Services;

public sealed class RemoteUpdateInfo
{
	public bool HasUpdate { get; set; }

	public bool Mandatory { get; set; }

	public string PackageType { get; set; } = "portable_swap";

	public string MinRequiredVersion { get; set; }

	public string LatestVersion { get; set; }

	public string DownloadUrl { get; set; }

	public string Changelog { get; set; }

	public string Sha256 { get; set; }

	public bool CheckSha256 { get; set; } = true;

	public bool SilentDownload { get; set; }

	public bool ModalDisplay { get; set; }
}
