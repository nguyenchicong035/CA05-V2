using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using SysInfoWpf.Services.Wizard;

namespace SysInfoWpf.Controls.Wizard;

public sealed class SelectionBar : UserControl
{
	public readonly ContentControl LeftHost = new ContentControl
	{
		VerticalAlignment = VerticalAlignment.Center
	};

	public readonly TextBlock CountText;

	public readonly TextBlock NamesText;

	public readonly StackPanel Buttons = new StackPanel
	{
		Orientation = Orientation.Horizontal,
		HorizontalAlignment = HorizontalAlignment.Right,
		VerticalAlignment = VerticalAlignment.Center
	};

	public readonly Button Primary = new Button
	{
		MinWidth = 170.0,
		MinHeight = 38.0,
		Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
		VerticalAlignment = VerticalAlignment.Center
	};

	public readonly Border Bar;

	public SelectionBar(TextBlock count = null, TextBlock names = null)
	{
		SelectionBar selectionBar = this;
		CountText = count ?? new TextBlock();
		CountText.VerticalAlignment = VerticalAlignment.Center;
		CountText.FontSize = 13.0;
		CountText.FontWeight = FontWeights.SemiBold;
		CountText.TextTrimming = TextTrimming.CharacterEllipsis;
		NamesText = names ?? new TextBlock();
		NamesText.FontSize = 12.5;
		NamesText.TextTrimming = TextTrimming.CharacterEllipsis;
		NamesText.VerticalAlignment = VerticalAlignment.Center;
		NamesText.Margin = new Thickness(12.0, 0.0, 8.0, 0.0);
		WizardLook.Muted(NamesText);
		Primary.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnMain");
		ToolTipService.SetShowOnDisabled(Primary, value: true);
		DockPanel dockPanel = new DockPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			LastChildFill = true
		};
		DockPanel.SetDock(CountText, Dock.Left);
		dockPanel.Children.Add(CountText);
		dockPanel.Children.Add(NamesText);
		StackPanel right = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		right.Children.Add(Buttons);
		right.Children.Add(Primary);
		Grid row = new Grid();
		row.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		row.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		row.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		row.Children.Add(LeftHost);
		Grid.SetColumn(dockPanel, 1);
		row.Children.Add(dockPanel);
		Grid.SetColumn(right, 2);
		row.Children.Add(right);
		Border top = new Border
		{
			Visibility = Visibility.Collapsed,
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
			ClipToBounds = true
		};
		Grid g = new Grid();
		g.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		g.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		g.Children.Add(top);
		Grid.SetRow(row, 1);
		g.Children.Add(row);
		bool stacked = false;
		g.SizeChanged += (object _, SizeChangedEventArgs __) =>
		{
			Fit();
		};
		right.SizeChanged += (object _, SizeChangedEventArgs __) =>
		{
			Fit();
		};
		LeftHost.SizeChanged += (object _, SizeChangedEventArgs __) =>
		{
			Fit();
		};
		Bar = WizardLook.Bar(g, new Thickness(20.0, 10.0, 20.0, 10.0), new Thickness(0.0, 1.0, 0.0, 0.0));
		Content = Bar;
		void Fit()
		{
			if (!(g.ActualWidth <= 0.0))
			{
				bool flag = SelectionBarLayout.Stack(g.ActualWidth, NaturalWidth(selectionBar.LeftHost), NaturalWidth(right));
				if (flag != stacked)
				{
					stacked = flag;
					if (flag)
					{
						row.Children.Remove(selectionBar.LeftHost);
						top.Child = selectionBar.LeftHost;
						top.Visibility = Visibility.Visible;
					}
					else
					{
						top.Child = null;
						top.Visibility = Visibility.Collapsed;
						Grid.SetColumn(selectionBar.LeftHost, 0);
						row.Children.Insert(0, selectionBar.LeftHost);
					}
				}
			}
		}
	}

	private static double NaturalWidth(FrameworkElement e)
	{
		if (e == null || e.Visibility == Visibility.Collapsed)
		{
			return 0.0;
		}
		if (e is ContentControl { Content: FrameworkElement content })
		{
			if (content.Visibility == Visibility.Collapsed)
			{
				return 0.0;
			}
			content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
			return content.DesiredSize.Width + content.Margin.Left + content.Margin.Right;
		}
		e.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
		return e.DesiredSize.Width;
	}

	public void Update(int n, IEnumerable<string> names, string primaryText, bool canNext = true)
	{
		CountText.Text = ((n == 0) ? WizardText.NoneSelected : WizardText.Selected(n));
		NamesText.Text = WizardLogic.ShortNames(names, 4);
		Primary.Content = primaryText;
		Primary.IsEnabled = (n > 0) & canNext;
		Primary.ToolTip = ((n == 0) ? WizardText.PickFirstTip : WizardText.ContinueTip);
	}
}
