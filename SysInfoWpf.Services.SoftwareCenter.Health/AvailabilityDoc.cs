using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Services.SoftwareCenter.Health;

public sealed class AvailabilityDoc
{
	[JsonPropertyName("typ")]
	public string Typ { get; set; } = "software_availability";

	[JsonPropertyName("schema")]
	public int Schema { get; set; } = 1;

	[JsonPropertyName("catalog_revision")]
	public long CatalogRevision { get; set; }

	[JsonPropertyName("catalog_sha256")]
	public string CatalogSha256 { get; set; } = "";

	[JsonPropertyName("sequence")]
	public long Sequence { get; set; }

	[JsonPropertyName("generated_at")]
	public long GeneratedAt { get; set; }

	[JsonPropertyName("expires_at")]
	public long ExpiresAt { get; set; }

	[JsonPropertyName("hidden")]
	public List<AvailabilityEntry> Hidden { get; set; } = new List<AvailabilityEntry>();

	public string ToPayloadJson()
	{
		return JsonSerializer.Serialize(this);
	}
}
