using System.Collections.Generic;
using System.Windows.Media;

namespace SysInfoWpf.Controls;

public sealed class ChartSeries
{
	public string Name;

	private Color _color;

	public bool Visible = true;

	public List<double> Values = new List<double>();

	public bool Smooth = true;

	public bool Fill;

	internal Brush BrushCache;

	internal Pen PenCache;

	internal Brush FillCache;

	public Color Color
	{
		get
		{
			return _color;
		}
		set
		{
			if (!(_color == value))
			{
				_color = value;
				BrushCache = null;
				PenCache = null;
				FillCache = null;
			}
		}
	}
}
