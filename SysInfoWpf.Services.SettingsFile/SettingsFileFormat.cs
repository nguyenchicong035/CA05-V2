using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using SysInfoWpf.Services.Prefs;

namespace SysInfoWpf.Services.SettingsFile;

public static class SettingsFileFormat
{
	public const string FormatId = "qa98-settings";

	public const int FormatVersion = 1;

	public const string Extension = ".qa98settings";

	public const string SeedFileName = "CA05.qa98settings";

	public const long MaxBytes = 2097152L;

	private const long MaxLibraryBytes = 1572864L;

	private static readonly JsonSerializerOptions Pretty = new JsonSerializerOptions
	{
		WriteIndented = true,
		Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
	};

	private static readonly HashSet<string> RootFields = new HashSet<string>(StringComparer.Ordinal) { "format", "format_version", "app_version", "saved_utc", "device", "label", "groups", "integrity" };

	private static readonly HashSet<string> GroupFields = new HashSet<string>(StringComparer.Ordinal) { "prefs", "images", "library" };

	private static (string Vi, string En) B(string vi, string en)
	{
		return (Vi: vi, En: en);
	}

	public static string SuggestedFileName(DateTime local)
	{
		return "CA05-settings-" + local.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) + ".qa98settings";
	}

	public static string ImageOf(string slot)
	{
		string[] array = (slot ?? "").Split('|');
		if (array.Length <= 5)
		{
			return "";
		}
		return array[5];
	}

	public static SettingsFileModel Build(PrefsDoc doc, string device, string appVersion, string label, DateTime savedUtc, IDictionary<string, string> trayIcons = null, IDictionary<string, byte[]> images = null, IDictionary<string, string> library = null)
	{
		SettingsFileModel settingsFileModel = new SettingsFileModel
		{
			Device = (device ?? ""),
			AppVersion = (appVersion ?? ""),
			Label = (label ?? "").Trim(),
			SavedUtc = savedUtc
		};
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		SettingsKeyRule settingsKeyRule = default;
		foreach (KeyValuePair<string, PrefItem> item in doc.Items.OrderBy((KeyValuePair<string, PrefItem> k) => k.Key, StringComparer.Ordinal))
		{
			bool flag = item.Value.V == null;
			bool flag2;
			if (!flag)
			{
				settingsKeyRule = SettingsGroups.Rule(item.Key);
				if (settingsKeyRule != null)
				{
					SettingClass settingClass = settingsKeyRule.Class;
					if ((uint)settingClass <= 1u)
					{
						flag2 = true;
						goto IL_00cc;
					}
				}
				flag2 = false;
				goto IL_00cc;
			}
			goto IL_00d3;
			IL_00cc:
			flag = !flag2;
			goto IL_00d3;
			IL_00d3:
			if (!flag)
			{
				PrefDef prefDef = PrefCatalog.Find(item.Key);
				JsonNode jsonNode = item.Value.V.DeepClone();
				if (trayIcons != null && item.Key.StartsWith("tray.icon", StringComparison.Ordinal) && trayIcons.TryGetValue(item.Key, out var value) && ImageOf(value).Length > 0 && images != null && images.ContainsKey(ImageOf(value)) && prefDef.Accepts(JsonValue.Create(value)))
				{
					jsonNode = JsonValue.Create(value);
					hashSet.Add(ImageOf(value));
				}
				if (prefDef.Accepts(jsonNode))
				{
					Prefs(settingsFileModel, settingsKeyRule.Group)[item.Key] = jsonNode;
				}
			}
		}
		if (images != null)
		{
			foreach (string item2 in hashSet.OrderBy((string x) => x, StringComparer.Ordinal))
			{
				Section(settingsFileModel, "tray", "images")[item2] = Convert.ToBase64String(images[item2]);
			}
		}
		if (library != null)
		{
			long num = 0L;
			foreach (KeyValuePair<string, string> item3 in library.OrderBy((KeyValuePair<string, string> k) => k.Key, StringComparer.Ordinal))
			{
				num += Encoding.UTF8.GetByteCount(item3.Value ?? "");
				if (num > 1572864)
				{
					break;
				}
				try
				{
					if (JsonNode.Parse(item3.Value) is JsonObject value2)
					{
						Section(settingsFileModel, "newpc", "library")[item3.Key] = value2;
					}
				}
				catch (JsonException)
				{
				}
			}
		}
		settingsFileModel.Sha256 = Sha(Canonical(settingsFileModel.Groups));
		return settingsFileModel;
	}

	private static JsonObject Section(SettingsFileModel m, string group, string name)
	{
		JsonObject jsonObject = m.Groups[group] as JsonObject;
		if (jsonObject == null)
		{
			jsonObject = (JsonObject)(m.Groups[group] = new JsonObject());
		}
		JsonObject jsonObject2 = jsonObject[name] as JsonObject;
		if (jsonObject2 == null)
		{
			jsonObject2 = (JsonObject)(jsonObject[name] = new JsonObject());
		}
		return jsonObject2;
	}

	private static JsonObject Prefs(SettingsFileModel m, string group)
	{
		return Section(m, group, "prefs");
	}

	public static string Canonical(JsonNode n)
	{
		return Sort(n)?.ToJsonString() ?? "null";
		static JsonNode Sort(JsonNode x)
		{
			if (x is JsonObject source)
			{
				return new JsonObject(from p in source.OrderBy((KeyValuePair<string, JsonNode> p) => p.Key, StringComparer.Ordinal)
					select KeyValuePair.Create(p.Key, Sort(p.Value)));
			}
			if (!(x is JsonArray source2))
			{
				return x?.DeepClone();
			}
			return new JsonArray(source2.Select(Sort).ToArray());
		}
	}

	public static string Sha(string s)
	{
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();
	}

	public static string Serialize(SettingsFileModel m)
	{
		JsonObject jsonObject = (JsonObject)JsonNode.Parse(Canonical(m.Groups));
		JsonObject jsonObject2 = new JsonObject();
		foreach (KeyValuePair<string, JsonNode> item in jsonObject)
		{
			jsonObject2[item.Key] = Sha(Canonical(item.Value)).Substring(0, 16);
		}
		return new JsonObject
		{
			["format"] = "qa98-settings",
			["format_version"] = 1,
			["app_version"] = m.AppVersion ?? "",
			["saved_utc"] = m.SavedUtc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
			["device"] = m.Device ?? "",
			["label"] = m.Label ?? "",
			["groups"] = jsonObject,
			["integrity"] = new JsonObject
			{
				["sha256"] = Sha(Canonical(jsonObject)),
				["groups"] = jsonObject2
			}
		}.ToJsonString(Pretty);
	}

	private static SettingsFileOpen Reject((string Vi, string En) r, SettingsFileKind kind = SettingsFileKind.Unknown, SettingsOpenStatus st = SettingsOpenStatus.Rejected)
	{
		SettingsFileOpen settingsFileOpen = new SettingsFileOpen
		{
			Status = st,
			Kind = kind
		};
		(settingsFileOpen.ReasonVi, settingsFileOpen.ReasonEn) = r;
		return settingsFileOpen;
	}

	public static SettingsFileOpen Parse(string json)
	{
		if (json == null || (long)Encoding.UTF8.GetByteCount(json) > 2097152L)
		{
			return Reject(B("Tệp lớn hơn 2 MB, không phải hồ sơ cài đặt.", "The file is larger than 2 MB and is not a settings profile."));
		}
		JsonObject jsonObject;
		try
		{
			JsonDocumentOptions documentOptions = new JsonDocumentOptions
			{
				AllowTrailingCommas = true
			};
			jsonObject = JsonNode.Parse(json, null, documentOptions) as JsonObject;
		}
		catch (Exception)
		{
			return Reject(B("Tệp không phải JSON hợp lệ.", "The file is not valid JSON."));
		}
		if (jsonObject == null)
		{
			return Reject(B("Tệp không phải hồ sơ cài đặt của CA05.", "The file is not a CA05 settings profile."));
		}
		string text = Str(jsonObject, "format");
		if (text == "qa98-tray-design")
		{
			return Reject(B("Đây là tệp thiết kế khay. Mở ở Tools › Khay hệ thống.", "This is a tray design file. Open it in Tools › System Tray."), SettingsFileKind.TrayDesign);
		}
		if (text == null && jsonObject["format_version"] != null && (jsonObject["software"] != null || jsonObject["settings"] != null))
		{
			return Reject(B("Đây là hồ sơ bộ app. Mở ở Thiết lập máy mới.", "This is an app set profile. Open it in New PC Setup."), SettingsFileKind.AppProfile);
		}
		if (text == null && jsonObject["items"] is JsonObject && jsonObject["schema"] != null)
		{
			return Reject(B("Đây là tệp prefs.json. Đóng CA05 rồi chép nó vào %AppData%\\SysInfo, không mở ở đây.", "This is a prefs.json file. Close CA05 and copy it into %AppData%\\SysInfo instead of opening it here."), SettingsFileKind.RawPrefs);
		}
		if (text != "qa98-settings")
		{
			return Reject(B("Tệp không phải hồ sơ cài đặt của CA05.", "The file is not a CA05 settings profile."));
		}
		long num = ((jsonObject["format_version"] is JsonValue jsonValue && jsonValue.TryGetValue<long>(out var value)) ? value : 0);
		if (num > 1)
		{
			return Reject(B("Cần bản CA05 mới hơn để mở tệp này.", "A newer version of CA05 is needed to open this file."), SettingsFileKind.Settings, SettingsOpenStatus.NeedsNewerApp);
		}
		if (num < 1)
		{
			return Reject(B("Tệp thiếu số phiên bản định dạng hợp lệ.", "The file has no valid format version."), SettingsFileKind.Settings);
		}
		if (!(jsonObject["groups"] is JsonObject jsonObject2))
		{
			return Reject(B("Tệp thiếu phần cài đặt.", "The file has no settings section."), SettingsFileKind.Settings);
		}
		SettingsFileModel m = new SettingsFileModel
		{
			AppVersion = (Str(jsonObject, "app_version") ?? ""),
			Device = (Str(jsonObject, "device") ?? ""),
			Label = (Str(jsonObject, "label") ?? ""),
			SavedUtc = (DateTime.TryParse(Str(jsonObject, "saved_utc"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var result) ? result : DateTime.MinValue)
		};
		foreach (KeyValuePair<string, JsonNode> item in jsonObject2)
		{
			if (SettingsGroups.Group(item.Key) == null || !(item.Value is JsonObject jsonObject3))
			{
				continue;
			}
			JsonObject jsonObject4 = new JsonObject();
			foreach (KeyValuePair<string, JsonNode> item2 in jsonObject3)
			{
				if (GroupFields.Contains(item2.Key) && item2.Value is JsonObject jsonObject5)
				{
					jsonObject4[item2.Key] = jsonObject5.DeepClone();
				}
			}
			m.Groups[item.Key] = jsonObject4;
		}
		string text2 = Sha(Canonical(jsonObject2));
		m.Sha256 = text2;
		JsonObject jsonObject6 = jsonObject["integrity"] as JsonObject;
		if (!string.Equals(Str(jsonObject6, "sha256"), text2, StringComparison.OrdinalIgnoreCase))
		{
			JsonObject o = jsonObject6?["groups"] as JsonObject;
			foreach (KeyValuePair<string, JsonNode> item3 in jsonObject2)
			{
				if (!string.Equals(Str(o, item3.Key), Sha(Canonical(item3.Value)).Substring(0, 16), StringComparison.OrdinalIgnoreCase))
				{
					m.BadGroups.Add(item3.Key);
				}
			}
			if (jsonObject2.Count == 0 || jsonObject2.All((KeyValuePair<string, JsonNode> g) => m.BadGroups.Contains(g.Key)))
			{
				return Reject(B("Tệp bị hỏng (mã kiểm không khớp).", "The file is damaged (checksum mismatch)."), SettingsFileKind.Settings);
			}
		}
		return new SettingsFileOpen
		{
			Status = SettingsOpenStatus.Ok,
			Kind = SettingsFileKind.Settings,
			Model = m
		};
	}

	private static string Str(JsonObject o, string k)
	{
		if (!(o?[k] is JsonValue jsonValue) || !jsonValue.TryGetValue<string>(out string value))
		{
			return null;
		}
		return value;
	}

	public static IEnumerable<string> UnknownFields(string json)
	{
		JsonObject root = JsonNode.Parse(json) as JsonObject;
		foreach (KeyValuePair<string, JsonNode> item in root)
		{
			if (!RootFields.Contains(item.Key))
			{
				yield return item.Key;
			}
		}
		if (!(root["groups"] is JsonObject jsonObject))
		{
			yield break;
		}
		foreach (KeyValuePair<string, JsonNode> g in jsonObject)
		{
			if (!(g.Value is JsonObject jsonObject2))
			{
				continue;
			}
			foreach (KeyValuePair<string, JsonNode> item2 in jsonObject2)
			{
				if (!GroupFields.Contains(item2.Key))
				{
					yield return g.Key + "." + item2.Key;
				}
			}
		}
	}
}
