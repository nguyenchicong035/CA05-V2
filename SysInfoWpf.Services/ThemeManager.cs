using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using SysInfoWpf.Services.Prefs;

namespace SysInfoWpf.Services;

public static class ThemeManager
{
	public sealed class ThemeDef
	{
		public string Id;

		public string NameVi;

		public string NameEn;

		public string DescVi;

		public string DescEn;

		public bool Dark;

		public string[] Core;

		public string[] Swatch
		{
			get
			{
				if (Core == null)
				{
					if (Dark)
					{
						return new string[4] { "#0F172A", "#1E293B", "#E2E8F0", "#38BDF8" };
					}
					return new string[4] { "#F3F5F9", "#FFFFFF", "#0F172A", "#2563EB" };
				}
				return new string[4]
				{
					Core[0],
					Core[1],
					Core[5],
					Core[8]
				};
			}
		}

		public string NameFor(bool en)
		{
			if (!en)
			{
				return NameVi;
			}
			return NameEn;
		}

		public string DescFor(bool en)
		{
			if (!en)
			{
				return DescVi;
			}
			return DescEn;
		}
	}

	private static readonly Dictionary<string, string> Light = new Dictionary<string, string>
	{
		["WindowBgBrush"] = "#F3F3F3",
		["Surface2Brush"] = "#FBFBFB",
		["SurfaceBrush"] = "#FFFFFF",
		["SidebarBgBrush"] = "#EEEEEE",
		["ChartBgBrush"] = "#FFFFFF",
		["LineBrush"] = "#E5E5E5",
		["LineStrongBrush"] = "#D1D1D1",
		["GridLineBrush"] = "#EDEDED",
		["RowAltBrush"] = "#80F7F7F7",
		["GpuToolTipBackground"] = "#FFFFFF",
		["GpuToolTipBorder"] = "#D1D1D1",
		["GpuToolTipTitle"] = "#1B1B1B",
		["GpuToolTipText"] = "#3B3B3B",
		["GpuToolTipSub"] = "#5E5E5E",
		["GpuToolTipChipBg"] = "#E5F1FB",
		["GpuToolTipChipBorder"] = "#005FB8",
		["GpuToolTipChipText"] = "#005FB8",
		["GpuToolTipMeaningBg"] = "#F5F5F5",
		["GpuToolTipAccent"] = "#9D5D00",
		["GpuToolTipValue"] = "#7A4100",
		["GpuToolTipTier1Bg"] = "#EFF6FC",
		["GpuToolTipTier1Accent"] = "#005FB8",
		["GpuToolTipTier2Bg"] = "#FFF9E8",
		["GpuToolTipTier2Accent"] = "#9D5D00",
		["GpuToolTipSourceBg"] = "#F5F5F5",
		["GpuToolTipSourceText"] = "#5E5E5E",
		["TextBrush"] = "#1B1B1B",
		["TextMutedBrush"] = "#5E5E5E",
		["TextDisabledBrush"] = "#6E6E6E",
		["HeaderTextBrush"] = "#005FB8",
		["AccentBrush"] = "#005FB8",
		["AccentDarkBrush"] = "#003E92",
		["AccentSoftBrush"] = "#E5F1FB",
		["SponsorBgBrush"] = "#F9F9F9",
		["SponsorHoverBrush"] = "#F0F0F0",
		["SponsorBorderBrush"] = "#E5E5E5",
		["SponsorBadgeBgBrush"] = "#E5F1FB",
		["SponsorBadgeFgBrush"] = "#005FB8",
		["SponsorDescBrush"] = "#5E5E5E",
		["HoverBrush"] = "#EDEDED",
		["SelectedBrush"] = "#E5F1FB",
		["SectionBgBrush"] = "#F9F9F9",
		["LinkBrush"] = "#005FB8",
		["LinkHoverBrush"] = "#003E92",
		["OkBrush"] = "#0F7B0F",
		["OkBgBrush"] = "#DFF6DD",
		["WarnBrush"] = "#9D5D00",
		["WarnBgBrush"] = "#FFF4CE",
		["ErrBrush"] = "#C42B1C",
		["ErrBgBrush"] = "#FDE7E9",
		["HeroChipOkBg"] = "#DFF6DD",
		["HeroChipOkBorder"] = "#9FD89F",
		["HeroChipOkFg"] = "#0F7B0F",
		["HeroChipWarnBg"] = "#FFF4CE",
		["HeroChipWarnBorder"] = "#F2C661",
		["HeroChipWarnFg"] = "#9D5D00",
		["HeroChipErrBg"] = "#FDE7E9",
		["HeroChipErrBorder"] = "#EEACB2",
		["HeroChipErrFg"] = "#C42B1C",
		["HeroChipNeutralBg"] = "#FFFFFF",
		["HeroChipNeutralBorder"] = "#D1D1D1",
		["HeroChipNeutralFg"] = "#5E5E5E",
		["NaBrush"] = "#5E5E5E",
		["NaBgBrush"] = "#EBEBEB",
		["EstBrush"] = "#8A5300",
		["EstBgBrush"] = "#FFF4CE",
		["TempCoolBrush"] = "#0F7B0F",
		["TempNormalBrush"] = "#00727A",
		["TempWarnBrush"] = "#CA5010",
		["TempHotBrush"] = "#C42B1C",
		["LoadBrush"] = "#0078D4",
		["MemBrush"] = "#8764B8",
		["FanBrush"] = "#00727A",
		["ScrollThumbBrush"] = "#C2C2C2",
		["ScrollThumbHoverBrush"] = "#8A8A8A",
		["ButtonBgBrush"] = "#FBFBFB",
		["OverlayBrush"] = "#000000",
		["InputBgBrush"] = "#FFFFFF",
		["CheckTickBrush"] = "#FFFFFF",
		["TrackBrush"] = "#E5E5E5",
		["CdiBorderBrush"] = "#CBD5E1",
		["CdiFillBrush"] = "#FFFFFF",
		["CdiTextBrush"] = "#0F172A",
		["CdiEmptyBrush"] = "#94A3B8",
		["CdiGridBrush"] = "#E2E8F0",
		["CdiAltBrush"] = "#F8FAFC",
		["CdiHeadFillBrush"] = "#F1F5F9",
		["CdiHeadTextBrush"] = "#334155",
		["CdiIdBrush"] = "#0369A1",
		["CdiRawBrush"] = "#475569",
		["CdiBadRowBrush"] = "#FEE2E2",
		["CdiSelRowBrush"] = "#DBEAFE",
		["BenchReadBrush"] = "#059669",
		["BenchWriteBrush"] = "#2563EB",
		["ThrottleTextBrush"] = "#C42B1C",
		["DiskOkBgBrush"] = "#F1FAF1",
		["DiskOkRimBrush"] = "#9FD89F",
		["DiskOkFgBrush"] = "#0F7B0F",
		["DiskWarnBgBrush"] = "#FFF9E8",
		["DiskWarnRimBrush"] = "#F2C661",
		["DiskWarnFgBrush"] = "#9D5D00",
		["DiskBadBgBrush"] = "#FDF3F4",
		["DiskBadRimBrush"] = "#EEACB2",
		["DiskBadFgBrush"] = "#C42B1C",
		["DiskNaBgBrush"] = "#F9F9F9",
		["DiskNaRimBrush"] = "#E5E5E5",
		["DiskNaFgBrush"] = "#8A8A8A",
		["DiskCoolBgBrush"] = "#EFF9FA",
		["DiskCoolRimBrush"] = "#9BD9DB",
		["DiskCoolFgBrush"] = "#006E75",
		["DiskWarmBgBrush"] = "#FFF5EF",
		["DiskWarmRimBrush"] = "#F4BFA6",
		["DiskWarmFgBrush"] = "#B5400D",
		["GhostHoverBrush"] = "#F0F0F0",
		["GlassBgBrush"] = "#F7FFFFFF",
		["GlassRimBrush"] = "#E5E5E5",
		["BackdropBrush"] = "#66000000",
		["HubCanvasBrush"] = "#F4F7FB",
		["HubCardBrush"] = "#FFFFFF",
		["HubCardBorderBrush"] = "#DCE3EC",
		["HubAccentBrush"] = "#1565E0",
		["HubAccentTextBrush"] = "#1565E0",
		["HubAccentSoftBrush"] = "#EAF2FE",
		["HubSubTextBrush"] = "#5B6B80",
		["HubPillInfoBg"] = "#E6F0FD",
		["HubPillInfoFg"] = "#1255C2",
		["HubPillOkBg"] = "#E3F5EA",
		["HubPillOkFg"] = "#14713A",
		["HubPillNeutralBg"] = "#F1F4F8",
		["HubPillNeutralFg"] = "#4A5568",
		["HubPillBorderBrush"] = "#D5DDE7",
		["HubInfoBg"] = "#EAF2FE",
		["HubInfoBorderBrush"] = "#C9DCF8",
		["HubInfoFg"] = "#1D4E9E",
		["HubOkPanelBg"] = "#EAF7EF",
		["HubOkPanelBorderBrush"] = "#BFE5CC",
		["HubErrRowBg"] = "#FDF1F0",
		["HubErrRowBorderBrush"] = "#F2C4BF",
		["HubDangerBrush"] = "#C62828",
		["HubDangerSolidBrush"] = "#C62828"
	};

	private static readonly Dictionary<string, string> Dark = new Dictionary<string, string>
	{
		["WindowBgBrush"] = "#202020",
		["Surface2Brush"] = "#2B2B2B",
		["SurfaceBrush"] = "#2B2B2B",
		["SidebarBgBrush"] = "#1C1C1C",
		["ChartBgBrush"] = "#1C1C1C",
		["LineBrush"] = "#3B3B3B",
		["LineStrongBrush"] = "#4F4F4F",
		["GridLineBrush"] = "#333333",
		["RowAltBrush"] = "#0FFFFFFF",
		["GpuToolTipBackground"] = "#2B2B2B",
		["GpuToolTipBorder"] = "#3B3B3B",
		["GpuToolTipTitle"] = "#FFFFFF",
		["GpuToolTipText"] = "#E0E0E0",
		["GpuToolTipSub"] = "#A8A8A8",
		["GpuToolTipChipBg"] = "#1A3133",
		["GpuToolTipChipBorder"] = "#3FC0C7",
		["GpuToolTipChipText"] = "#3FC0C7",
		["GpuToolTipMeaningBg"] = "#323232",
		["GpuToolTipAccent"] = "#FCE100",
		["GpuToolTipValue"] = "#FFF1A8",
		["GpuToolTipTier1Bg"] = "#1F3A4D",
		["GpuToolTipTier1Accent"] = "#60CDFF",
		["GpuToolTipTier2Bg"] = "#3A3018",
		["GpuToolTipTier2Accent"] = "#FCE100",
		["GpuToolTipSourceBg"] = "#202020",
		["GpuToolTipSourceText"] = "#A8A8A8",
		["TextBrush"] = "#FFFFFF",
		["TextMutedBrush"] = "#C8C8C8",
		["TextDisabledBrush"] = "#9E9E9E",
		["HeaderTextBrush"] = "#60CDFF",
		["AccentBrush"] = "#60CDFF",
		["AccentDarkBrush"] = "#99EBFF",
		["AccentSoftBrush"] = "#1F3A4D",
		["SponsorBgBrush"] = "#262626",
		["SponsorHoverBrush"] = "#303030",
		["SponsorBorderBrush"] = "#3B3B3B",
		["SponsorBadgeBgBrush"] = "#1F3A4D",
		["SponsorBadgeFgBrush"] = "#99EBFF",
		["SponsorDescBrush"] = "#A8A8A8",
		["HoverBrush"] = "#383838",
		["SelectedBrush"] = "#2D3E4C",
		["SectionBgBrush"] = "#262626",
		["LinkBrush"] = "#60CDFF",
		["LinkHoverBrush"] = "#99EBFF",
		["OkBrush"] = "#6CCB5F",
		["OkBgBrush"] = "#233B22",
		["WarnBrush"] = "#FCE100",
		["WarnBgBrush"] = "#433519",
		["ErrBrush"] = "#FF99A4",
		["ErrBgBrush"] = "#442726",
		["HeroChipOkBg"] = "#233B22",
		["HeroChipOkBorder"] = "#3F6B3A",
		["HeroChipOkFg"] = "#6CCB5F",
		["HeroChipWarnBg"] = "#433519",
		["HeroChipWarnBorder"] = "#7A6326",
		["HeroChipWarnFg"] = "#FCE100",
		["HeroChipErrBg"] = "#442726",
		["HeroChipErrBorder"] = "#7A3A3D",
		["HeroChipErrFg"] = "#FF99A4",
		["HeroChipNeutralBg"] = "#2B2B2B",
		["HeroChipNeutralBorder"] = "#4F4F4F",
		["HeroChipNeutralFg"] = "#C8C8C8",
		["NaBrush"] = "#C8C8C8",
		["NaBgBrush"] = "#3A3A3A",
		["EstBrush"] = "#FCE100",
		["EstBgBrush"] = "#3D3A16",
		["TempCoolBrush"] = "#6CCB5F",
		["TempNormalBrush"] = "#3FC0C7",
		["TempWarnBrush"] = "#F7894A",
		["TempHotBrush"] = "#FF99A4",
		["LoadBrush"] = "#60CDFF",
		["MemBrush"] = "#B4A0FF",
		["FanBrush"] = "#3FC0C7",
		["ScrollThumbBrush"] = "#5A5A5A",
		["ScrollThumbHoverBrush"] = "#8A8A8A",
		["ButtonBgBrush"] = "#373737",
		["OverlayBrush"] = "#FFFFFF",
		["InputBgBrush"] = "#323232",
		["CheckTickBrush"] = "#1B1B1B",
		["TrackBrush"] = "#3B3B3B",
		["CdiBorderBrush"] = "#3B4A61",
		["CdiFillBrush"] = "#111A2B",
		["CdiTextBrush"] = "#E2E8F0",
		["CdiEmptyBrush"] = "#7C8BA1",
		["CdiGridBrush"] = "#2A3649",
		["CdiAltBrush"] = "#162133",
		["CdiHeadFillBrush"] = "#1B2638",
		["CdiHeadTextBrush"] = "#CBD5E1",
		["CdiIdBrush"] = "#38BDF8",
		["CdiRawBrush"] = "#94A3B8",
		["CdiBadRowBrush"] = "#4A1D24",
		["CdiSelRowBrush"] = "#1E4466",
		["BenchReadBrush"] = "#34D399",
		["BenchWriteBrush"] = "#60A5FA",
		["ThrottleTextBrush"] = "#FF99A4",
		["DiskOkBgBrush"] = "#1F3020",
		["DiskOkRimBrush"] = "#3F6B3A",
		["DiskOkFgBrush"] = "#6CCB5F",
		["DiskWarnBgBrush"] = "#3A3018",
		["DiskWarnRimBrush"] = "#7A6326",
		["DiskWarnFgBrush"] = "#FCE100",
		["DiskBadBgBrush"] = "#3A2224",
		["DiskBadRimBrush"] = "#7A3A3D",
		["DiskBadFgBrush"] = "#FF99A4",
		["DiskNaBgBrush"] = "#262626",
		["DiskNaRimBrush"] = "#3B3B3B",
		["DiskNaFgBrush"] = "#9E9E9E",
		["DiskCoolBgBrush"] = "#1A3133",
		["DiskCoolRimBrush"] = "#2F6B6F",
		["DiskCoolFgBrush"] = "#3FC0C7",
		["DiskWarmBgBrush"] = "#3A2618",
		["DiskWarmRimBrush"] = "#7A4A2A",
		["DiskWarmFgBrush"] = "#F7894A",
		["GhostHoverBrush"] = "#1AFFFFFF",
		["GlassBgBrush"] = "#F7262626",
		["GlassRimBrush"] = "#1AFFFFFF",
		["BackdropBrush"] = "#80000000",
		["HubCanvasBrush"] = "#1A1D22",
		["HubCardBrush"] = "#24282E",
		["HubCardBorderBrush"] = "#363C45",
		["HubAccentBrush"] = "#2F7BEA",
		["HubAccentTextBrush"] = "#8AB8FF",
		["HubAccentSoftBrush"] = "#1D2C42",
		["HubSubTextBrush"] = "#A3AEBD",
		["HubPillInfoBg"] = "#1E3350",
		["HubPillInfoFg"] = "#8AB8FF",
		["HubPillOkBg"] = "#1E3A2A",
		["HubPillOkFg"] = "#74D69E",
		["HubPillNeutralBg"] = "#2E333A",
		["HubPillNeutralFg"] = "#C3CAD4",
		["HubPillBorderBrush"] = "#4A515B",
		["HubInfoBg"] = "#1C2A3E",
		["HubInfoBorderBrush"] = "#2E4A70",
		["HubInfoFg"] = "#A9C9F5",
		["HubOkPanelBg"] = "#1B3125",
		["HubOkPanelBorderBrush"] = "#2F5A40",
		["HubErrRowBg"] = "#3A2325",
		["HubErrRowBorderBrush"] = "#6B3A3D",
		["HubDangerBrush"] = "#FF8A80",
		["HubDangerSolidBrush"] = "#D03B3B"
	};

	public static readonly IReadOnlyList<ThemeDef> Themes = new List<ThemeDef>
	{
		T("light", "Sáng", "Light", "Mặc định, dễ đọc ban ngày", "Default, easy to read in daylight", false),
		T("dark", "Tối", "Dark", "Xám tối kiểu Windows, dịu mắt", "Windows-style dark gray, easy on the eyes", true),
		T("terminal", "Terminal", "Terminal", "Chữ xanh lá trên nền đen kiểu console", "Green-on-black console", true, "#050A06", "#0B140D", "#0E1A11", "#030603", "#1C3A23", "#B9F6C5", "#7BD88F", "#4F9A62", "#22C55E", "#4ADE80", "#0F2E19", "#12261A", "#173A22"),
		T("dracula", "Dracula", "Dracula", "Tím - hồng, theme quốc dân của dev", "Purple & pink, the dev classic", true, "#282A36", "#303241", "#343746", "#21222C", "#44475A", "#F8F8F2", "#C9CCE0", "#9EA4C8", "#BD93F9", "#D6BCFA", "#3B3355", "#383A4A", "#44475A"),
		T("monokai", "Monokai", "Monokai", "Nền nâu than, nhấn xanh chanh", "Charcoal with lime accents", true, "#272822", "#2F302A", "#34352E", "#1E1F1C", "#49483E", "#F8F8F2", "#CFCFC2", "#A59F85", "#A6E22E", "#C4F06A", "#353F22", "#3A3B33", "#49483E"),
		T("nord", "Nord", "Nord", "Xanh băng Bắc Âu, tương phản êm", "Arctic blue, soft contrast", true, "#2E3440", "#3B4252", "#3E4757", "#272C36", "#4C566A", "#ECEFF4", "#D8DEE9", "#A3ABBA", "#88C0D0", "#A3D4E2", "#33475A", "#434C5E", "#4C566A"),
		T("solarized", "Solarized Dark", "Solarized Dark", "Bảng màu khoa học, ít mỏi mắt", "Scientific palette, low eye strain", true, "#002B36", "#073642", "#08404E", "#00212B", "#0E5160", "#EEE8D5", "#A7B3B3", "#839496", "#2AA198", "#49C2B8", "#0A4A4D", "#0B4552", "#0E5160"),
		T("github", "GitHub Dark", "GitHub Dark", "Giống giao diện tối của GitHub", "Like GitHub's dark UI", true, "#0D1117", "#161B22", "#1A2029", "#010409", "#30363D", "#E6EDF3", "#9DA7B3", "#7D8590", "#2F81F7", "#58A6FF", "#0F2A4D", "#1C2330", "#1F2D45"),
		T("cyberpunk", "Cyberpunk", "Cyberpunk", "Neon xanh cyan trên nền tím đêm", "Neon cyan on a violet night", true, "#0B0221", "#140A33", "#1A0E40", "#07011A", "#2E1A5E", "#F2F2FF", "#C9BCFF", "#9D8DD0", "#00E5FF", "#67F0FF", "#0A2A3D", "#22134D", "#2E1A5E"),
		T("custom", "Tuỳ chỉnh", "Custom", "Tự chọn màu nhấn, nền, thẻ, chữ (Cài đặt › Giao diện › Tuỳ chỉnh màu)", "Pick your own accent, background, card and text colors", false)
	};

	private static PrefsLegacyBridge _prefsBridge;

	private static Dictionary<string, Color> _lightCache;

	private static Dictionary<string, Color> _darkCache;

	public static bool IsDark { get; private set; }

	private static string SettingsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SysInfo", "theme.txt");

	private static string CustomPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SysInfo", "theme_custom.txt");

	public static string CurrentId { get; private set; } = "light";

	public static event Action Changed;

	public static CustomColors LoadCustom()
	{
		try
		{
			if (File.Exists(CustomPath))
			{
				return ThemeCustom.Parse(File.ReadAllText(CustomPath));
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Theme.LoadCustom", ex);
		}
		return new CustomColors();
	}

	public static void SaveCustom(CustomColors c)
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(CustomPath));
			File.WriteAllText(CustomPath, ThemeCustom.Serialize(c));
		}
		catch (Exception ex)
		{
			Diag.Log("Theme", "Warn", "Lưu màu tuỳ chỉnh lỗi: " + ex.Message, ex);
		}
		ApplyTheme("custom");
	}

	private static ThemeDef T(string id, string vi, string en, string dvi, string den, bool dark, params string[] core)
	{
		return new ThemeDef
		{
			Id = id,
			NameVi = vi,
			NameEn = en,
			DescVi = dvi,
			DescEn = den,
			Dark = dark,
			Core = ((core.Length == 13) ? core : null)
		};
	}

	public static ThemeDef Find(string id)
	{
		foreach (ThemeDef theme in Themes)
		{
			if (string.Equals(theme.Id, id, StringComparison.OrdinalIgnoreCase))
			{
				return theme;
			}
		}
		return null;
	}

	public static void Load()
	{
		string id = "light";
		try
		{
			if (File.Exists(SettingsPath))
			{
				string text = File.ReadAllText(SettingsPath).Trim();
				if (Find(text) != null)
				{
					id = text.ToLowerInvariant();
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Log("Theme", "Warn", "Đọc theme đã lưu lỗi: " + ex.Message, ex);
		}
		ApplyTheme(id, save: false);
		StartPrefsBridge();
	}

	private static void StartPrefsBridge()
	{
		if (_prefsBridge != null)
		{
			return;
		}
		try
		{
			Dispatcher disp = Application.Current?.Dispatcher;
			UserPrefs prefs = UserPrefs.Current;
			PrefsLegacyBridge b = new PrefsLegacyBridge(prefs, new PrefsLegacyBridge.Legacy
			{
				ExportIni = () =>
				{
					Dictionary<string, string> dictionary = AppSettings.ExportTrayKeys();
					foreach (KeyValuePair<string, string> item in AppSettings.ExportSyncKeys())
					{
						dictionary[item.Key] = item.Value;
					}
					return dictionary;
				},
				ImportIni = (IDictionary<string, string> d) =>
				{
					AppSettings.ImportTrayKeys(d);
					AppSettings.ImportSyncKeys(d);
				},
				GetTheme = () => CurrentId,
				ApplyTheme = (string id) =>
				{
					ApplyTheme(id);
				},
				GetLanguage = () => LanguageManager.CurrentLanguage,
				SaveLanguage = (string v) =>
				{
					LanguageManager.SaveForNextStart(v);
				},
				LegacyWins = AppSettings.MigratedKey
			});
			_prefsBridge = b;
			b.Reconcile();
			AppSettings.Saved += b.PushIni;
			Changed += b.PushTheme;
			LanguageManager.SavedForNextStart += (string v) =>
			{
				b.PushLanguage(v);
				try
				{
					prefs.Flush();
				}
				catch (Exception ex2)
				{
					Diag.Silent("Prefs.flushLang", ex2);
				}
			};
			prefs.Changed += (string k) =>
			{
				if (disp == null || disp.CheckAccess())
				{
					b.Apply(k);
				}
				else
				{
					disp.BeginInvoke((Action)(() =>
					{
						b.Apply(k);
					}));
				}
			};
		}
		catch (Exception ex)
		{
			Diag.Silent("PrefsBridge.start", ex);
		}
	}

	public static void Toggle()
	{
		Apply(!IsDark);
	}

	public static void Apply(bool dark, bool save = true)
	{
		ApplyTheme(dark ? "dark" : "light", save);
	}

	public static void ApplyTheme(string id, bool save = true)
	{
		Application current = Application.Current;
		if (current == null)
		{
			return;
		}
		ThemeDef themeDef = Find(id) ?? Find("light");
		if (themeDef.Id == "custom")
		{
			CustomColors customColors = LoadCustom();
			themeDef.Dark = customColors.Dark;
			themeDef.Core = ThemeCustom.Core(customColors);
		}
		IsDark = themeDef.Dark;
		CurrentId = themeDef.Id;
		Dictionary<string, Color> dictionary = ResolvePalette(current, themeDef.Dark);
		if (themeDef.Core != null)
		{
			Derive(dictionary, themeDef.Core);
		}
		foreach (KeyValuePair<string, Color> item in dictionary)
		{
			SolidColorBrush solidColorBrush = new SolidColorBrush(item.Value);
			solidColorBrush.Freeze();
			current.Resources[item.Key] = solidColorBrush;
		}
		if (save)
		{
			try
			{
				Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
				File.WriteAllText(SettingsPath, themeDef.Id);
			}
			catch (Exception ex)
			{
				Diag.Log("Theme", "Warn", "Lưu theme lỗi: " + ex.Message, ex);
			}
		}
		Changed?.Invoke();
	}

	private static Color C(string hex)
	{
		return (Color)ColorConverter.ConvertFromString(hex);
	}

	private static Color Mix(Color a, Color b, double t)
	{
		return Color.FromArgb(byte.MaxValue, (byte)((double)(int)a.R + (double)(b.R - a.R) * t), (byte)((double)(int)a.G + (double)(b.G - a.G) * t), (byte)((double)(int)a.B + (double)(b.B - a.B) * t));
	}

	private static Color Alpha(Color c, byte a)
	{
		return Color.FromArgb(a, c.R, c.G, c.B);
	}

	private static void Derive(Dictionary<string, Color> p, string[] core)
	{
		Color color = C(core[0]);
		Color color2 = C(core[1]);
		Color c = C(core[2]);
		Color color3 = C(core[3]);
		Color color4 = C(core[4]);
		Color color5 = C(core[5]);
		Color color6 = C(core[6]);
		Color c2 = C(core[7]);
		Color color7 = C(core[8]);
		Color color8 = C(core[9]);
		Color c3 = C(core[10]);
		Color c4 = C(core[11]);
		Color c5 = C(core[12]);
		Color color9 = (p.ContainsKey("OkBrush") ? p["OkBrush"] : C("#34D399"));
		Color color10 = (p.ContainsKey("WarnBrush") ? p["WarnBrush"] : C("#FBBF24"));
		Color color11 = (p.ContainsKey("ErrBrush") ? p["ErrBrush"] : C("#F87171"));
		Color b = (p.ContainsKey("EstBrush") ? p["EstBrush"] : C("#FACC15"));
		Color color12 = Mix(color4, color5, 0.18);
		Color c6 = Mix(color4, color, 0.35);
		Color c7 = Mix(color, color2, 0.5);
		S("WindowBgBrush", color);
		S("SurfaceBrush", color2);
		S("Surface2Brush", c);
		S("SidebarBgBrush", color3);
		S("ChartBgBrush", Mix(color, color3, 0.5));
		S("LineBrush", color4);
		S("LineStrongBrush", color12);
		S("GridLineBrush", c6);
		S("RowAltBrush", Alpha(color4, 85));
		S("TextBrush", color5);
		S("TextMutedBrush", color6);
		S("TextDisabledBrush", c2);
		S("HeaderTextBrush", color8);
		S("AccentBrush", color7);
		S("AccentDarkBrush", color8);
		S("AccentSoftBrush", c3);
		S("HoverBrush", c4);
		S("SelectedBrush", c5);
		S("SectionBgBrush", c7);
		S("LinkBrush", color8);
		S("LinkHoverBrush", Mix(color8, color5, 0.35));
		S("OkBgBrush", Mix(color2, color9, 0.2));
		S("WarnBgBrush", Mix(color2, color10, 0.2));
		S("ErrBgBrush", Mix(color2, color11, 0.2));
		S("HeroChipOkBg", Mix(color2, color9, 0.2));
		S("HeroChipOkBorder", Mix(color2, color9, 0.45));
		S("HeroChipOkFg", color9);
		S("HeroChipWarnBg", Mix(color2, color10, 0.2));
		S("HeroChipWarnBorder", Mix(color2, color10, 0.45));
		S("HeroChipWarnFg", color10);
		S("HeroChipErrBg", Mix(color2, color11, 0.2));
		S("HeroChipErrBorder", Mix(color2, color11, 0.45));
		S("HeroChipErrFg", color11);
		S("HeroChipNeutralBg", color2);
		S("HeroChipNeutralBorder", color12);
		S("HeroChipNeutralFg", color6);
		S("NaBrush", c2);
		S("NaBgBrush", Mix(color2, color4, 0.6));
		S("EstBgBrush", Mix(color2, b, 0.18));
		S("ScrollThumbBrush", color12);
		S("ScrollThumbHoverBrush", Mix(color12, color5, 0.3));
		S("ButtonBgBrush", c);
		S("InputBgBrush", Mix(color, color2, 0.4));
		S("TrackBrush", color4);
		S("LoadBrush", color7);
		S("GpuToolTipBackground", color2);
		S("GpuToolTipBorder", color12);
		S("GpuToolTipTitle", color5);
		S("GpuToolTipText", Mix(color5, color6, 0.35));
		S("GpuToolTipSub", color6);
		S("GpuToolTipChipBg", c3);
		S("GpuToolTipChipBorder", color7);
		S("GpuToolTipChipText", color8);
		S("GpuToolTipMeaningBg", c7);
		S("GpuToolTipTier1Bg", Mix(color2, color7, 0.1));
		S("GpuToolTipTier1Accent", color8);
		S("GpuToolTipTier2Bg", Mix(color2, color10, 0.09));
		S("GpuToolTipTier2Accent", color10);
		S("GpuToolTipSourceBg", Mix(color2, color4, 0.5));
		S("GpuToolTipSourceText", color6);
		S("GpuToolTipSourceAccent", c2);
		S("GpuToolTipValue", color10);
		S("CdiBorderBrush", color4);
		S("CdiFillBrush", color2);
		S("CdiTextBrush", color5);
		S("CdiEmptyBrush", c2);
		S("CdiGridBrush", c6);
		S("CdiAltBrush", c7);
		S("CdiHeadFillBrush", color3);
		S("CdiHeadTextBrush", color6);
		S("CdiIdBrush", color8);
		S("CdiRawBrush", color6);
		S("CdiBadRowBrush", Mix(color2, color11, 0.25));
		S("CdiSelRowBrush", c5);
		S("SponsorBgBrush", color2);
		S("SponsorHoverBrush", c4);
		S("SponsorBorderBrush", color4);
		S("SponsorBadgeBgBrush", c3);
		S("SponsorBadgeFgBrush", color8);
		S("SponsorDescBrush", color6);
		S("DiskOkBgBrush", Mix(color2, color9, 0.14));
		S("DiskOkRimBrush", Mix(color2, color9, 0.45));
		S("DiskOkFgBrush", color9);
		S("DiskWarnBgBrush", Mix(color2, color10, 0.14));
		S("DiskWarnRimBrush", Mix(color2, color10, 0.45));
		S("DiskWarnFgBrush", color10);
		S("DiskBadBgBrush", Mix(color2, color11, 0.14));
		S("DiskBadRimBrush", Mix(color2, color11, 0.45));
		S("DiskBadFgBrush", color11);
		S("DiskNaBgBrush", Mix(color2, color4, 0.5));
		S("DiskNaRimBrush", color4);
		S("DiskNaFgBrush", c2);
		S("DiskCoolBgBrush", Mix(color2, color7, 0.12));
		S("DiskCoolRimBrush", Mix(color2, color7, 0.45));
		S("DiskCoolFgBrush", color8);
		S("DiskWarmBgBrush", Mix(color2, color10, 0.12));
		S("DiskWarmRimBrush", Mix(color2, color10, 0.4));
		S("DiskWarmFgBrush", color10);
		S("GhostHoverBrush", c4);
		S("GlassBgBrush", Alpha(color2, 242));
		S("GlassRimBrush", color4);
		S("HubCanvasBrush", Mix(color, color3, 0.5));
		S("HubCardBrush", color2);
		S("HubCardBorderBrush", color4);
		S("HubAccentBrush", color7);
		S("HubAccentTextBrush", color8);
		S("HubAccentSoftBrush", c3);
		S("HubSubTextBrush", color6);
		S("HubPillInfoBg", Mix(color2, color7, 0.18));
		S("HubPillInfoFg", color8);
		S("HubPillOkBg", Mix(color2, color9, 0.18));
		S("HubPillOkFg", color9);
		S("HubPillNeutralBg", Mix(color2, color4, 0.6));
		S("HubPillNeutralFg", color6);
		S("HubPillBorderBrush", color12);
		S("HubInfoBg", Mix(color2, color7, 0.12));
		S("HubInfoBorderBrush", Mix(color2, color7, 0.4));
		S("HubInfoFg", color8);
		S("HubOkPanelBg", Mix(color2, color9, 0.12));
		S("HubOkPanelBorderBrush", Mix(color2, color9, 0.4));
		S("HubErrRowBg", Mix(color2, color11, 0.12));
		S("HubErrRowBorderBrush", Mix(color2, color11, 0.4));
		S("HubDangerBrush", color11);
		void S(string k, Color value)
		{
			if (p.ContainsKey(k))
			{
				p[k] = value;
			}
		}
	}

	private static Dictionary<string, Color> ResolvePalette(Application app, bool dark)
	{
		if (_lightCache == null || _darkCache == null)
		{
			_lightCache = BuildPalette(app, dark: false);
			_darkCache = BuildPalette(app, dark: true);
		}
		return new Dictionary<string, Color>(dark ? _darkCache : _lightCache);
	}

	private static Dictionary<string, Color> BuildPalette(Application app, bool dark)
	{
		Dictionary<string, Color> dictionary = new Dictionary<string, Color>();
		foreach (KeyValuePair<string, string> item in dark ? Dark : Light)
		{
			try
			{
				dictionary[item.Key] = (Color)ColorConverter.ConvertFromString(item.Value);
			}
			catch (Exception)
			{
				dictionary[item.Key] = Colors.Magenta;
			}
		}
		try
		{
			ResourceDictionary resourceDictionary = FindThemeDictionary(app.Resources);
			ResourceDictionary resourceDictionary2 = null;
			if (resourceDictionary != null)
			{
				resourceDictionary2 = ((!dark) ? resourceDictionary : (resourceDictionary["DarkPalette"] as ResourceDictionary));
			}
			if (resourceDictionary2 != null)
			{
				foreach (string item2 in new List<string>(dictionary.Keys))
				{
					if (resourceDictionary2.Contains(item2) && resourceDictionary2[item2] is SolidColorBrush solidColorBrush)
					{
						dictionary[item2] = solidColorBrush.Color;
					}
				}
			}
		}
		catch (Exception ex2)
		{
			Diag.Log("Theme", "Warn", "Đọc bảng màu từ Theme.xaml lỗi, dùng bản dự phòng: " + ex2.Message, ex2);
		}
		return dictionary;
	}

	private static ResourceDictionary FindThemeDictionary(ResourceDictionary root)
	{
		if (root == null)
		{
			return null;
		}
		foreach (ResourceDictionary mergedDictionary in root.MergedDictionaries)
		{
			if (mergedDictionary.Source != null && mergedDictionary.Source.OriginalString.IndexOf("Theme.xaml", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return mergedDictionary;
			}
			ResourceDictionary resourceDictionary = FindThemeDictionary(mergedDictionary);
			if (resourceDictionary != null)
			{
				return resourceDictionary;
			}
		}
		return null;
	}

	public static Color ColorOf(string key, Color fallback)
	{
		if (!(Application.Current?.TryFindResource(key) is SolidColorBrush solidColorBrush))
		{
			return fallback;
		}
		return solidColorBrush.Color;
	}
}
