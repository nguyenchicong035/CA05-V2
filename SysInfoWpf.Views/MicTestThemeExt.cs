using System.Windows.Controls;

namespace SysInfoWpf.Views;

internal static class MicTestThemeExt
{
	public static TextBlock Muted(this TextBlock tb)
	{
		tb.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		return tb;
	}
}
