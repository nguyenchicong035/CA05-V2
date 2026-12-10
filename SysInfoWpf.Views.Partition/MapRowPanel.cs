using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Views.Partition;

public sealed class MapRowPanel : Panel
{
	public static readonly DependencyProperty WeightProperty = DependencyProperty.RegisterAttached("Weight", typeof(double), typeof(MapRowPanel), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsParentMeasure | FrameworkPropertyMetadataOptions.AffectsParentArrange));

	public double MinItem { get; set; } = 58.0;

	public static double GetWeight(UIElement e)
	{
		return (double)e.GetValue(WeightProperty);
	}

	public static void SetWeight(UIElement e, double v)
	{
		e.SetValue(WeightProperty, v);
	}

	private double[] Widths(double total, out double lead)
	{
		int count = InternalChildren.Count;
		lead = ((count > 0) ? Math.Min(total, PartitionLayoutMath.LeadWidth(total)) : 0.0);
		List<double> list = new List<double>();
		for (int i = 1; i < count; i++)
		{
			list.Add(GetWeight(InternalChildren[i]));
		}
		return PartitionLayoutMath.Split(Math.Max(0.0, total - lead), list, MinItem);
	}

	protected override Size MeasureOverride(Size available)
	{
		int count = InternalChildren.Count;
		double num = (double.IsInfinity(available.Width) ? (PartitionLayoutMath.LeadWidth(1000.0) + (double)(Math.Max(0, count - 1) * 120)) : available.Width);
		double num2 = (double.IsInfinity(available.Height) ? 0.0 : available.Height);
		double[] array = Widths(num, out var lead);
		double num3 = 0.0;
		for (int i = 0; i < count; i++)
		{
			UIElement uIElement = InternalChildren[i];
			double width = ((i == 0) ? lead : array[i - 1]);
			uIElement.Measure(new Size(width, double.IsInfinity(available.Height) ? double.PositiveInfinity : num2));
			num3 = Math.Max(num3, uIElement.DesiredSize.Height);
		}
		return new Size(num, double.IsInfinity(available.Height) ? num3 : Math.Min(num3, available.Height));
	}

	protected override Size ArrangeOverride(Size final)
	{
		int count = InternalChildren.Count;
		double[] array = Widths(final.Width, out var lead);
		double num = 0.0;
		for (int i = 0; i < count; i++)
		{
			double num2 = ((i == 0) ? lead : array[i - 1]);
			InternalChildren[i].Arrange(new Rect(num, 0.0, num2, final.Height));
			num += num2;
		}
		return final;
	}
}
