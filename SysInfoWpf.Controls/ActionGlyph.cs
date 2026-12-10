using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace SysInfoWpf.Controls;

public static class ActionGlyph
{
	public const string Install = "\ue896";

	public const string Update = "\ue895";

	public const string Uninstall = "\ue74d";

	public const string Undo = "\ue7a7";

	public const string Refresh = "\ue72c";

	public const string Reinstall = "\ue777";

	private static readonly Dictionary<string, DataTemplate> Templates = new Dictionary<string, DataTemplate>();

	private static readonly Dictionary<ImageSource, DataTemplate> IconTemplates = new Dictionary<ImageSource, DataTemplate>();

	public static void Set(ContentControl b, string glyph)
	{
		if (b != null)
		{
			if (string.IsNullOrEmpty(glyph))
			{
				b.ClearValue(ContentControl.ContentTemplateProperty);
			}
			else if (b.Content == null || b.Content is string)
			{
				b.ContentTemplate = Template(glyph);
			}
		}
	}

	private static DataTemplate Template(string glyph)
	{
		if (Templates.TryGetValue(glyph, out var value))
		{
			return value;
		}
		FrameworkElementFactory frameworkElementFactory = new FrameworkElementFactory(typeof(StackPanel));
		frameworkElementFactory.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
		FrameworkElementFactory frameworkElementFactory2 = new FrameworkElementFactory(typeof(TextBlock));
		frameworkElementFactory2.SetValue(TextBlock.TextProperty, glyph);
		frameworkElementFactory2.SetValue(TextBlock.FontFamilyProperty, new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"));
		frameworkElementFactory2.SetValue(TextBlock.FontSizeProperty, 14.0);
		frameworkElementFactory2.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
		frameworkElementFactory2.SetValue(FrameworkElement.MarginProperty, new Thickness(0.0, 1.0, 7.0, 0.0));
		FrameworkElementFactory frameworkElementFactory3 = new FrameworkElementFactory(typeof(TextBlock));
		frameworkElementFactory3.SetBinding(TextBlock.TextProperty, new Binding());
		frameworkElementFactory3.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
		frameworkElementFactory.AppendChild(frameworkElementFactory2);
		frameworkElementFactory.AppendChild(frameworkElementFactory3);
		value = new DataTemplate
		{
			VisualTree = frameworkElementFactory
		};
		value.Seal();
		return Templates[glyph] = value;
	}

	public static void SetIcon(ContentControl c, ImageSource img)
	{
		if (c != null && img != null && (c.Content == null || c.Content is string))
		{
			if (!IconTemplates.TryGetValue(img, out var value))
			{
				FrameworkElementFactory frameworkElementFactory = new FrameworkElementFactory(typeof(StackPanel));
				frameworkElementFactory.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
				FrameworkElementFactory frameworkElementFactory2 = new FrameworkElementFactory(typeof(Image));
				frameworkElementFactory2.SetValue(Image.SourceProperty, img);
				frameworkElementFactory2.SetValue(FrameworkElement.WidthProperty, 16.0);
				frameworkElementFactory2.SetValue(FrameworkElement.HeightProperty, 16.0);
				frameworkElementFactory2.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
				frameworkElementFactory2.SetValue(FrameworkElement.MarginProperty, new Thickness(0.0, 0.0, 8.0, 0.0));
				FrameworkElementFactory frameworkElementFactory3 = new FrameworkElementFactory(typeof(TextBlock));
				frameworkElementFactory3.SetBinding(TextBlock.TextProperty, new Binding());
				frameworkElementFactory3.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
				frameworkElementFactory.AppendChild(frameworkElementFactory2);
				frameworkElementFactory.AppendChild(frameworkElementFactory3);
				value = new DataTemplate
				{
					VisualTree = frameworkElementFactory
				};
				value.Seal();
				IconTemplates[img] = value;
			}
			c.ContentTemplate = value;
		}
	}
}
