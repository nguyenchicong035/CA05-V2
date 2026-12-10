using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace SysInfoWpf.Controls.Wizard;

public sealed class ReviewPage : UserControl
{
	public readonly ScrollViewer Scroll = new ScrollViewer
	{
		VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
		HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
	};

	public readonly TextBlock Title = new TextBlock
	{
		FontSize = 24.0,
		FontWeight = FontWeights.Bold,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
	};

	public readonly StackPanel PickedList = new StackPanel();

	public readonly ContentControl OptionsHost = new ContentControl
	{
		Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
	};

	public readonly ContentControl TermsHost = new ContentControl();

	public readonly CheckBox Agree = new CheckBox();

	public readonly Border AgreeBox;

	public readonly Button Back = new Button
	{
		Padding = new Thickness(16.0, 7.0, 16.0, 7.0),
		VerticalAlignment = VerticalAlignment.Center
	};

	public readonly Border Foot;

	private readonly StackPanel _body = new StackPanel
	{
		Margin = new Thickness(24.0, 16.0, 24.0, 16.0)
	};

	private readonly StackPanel _termsStack = new StackPanel();

	private readonly DockPanel _btns = new DockPanel();

	private readonly StackPanel _foot = new StackPanel();

	private bool _require = true;

	private bool _custom;

	public Button Primary { get; private set; } = new Button
	{
		MinWidth = 170.0,
		MinHeight = 38.0,
		VerticalAlignment = VerticalAlignment.Center
	};

	public TextBlock Hint { get; private set; } = new TextBlock
	{
		FontSize = 12.5,
		TextWrapping = TextWrapping.Wrap,
		TextAlignment = TextAlignment.Right,
		Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
		Visibility = Visibility.Collapsed
	};

	public bool RequireAgree
	{
		get
		{
			return _require;
		}
		set
		{
			_require = value;
			Paint();
		}
	}

	public event Action BackRequested;

	public event Action StartRequested;

	public event Action<PickCardItem> ItemRemoved;

	public event Action AgreeChanged;

	public ReviewPage()
	{
		Grid grid = new Grid
		{
			RowDefinitions = 
			{
				new RowDefinition
				{
					Height = new GridLength(1.0, GridUnitType.Star)
				},
				new RowDefinition
				{
					Height = GridLength.Auto
				}
			}
		};
		_body.Children.Add(Title);
		_body.Children.Add(PickedList);
		_body.Children.Add(OptionsHost);
		Scroll.Content = _body;
		grid.Children.Add(Scroll);
		TextBlock agreeText = new TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			Text = WizardText.Agree
		};
		Agree.Content = agreeText;
		Agree.Checked += (object _, RoutedEventArgs __) =>
		{
			Paint();
			AgreeChanged?.Invoke();
		};
		Agree.Unchecked += (object _, RoutedEventArgs __) =>
		{
			Paint();
			AgreeChanged?.Invoke();
		};
		AgreeBox = new Border
		{
			Child = Agree,
			CornerRadius = new CornerRadius(14.0),
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(12.0, 6.0, 12.0, 8.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		AgreeBox.SizeChanged += (object _, SizeChangedEventArgs e) =>
		{
			agreeText.MaxWidth = Math.Max(120.0, e.NewSize.Width - 56.0);
		};
		AgreeBox.SetResourceReference(Border.BackgroundProperty, "HubOkPanelBg");
		_termsStack.Children.Add(TermsHost);
		_termsStack.Children.Add(AgreeBox);
		Back.Content = WizardText.Back;
		Back.ToolTip = WizardText.BackTip;
		Back.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		Back.Click += (object _, RoutedEventArgs __) =>
		{
			BackRequested?.Invoke();
		};
		Primary.Content = WizardText.Start;
		Primary.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnMain");
		ToolTipService.SetShowOnDisabled(Primary, value: true);
		Primary.Click += (object _, RoutedEventArgs __) =>
		{
			StartRequested?.Invoke();
		};
		Hint.Text = WizardText.AgreeHint;
		Hint.SetResourceReference(TextBlock.ForegroundProperty, "WarnBrush");
		DockPanel.SetDock(Back, Dock.Left);
		_btns.Children.Add(Back);
		Primary.HorizontalAlignment = HorizontalAlignment.Right;
		_btns.Children.Add(Primary);
		_foot.Children.Add(_termsStack);
		_foot.Children.Add(_btns);
		_foot.Children.Add(Hint);
		Foot = WizardLook.Bar(_foot, new Thickness(24.0, 12.0, 24.0, 12.0), new Thickness(0.0, 1.0, 0.0, 0.0));
		Grid.SetRow(Foot, 1);
		grid.Children.Add(Foot);
		Content = grid;
		AutomationProperties.SetName(this, WizardText.StepReview);
		Paint();
	}

	public void UseParts(UIElement content, UIElement terms, Button primary, TextBlock hint)
	{
		_custom = true;
		Scroll.Content = content;
		_foot.Children.Remove(_termsStack);
		_foot.Children.Insert(0, terms);
		_btns.Children.Remove(Primary);
		Primary = primary;
		primary.HorizontalAlignment = HorizontalAlignment.Right;
		_btns.Children.Add(primary);
		_foot.Children.Remove(Hint);
		Hint = hint;
		_foot.Children.Add(hint);
	}

	public void SetPicked(IReadOnlyList<PickCardItem> picked, string primaryText)
	{
		Title.Text = WizardText.ReviewTitle(picked.Count);
		PickedList.Children.Clear();
		foreach (PickCardItem item2 in picked)
		{
			PickCardItem item = item2;
			DockPanel dockPanel = new DockPanel
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
			};
			Border border = PickCard.Logo(item2.Id, item2.Title, item2.Icon, 32.0);
			border.Margin = new Thickness(0.0, 0.0, 10.0, 0.0);
			border.VerticalAlignment = VerticalAlignment.Center;
			DockPanel.SetDock(border, Dock.Left);
			dockPanel.Children.Add(border);
			Button button = new Button
			{
				Content = WizardText.Remove,
				Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
				VerticalAlignment = VerticalAlignment.Center,
				ToolTip = WizardText.RemoveTip(item2.Title)
			};
			button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
			AutomationProperties.SetName(button, WizardText.RemoveTip(item2.Title));
			button.Click += (object _, RoutedEventArgs __) =>
			{
				ItemRemoved?.Invoke(item);
			};
			DockPanel.SetDock(button, Dock.Right);
			dockPanel.Children.Add(button);
			StackPanel stackPanel = new StackPanel
			{
				VerticalAlignment = VerticalAlignment.Center
			};
			stackPanel.Children.Add(new TextBlock
			{
				Text = item2.Title,
				FontSize = 13.5,
				FontWeight = FontWeights.SemiBold,
				TextTrimming = TextTrimming.CharacterEllipsis
			});
			if (item2.Sub.Length > 0)
			{
				stackPanel.Children.Add(WizardLook.Muted(new TextBlock
				{
					Text = item2.Sub,
					FontSize = 12.5,
					TextTrimming = TextTrimming.CharacterEllipsis
				}));
			}
			dockPanel.Children.Add(stackPanel);
			Border border2 = new Border
			{
				Child = dockPanel,
				Padding = new Thickness(14.0, 10.0, 14.0, 10.0),
				CornerRadius = new CornerRadius(14.0),
				BorderThickness = new Thickness(1.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
			};
			border2.SetResourceReference(Border.BackgroundProperty, "HubCardBrush");
			border2.SetResourceReference(Border.BorderBrushProperty, "HubCardBorderBrush");
			PickedList.Children.Add(border2);
		}
		Primary.Content = primaryText;
		Paint();
	}

	public void Paint(bool canStartOtherwise = true)
	{
		AgreeBox.Visibility = ((!_require) ? Visibility.Collapsed : Visibility.Visible);
		bool flag = !_require || Agree.IsChecked == true;
		AgreeBox.SetResourceReference(Border.BorderBrushProperty, flag ? "HubOkPanelBorderBrush" : "WarnBrush");
		if (!_custom)
		{
			Hint.Visibility = (flag ? (_require ? Visibility.Hidden : Visibility.Collapsed) : Visibility.Visible);
			Primary.IsEnabled = (flag & canStartOtherwise) && PickedList.Children.Count > 0;
		}
	}
}
