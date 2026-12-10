using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.Prefs;

public static class PrefCatalog
{
	public const int MaxKeyBytes = 8192;

	public const int MaxProfileBytes = 32768;

	public const int MaxDepth = 6;

	private static readonly Regex KeyRx;

	private static readonly Regex PathRx;

	private static readonly Dictionary<string, PrefDef> Exact;

	private static readonly List<PrefDef> Families;

	private static readonly HashSet<string> PortableDevice;

	private const PrefScope S = PrefScope.Sync;

	private const PrefScope D = PrefScope.Device;

	public static IReadOnlyList<PrefDef> All { get; }

	public static bool IsValidKey(string key)
	{
		if (key != null)
		{
			return KeyRx.IsMatch(key);
		}
		return false;
	}

	public static bool LooksLikePath(string s)
	{
		if (!string.IsNullOrEmpty(s))
		{
			return PathRx.IsMatch(s);
		}
		return false;
	}

	public static string Dyn(string family, string id)
	{
		StringBuilder stringBuilder = new StringBuilder(family.TrimEnd(new char[2] { '.', '*' })).Append('.');
		string text = (id ?? "").ToLowerInvariant();
		foreach (char c in text)
		{
			StringBuilder stringBuilder2 = stringBuilder;
			bool flag;
			switch (c)
			{
			case '.':
			case '0':
			case '1':
			case '2':
			case '3':
			case '4':
			case '5':
			case '6':
			case '7':
			case '8':
			case '9':
			case '_':
			case 'a':
			case 'b':
			case 'c':
			case 'd':
			case 'e':
			case 'f':
			case 'g':
			case 'h':
			case 'i':
			case 'j':
			case 'k':
			case 'l':
			case 'm':
			case 'n':
			case 'o':
			case 'p':
			case 'q':
			case 'r':
			case 's':
			case 't':
			case 'u':
			case 'v':
			case 'w':
			case 'x':
			case 'y':
			case 'z':
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			stringBuilder2.Append(flag ? c : '_');
		}
		return stringBuilder.ToString();
	}

	public static PrefDef Find(string key)
	{
		if (!IsValidKey(key))
		{
			return null;
		}
		if (Exact.TryGetValue(key, out var value))
		{
			return value;
		}
		PrefDef prefDef = null;
		foreach (PrefDef family in Families)
		{
			if (key.Length > family.Prefix.Length && key.StartsWith(family.Prefix, StringComparison.Ordinal) && (prefDef == null || family.Prefix.Length > prefDef.Prefix.Length))
			{
				prefDef = family;
			}
		}
		return prefDef;
	}

	public static bool IsPortable(string key)
	{
		PrefDef prefDef = Find(key);
		if (prefDef != null)
		{
			if (prefDef.Scope != PrefScope.Sync)
			{
				return PortableDevice.Contains(prefDef.Key);
			}
			return true;
		}
		return false;
	}

	private static PrefDef B(string k, PrefScope sc, bool? def = null)
	{
		return new PrefDef(k, sc, PrefKind.Bool, 16, def);
	}

	private static PrefDef I(string k, PrefScope sc, long min, long max, long? def = null)
	{
		return new PrefDef(k, sc, PrefKind.Int, 32, def, (JsonNode v) =>
		{
			long value = v.GetValue<long>();
			return value >= min && value <= max;
		});
	}

	private static PrefDef T(string k, PrefScope sc, int maxChars = 256, string def = null)
	{
		return new PrefDef(k, sc, PrefKind.Text, (sc == PrefScope.Sync) ? Math.Min(8192, maxChars * 4 + 8) : (maxChars * 4 + 8), def, (JsonNode v) => v.GetValue<string>().Length <= maxChars);
	}

	private static PrefDef E(string k, PrefScope sc, string def, params string[] allowed)
	{
		return new PrefDef(k, sc, PrefKind.Text, 64, def, (JsonNode v) => Array.IndexOf(allowed, v.GetValue<string>()) >= 0);
	}

	private static PrefDef Set(string k, PrefScope sc, int maxBytes = 8192)
	{
		return new PrefDef(k, sc, PrefKind.TextSet, maxBytes);
	}

	private static PrefDef J(string k, PrefScope sc, int maxBytes = 8192)
	{
		return new PrefDef(k, sc, PrefKind.Json, maxBytes);
	}

	static PrefCatalog()
	{
		KeyRx = new Regex("^[a-z][a-z0-9_.]{1,63}$", RegexOptions.CultureInvariant);
		PathRx = new Regex("(^|[^A-Za-z])[A-Za-z]:[\\\\/]|\\\\\\\\", RegexOptions.CultureInvariant);
		Exact = new Dictionary<string, PrefDef>(StringComparer.Ordinal);
		Families = new List<PrefDef>();
		PortableDevice = new HashSet<string>(StringComparer.Ordinal) { "hub.cache_gb", "hub.parallel", "hub.kbps", "hub.keep_installers", "ui.scale", "gpu.test_res", "sync.enabled", "tech.shared_cache_gb" };
		List<PrefDef> list = new List<PrefDef>
		{
			I("hub.sort", PrefScope.Sync, 0L, 32L),
			T("hub.chip", PrefScope.Sync, 128),
			T("hub.ext_target", PrefScope.Sync, 16),
			T("hub.install_locale", PrefScope.Sync, 16, ""),
			B("hub.advanced_open", PrefScope.Sync, false),
			B("hub.nav_open", PrefScope.Sync, false),
			I("hub.cache_gb", PrefScope.Device, 1L, 100L, 10L),
			B("hub.parallel", PrefScope.Device, true),
			B("hub.keep_installers", PrefScope.Device, false),
			I("hub.kbps", PrefScope.Device, 0L, 1000000L, 0L),
			E("hub.policy.*", PrefScope.Sync, null, "auto", "notify", "hold"),
			I("autoupd.daily_minutes", PrefScope.Sync, 0L, 1439L, 1200L),
			B("autoupd.on_battery", PrefScope.Sync, false),
			T("autoupd.restore_mode", PrefScope.Sync, 64),
			B("autoupd.enabled", PrefScope.Device, false),
			T("autoupd.consent_utc", PrefScope.Device, 40),
			Set("newpc.selected", PrefScope.Sync),
			J("newpc.opt.*", PrefScope.Sync),
			Set("newpc.extra_apps", PrefScope.Sync),
			Set("newpc.bext_seen", PrefScope.Sync),
			J("newpc.bext_web", PrefScope.Sync),
			I("newpc.defaults_v", PrefScope.Sync, 0L, 1000L, 0L),
			T("newpc.chip", PrefScope.Sync, 128),
			I("newpc.filter", PrefScope.Sync, 0L, 32L),
			B("newpc.session.restore_point", PrefScope.Sync),
			B("newpc.session.auto_restart", PrefScope.Sync, false),
			J("profiles.*", PrefScope.Sync, 32768),
			J("newpc.profile_sync_state", PrefScope.Device, 16384),
			T("tech.shared_cache_dir", PrefScope.Device, 1024, ""),
			T("settings.profile_dir", PrefScope.Device, 1024, ""),
			B("tech.shared_cache_write", PrefScope.Device, false),
			I("tech.shared_cache_gb", PrefScope.Device, 0L, 100000L, 50L),
			J("newpc.checkpoint", PrefScope.Device, 65536),
			T("office.product", PrefScope.Sync, 128),
			Set("office.apps", PrefScope.Sync),
			T("office.lang", PrefScope.Sync, 64),
			T("office.arch", PrefScope.Sync, 16),
			T("office.channel", PrefScope.Sync, 64),
			Set("office.addons", PrefScope.Sync),
			B("office.volume", PrefScope.Sync),
			B("office.keep_cache", PrefScope.Sync),
			B("office.download_only", PrefScope.Sync),
			T("office.cache_dir", PrefScope.Device, 1024),
			E("office.un_mode", PrefScope.Sync, "std", "std", "deep"),
			T("office.tools.chip", PrefScope.Sync, 128),
			T("office.tools.conv_target", PrefScope.Sync, 128),
			T("office.tools.lang_pick", PrefScope.Sync, 64),
			B("uninstall.show_system", PrefScope.Sync, false),
			I("uninstall.sort", PrefScope.Sync, 0L, 32L, 0L),
			T("uninstall.chip", PrefScope.Sync, 128),
			B("uninstall.restore_point", PrefScope.Sync),
			B("tray.enabled", PrefScope.Sync),
			B("tray.user_off", PrefScope.Sync, false),
			T("tray.dock", PrefScope.Sync, 512),
			B("tray.auto_pin", PrefScope.Sync),
			B("tray.single_click", PrefScope.Sync),
			B("tray.dock_left", PrefScope.Sync),
			B("tray.tooltip_all", PrefScope.Sync),
			B("tray.show_units", PrefScope.Sync),
			B("tray.speed_bits", PrefScope.Sync),
			T("tray.color_mode", PrefScope.Sync, 64),
			T("tray.fixed_color", PrefScope.Sync, 64),
			T("tray.font", PrefScope.Sync, 64),
			T("tray.text_size", PrefScope.Sync, 64),
			T("tray.battery_style", PrefScope.Sync, 64),
			I("tray.refresh_ms", PrefScope.Sync, 100L, 60000L),
			T("tray.icon1", PrefScope.Sync, 512),
			T("tray.icon2", PrefScope.Sync, 512),
			T("tray.icon3", PrefScope.Sync, 512),
			T("tray.icon4", PrefScope.Sync, 512),
			T("tray.icon5", PrefScope.Sync, 512),
			T("tray.icon6", PrefScope.Sync, 512),
			B("tray.net_widget", PrefScope.Sync),
			I("tray.net_widget_size", PrefScope.Sync, 8L, 20L),
			T("tray.lunar_format", PrefScope.Sync, 64),
			I("tray.battery_widget_size", PrefScope.Sync, 12L, 40L),
			I("tray.net_widget_x", PrefScope.Device, -2147483648L, 2147483647L),
			I("tray.net_widget_y", PrefScope.Device, -2147483648L, 2147483647L),
			I("tray.battery_widget_x", PrefScope.Device, -2147483648L, 2147483647L),
			I("tray.battery_widget_y", PrefScope.Device, -2147483648L, 2147483647L),
			B("ui.mica", PrefScope.Sync),
			I("ui.cpu_temp_warn", PrefScope.Sync, 50L, 110L),
			I("ui.cpu_temp_red", PrefScope.Sync, 50L, 120L),
			I("stress.cpu_lines", PrefScope.Sync, 1L, 4L),
			B("stress.extra_tiles", PrefScope.Sync),
			B("ui.close_keeps_tray", PrefScope.Sync),
			B("ui.auto_check_updates", PrefScope.Sync),
			T("ui.theme", PrefScope.Sync, 64),
			E("ui.language", PrefScope.Sync, null, "vi", "en"),
			new PrefDef("ui.scale", PrefScope.Device, PrefKind.Int, 32, null, (JsonNode v) =>
			{
				long value = v.GetValue<long>();
				return (value == 100 || value == 110 || value == 125) ? true : false;
			}),
			B("ui.start_with_windows", PrefScope.Device),
			B("ui.sponsor_collapsed", PrefScope.Sync, false),
			B("ai.search_enabled", PrefScope.Device, false),
			J("ui.roam_defaults", PrefScope.Sync, 1024),
			B("settingsfile.autosave", PrefScope.Device, false),
			T("settingsfile.path", PrefScope.Device, 1024, ""),
			T("settingsfile.seed_hash", PrefScope.Device, 64, ""),
			T("tools.recent", PrefScope.Sync, 4000),
			T("tools.last_page", PrefScope.Sync, 64),
			T("clean.scan_prefs", PrefScope.Sync, 600),
			T("gpu.test_res", PrefScope.Device, 16),
			T("driver.block_applied", PrefScope.Device, 20000),
			E("consent.telemetry", PrefScope.Device, "", "", "0", "1"),
			E("consent.area", PrefScope.Device, "", "", "0", "1"),
			I("consent.area_sent_at", PrefScope.Device, 0L, long.MaxValue),
			B("consent.area_off_sent", PrefScope.Device),
			B("battest.cpu_load_enabled", PrefScope.Sync, false),
			I("battest.cpu_load_percent", PrefScope.Sync, 10L, 100L, 40L),
			B("battest.keep_awake", PrefScope.Sync, true),
			I("battest.stop_at_percent", PrefScope.Sync, 0L, 99L, 20L),
			B("battest.chime", PrefScope.Sync, true),
			T("battest.profile", PrefScope.Sync, 64),
			E("battest.post_action", PrefScope.Sync, "None", "None", "Shutdown"),
			T("account.email", PrefScope.Device, 254),
			B("sync.enabled", PrefScope.Device, true),
			J("sync.budget", PrefScope.Device, 64),
			I("clean.temp_age", PrefScope.Sync, 0L, 4L),
			I("clean.dup_min_size", PrefScope.Sync, 0L, 4L),
			I("clean.stale_min_size", PrefScope.Sync, 0L, 4L),
			I("clean.stale_age", PrefScope.Sync, 0L, 3L),
			I("tools.device_category", PrefScope.Sync, 0L, 5L),
			I("tools.startup_filter", PrefScope.Sync, 0L, 5L),
			I("bloat.category", PrefScope.Sync, 0L, 5L),
			I("bloat.safety", PrefScope.Sync, 0L, 3L),
			I("bloat.source", PrefScope.Sync, 0L, 4L),
			B("bloat.all_store", PrefScope.Sync),
			B("printer.set_default", PrefScope.Sync),
			B("printer.test_page", PrefScope.Sync),
			Set("stress.loads", PrefScope.Sync, 256),
			E("stress.duration", PrefScope.Sync, null, "0", "5", "10", "15", "30"),
			I("stress.mem_pct", PrefScope.Sync, 50L, 92L),
			I("stress.max_temp", PrefScope.Sync, 40L, 120L),
			B("stress.auto_stop", PrefScope.Sync),
			B("stress.low_pri", PrefScope.Sync),
			B("stress.sound", PrefScope.Sync),
			E("gpu.duration", PrefScope.Sync, null, "300", "600", "900", "1800", "3600", "0"),
			E("gpu.temp_limit", PrefScope.Sync, null, "80", "85", "90", "95"),
			E("gpu.lod", PrefScope.Sync, null, "-1", "0", "1", "2", "3"),
			B("gpu.heavy_effect", PrefScope.Sync),
			B("gpu.keep_awake", PrefScope.Sync),
			E("ramdeep.time", PrefScope.Sync, null, "60", "300", "600", "1800", "3600", "0"),
			E("ramdeep.depth", PrefScope.Sync, null, "light", "normal", "hard"),
			Set("ramlab.tests", PrefScope.Sync, 256),
			B("gpuai.deep", PrefScope.Sync),
			B("npu.deep", PrefScope.Sync)
		};
		foreach (PrefDef item in list)
		{
			if (item.IsPrefix)
			{
				Families.Add(item);
			}
			else
			{
				Exact.Add(item.Key, item);
			}
		}
		All = list;
	}
}
