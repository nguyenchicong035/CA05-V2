using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SysInfoWpf.Views.Partition;

public sealed class TypedConfirmDialog : PDialog
{
	private readonly TextBox _t;

	private readonly string _key;

	public TypedConfirmDialog(Window owner, string title, string warning, string key)
		: base(owner, title, "Thêm vào hàng đợi", 560.0)
	{
		_key = key;
		Banner(warning, Color.FromRgb(254, 226, 226), Color.FromRgb(153, 27, 27));
		_t = Input("Gõ đúng \"" + key + "\" để xác nhận:", "");
	}

	protected override bool Validate()
	{
		if (!string.Equals((_t.Text ?? "").Trim(), _key, StringComparison.OrdinalIgnoreCase))
		{
			PMsg.Info(this, "Chưa gõ đúng \"" + _key + "\".", Title);
			return false;
		}
		return true;
	}
}
