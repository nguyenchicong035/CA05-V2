using System;
using System.Windows;
using System.Windows.Controls;

namespace SysInfoWpf.Controls;

public sealed class AspectBox : Decorator
{
	public double Ratio = 0.3125;

	protected override Size MeasureOverride(Size available)
	{
		double num = (double.IsInfinity(available.Width) ? 240.0 : available.Width);
		Size size = new Size(num, Math.Round(num * Ratio));
		Child?.Measure(size);
		return size;
	}

	protected override Size ArrangeOverride(Size final)
	{
		Child?.Arrange(new Rect(new Point(0.0, 0.0), final));
		return final;
	}
}
