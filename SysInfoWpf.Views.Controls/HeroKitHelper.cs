using System.Windows;
using System.Windows.Controls;

namespace SysInfoWpf.Views.Controls;

public static class HeroKitHelper
{
	public static Border BuildStatusChip(string text, int kind, string tooltip = null)
	{
		Border border = new Border();
		border.CornerRadius = new CornerRadius(999.0);
		border.Padding = new Thickness(12.0, 6.0, 12.0, 6.0);
		border.Margin = new Thickness(0.0, 0.0, 8.0, 8.0);
		border.BorderThickness = new Thickness(1.0);
		border.ToolTip = tooltip;
		border.SetResourceReference(Border.BackgroundProperty, kind switch
		{
			3 => (object)"HeroChipErrBg", 
			2 => "HeroChipWarnBg", 
			1 => "HeroChipOkBg", 
			_ => "HeroChipNeutralBg", 
		});
		border.SetResourceReference(Border.BorderBrushProperty, kind switch
		{
			3 => (object)"HeroChipErrBorder", 
			2 => "HeroChipWarnBorder", 
			1 => "HeroChipOkBorder", 
			_ => "HeroChipNeutralBorder", 
		});
		TextBlock textBlock = new TextBlock
		{
			Text = kind switch
			{
				3 => "✕  ", 
				2 => "⚠  ", 
				1 => "✓  ", 
				_ => "○  ", 
			} + text,
			FontSize = 12.5,
			FontWeight = FontWeights.SemiBold
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, kind switch
		{
			3 => (object)"HeroChipErrFg", 
			2 => "HeroChipWarnFg", 
			1 => "HeroChipOkFg", 
			_ => "HeroChipNeutralFg", 
		});
		border.Child = textBlock;
		return border;
	}

	public static HeroKind KindFromFreePercent(double freePct)
	{
		if (!(freePct < 10.0))
		{
			if (!(freePct < 20.0))
			{
				return HeroKind.Open;
			}
			return HeroKind.Partial;
		}
		return HeroKind.Error;
	}

	public static HeroKind KindFromMaxTemp(double maxTemp)
	{
		if (!double.IsNaN(maxTemp) && !double.IsInfinity(maxTemp))
		{
			if (!(maxTemp >= 85.0))
			{
				if (!(maxTemp >= 70.0))
				{
					return HeroKind.Open;
				}
				return HeroKind.Partial;
			}
			return HeroKind.Error;
		}
		return HeroKind.Open;
	}

	public static HeroKind KindFromProgress(int finished, int total, int failed)
	{
		if (total <= 0 || finished < total)
		{
			return HeroKind.Open;
		}
		if (failed <= 0)
		{
			return HeroKind.Locked;
		}
		return HeroKind.Partial;
	}
}
