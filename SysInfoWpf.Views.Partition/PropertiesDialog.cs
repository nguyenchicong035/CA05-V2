using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SysInfoWpf.Views.Partition;

public sealed class PropertiesDialog : PDialog
{
	public PropertiesDialog(Window owner, string title, IEnumerable<(string K, string V)> rows)
		: base(owner, title, "Đóng", 560.0)
	{
		Cancel.Visibility = Visibility.Collapsed;
		Grid grid = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = new GridLength(190.0)
				},
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				}
			}
		};
		int num = 0;
		foreach (var (text, text2) in rows)
		{
			grid.RowDefinitions.Add(new RowDefinition
			{
				Height = GridLength.Auto
			});
			TextBlock textBlock = new TextBlock
			{
				Text = text,
				Margin = new Thickness(0.0, 3.0, 8.0, 3.0),
				TextWrapping = TextWrapping.Wrap
			};
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			TextBox textBox = new TextBox
			{
				Text = text2,
				IsReadOnly = true,
				BorderThickness = new Thickness(0.0),
				Background = Brushes.Transparent,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 3.0, 0.0, 3.0)
			};
			textBox.SetResourceReference(Control.ForegroundProperty, "TextBrush");
			Grid.SetRow(textBlock, num);
			Grid.SetRow(textBox, num);
			Grid.SetColumn(textBox, 1);
			grid.Children.Add(textBlock);
			grid.Children.Add(textBox);
			num++;
		}
		Body.Children.Add(grid);
	}
}
