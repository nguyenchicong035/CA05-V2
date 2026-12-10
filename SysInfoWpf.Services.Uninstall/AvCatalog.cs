using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using SysInfoWpf.Services.SoftwareCenter;

namespace SysInfoWpf.Services.Uninstall;

internal static class AvCatalog
{
	private static readonly Regex SlugRe = new Regex("^[a-z0-9][a-z0-9._-]{0,63}$", RegexOptions.CultureInvariant);

	private static readonly Regex ShaRe = new Regex("^[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant);

	public static List<AvTool> Parse(string json)
	{
		List<AvTool> list = new List<AvTool>();
		if (string.IsNullOrWhiteSpace(json))
		{
			return list;
		}
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json, new JsonDocumentOptions
			{
				MaxDepth = 32
			});
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.ValueKind != JsonValueKind.Object)
			{
				return list;
			}
			JsonElement jsonElement = ((rootElement.TryGetProperty("catalog", out var value) && value.ValueKind == JsonValueKind.Object) ? value : rootElement);
			foreach (JsonElement item in new JsonElement[2] { jsonElement, rootElement }.Distinct())
			{
				if (!item.TryGetProperty("deep_uninstall_tools", out var value2) || value2.ValueKind != JsonValueKind.Array)
				{
					continue;
				}
				foreach (JsonElement item2 in value2.EnumerateArray())
				{
					AvTool t = One(item2, null);
					if (t != null && !list.Any((AvTool x) => x.Slug == t.Slug))
					{
						list.Add(t);
					}
				}
			}
			if (jsonElement.TryGetProperty("packages", out var value3) && value3.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item3 in value3.EnumerateArray())
				{
					if (item3.ValueKind == JsonValueKind.Object && item3.TryGetProperty("deep_uninstall", out var value4) && value4.ValueKind == JsonValueKind.Object)
					{
						AvTool t2 = One(value4, item3);
						if (t2 != null && !list.Any((AvTool x) => x.Slug == t2.Slug))
						{
							list.Add(t2);
						}
					}
				}
			}
		}
		catch (JsonException)
		{
		}
		return list;
	}

	private static string S(JsonElement e, string n)
	{
		if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(n, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return "";
		}
		return (value.GetString() ?? "").Trim();
	}

	private static bool B(JsonElement e, string n)
	{
		if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(n, out var value))
		{
			return value.ValueKind == JsonValueKind.True;
		}
		return false;
	}

	private static AvTool One(JsonElement e, JsonElement? pkg)
	{
		if (e.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		JsonElement p = pkg.GetValueOrDefault();
		AvTool avTool = new AvTool
		{
			Slug = Pick("slug"),
			NameVi = Pick("name_vi"),
			NameEn = Pick("name_en"),
			Publisher = Pick("publisher"),
			ToolUrl = S(e, "tool_url"),
			Sha256 = S(e, "sha256").ToLowerInvariant(),
			Signer = S(e, "signer"),
			SelfProtect = B(e, "self_protect"),
			NeedsReboot = B(e, "needs_reboot"),
			HintVi = S(e, "self_protect_hint_vi"),
			HintEn = S(e, "self_protect_hint_en"),
			StepsVi = S(e, "steps_vi"),
			StepsEn = S(e, "steps_en")
		};
		if (e.TryGetProperty("size", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var value2))
		{
			avTool.Size = value2;
		}
		if (e.TryGetProperty("match", out var value3) && value3.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value3.EnumerateArray())
			{
				if (item.ValueKind == JsonValueKind.String && (item.GetString() ?? "").Trim().Length >= 3)
				{
					avTool.Match.Add(item.GetString().Trim());
				}
			}
		}
		if (avTool.Match.Count == 0)
		{
			avTool.Match.AddRange(new string[2] { avTool.NameEn, avTool.NameVi }.Where((string x) => x.Length >= 3).Distinct(StringComparer.OrdinalIgnoreCase));
		}
		AvTool avTool2 = avTool;
		avTool2.Mode = S(e, "mode").ToLowerInvariant() switch
		{
			"gui" => AvToolMode.Gui, 
			"silent" => AvToolMode.Silent, 
			"captcha" => AvToolMode.Captcha, 
			"safemode" => AvToolMode.SafeMode, 
			_ => (AvToolMode)(-1), 
		};
		string text = S(e, "args");
		avTool.Args = ((text.Length == 0) ? new List<string>() : SoftwareCatalogParser.ParseSilentArgs(text));
		bool flag = text.Length > 0 && avTool.Args.Count == 0;
		if (((!SlugRe.IsMatch(avTool.Slug) || !Enum.IsDefined(avTool.Mode)) | flag) || avTool.Match.Count == 0)
		{
			return null;
		}
		if (!ShaRe.IsMatch(avTool.Sha256) || !avTool.ToolUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || !Uri.TryCreate(avTool.ToolUrl, UriKind.Absolute, out Uri _))
		{
			return null;
		}
		if (avTool.NameVi.Length == 0)
		{
			avTool.NameVi = ((avTool.NameEn.Length > 0) ? avTool.NameEn : avTool.Slug);
		}
		if (avTool.NameEn.Length == 0)
		{
			avTool.NameEn = avTool.NameVi;
		}
		return avTool;
		string Pick(string n)
		{
			string text2 = S(e, n);
			if (text2.Length <= 0 && pkg.HasValue)
			{
				return S(p, n);
			}
			return text2;
		}
	}
}
