using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Services.SoftwareCenter.Health;

public sealed class HealthList
{
	public const int Schema = 1;

	public const double MaxHiddenFraction = 0.25;

	public const int MaxBytes = 1048576;

	private static readonly JsonSerializerOptions Opt = new JsonSerializerOptions
	{
		WriteIndented = true
	};

	[JsonPropertyName("schema")]
	public int SchemaVersion { get; set; } = 1;

	[JsonPropertyName("generated_at")]
	public DateTime GeneratedUtc { get; set; }

	[JsonPropertyName("catalog_revision")]
	public long CatalogRevision { get; set; }

	[JsonPropertyName("hidden")]
	public List<HealthEntry> Hidden { get; set; } = new List<HealthEntry>();

	public static HealthList Parse(string json)
	{
		if (string.IsNullOrWhiteSpace(json) || json.Length > 1048576)
		{
			return null;
		}
		try
		{
			HealthList healthList = JsonSerializer.Deserialize<HealthList>(json);
			if (healthList == null || healthList.SchemaVersion != 1)
			{
				return null;
			}
			healthList.Hidden = (healthList.Hidden ?? new List<HealthEntry>()).Where((HealthEntry e) => e != null && ((e.WingetId ?? "").Length > 0 || (e.Slug ?? "").Length > 0)).ToList();
			foreach (HealthEntry item in healthList.Hidden)
			{
				HealthEntry current;
				HealthEntry healthEntry = (current = item);
				if (current.WingetId == null)
				{
					string text = (current.WingetId = "");
				}
				current = healthEntry;
				if (current.Slug == null)
				{
					string text = (current.Slug = "");
				}
				current = healthEntry;
				if (current.Version == null)
				{
					string text = (current.Version = "");
				}
				current = healthEntry;
				if (current.Reason == null)
				{
					string text = (current.Reason = "");
				}
				current = healthEntry;
				if (current.Note == null)
				{
					string text = (current.Note = "");
				}
			}
			return healthList;
		}
		catch (Exception)
		{
			return null;
		}
	}

	public string ToJson()
	{
		return JsonSerializer.Serialize(this, Opt);
	}
}
