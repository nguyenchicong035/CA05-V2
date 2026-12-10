using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SysInfoWpf.Services;

internal sealed class Win11MenuRenderer : ToolStripProfessionalRenderer
{
	private readonly Color _bg;

	private readonly Color _border;

	private readonly Color _hover;

	private readonly Color _fore;

	private readonly Color _accent;

	private readonly Color _disabled;

	public Win11MenuRenderer(bool dark)
		: base(new ProfessionalColorTable())
	{
		RoundedEdges = false;
		if (dark)
		{
			_bg = ColorTranslator.FromHtml("#2C2C2C");
			_border = ColorTranslator.FromHtml("#454545");
			_hover = ColorTranslator.FromHtml("#3D3D3D");
			_fore = Color.White;
			_accent = ColorTranslator.FromHtml("#60CDFF");
			_disabled = ColorTranslator.FromHtml("#8A8A8A");
		}
		else
		{
			_bg = ColorTranslator.FromHtml("#F9F9F9");
			_border = ColorTranslator.FromHtml("#D9D9D9");
			_hover = ColorTranslator.FromHtml("#E8E8E8");
			_fore = ColorTranslator.FromHtml("#1B1B1B");
			_accent = ColorTranslator.FromHtml("#0067C0");
			_disabled = ColorTranslator.FromHtml("#9A9A9A");
		}
	}

	protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
	{
		using SolidBrush brush = new SolidBrush(_bg);
		e.Graphics.FillRectangle(brush, e.AffectedBounds);
	}

	protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
	{
		using Pen pen = new Pen(_border);
		e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
	}

	protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
	{
	}

	protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
	{
		if (!e.Item.Selected || !e.Item.Enabled)
		{
			return;
		}
		Graphics graphics = e.Graphics;
		graphics.SmoothingMode = SmoothingMode.AntiAlias;
		using GraphicsPath path = TrayIconRenderer.RoundedRect(new RectangleF(4f, 1.5f, e.Item.Width - 8, e.Item.Height - 3), 4f);
		using SolidBrush brush = new SolidBrush(_hover);
		graphics.FillPath(brush, path);
	}

	protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
	{
		int num = e.Item.Height / 2;
		using Pen pen = new Pen(_border);
		e.Graphics.DrawLine(pen, 10, num, e.Item.Width - 10, num);
	}

	protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
	{
		e.TextColor = (e.Item.Enabled ? _fore : _disabled);
		base.OnRenderItemText(e);
	}

	protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
	{
		e.ArrowColor = ((e.Item != null && !e.Item.Enabled) ? _disabled : _fore);
		base.OnRenderArrow(e);
	}

	protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
	{
		Graphics graphics = e.Graphics;
		graphics.SmoothingMode = SmoothingMode.AntiAlias;
		Rectangle imageRectangle = e.ImageRectangle;
		float num = (float)imageRectangle.X + (float)imageRectangle.Width / 2f;
		float num2 = (float)imageRectangle.Y + (float)imageRectangle.Height / 2f;
		using Pen pen = new Pen(_accent, 2f)
		{
			StartCap = LineCap.Round,
			EndCap = LineCap.Round,
			LineJoin = LineJoin.Round
		};
		graphics.DrawLines(pen, new PointF[3]
		{
			new PointF(num - 4f, num2),
			new PointF(num - 1.2f, num2 + 3.2f),
			new PointF(num + 4.5f, num2 - 3.5f)
		});
	}
}
