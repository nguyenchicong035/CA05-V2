using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SysInfoWpf.Services.Prefs;

public static class PrefsMigrations
{
	public static readonly IReadOnlyDictionary<string, string> IniMap = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		["AutoCheckUpdates"] = "ui.auto_check_updates",
		["ShareArea"] = "consent.area",
		["TelemetryConsent"] = "consent.telemetry",
		["AreaSentAt"] = "consent.area_sent_at",
		["AreaOffSent"] = "consent.area_off_sent",
		["CloseKeepsTray"] = "ui.close_keeps_tray",
		["UiScale"] = "ui.scale",
		["ToolsRecent"] = "tools.recent",
		["ToolsLastPage"] = "tools.last_page",
		["TempScanPrefs"] = "clean.scan_prefs",
		["GpuTestRes"] = "gpu.test_res",
		["DriverBlockApplied"] = "driver.block_applied",
		["InstallCacheGb"] = "hub.cache_gb",
		["InstallParallel"] = "hub.parallel",
		["InstallKBps"] = "hub.kbps",
		["TrayEnabled"] = "tray.enabled",
		["TrayUserOff"] = "tray.user_off",
		["TrayDock"] = "tray.dock",
		["TrayAutoPin"] = "tray.auto_pin",
		["TraySingleClick"] = "tray.single_click",
		["TrayDockLeft"] = "tray.dock_left",
		["TrayTooltipAll"] = "tray.tooltip_all",
		["TrayShowUnits"] = "tray.show_units",
		["TraySpeedBits"] = "tray.speed_bits",
		["TrayColorMode"] = "tray.color_mode",
		["TrayFixedColor"] = "tray.fixed_color",
		["TrayFont"] = "tray.font",
		["TrayTextSize"] = "tray.text_size",
		["TrayBatteryStyle"] = "tray.battery_style",
		["TrayRefreshMs"] = "tray.refresh_ms",
		["TrayIcon1"] = "tray.icon1",
		["TrayIcon2"] = "tray.icon2",
		["TrayIcon3"] = "tray.icon3",
		["TrayIcon4"] = "tray.icon4",
		["TrayIcon5"] = "tray.icon5",
		["TrayIcon6"] = "tray.icon6",
		["UseMica"] = "ui.mica",
		["NetWidget"] = "tray.net_widget",
		["NetWidgetSize"] = "tray.net_widget_size",
		["TrayLunarFormat"] = "tray.lunar_format",
		["NetWidgetX"] = "tray.net_widget_x",
		["NetWidgetY"] = "tray.net_widget_y",
		["BatteryWidgetSize"] = "tray.battery_widget_size",
		["BatteryWidgetX"] = "tray.battery_widget_x",
		["BatteryWidgetY"] = "tray.battery_widget_y",
		["StressCpuLines"] = "stress.cpu_lines",
		["CpuTempWarn"] = "ui.cpu_temp_warn",
		["CpuTempRed"] = "ui.cpu_temp_red",
		["StressExtraTiles"] = "stress.extra_tiles"
	};

	public static JsonNode FromIni(PrefDef def, string v)
	{
		v = (v ?? "").Trim();
		switch (def.Kind)
		{
		case PrefKind.Bool:
			if (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase))
			{
				return JsonValue.Create(value: true);
			}
			if (v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase))
			{
				return JsonValue.Create(value: false);
			}
			return null;
		case PrefKind.Int:
		{
			if (!long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
			{
				return null;
			}
			return JsonValue.Create(result);
		}
		case PrefKind.Text:
			return JsonValue.Create(v);
		default:
			return null;
		}
	}

	public static string ToIni(PrefDef def, JsonNode v)
	{
		if (v == null)
		{
			return null;
		}
		return def.Kind switch
		{
			PrefKind.Bool => v.GetValue<bool>() ? "1" : "0", 
			PrefKind.Int => v.GetValue<long>().ToString(CultureInfo.InvariantCulture), 
			PrefKind.Text => v.GetValue<string>(), 
			_ => null, 
		};
	}

	public static bool Migrate(PrefsDoc doc, LegacySources src, long nowMs)
	{
		bool result = false;
		if (doc.Schema < 1)
		{
			ImportLegacy(doc, src ?? LegacySources.Default(), nowMs);
			doc.Schema = 1;
			result = true;
		}
		if (doc.Schema < 2)
		{
			ImportSchema2(doc, src ?? LegacySources.Default(), nowMs);
			doc.Schema = 2;
			result = true;
		}
		return result;
	}

	private static void Put(PrefsDoc doc, long nowMs, string key, JsonNode v)
	{
		PrefDef prefDef = PrefCatalog.Find(key);
		if (prefDef != null && v != null && !doc.Items.ContainsKey(key) && prefDef.Accepts(v))
		{
			doc.Items[key] = new PrefItem
			{
				V = v,
				T = nowMs,
				Dirty = (prefDef.Scope == PrefScope.Sync)
			};
		}
	}

	private static void ImportSchema2(PrefsDoc doc, LegacySources src, long nowMs)
	{
		Try("ad", () =>
		{
			if (string.IsNullOrEmpty(src.AdStateJson) || !File.Exists(src.AdStateJson))
			{
				return;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(src.AdStateJson, Encoding.UTF8));
			bool flag = jsonDocument.RootElement.TryGetProperty("Compact", out var value);
			if (flag)
			{
				JsonValueKind valueKind = value.ValueKind;
				bool flag2 = valueKind - 5 <= JsonValueKind.Object;
				flag = flag2;
			}
			if (flag)
			{
				Put(doc, nowMs, "ui.sponsor_collapsed", JsonValue.Create(value.GetBoolean()));
			}
		});
		Try("tech2", () =>
		{
			if (string.IsNullOrEmpty(src.TechnicianJson) || !File.Exists(src.TechnicianJson))
			{
				return;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(src.TechnicianJson, Encoding.UTF8));
			if (jsonDocument.RootElement.TryGetProperty("shared_cache_gb", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var value2))
			{
				Put(doc, nowMs, "tech.shared_cache_gb", JsonValue.Create(value2));
			}
		});
	}

	private static void ImportLegacy(PrefsDoc doc, LegacySources src, long nowMs)
	{
		Try("ini", () =>
		{
			if (File.Exists(src.SettingsIni))
			{
				string[] array = File.ReadAllLines(src.SettingsIni, Encoding.UTF8);
				foreach (string text in array)
				{
					int num = text.IndexOf('=');
					if (num > 0)
					{
						string text2 = text.Substring(0, num).Trim();
						string text3 = text.Substring(num + 1).Trim();
						if (text2 == "TrayRefreshSec" && int.TryParse(text3, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
						{
							text2 = "TrayRefreshMs";
							text3 = (result * 1000).ToString(CultureInfo.InvariantCulture);
						}
						if (IniMap.TryGetValue(text2, out var value))
						{
							PrefDef prefDef = PrefCatalog.Find(value);
							if (prefDef != null)
							{
								Put(value, FromIni(prefDef, text3));
							}
						}
					}
				}
			}
		});
		Try("theme", () =>
		{
			if (File.Exists(src.ThemeTxt))
			{
				Put("ui.theme", JsonValue.Create(File.ReadAllText(src.ThemeTxt).Trim().ToLowerInvariant()));
			}
		});
		Try("lang", () =>
		{
			if (File.Exists(src.LanguageTxt))
			{
				Put("ui.language", JsonValue.Create(File.ReadAllText(src.LanguageTxt).Trim().ToLowerInvariant()));
			}
		});
		Try("battery", () =>
		{
			if (!File.Exists(src.BatteryConfigJson))
			{
				return;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(src.BatteryConfigJson, Encoding.UTF8));
			JsonElement rootElement = jsonDocument.RootElement;
			int? num = ((rootElement.TryGetProperty("TargetPercent", out var value) && value.ValueKind == JsonValueKind.Number) ? new int?(value.GetInt32()) : ((rootElement.TryGetProperty("StopLevel", out var value2) && value2.ValueKind == JsonValueKind.Number) ? new int?(value2.GetInt32()) : ((int?)null)));
			if (num.HasValue)
			{
				Put("battest.stop_at_percent", JsonValue.Create((long)Math.Clamp(num.Value, 0, 99), (JsonNodeOptions?)null));
			}
			bool flag = rootElement.TryGetProperty("KeepAwake", out var value3);
			if (flag)
			{
				JsonValueKind valueKind = value3.ValueKind;
				bool flag2 = valueKind - 5 <= JsonValueKind.Object;
				flag = flag2;
			}
			if (flag)
			{
				Put("battest.keep_awake", JsonValue.Create(value3.GetBoolean()));
			}
			if (rootElement.TryGetProperty("Profile", out var value4) && value4.ValueKind == JsonValueKind.String)
			{
				Put("battest.profile", JsonValue.Create(value4.GetString()));
			}
			if (rootElement.TryGetProperty("ActionKey", out var value5) && value5.ValueKind == JsonValueKind.String)
			{
				Put("battest.post_action", JsonValue.Create(string.Equals(value5.GetString(), "Shutdown", StringComparison.OrdinalIgnoreCase) ? "Shutdown" : "None"));
			}
		});
		Try("tech", () =>
		{
			if (!File.Exists(src.TechnicianJson))
			{
				return;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(src.TechnicianJson, Encoding.UTF8));
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.TryGetProperty("shared_cache_dir", out var value) && value.ValueKind == JsonValueKind.String)
			{
				Put("tech.shared_cache_dir", JsonValue.Create(value.GetString()));
			}
			bool flag = rootElement.TryGetProperty("shared_cache_write", out var value2);
			if (flag)
			{
				JsonValueKind valueKind = value2.ValueKind;
				bool flag2 = valueKind - 5 <= JsonValueKind.Object;
				flag = flag2;
			}
			if (flag)
			{
				Put("tech.shared_cache_write", JsonValue.Create(value2.GetBoolean()));
			}
		});
		void Put(string key, JsonNode v)
		{
			PrefsMigrations.Put(doc, nowMs, key, v);
		}
	}

	private static void Try(string what, Action a)
	{
		try
		{
			a();
		}
		catch (Exception ex)
		{
			Diag.Silent("Prefs.migrate." + what, ex);
		}
	}
}
