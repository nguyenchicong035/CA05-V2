using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace SysInfoWpf.Views.Partition;

public sealed class AmountDialog : PDialog
{
	private readonly TextBox _t;

	public double Value;

	public AmountDialog(Window owner, string title, string label, double def)
		: base(owner, title, "Lập kế hoạch", 440.0)
	{
		_t = Input(label, def.ToString("0", PDialog.Inv));
	}

	protected override bool Validate()
	{
		if (!double.TryParse((_t.Text ?? "").Replace(',', '.'), NumberStyles.Float, PDialog.Inv, out Value) || Value <= 0.0)
		{
			PMsg.Info(this, "Nhập số GB lớn hơn 0.", Title);
			return false;
		}
		return true;
	}
}
