using System;
using System.Drawing;
using System.Text;

namespace SysInfoWpf.Services;

internal sealed class TrayFace
{
	public TrayIconKind Kind;

	public string Text1 = "--";

	public string Text2;

	public Color C1;

	public Color C2;

	public Color Fill;

	public float Frac = -1f;

	public float[] Hist;

	public bool Light;

	public TrayBackground Bg;

	public string Image = "";

	public string Key
	{
		get
		{
			StringBuilder stringBuilder = new StringBuilder(64);
			stringBuilder.Append((int)Kind).Append('|').Append(Text1)
				.Append('|')
				.Append(Text2)
				.Append('|')
				.Append(C1.ToArgb())
				.Append(',')
				.Append(C2.ToArgb())
				.Append(',')
				.Append(Fill.ToArgb())
				.Append('|')
				.Append((Frac < 0f) ? (-1) : ((int)Math.Round(Frac * 50f)))
				.Append('|')
				.Append(Light ? 'L' : 'D')
				.Append((int)Bg)
				.Append('|')
				.Append(Image)
				.Append('|');
			if (Hist != null)
			{
				float[] hist = Hist;
				foreach (float val in hist)
				{
					stringBuilder.Append((char)(65 + (int)Math.Round(Math.Max(0f, Math.Min(1f, val)) * 40f)));
				}
			}
			return stringBuilder.ToString();
		}
	}

	public Bitmap Draw()
	{
		switch (Kind)
		{
		case TrayIconKind.Tile:
		case TrayIconKind.Alternate:
			return TrayIconRenderer.DrawTile(Text1, Fill);
		case TrayIconKind.Bar:
			return TrayIconRenderer.DrawBar(Text1, Frac, Fill);
		case TrayIconKind.Gauge:
			return TrayIconRenderer.DrawGauge(Text1, Frac, Fill);
		case TrayIconKind.Graph:
			return TrayIconRenderer.DrawGraph(Text1, Hist, Fill);
		case TrayIconKind.Custom:
			return TrayIconRenderer.DrawCustom(Image, Text1, Fill);
		default:
			return TrayIconRenderer.DrawText(Text1, C1, Text2, C2, Light, Bg);
		}
	}
}
