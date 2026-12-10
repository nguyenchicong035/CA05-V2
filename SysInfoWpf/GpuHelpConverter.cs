using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace SysInfoWpf;

public sealed class GpuHelpConverter : IMultiValueConverter
{
	private static readonly GpuBadgeConverter BadgeConv = new GpuBadgeConverter();

	public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
	{
		string text = ((values != null && values.Length != 0) ? (values[0] as string) : null);
		FrameworkElement target = ((values != null && values.Length > 2) ? (values[2] as FrameworkElement) : null);
		string text2 = (parameter as string) ?? string.Empty;
		if (text2.StartsWith("label:", StringComparison.Ordinal))
		{
			return GpuHelpText.T(text2.Substring(6));
		}
		if (string.IsNullOrEmpty(text))
		{
			return Finish(text2, string.Empty);
		}
		string text3;
		try
		{
			switch (text2)
			{
			case "title":
				text3 = GpuHelpText.T(text + ".title");
				break;
			case "abbr":
				text3 = GpuHelpText.T(text + ".abbr");
				break;
			case "explain":
				text3 = GpuHelpText.T(text + ".explain");
				break;
			case "meaning":
			case "meaningVis":
				text3 = GpuMeaning.Build(text, target);
				break;
			case "value":
			case "valueVis":
				text3 = CurrentValue(target);
				break;
			case "source":
			case "sourceVis":
				text3 = SourceNote(target);
				break;
			default:
				text3 = string.Empty;
				break;
			}
		}
		catch (Exception)
		{
			text3 = string.Empty;
		}
		return Finish(text2, text3);
	}

	public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
	{
		throw new NotSupportedException();
	}

	private static object Finish(string mode, string text)
	{
		if (mode.EndsWith("Vis", StringComparison.Ordinal))
		{
			return string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
		}
		return text ?? string.Empty;
	}

	internal static string CurrentValue(FrameworkElement target)
	{
		string value = ((target is ContentControl contentControl) ? (contentControl.Content as string) : null);
		if (string.IsNullOrEmpty(value))
		{
			return string.Empty;
		}
		if ((bool)BadgeConv.Convert(value, typeof(bool), "fallback", null))
		{
			return string.Empty;
		}
		return (string)BadgeConv.Convert(value, typeof(string), "value", null);
	}

	internal static string SourceNote(FrameworkElement target)
	{
		SourceInfo((target != null) ? GpuHelp.GetKey(target) : null, target, out var _, out var text);
		return text;
	}

	internal static string TextKey(string key, FrameworkElement target)
	{
		if (key != "temp")
		{
			return key;
		}
		GpuInfo gpuInfo = GpuOf(target);
		if (gpuInfo == null || !gpuInfo.IsSocShared)
		{
			return key;
		}
		if (gpuInfo.VendorId != 32902)
		{
			return "temp.soc.x";
		}
		return "temp.soc";
	}

	internal static GpuInfo GpuOf(FrameworkElement target)
	{
		return ((target != null) ? (target.DataContext as GpuTabViewModel) : null)?.Gpu;
	}

	internal static void SourceInfo(string key, FrameworkElement target, out string tag, out string text)
	{
		string text2 = string.Empty;
		text = string.Empty;
		switch (key)
		{
		case "load":
		case "pstate":
		case "vramuse":
		case "clock":
		case "suspended":
			text2 = "LIVE";
			break;
		case "temp":
		{
			GpuInfo gpuInfo = GpuOf(target);
			text2 = ((gpuInfo != null && gpuInfo.IsSocShared) ? "SOC" : "LIVE");
			break;
		}
		case "tier":
		case "codename":
		case "isvbadge":
			text2 = "REF";
			break;
		case "drvmissing":
			text2 = "OS";
			break;
		case "fp32":
			text2 = "CALC";
			break;
		case "type":
			text2 = "OS";
			break;
		default:
		{
			string value = ((target is ContentControl contentControl) ? (contentControl.Content as string) : null);
			if (string.IsNullOrEmpty(value))
			{
				tag = string.Empty;
				return;
			}
			if ((bool)BadgeConv.Convert(value, typeof(bool), "fallback", null))
			{
				tag = string.Empty;
				text = GpuHelpText.T("src.none");
				return;
			}
			switch ((string)BadgeConv.Convert(value, typeof(string), "kind", null))
			{
			case "HW":
				text2 = "LIVE";
				break;
			case "DRV":
				text2 = "OS";
				break;
			case "REF":
				text2 = "REF";
				break;
			default:
				if (key == "vramcap")
				{
					text2 = "OS";
				}
				break;
			}
			break;
		}
		case "source":
		case "block.ai":
		case "block.compute":
		case "block.memory":
			break;
		}
		tag = HnqaSource.Label(text2);
		if (text2.Length == 0)
		{
			return;
		}
		text = ((key == "type") ? GpuHelpText.T("srctext.type") : GpuHelpText.T("srctext." + text2.ToLowerInvariant()));
		GpuInfo gpuInfo2 = GpuOf(target);
		if (gpuInfo2 != null)
		{
			if (text2 == "REF" && gpuInfo2.DeviceId != 0)
			{
				text = text + "  (DEV_" + gpuInfo2.DeviceId.ToString("X4", CultureInfo.InvariantCulture) + ")";
			}
			if (key == "clock" && gpuInfo2.IsPowerSocPackage)
			{
				text = text + " " + GpuHelpText.T("srctext.clockpkg");
			}
		}
	}
}
