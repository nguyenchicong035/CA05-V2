using System;
using System.Windows;
using System.Windows.Controls;
using SysInfoWpf.Services.Phien5;

namespace SysInfoWpf.Controls;

public sealed class CardFlowPanel : Panel
{
	private bool _grid;

	public double MinCell = 212.0;

	public double Gap = 12.0;

	public bool IsGrid
	{
		get
		{
			return _grid;
		}
		set
		{
			if (_grid != value)
			{
				_grid = value;
				InvalidateMeasure();
			}
		}
	}

	public int Cols { get; private set; } = 1;

	protected override Size MeasureOverride(Size available)
	{
		double num = (double.IsInfinity(available.Width) ? 800.0 : available.Width);
		if (!_grid)
		{
			Cols = 1;
			double num2 = 0.0;
			double num3 = 0.0;
			foreach (UIElement internalChild in InternalChildren)
			{
				internalChild.Measure(new Size(num, double.PositiveInfinity));
				num2 += internalChild.DesiredSize.Height;
				num3 = Math.Max(num3, internalChild.DesiredSize.Width);
			}
			return new Size(double.IsInfinity(available.Width) ? num3 : num, num2);
		}
		(int Cols, double CardWidth) tuple = CardGridLogic.Columns(num, MinCell, Gap);
		int item = tuple.Cols;
		double item2 = tuple.CardWidth;
		Cols = item;
		double num4 = 0.0;
		double num5 = 0.0;
		int num6 = 0;
		foreach (UIElement internalChild2 in InternalChildren)
		{
			internalChild2.Measure(new Size(item2, double.PositiveInfinity));
			num5 = Math.Max(num5, internalChild2.DesiredSize.Height);
			if (++num6 % item == 0)
			{
				num4 += num5 + Gap;
				num5 = 0.0;
			}
		}
		if (num6 % item != 0)
		{
			num4 += num5 + Gap;
		}
		return new Size(num, Math.Max(0.0, num4));
	}

	protected override Size ArrangeOverride(Size final)
	{
		double width = final.Width;
		if (!_grid)
		{
			double num = 0.0;
			{
				foreach (UIElement internalChild in InternalChildren)
				{
					internalChild.Arrange(new Rect(0.0, num, width, internalChild.DesiredSize.Height));
					num += internalChild.DesiredSize.Height;
				}
				return final;
			}
		}
		(int Cols, double CardWidth) tuple = CardGridLogic.Columns(width, MinCell, Gap);
		int item = tuple.Cols;
		double item2 = tuple.CardWidth;
		UIElementCollection internalChildren = InternalChildren;
		double num2 = 0.0;
		for (int i = 0; i < internalChildren.Count; i += item)
		{
			double num3 = 0.0;
			for (int j = i; j < Math.Min(internalChildren.Count, i + item); j++)
			{
				num3 = Math.Max(num3, internalChildren[j].DesiredSize.Height);
			}
			for (int k = i; k < Math.Min(internalChildren.Count, i + item); k++)
			{
				internalChildren[k].Arrange(new Rect((double)(k - i) * (item2 + Gap), num2, item2, num3));
			}
			num2 += num3 + Gap;
		}
		return final;
	}
}
