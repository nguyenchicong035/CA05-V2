using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.Power;

public static class ScreenDimmingLogic
{
	public enum Vendor
	{
		Other,
		Intel,
		Amd
	}

	public sealed record Adapter(string SubKey, string Provider, string Desc, int? FeatureTestControl, int? VariBright);

	public sealed record Write(string Key, string Name, int New, int? Old);

	public sealed class Backup
	{
		public bool? Adapt { get; set; }

		public bool? SaverDim { get; set; }

		public List<Write> Writes { get; set; } = new List<Write>();
	}

	public const string DisplayClass = "SYSTEM\\CurrentControlSet\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}";

	public const string GraphicsDrivers = "SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers";

	public const string CabcValue = "CABCOption";

	public const string IntelValue = "FeatureTestControl";

	public const string AmdValue = "PP_VariBrightFeatureEnable";

	public const int DpstOffBit = 16;

	private static readonly Regex IntelRx = new Regex("\\bintel\\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex AmdRx = new Regex("\\b(advanced micro devices|amd|ati|radeon)\\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex AdapterKeyRx = new Regex("^" + Regex.Escape("SYSTEM\\CurrentControlSet\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}") + "\\\\\\d{4}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public static Vendor VendorOf(string provider, string desc)
	{
		string[] array = new string[2] { provider, desc };
		foreach (string text in array)
		{
			if (!string.IsNullOrWhiteSpace(text))
			{
				if (IntelRx.IsMatch(text))
				{
					return Vendor.Intel;
				}
				if (AmdRx.IsMatch(text))
				{
					return Vendor.Amd;
				}
			}
		}
		return Vendor.Other;
	}

	public static bool IsAllowed(Write w)
	{
		if (w != null)
		{
			if (!(w.Name == "CABCOption") || !string.Equals(w.Key, "SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers", StringComparison.OrdinalIgnoreCase))
			{
				if (w.Name == "FeatureTestControl" || w.Name == "PP_VariBrightFeatureEnable")
				{
					return AdapterKeyRx.IsMatch(w.Key ?? "");
				}
				return false;
			}
			return true;
		}
		return false;
	}

	public static bool ShouldRestore(int? current, Write w)
	{
		if (IsAllowed(w))
		{
			return current == w.New;
		}
		return false;
	}

	public static bool DpstOff(int ftc)
	{
		return (ftc & 0x10) != 0;
	}

	public static List<Write> PlanOff(int? cabc, IEnumerable<Adapter> adapters)
	{
		List<Write> list = new List<Write>();
		if (cabc != 0)
		{
			list.Add(new Write("SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers", "CABCOption", 0, cabc));
		}
		foreach (Adapter item in adapters ?? Enumerable.Empty<Adapter>())
		{
			switch (VendorOf(item.Provider, item.Desc))
			{
			case Vendor.Intel:
			{
				int? featureTestControl = item.FeatureTestControl;
				if (featureTestControl.HasValue)
				{
					int valueOrDefault = featureTestControl.GetValueOrDefault();
					if (!DpstOff(valueOrDefault))
					{
						list.Add(new Write("SYSTEM\\CurrentControlSet\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}\\" + item.SubKey, "FeatureTestControl", valueOrDefault | 0x10, valueOrDefault));
					}
				}
				break;
			}
			case Vendor.Amd:
				if (item.VariBright != 0)
				{
					list.Add(new Write("SYSTEM\\CurrentControlSet\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}\\" + item.SubKey, "PP_VariBrightFeatureEnable", 0, item.VariBright));
				}
				break;
			}
		}
		return list;
	}

	public static bool NeedsRestart(IEnumerable<Write> writes)
	{
		return writes.Any((Write x) => x.Name == "FeatureTestControl" || x.Name == "PP_VariBrightFeatureEnable");
	}

	public static bool AllOff(int? cabc, IEnumerable<Adapter> adapters)
	{
		return PlanOff(cabc, adapters).Count == 0;
	}

	public static List<Write> PlanOn(int? cabc, IEnumerable<Adapter> adapters)
	{
		List<Write> list = new List<Write>();
		if (cabc == 0)
		{
			list.Add(new Write("SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers", "CABCOption", 1, cabc));
		}
		foreach (Adapter item in adapters ?? Enumerable.Empty<Adapter>())
		{
			switch (VendorOf(item.Provider, item.Desc))
			{
			case Vendor.Intel:
			{
				int? featureTestControl = item.FeatureTestControl;
				if (featureTestControl.HasValue)
				{
					int valueOrDefault = featureTestControl.GetValueOrDefault();
					if (DpstOff(valueOrDefault))
					{
						list.Add(new Write("SYSTEM\\CurrentControlSet\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}\\" + item.SubKey, "FeatureTestControl", valueOrDefault & -17, valueOrDefault));
					}
				}
				break;
			}
			case Vendor.Amd:
				if (item.VariBright == 0)
				{
					list.Add(new Write("SYSTEM\\CurrentControlSet\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}\\" + item.SubKey, "PP_VariBrightFeatureEnable", 1, item.VariBright));
				}
				break;
			}
		}
		return list;
	}

	public static List<(string Vi, string En, bool Off, bool Present)> Status(int? cabc, IEnumerable<Adapter> adapters, bool? adapt = null, bool? saverDim = null)
	{
		List<(string, string, bool, bool)> list = new List<(string, string, bool, bool)>
		{
			("Theo ánh sáng phòng", "From room light", adapt != true, adapt.HasValue),
			("Theo nội dung (Windows)", "From content (Windows)", cabc == 0, true),
			("Giảm sáng khi Tiết kiệm pin", "Dim on Energy Saver", saverDim != true, saverDim.HasValue)
		};
		List<Adapter> source = (adapters ?? Enumerable.Empty<Adapter>()).ToList();
		List<Adapter> list2 = source.Where((Adapter a) => VendorOf(a.Provider, a.Desc) == Vendor.Intel && a.FeatureTestControl.HasValue).ToList();
		if (list2.Count > 0)
		{
			list.Add(("Tiết kiệm điện màn hình Intel (DPST)", "Intel Display Power Saving (DPST)", list2.All((Adapter a) => DpstOff(a.FeatureTestControl.Value)), true));
		}
		List<Adapter> list3 = source.Where((Adapter a) => VendorOf(a.Provider, a.Desc) == Vendor.Amd).ToList();
		if (list3.Count > 0)
		{
			list.Add(("AMD Vari-Bright", "AMD Vari-Bright", list3.All((Adapter a) => a.VariBright == 0), true));
		}
		return list;
	}
}
