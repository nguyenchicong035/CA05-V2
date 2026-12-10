using System;

namespace SysInfoWpf.Services;

public sealed class TrayIconSlot
{
	public bool Enabled { get; set; }

	public TrayIconKind Kind { get; set; } = TrayIconKind.Tile;

	public TrayMetric Metric1 { get; set; } = TrayMetric.CpuLoad;

	public TrayMetric Metric2 { get; set; }

	public TrayBackground Background { get; set; }

	public string CustomImage { get; set; } = "";

	public bool HasMetric2
	{
		get
		{
			if (Kind != TrayIconKind.Text2)
			{
				return Kind == TrayIconKind.Alternate;
			}
			return true;
		}
	}

	public bool Uses(TrayMetric m)
	{
		if (Kind != TrayIconKind.Battery)
		{
			if (Metric1 != m)
			{
				if (HasMetric2)
				{
					return Metric2 == m;
				}
				return false;
			}
			return true;
		}
		return false;
	}

	public static TrayIconKind BestKindFor(TrayMetric m)
	{
		switch (m)
		{
		case TrayMetric.NetDown:
		case TrayMetric.NetUp:
		case TrayMetric.NetTotal:
		case TrayMetric.DiskRead:
		case TrayMetric.DiskWrite:
			return TrayIconKind.Graph;
		case TrayMetric.CpuTemp:
		case TrayMetric.GpuTemp:
		case TrayMetric.BatteryTime:
		case TrayMetric.Clock:
		case TrayMetric.DiskTemp:
			return TrayIconKind.Tile;
		default:
			return TrayIconKind.Bar;
		}
	}

	public static TrayIconSlot[] Defaults()
	{
		return new TrayIconSlot[6]
		{
			new TrayIconSlot
			{
				Enabled = false,
				Kind = TrayIconKind.Tile,
				Metric1 = TrayMetric.CpuTemp
			},
			new TrayIconSlot
			{
				Enabled = true,
				Kind = TrayIconKind.Battery,
				Metric1 = TrayMetric.BatteryPercent
			},
			new TrayIconSlot
			{
				Enabled = false,
				Kind = TrayIconKind.Tile,
				Metric1 = TrayMetric.DiskTemp
			},
			new TrayIconSlot
			{
				Enabled = false,
				Kind = TrayIconKind.Bar,
				Metric1 = TrayMetric.CpuLoad
			},
			new TrayIconSlot
			{
				Enabled = false,
				Kind = TrayIconKind.Bar,
				Metric1 = TrayMetric.RamUsage
			},
			new TrayIconSlot
			{
				Enabled = false,
				Kind = TrayIconKind.Tile,
				Metric1 = TrayMetric.GpuTemp
			}
		};
	}

	public static TrayIconSlot[] Preset(TrayPreset p)
	{
		TrayIconSlot[] array = Defaults();
		switch (p)
		{
		case TrayPreset.Network:
			array[2] = S(on: true, TrayIconKind.Graph, TrayMetric.NetDown);
			array[3] = S(on: true, TrayIconKind.Graph, TrayMetric.NetUp);
			break;
		case TrayPreset.Performance:
			array[2] = S(on: true, TrayIconKind.Bar, TrayMetric.CpuLoad);
			array[3] = S(on: true, TrayIconKind.Bar, TrayMetric.RamUsage);
			array[4] = S(on: true, TrayIconKind.Tile, TrayMetric.GpuTemp);
			array[5] = S(on: false, TrayIconKind.Bar, TrayMetric.GpuLoad);
			break;
		case TrayPreset.Compact:
			array[2] = S(on: true, TrayIconKind.Alternate, TrayMetric.NetDown, TrayMetric.NetUp);
			array[3] = S(on: true, TrayIconKind.Alternate, TrayMetric.CpuLoad, TrayMetric.RamUsage);
			array[4] = S(on: false, TrayIconKind.Graph, TrayMetric.NetDown);
			array[5] = S(on: false, TrayIconKind.Bar, TrayMetric.CpuLoad);
			break;
		case TrayPreset.Gauges:
			array[0] = S(on: true, TrayIconKind.Gauge, TrayMetric.CpuTemp);
			array[2] = S(on: true, TrayIconKind.Gauge, TrayMetric.CpuLoad);
			array[3] = S(on: true, TrayIconKind.Gauge, TrayMetric.RamUsage);
			array[4] = S(on: false, TrayIconKind.Gauge, TrayMetric.GpuLoad);
			array[5] = S(on: false, TrayIconKind.Graph, TrayMetric.NetDown);
			break;
		case TrayPreset.Full:
		{
			for (int i = 2; i < array.Length; i++)
			{
				array[i].Enabled = true;
			}
			break;
		}
		}
		return array;
		static TrayIconSlot S(bool on, TrayIconKind k, TrayMetric a, TrayMetric b = TrayMetric.None)
		{
			return new TrayIconSlot
			{
				Enabled = on,
				Kind = k,
				Metric1 = a,
				Metric2 = b
			};
		}
	}

	public TrayIconSlot Clone()
	{
		return new TrayIconSlot
		{
			Enabled = Enabled,
			Kind = Kind,
			Metric1 = Metric1,
			Metric2 = Metric2,
			Background = Background,
			CustomImage = CustomImage
		};
	}

	public bool SameAs(TrayIconSlot o)
	{
		if (o != null && o.Enabled == Enabled && o.Kind == Kind && o.Metric1 == Metric1 && o.Metric2 == Metric2 && o.Background == Background)
		{
			return string.Equals(o.CustomImage ?? "", CustomImage ?? "", StringComparison.Ordinal);
		}
		return false;
	}

	public void Normalize()
	{
		if (!Enum.IsDefined(typeof(TrayIconKind), Kind))
		{
			Kind = TrayIconKind.Tile;
		}
		if (!Enum.IsDefined(typeof(TrayMetric), Metric1) || Metric1 == TrayMetric.None)
		{
			Metric1 = TrayMetric.CpuLoad;
		}
		if (!Enum.IsDefined(typeof(TrayMetric), Metric2))
		{
			Metric2 = TrayMetric.None;
		}
		if (!Enum.IsDefined(typeof(TrayBackground), Background))
		{
			Background = TrayBackground.None;
		}
		if (Kind == TrayIconKind.Text2 && Metric2 == TrayMetric.None)
		{
			Kind = TrayIconKind.Text1;
		}
		if (Kind == TrayIconKind.Alternate && (Metric2 == TrayMetric.None || Metric2 == Metric1))
		{
			Kind = TrayIconKind.Tile;
		}
		CustomImage = SafeFileName(CustomImage);
	}

	public static string SafeFileName(string name)
	{
		name = (name ?? "").Trim();
		if (name.Length == 0 || name.Length > 80)
		{
			return "";
		}
		string text = name;
		foreach (char c in text)
		{
			if ((!char.IsLetterOrDigit(c) || c >= '\u0080') && c != '_' && c != '-' && c != '.')
			{
				return "";
			}
		}
		if (name.StartsWith(".", StringComparison.Ordinal) || name.Contains(".."))
		{
			return "";
		}
		if (!name.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
		{
			return "";
		}
		return name;
	}

	public string Serialize()
	{
		return (Enabled ? "1" : "0") + "|" + Kind.ToString() + "|" + Metric1.ToString() + "|" + Metric2.ToString() + "|" + Background.ToString() + "|" + CustomImage;
	}

	public static TrayIconSlot Parse(string v)
	{
		string[] array = (v ?? "").Split('|');
		if (array.Length < 4)
		{
			return null;
		}
		TrayIconSlot trayIconSlot = new TrayIconSlot();
		trayIconSlot.Enabled = array[0].Trim() == "1";
		trayIconSlot.Kind = AppSettings.ParseEnum(array[1].Trim(), TrayIconKind.Tile);
		trayIconSlot.Metric1 = AppSettings.ParseEnum(array[2].Trim(), TrayMetric.CpuLoad);
		trayIconSlot.Metric2 = AppSettings.ParseEnum(array[3].Trim(), TrayMetric.None);
		trayIconSlot.Background = ((array.Length > 4) ? AppSettings.ParseEnum(array[4].Trim(), TrayBackground.None) : TrayBackground.None);
		trayIconSlot.CustomImage = ((array.Length > 5) ? array[5].Trim() : "");
		trayIconSlot.Normalize();
		return trayIconSlot;
	}
}
