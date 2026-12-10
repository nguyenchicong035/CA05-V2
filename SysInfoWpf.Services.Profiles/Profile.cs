using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Services.Profiles;

public sealed class Profile
{
	public const int CurrentFormat = 1;

	public const string Latest = "latest";

	public static readonly (string Vi, string En) OfficeLicense = Bi("CA05 không cung cấp giấy phép và không kích hoạt Office", "CA05 does not provide a license and does not activate Office");

	[JsonPropertyName("format_version")]
	public int FormatVersion { get; set; } = 1;

	[JsonPropertyName("name")]
	public string Name { get; set; } = "";

	[JsonPropertyName("description")]
	public string Description { get; set; } = "";

	[JsonPropertyName("created_utc")]
	public DateTime CreatedUtc { get; set; }

	[JsonPropertyName("creator")]
	public string Creator { get; set; } = "";

	[JsonPropertyName("software")]
	public List<ProfileSoftware> Software { get; set; } = new List<ProfileSoftware>();

	[JsonPropertyName("office")]
	public ProfileOffice Office { get; set; }

	[JsonPropertyName("settings")]
	public List<ProfileSetting> Settings { get; set; } = new List<ProfileSetting>();

	[JsonPropertyName("session")]
	public ProfileSession Session { get; set; } = new ProfileSession();

	[JsonPropertyName("advanced")]
	public ProfileAdvanced Advanced { get; set; }

	[JsonPropertyName("notes")]
	public List<string> Notes { get; set; } = new List<string>();

	[JsonPropertyName("browser_extensions")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<ProfileBrowserExt> BrowserExtensions { get; set; }

	[JsonPropertyName("newpc_options")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public ProfileNewPcOptions NewPcOptions { get; set; }

	[JsonPropertyName("integrity")]
	public ProfileIntegrity Integrity { get; set; }

	private static (string Vi, string En) Bi(string vi, string en)
	{
		return (Vi: vi, En: en);
	}
}
