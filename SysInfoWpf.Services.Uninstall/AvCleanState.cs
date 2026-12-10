using System;
using System.Collections.Generic;
using System.Text.Json;

namespace SysInfoWpf.Services.Uninstall;

internal sealed class AvCleanState
{
	public string Slug { get; set; } = "";

	public string Name { get; set; } = "";

	public string Publisher { get; set; } = "";

	public string KeyName { get; set; } = "";

	public string KeyRoot { get; set; } = "";

	public List<string> Dirs { get; set; } = new List<string>();

	public List<string> Services { get; set; } = new List<string>();

	public AvStage Stage { get; set; }

	public DateTime BootUtc { get; set; }

	public DateTime SavedUtc { get; set; }

	public string ToolPath { get; set; } = "";

	public bool ToolOk { get; set; }

	public string ToJson()
	{
		return JsonSerializer.Serialize(this, new JsonSerializerOptions
		{
			WriteIndented = true
		});
	}

	public static AvCleanState FromJson(string s)
	{
		try
		{
			return JsonSerializer.Deserialize<AvCleanState>(s ?? "");
		}
		catch (JsonException)
		{
			return null;
		}
	}
}
