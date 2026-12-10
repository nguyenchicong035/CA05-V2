using System.Windows;

namespace SysInfoWpf;

public static class GpuHelp
{
	public static readonly DependencyProperty KeyProperty = DependencyProperty.RegisterAttached("Key", typeof(string), typeof(GpuHelp), new PropertyMetadata(string.Empty));

	public static string GetKey(DependencyObject d)
	{
		return (string)d.GetValue(KeyProperty);
	}

	public static void SetKey(DependencyObject d, string value)
	{
		d.SetValue(KeyProperty, value);
	}
}
