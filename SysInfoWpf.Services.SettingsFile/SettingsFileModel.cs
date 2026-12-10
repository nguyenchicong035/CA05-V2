using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace SysInfoWpf.Services.SettingsFile;

public sealed class SettingsFileModel
{
	public string AppVersion = "";

	public DateTime SavedUtc;

	public string Device = "";

	public string Label = "";

	public JsonObject Groups = new JsonObject();

	public HashSet<string> BadGroups = new HashSet<string>(StringComparer.Ordinal);

	public string Sha256 = "";

	public JsonObject PrefsOf(string group)
	{
		return Groups[group]?["prefs"] as JsonObject;
	}
}
