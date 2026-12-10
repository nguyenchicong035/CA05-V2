using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SysInfoWpf.Services.BrowserExt;

public static class BrowserExtTarget
{
	public const string HubBothKey = "both.v2";

	public static BrowserKind? FromProgId(string progId)
	{
		string text = (progId ?? "").Trim();
		if (text.StartsWith("ChromeHTML", StringComparison.OrdinalIgnoreCase))
		{
			return BrowserKind.Chrome;
		}
		if (text.StartsWith("MSEdgeHTM", StringComparison.OrdinalIgnoreCase))
		{
			return BrowserKind.Edge;
		}
		return null;
	}

	public static ExtTarget Default(string progId, IEnumerable<BrowserKind> present)
	{
		List<BrowserKind> list = (present ?? Enumerable.Empty<BrowserKind>()).ToList();
		BrowserKind? browserKind = FromProgId(progId);
		if (browserKind.HasValue)
		{
			BrowserKind valueOrDefault = browserKind.GetValueOrDefault();
			if (list.Contains(valueOrDefault))
			{
				return Of(valueOrDefault);
			}
		}
		if (list.Contains(BrowserKind.Chrome))
		{
			return ExtTarget.Chrome;
		}
		if (list.Contains(BrowserKind.Edge))
		{
			return ExtTarget.Edge;
		}
		return ExtTarget.Chrome;
	}

	public static ExtTarget Of(BrowserKind b)
	{
		if (b != BrowserKind.Chrome)
		{
			return ExtTarget.Edge;
		}
		return ExtTarget.Chrome;
	}

	public static List<ExtTarget> Choices(IEnumerable<BrowserKind> present)
	{
		List<BrowserKind> list = (present ?? Enumerable.Empty<BrowserKind>()).Distinct().ToList();
		List<ExtTarget> list2 = new List<ExtTarget>();
		if (list.Contains(BrowserKind.Chrome))
		{
			list2.Add(ExtTarget.Chrome);
		}
		if (list.Contains(BrowserKind.Edge))
		{
			list2.Add(ExtTarget.Edge);
		}
		if (list2.Count == 2)
		{
			list2.Add(ExtTarget.Both);
		}
		return list2;
	}

	public static ExtTarget Normalize(ExtTarget? saved, string progId, IEnumerable<BrowserKind> present)
	{
		List<ExtTarget> list = Choices(present);
		if (saved.HasValue)
		{
			ExtTarget valueOrDefault = saved.GetValueOrDefault();
			if (list.Contains(valueOrDefault))
			{
				return valueOrDefault;
			}
		}
		return Default(progId, present);
	}

	public static IEnumerable<BrowserKind> BrowsersOf(ExtTarget t)
	{
		if (t == ExtTarget.Both)
		{
			return new BrowserKind[2]
			{
				BrowserKind.Chrome,
				BrowserKind.Edge
			};
		}
		return new BrowserKind[1] { (t != ExtTarget.Chrome) ? BrowserKind.Edge : BrowserKind.Chrome };
	}

	public static List<BrowserKind> Targets(BrowserExtension e, ExtTarget t)
	{
		if (e == null)
		{
			return new List<BrowserKind>();
		}
		List<BrowserKind> list = new BrowserKind[2]
		{
			BrowserKind.Chrome,
			BrowserKind.Edge
		}.Where(e.Supports).ToList();
		if (list.Count <= 1)
		{
			return list;
		}
		return BrowsersOf(t).Where(list.Contains).ToList();
	}

	public static BrowserKind? OnlyFor(BrowserExtension e)
	{
		if (e == null)
		{
			return null;
		}
		bool flag = e.Supports(BrowserKind.Chrome);
		bool flag2 = e.Supports(BrowserKind.Edge);
		if (!flag || flag2)
		{
			if (!flag2 || flag)
			{
				return null;
			}
			return BrowserKind.Edge;
		}
		return BrowserKind.Chrome;
	}

	public static string ToKey(ExtTarget t)
	{
		return t switch
		{
			ExtTarget.Edge => "edge", 
			ExtTarget.Both => "both", 
			_ => "chrome", 
		};
	}

	public static ExtTarget? Parse(string s)
	{
		return (s ?? "").Trim().ToLowerInvariant() switch
		{
			"chrome" => (ExtTarget?)ExtTarget.Chrome, 
			"edge" => ExtTarget.Edge, 
			"both" => ExtTarget.Both, 
			_ => null, 
		};
	}

	public static string HubKey(ExtTarget t)
	{
		if (t != ExtTarget.Both)
		{
			return ToKey(t);
		}
		return "both.v2";
	}

	public static ExtTarget HubDefault(IEnumerable<BrowserKind> present)
	{
		List<BrowserKind> list = (present ?? Enumerable.Empty<BrowserKind>()).ToList();
		if (!list.Contains(BrowserKind.Chrome) && list.Contains(BrowserKind.Edge))
		{
			return ExtTarget.Edge;
		}
		return ExtTarget.Chrome;
	}

	public static (ExtTarget Target, bool Rewrite) HubInitial(string saved, IEnumerable<BrowserKind> present)
	{
		List<BrowserKind> present2 = (present ?? Enumerable.Empty<BrowserKind>()).ToList();
		string text = (saved ?? "").Trim().ToLowerInvariant();
		bool flag = text == "both";
		ExtTarget? extTarget;
		if (text == "both.v2")
		{
			extTarget = ExtTarget.Both;
		}
		else
		{
			extTarget = (flag ? ((ExtTarget?)null) : Parse(text));
		}
		ExtTarget item;
		if (extTarget.HasValue)
		{
			ExtTarget valueOrDefault = extTarget.GetValueOrDefault();
			if (Choices(present2).Contains(valueOrDefault))
			{
				item = valueOrDefault;
				goto IL_0087;
			}
		}
		item = HubDefault(present2);
		goto IL_0087;
		IL_0087:
		return (Target: item, Rewrite: flag);
	}

	public static ExtEnableState ReadEnableState(string prefsJson, string extId)
	{
		if (string.IsNullOrEmpty(prefsJson) || !BrowserExtensionParser.IsExtensionId(extId))
		{
			return ExtEnableState.Unknown;
		}
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(prefsJson, new JsonDocumentOptions
			{
				MaxDepth = 64
			});
			return FromSettings(jsonDocument.RootElement, extId);
		}
		catch (JsonException)
		{
			return ExtEnableState.Unknown;
		}
	}

	private static ExtEnableState FromSettings(JsonElement root, string extId)
	{
		if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("extensions", out var value) || value.ValueKind != JsonValueKind.Object || !value.TryGetProperty("settings", out var value2) || value2.ValueKind != JsonValueKind.Object || !value2.TryGetProperty(extId, out var value3) || value3.ValueKind != JsonValueKind.Object)
		{
			return ExtEnableState.Unknown;
		}
		if (value3.TryGetProperty("disable_reasons", out var value4))
		{
			if (value4.ValueKind == JsonValueKind.Number && value4.TryGetInt64(out var value5))
			{
				if (value5 == 0L)
				{
					return ExtEnableState.Enabled;
				}
				return ExtEnableState.Disabled;
			}
			if (value4.ValueKind == JsonValueKind.Array)
			{
				if (value4.GetArrayLength() <= 0)
				{
					return ExtEnableState.Enabled;
				}
				return ExtEnableState.Disabled;
			}
		}
		if (value3.TryGetProperty("state", out var value6) && value6.ValueKind == JsonValueKind.Number && value6.TryGetInt32(out var value7))
		{
			if (value7 != 0)
			{
				return ExtEnableState.Enabled;
			}
			return ExtEnableState.Disabled;
		}
		return ExtEnableState.Enabled;
	}

	public static ExtEnableState Combine(ExtEnableState secure, ExtEnableState plain)
	{
		if (secure == ExtEnableState.Unknown)
		{
			return plain;
		}
		return secure;
	}

	public static ExtEnableState Merge(IEnumerable<ExtEnableState> perProfile)
	{
		List<ExtEnableState> list = (perProfile ?? Enumerable.Empty<ExtEnableState>()).ToList();
		if (!list.Contains(ExtEnableState.Enabled))
		{
			if (!list.Contains(ExtEnableState.Disabled))
			{
				return ExtEnableState.Unknown;
			}
			return ExtEnableState.Disabled;
		}
		return ExtEnableState.Enabled;
	}

	public static Dictionary<string, ExtEnableState> ScanEnableStates(string userDataDir, IEnumerable<string> ids)
	{
		List<string> list = (ids ?? Enumerable.Empty<string>()).Where(BrowserExtensionParser.IsExtensionId).Distinct().ToList();
		Dictionary<string, List<ExtEnableState>> dictionary = list.ToDictionary((string i) => i, (string _) => new List<ExtEnableState>(), StringComparer.Ordinal);
		foreach (string item in BrowserProfileScan.Profiles(userDataDir))
		{
			string path = Path.Combine(userDataDir, item);
			string s = ReadText(Path.Combine(path, "Secure Preferences"));
			string s2 = ReadText(Path.Combine(path, "Preferences"));
			JsonDocument jsonDocument = ParseJson(s);
			JsonDocument jsonDocument2 = ParseJson(s2);
			try
			{
				foreach (string item2 in list)
				{
					dictionary[item2].Add(Combine((jsonDocument != null) ? FromSettings(jsonDocument.RootElement, item2) : ExtEnableState.Unknown, (jsonDocument2 != null) ? FromSettings(jsonDocument2.RootElement, item2) : ExtEnableState.Unknown));
				}
			}
			finally
			{
				jsonDocument?.Dispose();
				jsonDocument2?.Dispose();
			}
		}
		return dictionary.ToDictionary((KeyValuePair<string, List<ExtEnableState>> kv) => kv.Key, (KeyValuePair<string, List<ExtEnableState>> kv) => Merge(kv.Value), StringComparer.Ordinal);
	}

	private static JsonDocument ParseJson(string s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return null;
		}
		try
		{
			return JsonDocument.Parse(s, new JsonDocumentOptions
			{
				MaxDepth = 64
			});
		}
		catch (JsonException)
		{
			return null;
		}
	}

	private static string ReadText(string path)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(path);
			if (!fileInfo.Exists || fileInfo.Length > 33554432)
			{
				return null;
			}
			using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			using StreamReader streamReader = new StreamReader(stream);
			return streamReader.ReadToEnd();
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
			return null;
		}
	}
}
