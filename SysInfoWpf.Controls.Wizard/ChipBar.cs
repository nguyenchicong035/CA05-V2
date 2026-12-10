using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using SysInfoWpf.Services.Wizard;

namespace SysInfoWpf.Controls.Wizard;

public sealed class ChipBar : UserControl
{
	public readonly Grid Host = new Grid
	{
		ClipToBounds = true
	};

	public readonly StackPanel Panel = new StackPanel
	{
		Orientation = Orientation.Horizontal,
		VerticalAlignment = VerticalAlignment.Center
	};

	public readonly StackPanel Side = new StackPanel
	{
		Orientation = Orientation.Horizontal,
		VerticalAlignment = VerticalAlignment.Center,
		Margin = new Thickness(12.0, 0.0, 0.0, 0.0)
	};

	public Border More;

	public readonly List<ChipItem> Hidden = new List<ChipItem>();

	private readonly List<(Border Chip, ChipItem Item)> _chips = new List<(Border, ChipItem)>();

	private string _sig;

	private readonly WrapPanel _wrapPanel = new WrapPanel
	{
		Orientation = Orientation.Horizontal,
		VerticalAlignment = VerticalAlignment.Center
	};

	private bool _wrap;

	public string ActiveKey { get; private set; } = "";

	public bool WrapAll
	{
		get
		{
			return _wrap;
		}
		set
		{
			if (_wrap != value)
			{
				_wrap = value;
				Host.Children.Clear();
				Host.Children.Add(value ? ((Panel)_wrapPanel) : ((Panel)Panel));
				_sig = null;
			}
		}
	}

	private Panel Row
	{
		get
		{
			if (!_wrap)
			{
				return Panel;
			}
			return _wrapPanel;
		}
	}

	public event Action<string> ChipChanged;

	public event Action<string> SideChipChanged;

	public ChipBar()
	{
		Grid grid = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = GridLength.Auto
				}
			}
		};
		Host.Children.Add(Panel);
		Host.SizeChanged += (object _, SizeChangedEventArgs __) =>
		{
			LayoutChips();
		};
		grid.Children.Add(Host);
		Grid.SetColumn(Side, 1);
		grid.Children.Add(Side);
		Content = grid;
		AutomationProperties.SetName(this, WizardText.Categories);
	}

	public void SetChips(IReadOnlyList<ChipItem> chips, string activeKey)
	{
		if (chips == null)
		{
			chips = Array.Empty<ChipItem>();
		}
		string text = string.Join("|", chips.Select((ChipItem c) => c.Key + "/" + c.Text)) + "#" + activeKey;
		if (text == _sig)
		{
			return;
		}
		_sig = text;
		ActiveKey = activeKey ?? "";
		Row.Children.Clear();
		_chips.Clear();
		foreach (ChipItem chip in chips)
		{
			ChipItem item = chip;
			Border border = MakeChip(chip.Text, chip.Key == ActiveKey, () =>
			{
				Pick(item.Key);
			});
			if (_wrap)
			{
				border.Margin = new Thickness(0.0, 2.0, 6.0, 2.0);
			}
			Row.Children.Add(border);
			_chips.Add((border, chip));
		}
		More = MakeChip(WizardText.More, on: false, OpenMoreMenu);
		More.ToolTip = WizardText.MoreTip;
		Row.Children.Add(More);
		if (_wrap)
		{
			More.Visibility = Visibility.Collapsed;
		}
		else
		{
			LayoutChips();
		}
	}

	public void SetSide(IReadOnlyList<ChipItem> chips, string activeKey)
	{
		Side.Children.Clear();
		foreach (ChipItem item in chips ?? Array.Empty<ChipItem>())
		{
			string k = item.Key;
			Side.Children.Add(MakeChip(item.Text, k == activeKey, () =>
			{
				SideChipChanged?.Invoke(k);
			}, small: true));
		}
	}

	private void Pick(string key)
	{
		ChipChanged?.Invoke(key);
	}

	public void Select(string key)
	{
		Pick(key);
	}

	public void LayoutChips()
	{
		if (More == null || _chips.Count == 0 || _wrap)
		{
			return;
		}
		double actualWidth = Host.ActualWidth;
		if (actualWidth <= 0.0)
		{
			return;
		}
		Size availableSize = new Size(double.PositiveInfinity, double.PositiveInfinity);
		foreach (var chip in _chips)
		{
			chip.Chip.Visibility = Visibility.Visible;
			chip.Chip.Measure(availableSize);
		}
		((TextBlock)More.Child).Text = WizardText.More;
		More.Measure(availableSize);
		int activeIndex = _chips.FindIndex(((Border Chip, ChipItem Item) c) => c.Item.Key == ActiveKey);
		int num = WizardLogic.VisibleChips(_chips.Select(((Border Chip, ChipItem Item) c) => c.Chip.DesiredSize.Width).ToList(), actualWidth, activeIndex, More.DesiredSize.Width);
		Hidden.Clear();
		for (int num2 = num; num2 < _chips.Count; num2++)
		{
			_chips[num2].Chip.Visibility = Visibility.Collapsed;
			Hidden.Add(_chips[num2].Item);
		}
		if (Hidden.Count == 0)
		{
			More.Visibility = Visibility.Collapsed;
			return;
		}
		ChipItem chipItem = Hidden.FirstOrDefault((ChipItem c) => c.Key == ActiveKey);
		if (chipItem != null)
		{
			((TextBlock)More.Child).Text = chipItem.Text + " ▾";
		}
		PaintChip(More, chipItem != null);
		AutomationProperties.SetName(More, ((TextBlock)More.Child).Text);
		More.Visibility = Visibility.Visible;
	}

	private void OpenMoreMenu()
	{
		ContextMenu contextMenu = new ContextMenu
		{
			PlacementTarget = More,
			Placement = PlacementMode.Bottom
		};
		foreach (ChipItem item in Hidden)
		{
			MenuItem menuItem = new MenuItem
			{
				Header = item.Text,
				IsChecked = (item.Key == ActiveKey)
			};
			string k = item.Key;
			menuItem.Click += (object _, RoutedEventArgs __) =>
			{
				Pick(k);
			};
			contextMenu.Items.Add(menuItem);
		}
		contextMenu.IsOpen = true;
	}

	public static Border MakeChip(string text, bool on, Action pick, bool small = false)
	{
		TextBlock child = new TextBlock
		{
			Text = text,
			FontSize = 12.5
		};
		ClickableBorder clickableBorder = new ClickableBorder
		{
			Child = child,
			CornerRadius = new CornerRadius(18.0),
			Padding = (small ? new Thickness(10.0, 4.0, 10.0, 5.0) : new Thickness(14.0, 5.0, 14.0, 6.0)),
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
			BorderThickness = new Thickness(1.0),
			Cursor = Cursors.Hand,
			Focusable = true
		};
		PaintChip(clickableBorder, on);
		AutomationProperties.SetName(clickableBorder, text);
		clickableBorder.Click += (object _, RoutedEventArgs __) =>
		{
			pick();
		};
		return clickableBorder;
	}

	public static void PaintChip(Border chip, bool on)
	{
		TextBlock textBlock = (TextBlock)chip.Child;
		textBlock.FontWeight = (on ? FontWeights.SemiBold : FontWeights.Normal);
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, on ? "CheckTickBrush" : "TextBrush");
		chip.SetResourceReference(Border.BackgroundProperty, on ? "TextBrush" : "HubCardBrush");
		chip.SetResourceReference(Border.BorderBrushProperty, on ? "TextBrush" : "HubCardBorderBrush");
	}
}
