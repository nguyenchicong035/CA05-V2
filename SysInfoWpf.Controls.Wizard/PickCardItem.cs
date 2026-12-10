using System.Windows.Media;

namespace SysInfoWpf.Controls.Wizard;

public sealed class PickCardItem
{
	public string Id = "";

	public string Title = "";

	public string Sub = "";

	public string Badge = "";

	public string BadgeTone = "";

	public ImageSource Icon;

	public bool Selected;

	public bool Enabled = true;

	public bool Pick;

	public object Tag;
}
