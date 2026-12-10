using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using SysInfoWpf.Services.Prefs;
using SysInfoWpf.Services.Profiles;

namespace SysInfoWpf.Services.SettingsFile;

public static class NewPcProfileFile
{
	public static string SuggestedFileName(DateTime local)
	{
		return "CA05-maymoi-" + local.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) + ".qa98settings";
	}

	public static SettingsFileModel Build(Profile p, PrefsDoc snap, string device, string appVersion, DateTime nowUtc)
	{
		if (p == null)
		{
			throw new ArgumentNullException("p");
		}
		PrefsDoc prefsDoc = new PrefsDoc();
		if (snap != null)
		{
			foreach (KeyValuePair<string, PrefItem> item in snap.Items)
			{
				if (item.Value?.V != null && !item.Key.StartsWith("profiles.", StringComparison.Ordinal))
				{
					SettingsKeyRule settingsKeyRule = SettingsGroups.Rule(item.Key);
					if (settingsKeyRule != null && settingsKeyRule.Class == SettingClass.A && settingsKeyRule.Group == "newpc")
					{
						prefsDoc.Items[item.Key] = item.Value.Clone();
					}
				}
			}
		}
		if (p.Integrity == null)
		{
			ProfileFormat.Seal(p);
		}
		Dictionary<string, string> library = new Dictionary<string, string>(StringComparer.Ordinal) { [ProfileSync.FileNameFor(p.Name)] = ProfileFormat.Serialize(p) };
		return SettingsFileFormat.Build(prefsDoc, device, appVersion, p.Name, nowUtc, null, null, library);
	}

	public static List<Profile> ProfilesIn(SettingsFileModel m)
	{
		List<Profile> list = new List<Profile>();
		if (m == null || m.BadGroups.Contains("newpc") || !(m.Groups["newpc"] is JsonObject jsonObject))
		{
			return list;
		}
		HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
		if (jsonObject["library"] is JsonObject source)
		{
			foreach (KeyValuePair<string, JsonNode> item in source.OrderBy((KeyValuePair<string, JsonNode> k) => k.Key, StringComparer.Ordinal))
			{
				Take(item.Value);
			}
		}
		if (jsonObject["prefs"] is JsonObject source2)
		{
			foreach (KeyValuePair<string, JsonNode> item2 in source2.Where((KeyValuePair<string, JsonNode> k) => k.Key.StartsWith("profiles.", StringComparison.Ordinal)).OrderBy((KeyValuePair<string, JsonNode> k) => k.Key, StringComparer.Ordinal))
			{
				Take(item2.Value);
			}
		}
		return list;
		void Take(JsonNode n)
		{
			if (n is JsonObject jsonObject2)
			{
				ProfileOpenResult profileOpenResult;
				try
				{
					profileOpenResult = ProfileFormat.Parse(jsonObject2.ToJsonString());
				}
				catch (Exception)
				{
					return;
				}
				if (profileOpenResult?.Profile != null && profileOpenResult.CanRun && seen.Add(ProfileSync.KeyFor(profileOpenResult.Profile.Name)))
				{
					list.Add(profileOpenResult.Profile);
				}
			}
		}
	}

	public static Profile Pick(SettingsFileModel m)
	{
		List<Profile> source = ProfilesIn(m);
		return source.FirstOrDefault((Profile p) => string.Equals(p.Name, m?.Label, StringComparison.Ordinal)) ?? source.OrderByDescending((Profile p) => p.CreatedUtc).FirstOrDefault();
	}
}
