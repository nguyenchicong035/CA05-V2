using System;

namespace SysInfoWpf.Services;

public sealed class RemoteAdConfig
{
	public bool IsActive { get; set; }

	public int CampaignId { get; set; }

	public string Badge { get; set; }

	public string Title { get; set; }

	public string Subtitle { get; set; }

	public string TargetUrl { get; set; }

	public string ImageUrl { get; set; }

	public bool IsDefault { get; set; }

	public bool Offline { get; set; }

	public string AdType { get; set; } = "native";

	public string HtmlCode { get; set; }

	public string Revision { get; set; }

	public bool IsHtml => string.Equals(AdType, "html", StringComparison.OrdinalIgnoreCase);

	public int MinViewSec { get; set; } = 2;
}
