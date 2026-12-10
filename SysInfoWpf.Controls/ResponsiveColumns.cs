using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace SysInfoWpf.Controls;

public sealed class ResponsiveColumns : Panel
{
	public static readonly DependencyProperty ThresholdProperty = DependencyProperty.Register("Threshold", typeof(double), typeof(ResponsiveColumns), new FrameworkPropertyMetadata(640.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

	public static readonly DependencyProperty GapProperty = DependencyProperty.Register("Gap", typeof(double), typeof(ResponsiveColumns), new FrameworkPropertyMetadata(16.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

	public double Threshold
	{
		get
		{
			return (double)GetValue(ThresholdProperty);
		}
		set
		{
			SetValue(ThresholdProperty, value);
		}
	}

	public double Gap
	{
		get
		{
			return (double)GetValue(GapProperty);
		}
		set
		{
			SetValue(GapProperty, value);
		}
	}

	private List<UIElement> Visible()
	{
		List<UIElement> list = new List<UIElement>();
		foreach (UIElement internalChild in InternalChildren)
		{
			if (internalChild.Visibility != Visibility.Collapsed)
			{
				list.Add(internalChild);
			}
		}
		return list;
	}

	private bool Wide(double width, int n)
	{
		if (n > 1 && !double.IsInfinity(width))
		{
			return width >= Threshold;
		}
		return false;
	}

	protected override Size MeasureOverride(Size available)
	{
		List<UIElement> list = Visible();
		foreach (UIElement internalChild in InternalChildren)
		{
			if (internalChild.Visibility == Visibility.Collapsed)
			{
				internalChild.Measure(new Size(0.0, 0.0));
			}
		}
		int count = list.Count;
		if (count == 0)
		{
			return new Size(0.0, 0.0);
		}
		if (Wide(available.Width, count))
		{
			double width = Math.Max(0.0, (available.Width - Gap * (double)(count - 1)) / (double)count);
			double num = 0.0;
			foreach (UIElement item in list)
			{
				item.Measure(new Size(width, double.PositiveInfinity));
				num = Math.Max(num, item.DesiredSize.Height);
			}
			return new Size(available.Width, num);
		}
		double num2 = 0.0;
		double num3 = 0.0;
		for (int i = 0; i < count; i++)
		{
			list[i].Measure(new Size(available.Width, double.PositiveInfinity));
			num2 += list[i].DesiredSize.Height + ((i > 0) ? Gap : 0.0);
			num3 = Math.Max(num3, list[i].DesiredSize.Width);
		}
		return new Size(double.IsInfinity(available.Width) ? num3 : available.Width, num2);
	}

	protected override Size ArrangeOverride(Size final)
	{
		List<UIElement> list = Visible();
		foreach (UIElement internalChild in InternalChildren)
		{
			if (internalChild.Visibility == Visibility.Collapsed)
			{
				internalChild.Arrange(new Rect(0.0, 0.0, 0.0, 0.0));
			}
		}
		int count = list.Count;
		if (count == 0)
		{
			return final;
		}
		if (Wide(final.Width, count))
		{
			double num = Math.Max(0.0, (final.Width - Gap * (double)(count - 1)) / (double)count);
			for (int i = 0; i < count; i++)
			{
				list[i].Arrange(new Rect((double)i * (num + Gap), 0.0, num, final.Height));
			}
			return final;
		}
		double num2 = 0.0;
		for (int j = 0; j < count; j++)
		{
			double height = list[j].DesiredSize.Height;
			list[j].Arrange(new Rect(0.0, num2, final.Width, height));
			num2 += height + Gap;
		}
		return final;
	}
}
