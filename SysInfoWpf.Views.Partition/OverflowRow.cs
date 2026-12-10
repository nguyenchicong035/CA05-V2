using System;
using System.Windows;
using System.Windows.Controls;

namespace SysInfoWpf.Views.Partition;

public sealed class OverflowRow : Panel
{
	public int VisibleCount { get; private set; }

	public OverflowRow()
	{
		ClipToBounds = true;
	}

	protected override Size MeasureOverride(Size available)
	{
		double num = 0.0;
		double num2 = 0.0;
		foreach (UIElement internalChild in InternalChildren)
		{
			internalChild.Measure(new Size(double.PositiveInfinity, available.Height));
			num2 = Math.Max(num2, internalChild.DesiredSize.Height);
			num += internalChild.DesiredSize.Width;
		}
		return new Size(double.IsInfinity(available.Width) ? num : Math.Min(num, available.Width), num2);
	}

	protected override Size ArrangeOverride(Size final)
	{
		double num = 0.0;
		bool flag = false;
		int num2 = 0;
		foreach (UIElement internalChild in InternalChildren)
		{
			double width = internalChild.DesiredSize.Width;
			if (flag || num + width > final.Width + 0.5)
			{
				flag = true;
				internalChild.Arrange(new Rect(final.Width + 4000.0, 0.0, width, final.Height));
				internalChild.IsHitTestVisible = false;
			}
			else
			{
				internalChild.IsHitTestVisible = true;
				internalChild.Arrange(new Rect(num, 0.0, width, final.Height));
				num += width;
				num2++;
			}
		}
		VisibleCount = num2;
		return final;
	}
}
