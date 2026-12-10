using System;
using System.Windows.Media;

namespace SysInfoWpf.Controls;

public sealed class SpotlightItem
{
	public string Title = "";

	public string Subtitle = "";

	public string IconKey = "info";

	public ImageSource Icon;

	public string Group = "";

	public string Badge = "";

	public Action Open;
}
