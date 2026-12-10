namespace SysInfoWpf.Services;

public sealed class RemoteAppInfo
{
	public bool NameProvided { get; set; }

	public string Name { get; set; }

	public bool WebsiteProvided { get; set; }

	public string WebsiteUrl { get; set; }

	public bool CommunityProvided { get; set; }

	public string CommunityUrl { get; set; }
}
