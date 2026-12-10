using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Controls;

public sealed class WeightedRow : Panel
{
	public static readonly DependencyProperty WeightProperty = DependencyProperty.RegisterAttached("Weight", typeof(double), typeof(WeightedRow), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsParentMeasure | FrameworkPropertyMetadataOptions.AffectsParentArrange));

	public static readonly DependencyProperty MinItemProperty = DependencyProperty.Register("MinItem", typeof(double), typeof(WeightedRow), new FrameworkPropertyMetadata(48.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

	public double MinItem
	{
		get
		{
			return (double)GetValue(MinItemProperty);
		}
		set
		{
			SetValue(MinItemProperty, value);
		}
	}

	public static double GetWeight(DependencyObject e)
	{
		return (double)e.GetValue(WeightProperty);
	}

	public static void SetWeight(DependencyObject e, double v)
	{
		e.SetValue(WeightProperty, v);
	}

	private double[] Widths(double total)
	{
		List<double> list = new List<double>();
		foreach (UIElement internalChild in InternalChildren)
		{
			list.Add(GetWeight(internalChild));
		}
		return PartitionLayoutMath.Split(total, list, MinItem);
	}

	protected override Size MeasureOverride(Size available)
	{
		int count = InternalChildren.Count;
		double num = (double.IsInfinity(available.Width) ? ((double)count * Math.Max(MinItem, 120.0)) : available.Width);
		double[] array = Widths(num);
		double num2 = 0.0;
		for (int i = 0; i < count; i++)
		{
			InternalChildren[i].Measure(new Size(array[i], available.Height));
			num2 = Math.Max(num2, InternalChildren[i].DesiredSize.Height);
		}
		return new Size(num, num2);
	}

	protected override Size ArrangeOverride(Size final)
	{
		double[] array = Widths(final.Width);
		double num = 0.0;
		for (int i = 0; i < InternalChildren.Count; i++)
		{
			InternalChildren[i].Arrange(new Rect(num, 0.0, array[i], final.Height));
			num += array[i];
		}
		return final;
	}
}
