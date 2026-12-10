using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class SearchQueryService
{
	private sealed class Saved
	{
		public string Etag { get; set; } = "";

		public string Json { get; set; } = "";
	}

	public const string Display = "Display";

	public const string Cpu = "CPU";

	public const string Gpu = "GPU";

	public const string Ram = "RAM";

	public const string Storage = "Storage";

	public const string Battery = "Battery";

	public static readonly IReadOnlyDictionary<string, string> Defaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["Display/brightness"] = "Nits",
		["Display/panel_type"] = "Panel Type",
		["Display/contrast"] = "Contrast Ratio",
		["Display/gamut"] = "Color Gamut",
		["Display/refresh_hz"] = "Hz",
		["CPU/default"] = "specs ark TDP GHz",
		["GPU/default"] = "specs TGP VRAM techpowerup",
		["RAM/default"] = "specs SODIMM MHz DDR",
		["Storage/default"] = "specs read write speed TBW NVMe",
		["Storage/sata"] = "specs read write speed TBW SATA",
		["Storage/form_factor"] = "specs form factor M.2 2280 2242 2230 2.5\"",
		["Battery/default"] = "battery specs Wh mAh"
	};

	private const string StateFile = "search_rules.json";

	private static readonly ConcurrentDictionary<string, string> Server = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	private static volatile bool _loaded;

	private static readonly object LoadLock = new object();

	public static readonly IReadOnlyList<string> PanelFieldIds = new string[9] { "name", "monitor_id", "descriptor", "monitor_type", "panel_code", "oem_part", "vendor", "size_inch", "resolution" };

	public static readonly IReadOnlyList<string> DefaultPanelKeyFields = new string[3] { "name", "monitor_id", "descriptor" };

	public const int MaxPanelKeyFields = 6;

	public static readonly IReadOnlyList<string> LockedPanelKeyFields = new string[4] { "name", "monitor_id", "descriptor", "monitor_type" };

	public static string Etag { get; private set; } = "";

	public static IReadOnlyList<string> PanelKeyFields => LockedPanelKeyFields;

	public static string Suffix(string category, string attribute = "default")
	{
		EnsureLoaded();
		string key = category + "/" + (string.IsNullOrEmpty(attribute) ? "default" : attribute);
		if (Server.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value))
		{
			return value.Trim();
		}
		if (!Defaults.TryGetValue(key, out var value2))
		{
			return "";
		}
		return value2;
	}

	public static string Query(string subject, string category, string attribute = "default")
	{
		string text = Collapse(subject);
		if (text.Length == 0)
		{
			return "";
		}
		string text2 = Suffix(category, attribute);
		if (text2.Length != 0)
		{
			return text + " " + text2;
		}
		return text;
	}

	public static string Url(string subject, string category, string attribute = "default", bool clean = true)
	{
		return SpecSearch.Url(Query(subject, category, attribute), clean);
	}

	public static string PanelBase(string monitorName, string monitorId, string descriptor)
	{
		List<string> list = new List<string>(3);
		string[] array = new string[3] { monitorName, monitorId, descriptor };
		for (int i = 0; i < array.Length; i++)
		{
			string text = Collapse(array[i]);
			if (text.Length != 0 && !text.StartsWith("N/A", StringComparison.OrdinalIgnoreCase))
			{
				list.Add(text);
			}
		}
		string text2 = string.Join(" ", list);
		if (text2.Length <= 255)
		{
			return text2;
		}
		return text2.Substring(0, 255);
	}

	public static string PanelFieldLabel(string id)
	{
		return id switch
		{
			"name" => "Tên màn hình", 
			"monitor_id" => "Mã định danh màn hình", 
			"descriptor" => "Mã mô tả nhà sản xuất", 
			"monitor_type" => "Loại màn hình", 
			"panel_code" => "Mã tấm nền", 
			"oem_part" => "Mã linh kiện OEM", 
			"vendor" => "Nhà sản xuất", 
			"size_inch" => "Kích thước", 
			"resolution" => "Độ phân giải tối đa", 
			_ => id ?? "", 
		};
	}

	public static IReadOnlyList<string> CleanKeyFields(IEnumerable<string> ids)
	{
		HashSet<string> hashSet = new HashSet<string>(PanelFieldIds, StringComparer.Ordinal);
		List<string> list = new List<string>();
		foreach (string item in ids ?? Array.Empty<string>())
		{
			string text = (item ?? "").Trim().ToLowerInvariant();
			if (text.Length != 0 && hashSet.Contains(text) && !list.Contains(text))
			{
				list.Add(text);
				if (list.Count >= 6)
				{
					break;
				}
			}
		}
		if (list.Count <= 0)
		{
			return DefaultPanelKeyFields;
		}
		return list;
	}

	public static string PanelKeyLabel(IReadOnlyList<string> keys = null)
	{
		IReadOnlyList<string> readOnlyList = keys ?? PanelKeyFields;
		StringBuilder stringBuilder = new StringBuilder();
		foreach (string item in readOnlyList)
		{
			if (stringBuilder.Length > 0)
			{
				stringBuilder.Append(' ');
			}
			stringBuilder.Append('{').Append(PanelFieldLabel(item)).Append('}');
		}
		return stringBuilder.ToString();
	}

	public static string PanelBase(IReadOnlyDictionary<string, string> fields, IReadOnlyList<string> keys = null)
	{
		if (fields == null)
		{
			return "";
		}
		List<string> list = new List<string>();
		foreach (string item in keys ?? PanelKeyFields)
		{
			string text = (fields.TryGetValue(item, out var value) ? Collapse(value) : "");
			if (text.Length != 0 && !text.StartsWith("N/A", StringComparison.OrdinalIgnoreCase))
			{
				list.Add(text);
			}
		}
		string text2 = Collapse(string.Join(" ", list));
		if (text2.Length <= 255)
		{
			return text2;
		}
		return text2.Substring(0, 255);
	}

	public static string PanelFieldsJson(IReadOnlyDictionary<string, string> fields)
	{
		if (fields == null)
		{
			return "";
		}
		SortedDictionary<string, string> sortedDictionary = new SortedDictionary<string, string>(StringComparer.Ordinal);
		foreach (string panelFieldId in PanelFieldIds)
		{
			string text = (fields.TryGetValue(panelFieldId, out var value) ? Collapse(value) : "");
			if (text.Length != 0 && !text.StartsWith("N/A", StringComparison.OrdinalIgnoreCase))
			{
				sortedDictionary[panelFieldId] = ((text.Length > 120) ? text.Substring(0, 120) : text);
			}
		}
		if (sortedDictionary.Count != 0)
		{
			return JsonSerializer.Serialize(sortedDictionary, new JsonSerializerOptions
			{
				Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
			});
		}
		return "";
	}

	public static string Collapse(string s)
	{
		return Regex.Replace(Regex.Replace(s ?? "", "[\\x00-\\x1F\\x7F]", " "), "\\s+", " ").Trim();
	}

	public static int Apply(string json, string etag, bool persist = true)
	{
		Dictionary<string, string> dictionary = Parse(json);
		if (dictionary == null)
		{
			return -1;
		}
		lock (LoadLock)
		{
			Server.Clear();
			foreach (KeyValuePair<string, string> item in dictionary)
			{
				Server[item.Key] = item.Value;
			}
			Etag = etag ?? "";
			_loaded = true;
		}
		if (persist)
		{
			try
			{
				HwDbCache.WriteState("search_rules.json", JsonSerializer.Serialize(new Saved
				{
					Etag = Etag,
					Json = json
				}));
			}
			catch (Exception ex)
			{
				Diag.Silent("SearchRules.Save", ex);
			}
		}
		return dictionary.Count;
	}

	public static Dictionary<string, string> Parse(string json)
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json ?? "");
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.ValueKind != JsonValueKind.Object || !rootElement.TryGetProperty("rules", out var value) || value.ValueKind != JsonValueKind.Array)
			{
				return null;
			}
			Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (JsonElement item in value.EnumerateArray())
			{
				if (item.ValueKind == JsonValueKind.Object)
				{
					string text = Str(item, "category");
					string text2 = Str(item, "attribute_key");
					string text3 = Collapse(Str(item, "suffix"));
					if (text.Length != 0 && text2.Length != 0 && text3.Length != 0 && text3.Length <= 255 && Regex.IsMatch(text2, "^[a-z0-9_]{2,40}$"))
					{
						dictionary[text + "/" + text2] = text3;
					}
				}
			}
			return dictionary;
		}
		catch (JsonException)
		{
			return null;
		}
	}

	public static void ResetForTests()
	{
		lock (LoadLock)
		{
			Server.Clear();
			Etag = "";
			_loaded = true;
		}
	}

	private static void EnsureLoaded()
	{
		if (_loaded)
		{
			return;
		}
		lock (LoadLock)
		{
			if (_loaded)
			{
				return;
			}
			try
			{
				string text = HwDbCache.ReadState("search_rules.json");
				if (string.IsNullOrEmpty(text))
				{
					return;
				}
				Saved saved = JsonSerializer.Deserialize<Saved>(text);
				Dictionary<string, string> dictionary = ((saved != null) ? Parse(saved.Json) : null);
				if (dictionary == null)
				{
					return;
				}
				foreach (KeyValuePair<string, string> item in dictionary)
				{
					Server[item.Key] = item.Value;
				}
				Etag = saved.Etag ?? "";
			}
			catch (Exception ex)
			{
				Diag.Silent("SearchRules.Load", ex);
			}
			finally
			{
				_loaded = true;
			}
		}
	}

	private static string Str(JsonElement o, string name)
	{
		if (!o.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return "";
		}
		return value.GetString() ?? "";
	}
}
