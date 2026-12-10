using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using SysInfoWpf.Controls.Wizard;

namespace SysInfoWpf.Views;

internal static class HubPageLook
{
	public const double CardRadius = 14.0;

	public const double SideWidth = 290.0;

	public static Border Card(UIElement child, Thickness margin)
	{
		Border border = new Border();
		border.Child = child;
		border.Margin = margin;
		border.Padding = new Thickness(16.0, 14.0, 16.0, 14.0);
		border.CornerRadius = new CornerRadius(14.0);
		border.BorderThickness = new Thickness(1.0);
		border.SetResourceReference(Border.BackgroundProperty, "HubCardBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "HubCardBorderBrush");
		return border;
	}

	public static Border Side(Panel content)
	{
		Border border = new Border();
		border.Width = 290.0;
		border.BorderThickness = new Thickness(1.0, 0.0, 0.0, 0.0);
		border.Child = new ScrollViewer
		{
			Content = content,
			Padding = new Thickness(20.0, 16.0, 18.0, 16.0),
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
		};
		border.SetResourceReference(Border.BackgroundProperty, "HubCardBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "HubCardBorderBrush");
		return border;
	}

	public static TextBlock SideTitle(string text, double top = 0.0)
	{
		return new TextBlock
		{
			Text = text,
			FontSize = 17.0,
			FontWeight = FontWeights.Bold,
			Margin = new Thickness(0.0, top, 0.0, 8.0),
			TextWrapping = TextWrapping.Wrap
		};
	}

	public static Line Dashed()
	{
		Line line = new Line();
		line.X1 = 0.0;
		line.X2 = 1.0;
		line.Stretch = Stretch.Fill;
		line.Height = 1.0;
		line.StrokeThickness = 1.0;
		line.StrokeDashArray = new DoubleCollection { 3.0, 3.0 };
		line.SnapsToDevicePixels = true;
		line.SetResourceReference(Shape.StrokeProperty, "HubCardBorderBrush");
		return line;
	}

	public static FrameworkElement SumRow(string label, TextBlock value, string valueKey = null)
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 7.0, 0.0, 7.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		TextBlock textBlock = new TextBlock
		{
			Text = label,
			FontSize = 13.5,
			VerticalAlignment = VerticalAlignment.Center,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0)
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "HubSubTextBrush");
		value.FontSize = 13.5;
		value.FontWeight = FontWeights.Bold;
		value.VerticalAlignment = VerticalAlignment.Center;
		value.TextAlignment = TextAlignment.Right;
		value.TextWrapping = TextWrapping.Wrap;
		value.MaxWidth = 174.0;
		if (valueKey != null)
		{
			value.SetResourceReference(TextBlock.ForegroundProperty, valueKey);
		}
		Grid.SetColumn(value, 1);
		grid.Children.Add(textBlock);
		grid.Children.Add(value);
		return new StackPanel
		{
			Children = 
			{
				(UIElement)grid,
				(UIElement)Dashed()
			}
		};
	}

	public static FrameworkElement StepRow(int n, string text, bool last = false)
	{
		TextBlock textBlock = new TextBlock
		{
			FontSize = 13.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 8.0, 0.0, 8.0),
			LineHeight = 20.0
		};
		textBlock.Inlines.Add(new Run($"{n}. ")
		{
			FontWeight = FontWeights.Bold
		});
		textBlock.Inlines.Add(new Run(text));
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(textBlock);
		if (!last)
		{
			stackPanel.Children.Add(Dashed());
		}
		return stackPanel;
	}

	public static Border InfoBox(string title, string body, Thickness margin)
	{
		Border border = WizardLook.InfoBox(title, body);
		border.Margin = margin;
		return border;
	}

	public static Grid TwoColumns(UIElement main, UIElement side)
	{
		Grid grid = new Grid();
		grid.SetResourceReference(Panel.BackgroundProperty, "HubCanvasBrush");
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.Children.Add(main);
		Grid.SetColumn(side, 1);
		grid.Children.Add(side);
		return grid;
	}
}
