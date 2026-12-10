using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SysInfoWpf.Services;

internal static class TrayIconRenderer
{
	public const int Size = 32;

	private static readonly Color BatGreen = ColorTranslator.FromHtml("#16A34A");

	private static readonly Color BatOrange = ColorTranslator.FromHtml("#E07B00");

	private static readonly Color BatRed = ColorTranslator.FromHtml("#DC2626");

	private static readonly Color ChargeYellow = ColorTranslator.FromHtml("#FFCC00");

	private static readonly Color TileOk = ColorTranslator.FromHtml("#1E88E5");

	private static readonly Color TileWarn = ColorTranslator.FromHtml("#F57C00");

	private static readonly Color TileCrit = ColorTranslator.FromHtml("#D32F2F");

	private static readonly Color TileNone = ColorTranslator.FromHtml("#5B6472");

	private static readonly Color[] TxtOk = new Color[2]
	{
		ColorTranslator.FromHtml("#6BF08F"),
		ColorTranslator.FromHtml("#0B7A35")
	};

	private static readonly Color[] TxtWarn = new Color[2]
	{
		ColorTranslator.FromHtml("#FFC53D"),
		ColorTranslator.FromHtml("#A65400")
	};

	private static readonly Color[] TxtCrit = new Color[2]
	{
		ColorTranslator.FromHtml("#FF6B6B"),
		ColorTranslator.FromHtml("#C01818")
	};

	private static readonly Color[] TxtNeutral = new Color[2]
	{
		ColorTranslator.FromHtml("#FFFFFF"),
		ColorTranslator.FromHtml("#000000")
	};

	private static readonly Color[] TxtCyan = new Color[2]
	{
		ColorTranslator.FromHtml("#5CE1FF"),
		ColorTranslator.FromHtml("#006C88")
	};

	private static readonly Color[] TxtYellow = new Color[2]
	{
		ColorTranslator.FromHtml("#FFE45C"),
		ColorTranslator.FromHtml("#8A6A00")
	};

	private static readonly Color[] TxtOrange = new Color[2]
	{
		ColorTranslator.FromHtml("#FFA552"),
		ColorTranslator.FromHtml("#B04A00")
	};

	private static readonly Color[] TxtPink = new Color[2]
	{
		ColorTranslator.FromHtml("#FF8AD0"),
		ColorTranslator.FromHtml("#B0105A")
	};

	private static readonly Color[] TxtBlue = new Color[2]
	{
		ColorTranslator.FromHtml("#8AB8FF"),
		ColorTranslator.FromHtml("#1A44C8")
	};

	private static readonly object Gate = new object();

	private static readonly Dictionary<TrayFont, (FontFamily Family, FontStyle Style)> Fonts = new Dictionary<TrayFont, (FontFamily, FontStyle)>();

	public const int AlternateMs = 3000;

	private static readonly Color Panel = ColorTranslator.FromHtml("#161B26");

	private static readonly Color Track = ColorTranslator.FromHtml("#3A4458");

	private static readonly Color Halo = Color.FromArgb(235, 8, 10, 16);

	private static readonly Color BarWarn = ColorTranslator.FromHtml("#F59E0B");

	private static readonly Color BarCrit = ColorTranslator.FromHtml("#EF4444");

	private static readonly Color BarNeutral = ColorTranslator.FromHtml("#60A5FA");

	private const int SystemTrayServiceHistory = 30;

	private static readonly Color W11Green = ColorTranslator.FromHtml("#107C41");

	private static readonly Color W11Yellow = ColorTranslator.FromHtml("#FFA900");

	private static readonly Color W11Red = ColorTranslator.FromHtml("#E81123");

	private static readonly Color W11Shell = ColorTranslator.FromHtml("#202020");

	public static string MenuFontName => FontFor(TrayFont.SegoeUi).Family.Name;

	public static int IconPx
	{
		get
		{
			if (TaskbarDock.TryGetScale(out var scale))
			{
				return TrayPopupPlacement.TrayIconPx(scale);
			}
			int val = 32;
			try
			{
				val = SystemInformation.SmallIconSize.Width;
			}
			catch (Exception ex)
			{
				Diag.Silent("SystemTrayService.Catch", ex);
			}
			return Math.Max(16, Math.Min(64, val));
		}
	}

	private static (FontFamily Family, FontStyle Style) FontFor(TrayFont which)
	{
		lock (Gate)
		{
			if (Fonts.TryGetValue(which, out (FontFamily, FontStyle) value))
			{
				return value;
			}
			string[] array = which switch
			{
				TrayFont.Bahnschrift => new string[4] { "Bahnschrift SemiBold Condensed", "Bahnschrift Condensed", "Bahnschrift", "Segoe UI" }, 
				TrayFont.Consolas => new string[3] { "Consolas", "Cascadia Mono", "Courier New" }, 
				TrayFont.Arial => new string[2] { "Arial", "Segoe UI" }, 
				TrayFont.Tahoma => new string[3] { "Tahoma", "Verdana", "Segoe UI" }, 
				_ => new string[3] { "Segoe UI", "Tahoma", "Arial" }, 
			};
			FontFamily fontFamily = null;
			FontStyle item = FontStyle.Bold;
			string[] array2 = array;
			foreach (string name in array2)
			{
				try
				{
					FontFamily fontFamily2 = new FontFamily(name);
					if (fontFamily2.IsStyleAvailable(FontStyle.Bold))
					{
						fontFamily = fontFamily2;
						item = FontStyle.Bold;
						break;
					}
					if (fontFamily2.IsStyleAvailable(FontStyle.Regular))
					{
						fontFamily = fontFamily2;
						item = FontStyle.Regular;
						break;
					}
					fontFamily2.Dispose();
				}
				catch (ArgumentException ex)
				{
					Diag.Silent("SystemTrayService.Catch", ex);
				}
			}
			if (fontFamily == null)
			{
				fontFamily = FontFamily.GenericSansSerif;
				item = FontStyle.Bold;
			}
			(FontFamily, FontStyle) tuple = (fontFamily, item);
			Fonts[which] = tuple;
			return tuple;
		}
	}

	public static void DisposeShared()
	{
		lock (Gate)
		{
			foreach (var value in Fonts.Values)
			{
				try
				{
					if (value.Family != FontFamily.GenericSansSerif)
					{
						value.Family.Dispose();
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("SystemTrayService.Catch", ex);
				}
			}
			Fonts.Clear();
		}
	}

	public static bool IsTaskbarLight()
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize");
			return registryKey?.GetValue("SystemUsesLightTheme") is int num && num != 0;
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static Color FixedColor(bool light)
	{
		int num = (light ? 1 : 0);
		return AppSettings.TrayFixedColor switch
		{
			TrayFixedColor.Cyan => TxtCyan[num], 
			TrayFixedColor.Green => TxtOk[num], 
			TrayFixedColor.Yellow => TxtYellow[num], 
			TrayFixedColor.Orange => TxtOrange[num], 
			TrayFixedColor.Pink => TxtPink[num], 
			TrayFixedColor.Blue => TxtBlue[num], 
			_ => TxtNeutral[num], 
		};
	}

	public static Color TextColorFor(TrayMetricValue v, bool lightBackground)
	{
		if (AppSettings.TrayColorMode == TrayColorMode.Fixed)
		{
			return FixedColor(lightBackground);
		}
		int num = (lightBackground ? 1 : 0);
		if (v != null && (v.Metric == TrayMetric.NetDown || v.Metric == TrayMetric.DiskRead))
		{
			return TxtCyan[num];
		}
		if (v != null && (v.Metric == TrayMetric.NetUp || v.Metric == TrayMetric.DiskWrite))
		{
			return TxtOrange[num];
		}
		return (v?.Level ?? (-1)) switch
		{
			0 => TxtOk[num], 
			1 => TxtWarn[num], 
			2 => TxtCrit[num], 
			_ => TxtNeutral[num], 
		};
	}

	public static Color TileColorFor(TrayMetricValue v)
	{
		if (AppSettings.TrayColorMode == TrayColorMode.Fixed)
		{
			if (AppSettings.TrayFixedColor != TrayFixedColor.Auto)
			{
				return FixedColor(light: true);
			}
			return TileOk;
		}
		if (v != null && IsFlow(v.Metric))
		{
			if (!(v.Short == "--"))
			{
				return FlowTile(v.Metric);
			}
			return TileNone;
		}
		switch (v?.Level ?? (-1))
		{
		case 2:
			return TileCrit;
		case 1:
			return TileWarn;
		default:
			if (v == null || !(v.Short != "--"))
			{
				return TileNone;
			}
			return CategoryTile(v.Metric);
		}
	}

	public static Color CategoryTile(TrayMetric m)
	{
		switch (m)
		{
		case TrayMetric.CpuLoad:
		case TrayMetric.CpuTemp:
		case TrayMetric.CpuClock:
		case TrayMetric.CpuPower:
			return ColorTranslator.FromHtml("#2563EB");
		case TrayMetric.RamUsage:
		case TrayMetric.RamFree:
		case TrayMetric.RamUsedGb:
			return ColorTranslator.FromHtml("#7C3AED");
		case TrayMetric.GpuTemp:
		case TrayMetric.GpuLoad:
			return ColorTranslator.FromHtml("#059669");
		case TrayMetric.NpuLoad:
			return ColorTranslator.FromHtml("#0891B2");
		case TrayMetric.BatteryPercent:
		case TrayMetric.BatteryPower:
		case TrayMetric.BatteryTime:
			return BatGreen;
		case TrayMetric.FanRpm:
			return ColorTranslator.FromHtml("#0E7490");
		case TrayMetric.DiskTemp:
			return ColorTranslator.FromHtml("#B45309");
		case TrayMetric.Clock:
			return ColorTranslator.FromHtml("#475569");
		case TrayMetric.NetDown:
		case TrayMetric.NetUp:
		case TrayMetric.NetTotal:
		case TrayMetric.DiskRead:
		case TrayMetric.DiskWrite:
			return FlowTile(m);
		default:
			return TileOk;
		}
	}

	private static Color CategoryLine(TrayMetric m)
	{
		switch (m)
		{
		case TrayMetric.CpuLoad:
		case TrayMetric.CpuTemp:
		case TrayMetric.CpuClock:
		case TrayMetric.CpuPower:
			return ColorTranslator.FromHtml("#60A5FA");
		case TrayMetric.RamUsage:
		case TrayMetric.RamFree:
		case TrayMetric.RamUsedGb:
			return ColorTranslator.FromHtml("#A78BFA");
		case TrayMetric.GpuTemp:
		case TrayMetric.GpuLoad:
			return ColorTranslator.FromHtml("#34D399");
		case TrayMetric.NpuLoad:
			return ColorTranslator.FromHtml("#22D3EE");
		case TrayMetric.BatteryPercent:
		case TrayMetric.BatteryPower:
		case TrayMetric.BatteryTime:
			return ColorTranslator.FromHtml("#4ADE80");
		case TrayMetric.FanRpm:
			return ColorTranslator.FromHtml("#67E8F9");
		default:
			return BarNeutral;
		}
	}

	private static Color Lighten(Color c, float f)
	{
		return Color.FromArgb(c.A, (int)((float)(int)c.R + (float)(255 - c.R) * f), (int)((float)(int)c.G + (float)(255 - c.G) * f), (int)((float)(int)c.B + (float)(255 - c.B) * f));
	}

	public static Color BatteryLevelColor(int percent, bool charging, WindowsBatteryLevels th)
	{
		if (percent >= 30)
		{
			return BatGreen;
		}
		if (percent >= 15)
		{
			return BatOrange;
		}
		return BatRed;
	}

	private static bool IsFlow(TrayMetric m)
	{
		if (m != TrayMetric.NetDown && m != TrayMetric.NetUp && m != TrayMetric.NetTotal && m != TrayMetric.DiskRead)
		{
			return m == TrayMetric.DiskWrite;
		}
		return true;
	}

	private static Color FlowTile(TrayMetric m)
	{
		return m switch
		{
			TrayMetric.NetDown => ColorTranslator.FromHtml("#0284C7"), 
			TrayMetric.NetUp => ColorTranslator.FromHtml("#EA580C"), 
			TrayMetric.NetTotal => ColorTranslator.FromHtml("#4F46E5"), 
			TrayMetric.DiskRead => ColorTranslator.FromHtml("#0F766E"), 
			_ => ColorTranslator.FromHtml("#BE185D"), 
		};
	}

	private static Color FlowLine(TrayMetric m)
	{
		return m switch
		{
			TrayMetric.NetDown => ColorTranslator.FromHtml("#38BDF8"), 
			TrayMetric.NetUp => ColorTranslator.FromHtml("#FB923C"), 
			TrayMetric.NetTotal => ColorTranslator.FromHtml("#A5B4FC"), 
			TrayMetric.DiskRead => ColorTranslator.FromHtml("#2DD4BF"), 
			_ => ColorTranslator.FromHtml("#F472B6"), 
		};
	}

	public static Color LevelLineColor(TrayMetricValue v)
	{
		if (AppSettings.TrayColorMode == TrayColorMode.Fixed)
		{
			if (AppSettings.TrayFixedColor != TrayFixedColor.Auto)
			{
				return FixedColor(light: false);
			}
			return BarNeutral;
		}
		if (v != null && IsFlow(v.Metric))
		{
			return FlowLine(v.Metric);
		}
		switch (v?.Level ?? (-1))
		{
		case 1:
			return BarWarn;
		case 2:
			return BarCrit;
		default:
			if (v == null)
			{
				return BarNeutral;
			}
			return CategoryLine(v.Metric);
		}
	}

	public static Color AlternateColor(TrayMetricValue v)
	{
		if (v == null || v.Short == "--")
		{
			return TileNone;
		}
		if (AppSettings.TrayColorMode == TrayColorMode.Fixed || v.Metric == TrayMetric.CpuTemp || v.Metric == TrayMetric.GpuTemp || v.Metric == TrayMetric.DiskTemp || IsFlow(v.Metric))
		{
			return TileColorFor(v);
		}
		if (v.Level == 2)
		{
			return TileCrit;
		}
		switch (v.Metric)
		{
		case TrayMetric.CpuLoad:
		case TrayMetric.CpuClock:
		case TrayMetric.CpuPower:
			return ColorTranslator.FromHtml("#2563EB");
		case TrayMetric.RamUsage:
		case TrayMetric.RamFree:
		case TrayMetric.RamUsedGb:
			return ColorTranslator.FromHtml("#7C3AED");
		case TrayMetric.GpuLoad:
			return ColorTranslator.FromHtml("#059669");
		case TrayMetric.NpuLoad:
			return ColorTranslator.FromHtml("#0891B2");
		case TrayMetric.BatteryPercent:
		case TrayMetric.BatteryPower:
		case TrayMetric.BatteryTime:
			return BatGreen;
		default:
			return ColorTranslator.FromHtml("#475569");
		}
	}

	private static double ScaleFloor(TrayMetric m)
	{
		switch (m)
		{
		case TrayMetric.NetDown:
		case TrayMetric.NetUp:
		case TrayMetric.NetTotal:
			if (!AppSettings.TraySpeedBits)
			{
				return 0.125;
			}
			return 1.0;
		case TrayMetric.DiskRead:
		case TrayMetric.DiskWrite:
			return 1.0;
		case TrayMetric.BatteryPower:
		case TrayMetric.CpuPower:
			return 15.0;
		case TrayMetric.FanRpm:
			return 2000.0;
		case TrayMetric.CpuClock:
			return 5.0;
		case TrayMetric.BatteryTime:
			return 300.0;
		case TrayMetric.RamFree:
		case TrayMetric.RamUsedGb:
			return 16.0;
		default:
			return 1.0;
		}
	}

	public static float Fraction(TrayMetricValue v, IReadOnlyList<double> hist)
	{
		if (v == null || double.IsNaN(v.Raw))
		{
			return -1f;
		}
		double val;
		switch (v.Metric)
		{
		case TrayMetric.CpuLoad:
		case TrayMetric.RamUsage:
		case TrayMetric.GpuLoad:
		case TrayMetric.BatteryPercent:
		case TrayMetric.NpuLoad:
			val = v.Raw / 100.0;
			break;
		case TrayMetric.CpuTemp:
		case TrayMetric.GpuTemp:
		case TrayMetric.DiskTemp:
			val = (v.Raw - 30.0) / 70.0;
			break;
		case TrayMetric.Clock:
			return -1f;
		default:
		{
			double num = v.Raw;
			if (hist != null)
			{
				foreach (double item in hist)
				{
					if (item > num)
					{
						num = item;
					}
				}
			}
			val = v.Raw / Math.Max(num, ScaleFloor(v.Metric));
			break;
		}
		}
		return (float)Math.Max(0.0, Math.Min(1.0, val));
	}

	public static float[] NormalizeHistory(TrayMetricValue v, IReadOnlyList<double> hist)
	{
		if (hist == null || hist.Count == 0)
		{
			return null;
		}
		double num = ScaleFloor(v?.Metric ?? TrayMetric.None);
		foreach (double item in hist)
		{
			if (item > num)
			{
				num = item;
			}
		}
		if (v != null && (v.Metric == TrayMetric.CpuLoad || v.Metric == TrayMetric.GpuLoad || v.Metric == TrayMetric.RamUsage || v.Metric == TrayMetric.BatteryPercent || v.Metric == TrayMetric.NpuLoad))
		{
			num = 100.0;
		}
		float[] array = new float[hist.Count];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = (float)Math.Max(0.0, Math.Min(1.0, hist[i] / num));
		}
		return array;
	}

	public static string BigText(TrayMetricValue v)
	{
		string text = ((v != null && !string.IsNullOrEmpty(v.Short)) ? v.Short : "--");
		if (IconPx < 24 && text.Length > 1)
		{
			text = text.TrimEnd(new char[2] { '%', '°' });
		}
		if (text.Length != 0)
		{
			return text;
		}
		return "--";
	}

	private static float BigInk()
	{
		if (AppSettings.TrayTextSize != TrayTextSize.Normal)
		{
			if (AppSettings.TrayTextSize != TrayTextSize.Large)
			{
				return 1f;
			}
			return 0.9f;
		}
		return 0.78f;
	}

	public static TrayFace Face(TrayIconSlot s, TrayMetricValue v1, TrayMetricValue v2, float[] hist, bool light, long nowMs)
	{
		TrayFace trayFace = new TrayFace
		{
			Kind = s.Kind,
			Light = light,
			Bg = s.Background,
			Image = (s.CustomImage ?? "")
		};
		if (v1 == null)
		{
			v1 = TrayMetricValue.Missing(s.Metric1);
		}
		switch (s.Kind)
		{
		case TrayIconKind.Tile:
			trayFace.Text1 = BigText(v1);
			trayFace.Fill = TileColorFor(v1);
			break;
		case TrayIconKind.Alternate:
		{
			TrayMetricValue v3 = ((v2 != null && nowMs / 3000 % 2 == 1) ? v2 : v1);
			trayFace.Text1 = BigText(v3);
			trayFace.Fill = AlternateColor(v3);
			break;
		}
		case TrayIconKind.Bar:
		case TrayIconKind.Gauge:
			trayFace.Text1 = BigText(v1);
			trayFace.Fill = LevelLineColor(v1);
			trayFace.Frac = v1.Frac;
			break;
		case TrayIconKind.Graph:
			trayFace.Text1 = BigText(v1);
			trayFace.Fill = LevelLineColor(v1);
			trayFace.Hist = hist;
			break;
		case TrayIconKind.Custom:
			trayFace.Text1 = BigText(v1);
			trayFace.Fill = TileColorFor(v1);
			break;
		default:
		{
			bool lightBackground = s.Background == TrayBackground.Light || ((s.Background == TrayBackground.None) & light);
			bool flag = s.Kind == TrayIconKind.Text2 && v2 != null;
			trayFace.Text1 = v1.Prefix + (flag ? BigText(v1) : v1.Short);
			trayFace.C1 = TextColorFor(v1, lightBackground);
			if (flag)
			{
				trayFace.Text2 = v2.Prefix + BigText(v2);
				trayFace.C2 = TextColorFor(v2, lightBackground);
			}
			trayFace.Kind = (flag ? TrayIconKind.Text2 : TrayIconKind.Text1);
			break;
		}
		}
		return trayFace;
	}

	public static Bitmap DrawBar(string text, float frac, Color bar)
	{
		int iconPx = IconPx;
		(FontFamily, FontStyle) tuple = FontFor(AppSettings.TrayFont);
		Bitmap result = NewPixelCanvas(iconPx, out var g);
		try
		{
			using (GraphicsPath path = RoundedRect(new RectangleF(0f, 0f, iconPx, iconPx), (float)iconPx * 0.2f))
			{
				using SolidBrush brush = new SolidBrush(Panel);
				g.FillPath(brush, path);
			}
			int num = ((iconPx >= 20) ? 3 : 2);
			int num2 = Math.Max(2, (int)Math.Round((float)iconPx * 0.14f));
			int num3 = iconPx - 1 - num;
			int num4 = iconPx - 2 * num2;
			SmoothingMode smoothingMode = g.SmoothingMode;
			g.SmoothingMode = SmoothingMode.None;
			using (SolidBrush brush2 = new SolidBrush(Track))
			{
				g.FillRectangle(brush2, num2, num3, num4, num);
			}
			if (frac > 0f)
			{
				int width = Math.Max(1, (int)Math.Round((float)num4 * Math.Min(1f, frac)));
				using SolidBrush brush3 = new SolidBrush(bar);
				g.FillRectangle(brush3, num2, num3, width, num);
			}
			g.SmoothingMode = smoothingMode;
			DrawSharpLines(box: new RectangleF(1f, 1f, (float)iconPx - 2f, (float)num3 - 2f), g: g, lines: new string[1] { text ?? "--" }, colors: new Color[1] { Color.White }, family: tuple.Item1, style: tuple.Item2, inkFraction: BigInk(), minAspectOverride: 0.5f);
			return result;
		}
		finally
		{
			g.Dispose();
		}
	}

	public static Bitmap DrawGraph(string text, float[] hist, Color line)
	{
		int iconPx = IconPx;
		(FontFamily, FontStyle) tuple = FontFor(AppSettings.TrayFont);
		Bitmap result = NewPixelCanvas(iconPx, out var g);
		try
		{
			using (GraphicsPath path = RoundedRect(new RectangleF(0f, 0f, iconPx, iconPx), (float)iconPx * 0.2f))
			{
				using (SolidBrush brush = new SolidBrush(Panel))
				{
					g.FillPath(brush, path);
				}
				if (hist != null && hist.Length != 0)
				{
					g.SetClip(path, CombineMode.Replace);
					float num = (float)iconPx / 29f;
					int num2 = hist.Length;
					List<PointF> list = new List<PointF>(num2 + 2);
					for (int i = 0; i < num2; i++)
					{
						float x = (float)iconPx - (float)(num2 - 1 - i) * num;
						float y = (float)iconPx - 0.5f - hist[i] * ((float)iconPx - 2f);
						list.Add(new PointF(x, y));
					}
					if (num2 == 1)
					{
						list.Insert(0, new PointF(list[0].X - num, list[0].Y));
					}
					List<PointF> list2 = new List<PointF>(list)
					{
						new PointF(list[list.Count - 1].X, iconPx),
						new PointF(list[0].X, iconPx)
					};
					using (SolidBrush brush2 = new SolidBrush(Color.FromArgb(170, line)))
					{
						g.FillPolygon(brush2, list2.ToArray());
					}
					using (Pen pen = new Pen(line, Math.Max(1f, (float)iconPx / 16f))
					{
						LineJoin = LineJoin.Round
					})
					{
						g.DrawLines(pen, list.ToArray());
					}
					g.ResetClip();
				}
			}
			DrawHaloText(g, text ?? "--", new RectangleF(1f, 1f, (float)iconPx - 2f, (float)iconPx - 2f), Color.White, Halo, tuple.Item1, tuple.Item2, BigInk(), (iconPx < 24) ? 1.2f : Math.Max(1.5f, (float)iconPx / 14f));
			return result;
		}
		finally
		{
			g.Dispose();
		}
	}

	public static Bitmap DrawGauge(string text, float frac, Color ring)
	{
		int iconPx = IconPx;
		(FontFamily, FontStyle) tuple = FontFor(AppSettings.TrayFont);
		Bitmap result = NewPixelCanvas(iconPx, out var g);
		try
		{
			float num = Math.Max(2f, (float)Math.Round((float)iconPx / 8f));
			using (SolidBrush brush = new SolidBrush(Panel))
			{
				g.FillEllipse(brush, 0f, 0f, iconPx, iconPx);
			}
			RectangleF rect = new RectangleF(num / 2f, num / 2f, (float)iconPx - num, (float)iconPx - num);
			using (Pen pen = new Pen(Track, num))
			{
				g.DrawEllipse(pen, rect);
			}
			if (frac > 0f)
			{
				using Pen pen2 = new Pen(ring, num)
				{
					StartCap = LineCap.Round,
					EndCap = LineCap.Round
				};
				g.DrawArc(pen2, rect, -90f, Math.Max(6f, 360f * Math.Min(1f, frac)));
			}
			float num2 = num + 1f;
			DrawSharpLines(g, new string[1] { text ?? "--" }, new Color[1] { Color.White }, new RectangleF(num2, num2, (float)iconPx - 2f * num2, (float)iconPx - 2f * num2), tuple.Item1, tuple.Item2, BigInk(), 0.5f);
			return result;
		}
		finally
		{
			g.Dispose();
		}
	}

	public static Bitmap DrawCustom(string imageName, string text, Color fallback)
	{
		Bitmap image = TrayDesignStore.GetImage(imageName);
		if (image == null)
		{
			return DrawTile(text, fallback);
		}
		int iconPx = IconPx;
		(FontFamily, FontStyle) tuple = FontFor(AppSettings.TrayFont);
		Bitmap result = NewPixelCanvas(iconPx, out var g);
		try
		{
			g.InterpolationMode = InterpolationMode.HighQualityBicubic;
			g.DrawImage(image, new Rectangle(0, 0, iconPx, iconPx));
			DrawHaloText(g, text ?? "--", new RectangleF(1f, 1f, (float)iconPx - 2f, (float)iconPx - 2f), Color.White, Halo, tuple.Item1, tuple.Item2, BigInk() * 0.94f, Math.Max(2f, (float)iconPx / 8f));
			return result;
		}
		finally
		{
			g.Dispose();
		}
	}

	private static void DrawHaloText(Graphics g, string text, RectangleF box, Color fore, Color halo, FontFamily family, FontStyle style, float inkFraction, float haloWidth)
	{
		if (string.IsNullOrEmpty(text) || box.Width <= 0f || box.Height <= 0f)
		{
			return;
		}
		StringFormat genericTypographic = StringFormat.GenericTypographic;
		float num = Math.Max(4f, (float)Math.Floor(box.Height * inkFraction + 0.01f));
		int num2 = 4;
		RectangleF empty = RectangleF.Empty;
		for (int num3 = (int)Math.Ceiling(box.Height * 2f) + 2; num3 >= 4; num3--)
		{
			empty = InkBounds(text, family, style, num3, genericTypographic);
			if (!(empty.Height > num + 0.01f) && (empty.Width <= box.Width + 0.01f || empty.Width * 0.5f <= box.Width + 0.01f))
			{
				num2 = num3;
				break;
			}
		}
		empty = InkBounds(text, family, style, num2, genericTypographic);
		if (empty.Width <= 0f || empty.Height <= 0f)
		{
			return;
		}
		float num4 = ((empty.Width > box.Width) ? (box.Width / empty.Width) : 1f);
		float offsetY = (float)Math.Round(box.Y + (box.Height - empty.Height) / 2f);
		float offsetX = (float)Math.Round(box.X + (box.Width - empty.Width * num4) / 2f);
		SmoothingMode smoothingMode = g.SmoothingMode;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		using (GraphicsPath graphicsPath = new GraphicsPath())
		{
			using Matrix matrix = new Matrix();
			graphicsPath.AddString(text, family, (int)style, num2, new PointF(0f, 0f), genericTypographic);
			matrix.Translate(0f - empty.X, 0f - empty.Y);
			matrix.Scale(num4, 1f, MatrixOrder.Append);
			matrix.Translate(offsetX, offsetY, MatrixOrder.Append);
			graphicsPath.Transform(matrix);
			using (Pen pen = new Pen(halo, haloWidth)
			{
				LineJoin = LineJoin.Round
			})
			{
				g.DrawPath(pen, graphicsPath);
			}
			using SolidBrush brush = new SolidBrush(fore);
			g.FillPath(brush, graphicsPath);
		}
		g.SmoothingMode = smoothingMode;
	}

	public static Bitmap DrawBattery(int percent, bool charging, bool lightTaskbar, Color level)
	{
		if (AppSettings.TrayBatteryStyle != TrayBatteryStyle.Block)
		{
			return DrawBatteryWindows(percent, charging, lightTaskbar, level);
		}
		return DrawBatteryBlock(percent, charging, lightTaskbar, level);
	}

	public static Bitmap DrawBatteryWindows(int percent, bool charging, bool lightTaskbar, Color level)
	{
		percent = Math.Max(0, Math.Min(100, percent));
		int iconPx = IconPx;
		Color color = (lightTaskbar ? W11Shell : Color.White);
		Color color2;
		if (charging)
		{
			color2 = W11Green;
		}
		else if (percent <= 5)
		{
			color2 = W11Red;
		}
		else
		{
			color2 = ((percent <= 20) ? W11Yellow : color);
		}
		int num = ((iconPx >= 32) ? 3 : 2);
		int num2 = iconPx - num;
		int num3 = (int)Math.Round((double)num2 * 0.7 / 2.0) * 2;
		int num4 = (iconPx - num3) / 2;
		int num5 = ((iconPx < 24) ? 1 : 2);
		int num6 = ((iconPx < 32) ? 1 : 2);
		float num7 = (float)num3 * 0.3f;
		int num8 = num5 + num6;
		float num9 = num2 - 2 * num8;
		float num10 = num3 - 2 * num8;
		int num11 = (int)Math.Round((double)(num9 * (float)percent) / 100.0);
		if (percent > 0 && num11 < 1)
		{
			num11 = 1;
		}
		Bitmap result = NewPixelCanvas(iconPx, out var g);
		try
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using (Pen pen = new Pen(color, num5))
			{
				using GraphicsPath path = RoundedRect(new RectangleF((float)num5 / 2f, (float)num4 + (float)num5 / 2f, num2 - num5, num3 - num5), Math.Max(1f, num7 - (float)num5 / 2f));
				g.DrawPath(pen, path);
			}
			int num12 = Math.Max(3, (int)Math.Round((double)num3 * 0.42 / 2.0) * 2);
			using (SolidBrush brush = new SolidBrush(color))
			{
				using GraphicsPath path2 = RoundedRect(new RectangleF(num2 - 1, (float)num4 + (float)(num3 - num12) / 2f, num + 1, num12), Math.Min(1.2f, (float)num / 2f + 0.2f));
				g.FillPath(brush, path2);
			}
			if (num11 > 0)
			{
				using SolidBrush brush2 = new SolidBrush(color2);
				using GraphicsPath path3 = RoundedRect(new RectangleF(num8, num4 + num8, num11, num10), Math.Min(Math.Max(0.8f, num7 - (float)num8), Math.Min(num11, num10) / 2f));
				g.FillPath(brush2, path3);
			}
			if (charging)
			{
				float num13 = Math.Min(iconPx, (float)num3 + ((iconPx >= 24) ? 4f : 2f));
				float num14 = num13 * 0.62f;
				float num15 = (float)num2 / 2f;
				float num16 = (float)num4 + (float)num3 / 2f;
				PointF[] array = new PointF[6]
				{
					new PointF(0.66f, 0f),
					new PointF(0.1f, 0.56f),
					new PointF(0.44f, 0.56f),
					new PointF(0.32f, 1f),
					new PointF(0.9f, 0.4f),
					new PointF(0.55f, 0.4f)
				};
				PointF[] array2 = new PointF[array.Length];
				for (int i = 0; i < array.Length; i++)
				{
					array2[i] = new PointF(num15 - num14 / 2f + array[i].X * num14, num16 - num13 / 2f + array[i].Y * num13);
				}
				if (iconPx >= 24)
				{
					float width = ((iconPx >= 32) ? 4f : 3f);
					g.CompositingMode = CompositingMode.SourceCopy;
					using (Pen pen2 = new Pen(Color.Transparent, width)
					{
						LineJoin = LineJoin.Round
					})
					{
						using SolidBrush brush3 = new SolidBrush(Color.Transparent);
						g.FillPolygon(brush3, array2);
						g.DrawPolygon(pen2, array2);
					}
					g.CompositingMode = CompositingMode.SourceOver;
					using SolidBrush brush4 = new SolidBrush(color);
					g.FillPolygon(brush4, array2);
				}
				else
				{
					GraphicsState gstate = g.Save();
					using (SolidBrush brush5 = new SolidBrush(color))
					{
						g.FillPolygon(brush5, array2);
					}
					if (num11 > 0)
					{
						g.SetClip(new RectangleF(num8, num4 + num8, num11, num10));
						using SolidBrush brush6 = new SolidBrush(Color.White);
						g.FillPolygon(brush6, array2);
					}
					g.Restore(gstate);
				}
			}
		}
		finally
		{
			g.Dispose();
		}
		return result;
	}

	public static Bitmap DrawBatteryNumber(int percent, bool charging, bool lightTaskbar)
	{
		percent = Math.Max(0, Math.Min(100, percent));
		int iconPx = IconPx;
		int num = iconPx * 4;
		(FontFamily, FontStyle) tuple = FontFor(AppSettings.TrayFont);
		Color baseColor = (lightTaskbar ? W11Shell : Color.White);
		string s = percent.ToString(CultureInfo.InvariantCulture);
		float num2;
		if (AppSettings.TrayTextSize != TrayTextSize.Normal)
		{
			num2 = ((AppSettings.TrayTextSize == TrayTextSize.Large) ? 0.72f : 0.82f);
		}
		else
		{
			num2 = 0.62f;
		}
		Bitmap bitmap = new Bitmap(iconPx, iconPx, PixelFormat.Format32bppArgb);
		bitmap.SetResolution(96f, 96f);
		using GraphicsPath graphicsPath = new GraphicsPath();
		Graphics g;
		using Bitmap bitmap2 = NewPixelCanvas(num, out g);
		try
		{
			graphicsPath.AddString(s, tuple.Item1, (int)tuple.Item2, 100f, PointF.Empty, StringFormat.GenericTypographic);
			RectangleF bounds = graphicsPath.GetBounds();
			if (bounds.Width > 0f && bounds.Height > 0f)
			{
				float num3 = (iconPx - 1) * 4;
				float num4 = Math.Max(5f, (float)Math.Round((float)iconPx * num2)) * 4f / bounds.Height;
				float num5 = num4;
				if (bounds.Width * num5 > num3)
				{
					num5 = num3 / bounds.Width;
					if (num5 < num4 * 0.62f)
					{
						num4 = num5 / 0.62f;
					}
				}
				int num6 = Math.Max(5, (int)Math.Round(bounds.Height * num4 / 4f));
				num4 = (float)num6 * 4f / bounds.Height;
				num5 = Math.Min(num5, num3 / bounds.Width);
				float offsetX = ((float)num - bounds.Width * num5) / 2f;
				float offsetY = (iconPx - num6) / 2 * 4;
				using (Matrix matrix = new Matrix())
				{
					matrix.Translate(0f - bounds.X, 0f - bounds.Y);
					matrix.Scale(num5, num4, MatrixOrder.Append);
					matrix.Translate(offsetX, offsetY, MatrixOrder.Append);
					graphicsPath.Transform(matrix);
				}
				using SolidBrush brush = new SolidBrush(Color.White);
				g.FillPath(brush, graphicsPath);
			}
		}
		finally
		{
			g.Dispose();
		}
		for (int i = 0; i < iconPx; i++)
		{
			for (int j = 0; j < iconPx; j++)
			{
				int num7 = 0;
				for (int k = 0; k < 4; k++)
				{
					for (int l = 0; l < 4; l++)
					{
						num7 += bitmap2.GetPixel(j * 4 + l, i * 4 + k).A;
					}
				}
				if (num7 != 0)
				{
					double x = (double)num7 / 4080.0;
					int val = (int)Math.Round(255.0 * Math.Pow(x, lightTaskbar ? 0.9 : 0.8));
					bitmap.SetPixel(j, i, Color.FromArgb(Math.Min(255, val), baseColor));
				}
			}
		}
		return bitmap;
	}

	public static Bitmap DrawBatteryBlock(int percent, bool charging, bool lightTaskbar, Color level)
	{
		percent = Math.Max(0, Math.Min(100, percent));
		int iconPx = IconPx;
		(FontFamily, FontStyle) tuple = FontFor(AppSettings.TrayFont);
		Bitmap result = NewPixelCanvas(iconPx, out var g);
		try
		{
			float num = Math.Max(2f, (float)Math.Round((float)iconPx / 8f));
			float num2 = (float)Math.Round((float)iconPx * 0.44f);
			if ((iconPx - (int)num2) % 2 != 0)
			{
				num2++;
			}
			RectangleF r = new RectangleF(0f, num, iconPx, (float)iconPx - num);
			float num3 = Math.Max(2f, (float)iconPx * 0.2f);
			float num4 = (charging ? Math.Max(1f, (float)Math.Round((float)iconPx / 16f)) : 0f);
			using (GraphicsPath path = RoundedRect(new RectangleF(((float)iconPx - num2) / 2f, 0f, num2, num + 1f), Math.Min(1.5f, num / 2f)))
			{
				using SolidBrush brush = new SolidBrush(charging ? ChargeYellow : level);
				g.FillPath(brush, path);
			}
			using (GraphicsPath path2 = RoundedRect(r, num3))
			{
				using SolidBrush brush2 = new SolidBrush(charging ? ChargeYellow : level);
				g.FillPath(brush2, path2);
			}
			if (charging)
			{
				using GraphicsPath path3 = RoundedRect(new RectangleF(r.X + num4, r.Y + num4, r.Width - 2f * num4, r.Height - 2f * num4), Math.Max(1f, num3 - num4));
				using SolidBrush brush3 = new SolidBrush(level);
				g.FillPath(brush3, path3);
			}
			float num5 = (charging ? num4 : 1f);
			RectangleF box = new RectangleF(num5, r.Y + num5, (float)iconPx - 2f * num5, r.Height - 2f * num5);
			float inkFraction;
			if (AppSettings.TrayTextSize != TrayTextSize.Normal)
			{
				inkFraction = ((AppSettings.TrayTextSize == TrayTextSize.Large) ? 0.9f : 1f);
			}
			else
			{
				inkFraction = 0.78f;
			}
			DrawSharpLines(g, new string[1] { percent.ToString(CultureInfo.InvariantCulture) }, new Color[1] { Color.White }, box, tuple.Item1, tuple.Item2, inkFraction, 0.5f);
			return result;
		}
		finally
		{
			g.Dispose();
		}
	}

	public static Bitmap DrawTile(string text, Color fill)
	{
		int iconPx = IconPx;
		(FontFamily, FontStyle) tuple = FontFor(AppSettings.TrayFont);
		Bitmap result = NewPixelCanvas(iconPx, out var g);
		try
		{
			float radius = (float)iconPx * 0.19f;
			using (GraphicsPath path = RoundedRect(new RectangleF(0f, 0f, iconPx, iconPx), radius))
			{
				using LinearGradientBrush brush = new LinearGradientBrush(new RectangleF(0f, 0f, iconPx, iconPx), Lighten(fill, 0.16f), fill, 90f);
				g.FillPath(brush, path);
			}
			Color color = ((0.299 * (double)(int)fill.R + 0.587 * (double)(int)fill.G + 0.114 * (double)(int)fill.B > 160.0) ? ColorTranslator.FromHtml("#14100A") : Color.White);
			string text2 = text ?? "--";
			if (iconPx < 24 && text2.Length > 2)
			{
				text2 = text2.TrimEnd(new char[2] { '°', '%' });
			}
			float num = Math.Max(1f, (float)iconPx / 16f);
			float inkFraction;
			if (AppSettings.TrayTextSize != TrayTextSize.Normal)
			{
				inkFraction = ((AppSettings.TrayTextSize == TrayTextSize.Large) ? 0.82f : 0.9f);
			}
			else
			{
				inkFraction = 0.72f;
			}
			DrawSharpLines(g, new string[1] { text2 }, new Color[1] { color }, new RectangleF(num, num, (float)iconPx - 2f * num, (float)iconPx - 2f * num), tuple.Item1, tuple.Item2, inkFraction);
			return result;
		}
		finally
		{
			g.Dispose();
		}
	}

	public static Bitmap DrawText(string line1, Color color1, string line2, Color color2, bool lightTaskbar, TrayBackground bg)
	{
		int iconPx = IconPx;
		(FontFamily, FontStyle) tuple = FontFor(AppSettings.TrayFont);
		Bitmap result = NewPixelCanvas(iconPx, out var g);
		try
		{
			if (bg != TrayBackground.None)
			{
				Color color3 = ((bg == TrayBackground.Dark) ? Color.FromArgb(235, 27, 31, 39) : Color.FromArgb(240, 245, 245, 245));
				using GraphicsPath path = RoundedRect(new RectangleF(0f, 0f, iconPx, iconPx), (float)iconPx * 0.18f);
				using SolidBrush brush = new SolidBrush(color3);
				g.FillPath(brush, path);
			}
			float num = ((bg != TrayBackground.None) ? 1f : 0f);
			RectangleF box = new RectangleF(num, num, (float)iconPx - 2f * num, (float)iconPx - 2f * num);
			if (string.IsNullOrEmpty(line2))
			{
				DrawSharpLines(g, new string[1] { line1 ?? "--" }, new Color[1] { color1 }, box, tuple.Item1, tuple.Item2, InkFraction());
			}
			else
			{
				DrawSharpLines(g, new string[2]
				{
					line1 ?? "--",
					line2
				}, new Color[2] { color1, color2 }, box, tuple.Item1, tuple.Item2, InkFraction());
			}
		}
		finally
		{
			g.Dispose();
		}
		return result;
	}

	private static float InkFraction()
	{
		return AppSettings.TrayTextSize switch
		{
			TrayTextSize.Normal => 0.75f, 
			TrayTextSize.Large => 0.9f, 
			_ => 1f, 
		};
	}

	private static Bitmap NewPixelCanvas(int px, out Graphics g)
	{
		Bitmap bitmap = new Bitmap(px, px, PixelFormat.Format32bppArgb);
		bitmap.SetResolution(96f, 96f);
		g = Graphics.FromImage(bitmap);
		g.Clear(Color.Transparent);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.PixelOffsetMode = PixelOffsetMode.HighQuality;
		g.CompositingQuality = CompositingQuality.HighQuality;
		g.InterpolationMode = InterpolationMode.HighQualityBicubic;
		g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
		return bitmap;
	}

	private static void DrawSharpLines(Graphics g, string[] lines, Color[] colors, RectangleF box, FontFamily family, FontStyle style, float inkFraction, float minAspectOverride = 0f)
	{
		if (lines == null || lines.Length == 0 || box.Width <= 0f || box.Height <= 0f)
		{
			return;
		}
		int num = lines.Length;
		float num2 = box.Height / (float)num;
		float num3 = Math.Max(4f, (float)Math.Floor(num2 * inkFraction + 0.01f) - ((num > 1) ? 1f : 0f));
		float num4 = ((minAspectOverride > 0f) ? Math.Min(minAspectOverride, MinAspect()) : MinAspect());
		StringFormat genericTypographic = StringFormat.GenericTypographic;
		int num5 = 4;
		float num6 = 0f;
		for (int num7 = (int)Math.Ceiling(num2 * 2f) + 2; num7 >= 4; num7--)
		{
			bool flag = true;
			num6 = 0f;
			for (int i = 0; i < lines.Length; i++)
			{
				RectangleF rectangleF = InkBounds(lines[i], family, style, num7, genericTypographic);
				if (rectangleF.Height > num3 + 0.01f)
				{
					flag = false;
					break;
				}
				num6 = Math.Max(num6, rectangleF.Width);
			}
			if (flag && (num6 <= box.Width + 0.01f || num6 * num4 <= box.Width + 0.01f))
			{
				num5 = num7;
				break;
			}
		}
		TextRenderingHint textRenderingHint = g.TextRenderingHint;
		SmoothingMode smoothingMode = g.SmoothingMode;
		g.TextRenderingHint = ((num5 < 15) ? TextRenderingHint.SingleBitPerPixelGridFit : TextRenderingHint.AntiAliasGridFit);
		try
		{
			using Font font = new Font(family, num5, style, GraphicsUnit.Pixel);
			for (int j = 0; j < num; j++)
			{
				if (string.IsNullOrEmpty(lines[j]))
				{
					continue;
				}
				Color color = ((colors != null && j < colors.Length) ? colors[j] : Color.White);
				RectangleF rectangleF2 = InkBounds(lines[j], family, style, num5, genericTypographic);
				float num8 = (float)Math.Round(box.Y + (float)j * num2 + (num2 - rectangleF2.Height) / 2f);
				if (rectangleF2.Width <= box.Width + 0.01f)
				{
					float x = (float)Math.Round(box.X + (box.Width - rectangleF2.Width) / 2f - rectangleF2.X);
					using (SolidBrush brush = new SolidBrush(color))
					{
						g.DrawString(lines[j], font, brush, x, num8 - rectangleF2.Y, genericTypographic);
					}
					continue;
				}
				float scaleX = box.Width / rectangleF2.Width;
				using GraphicsPath graphicsPath = new GraphicsPath();
				using Matrix matrix = new Matrix();
				using SolidBrush brush2 = new SolidBrush(color);
				graphicsPath.AddString(lines[j], family, (int)style, num5, new PointF(0f, 0f), genericTypographic);
				matrix.Translate(0f - rectangleF2.X, 0f - rectangleF2.Y);
				matrix.Scale(scaleX, 1f, MatrixOrder.Append);
				matrix.Translate(box.X, num8, MatrixOrder.Append);
				graphicsPath.Transform(matrix);
				g.SmoothingMode = ((num5 < 15) ? SmoothingMode.None : SmoothingMode.AntiAlias);
				g.FillPath(brush2, graphicsPath);
				g.SmoothingMode = smoothingMode;
			}
		}
		finally
		{
			g.TextRenderingHint = textRenderingHint;
			g.SmoothingMode = smoothingMode;
		}
	}

	private static float MinAspect()
	{
		return AppSettings.TrayTextSize switch
		{
			TrayTextSize.Normal => 0.85f, 
			TrayTextSize.Large => 0.75f, 
			_ => 0.62f, 
		};
	}

	private static RectangleF InkBounds(string text, FontFamily family, FontStyle style, float em, StringFormat sf)
	{
		if (string.IsNullOrEmpty(text))
		{
			return RectangleF.Empty;
		}
		using GraphicsPath graphicsPath = new GraphicsPath();
		graphicsPath.AddString(text, family, (int)style, em, new PointF(0f, 0f), sf);
		return graphicsPath.GetBounds();
	}

	public static GraphicsPath RoundedRect(RectangleF r, float radius)
	{
		float num = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
		GraphicsPath graphicsPath = new GraphicsPath();
		if (num <= 0.01f)
		{
			graphicsPath.AddRectangle(r);
			return graphicsPath;
		}
		graphicsPath.AddArc(r.Left, r.Top, num, num, 180f, 90f);
		graphicsPath.AddArc(r.Right - num, r.Top, num, num, 270f, 90f);
		graphicsPath.AddArc(r.Right - num, r.Bottom - num, num, num, 0f, 90f);
		graphicsPath.AddArc(r.Left, r.Bottom - num, num, num, 90f, 90f);
		graphicsPath.CloseFigure();
		return graphicsPath;
	}
}
