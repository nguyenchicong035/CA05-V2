using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Ai;

namespace SysInfoWpf.Controls;

public sealed class SpotlightSearch : Window
{
	private static readonly Dictionary<Window, SpotlightSearch> Open = new Dictionary<Window, SpotlightSearch>();

	private readonly SpotlightOptions _opt;

	private readonly TextBox _box = new TextBox();

	private readonly TextBlock _placeholder = new TextBlock();

	private readonly StackPanel _list = new StackPanel();

	private readonly ScrollViewer _scroll = new ScrollViewer();

	private readonly WrapPanel _chips = new WrapPanel();

	private readonly TextBlock _count = new TextBlock();

	private readonly Border _card = new Border();

	private readonly DispatcherTimer _debounce = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(60L)
	};

	private readonly List<SpotlightItem> _items = new List<SpotlightItem>();

	private readonly List<Border> _rows = new List<Border>();

	private string _chip = "";

	private int _sel = -1;

	private bool _closing;

	private IDisposable _backdrop;

	public static void Show(Window owner, SpotlightOptions options, string initialQuery = "")
	{
		if (owner != null && options != null)
		{
			if (Open.TryGetValue(owner, out var value) && value.IsLoaded)
			{
				value.Activate();
				value.FocusBox(initialQuery);
				return;
			}
			SpotlightSearch spotlightSearch = new SpotlightSearch(owner, options);
			Open[owner] = spotlightSearch;
			spotlightSearch.Show();
			spotlightSearch.FocusBox(initialQuery);
		}
	}

	public static void InstallHotkeys(Window owner, Func<SpotlightOptions> optionsFactory)
	{
		if (owner == null || optionsFactory == null)
		{
			return;
		}
		owner.PreviewKeyDown += (object s, KeyEventArgs e) =>
		{
			if ((Keyboard.Modifiers & ModifierKeys.Control) == 0 || (Keyboard.Modifiers & (ModifierKeys.Alt | ModifierKeys.Shift)) != 0 || (e.Key != Key.F && e.Key != Key.K))
			{
				return;
			}
			e.Handled = true;
			try
			{
				Show(owner, optionsFactory());
			}
			catch (Exception ex)
			{
				Diag.Silent("Spotlight.Hotkey", ex);
			}
		};
	}

	private SpotlightSearch(Window owner, SpotlightOptions opt)
	{
		_opt = opt;
		opt.RequestRefresh = () =>
		{
			if (IsVisible)
			{
				Refresh();
			}
		};
		Owner = owner;
		WindowStyle = WindowStyle.None;
		AllowsTransparency = true;
		Background = Brushes.Transparent;
		ShowInTaskbar = false;
		ResizeMode = ResizeMode.NoResize;
		SizeToContent = SizeToContent.Height;
		Width = 760.0;
		WindowStartupLocation = WindowStartupLocation.Manual;
		if (Application.Current?.TryFindResource("UiFont") is FontFamily fontFamily)
		{
			FontFamily = fontFamily;
		}
		UseLayoutRounding = true;
		SnapsToDevicePixels = true;
		Content = BuildCard();
		_debounce.Tick += (object? s, EventArgs e) =>
		{
			_debounce.Stop();
			Refresh();
		};
		Loaded += (object s, RoutedEventArgs e) =>
		{
			PositionOverOwner();
			try
			{
				_backdrop = Backdrop.Show(Owner, blur: false);
			}
			catch (Exception ex)
			{
				Diag.Silent("Spotlight.Backdrop", ex);
			}
			if (Owner != null)
			{
				Owner.Activated += OwnerActivated;
			}
			Animate();
			Refresh();
		};
		Closed += (object? s, EventArgs e) =>
		{
			if (Owner != null)
			{
				Owner.Activated -= OwnerActivated;
			}
			try
			{
				_backdrop?.Dispose();
			}
			catch
			{
			}
			_backdrop = null;
			if (Owner != null && Open.TryGetValue(Owner, out var value) && value == this)
			{
				Open.Remove(Owner);
			}
			try
			{
				_opt.Closed?.Invoke();
			}
			catch (Exception ex)
			{
				Diag.Silent("Spotlight.Closed", ex);
			}
			try
			{
				Owner?.Activate();
			}
			catch
			{
			}
		};
		PreviewKeyDown += OnKey;
	}

	private void OwnerActivated(object sender, EventArgs e)
	{
		if (!_closing)
		{
			CloseSoft();
		}
	}

	private UIElement BuildCard()
	{
		_card.CornerRadius = new CornerRadius(8.0);
		_card.BorderThickness = new Thickness(1.0);
		_card.Margin = new Thickness(24.0);
		_card.Effect = new DropShadowEffect
		{
			BlurRadius = 48.0,
			ShadowDepth = 14.0,
			Direction = 270.0,
			Opacity = 0.35
		};
		_card.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		_card.SetResourceReference(Border.BorderBrushProperty, "LineStrongBrush");
		_card.RenderTransformOrigin = new Point(0.5, 0.2);
		_card.RenderTransform = new ScaleTransform(1.0, 1.0);
		DockPanel dockPanel = new DockPanel();
		Grid grid = new Grid
		{
			Margin = new Thickness(22.0, 18.0, 18.0, 14.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		Path path = new Path
		{
			Data = Geometry.Parse("M10.5,3 A7.5,7.5 0 1 1 10.5,18 A7.5,7.5 0 1 1 10.5,3 Z M16,16 L21.5,21.5"),
			StrokeThickness = 2.2,
			StrokeStartLineCap = PenLineCap.Round,
			StrokeEndLineCap = PenLineCap.Round,
			Width = 22.0,
			Height = 22.0,
			Stretch = Stretch.Uniform,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 14.0, 0.0)
		};
		path.SetResourceReference(Shape.StrokeProperty, "AccentBrush");
		grid.Children.Add(path);
		Grid grid2 = new Grid();
		_box.FontSize = 21.0;
		_box.BorderThickness = new Thickness(0.0);
		_box.Background = Brushes.Transparent;
		_box.Padding = new Thickness(0.0, 4.0, 0.0, 4.0);
		_box.VerticalContentAlignment = VerticalAlignment.Center;
		_box.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		_box.SetResourceReference(TextBoxBase.CaretBrushProperty, "AccentBrush");
		_box.FocusVisualStyle = null;
		_box.TextChanged += (object s, TextChangedEventArgs e) =>
		{
			_placeholder.Visibility = ((!string.IsNullOrEmpty(_box.Text)) ? Visibility.Collapsed : Visibility.Visible);
			_debounce.Stop();
			_debounce.Start();
		};
		_box.Style = new Style(typeof(TextBox));
		_placeholder.Text = LanguageManager.Translate(_opt.Placeholder ?? "");
		_placeholder.FontSize = 21.0;
		_placeholder.IsHitTestVisible = false;
		_placeholder.VerticalAlignment = VerticalAlignment.Center;
		_placeholder.Margin = new Thickness(2.0, 0.0, 0.0, 0.0);
		_placeholder.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		grid2.Children.Add(_box);
		grid2.Children.Add(_placeholder);
		Grid.SetColumn(grid2, 1);
		grid.Children.Add(grid2);
		Border border = KeyCap("Esc");
		border.VerticalAlignment = VerticalAlignment.Center;
		border.Margin = new Thickness(12.0, 0.0, 0.0, 0.0);
		border.Cursor = Cursors.Hand;
		border.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			CloseSoft();
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		Grid grid3 = null;
		if (_opt.AiSource != null)
		{
			grid3 = new Grid();
			AiSearchBox aiSearchBox = new AiSearchBox(_box, _placeholder, grid3, new CornerRadius(12.0), new Thickness(10.0, 8.0, 8.0, 4.0), null, 0.0, LanguageManager.IsEnglish ? "Ask in plain words: slow PC, check battery, flaky network…" : "Hỏi bằng lời: máy chạy chậm, kiểm tra pin, mạng chập chờn…");
			aiSearchBox.Button.Margin = new Thickness(12.0, 0.0, 0.0, 0.0);
			stackPanel.Children.Add(aiSearchBox.Button);
			AiSearchHook.Attach(this, () =>
			{
				if ((_box.Text ?? "").Trim().Length > 0)
				{
					Refresh();
				}
			});
		}
		stackPanel.Children.Add(border);
		Grid.SetColumn(stackPanel, 2);
		grid.Children.Add(stackPanel);
		FrameworkElement element = grid;
		if (grid3 != null)
		{
			grid3.Children.Insert(0, grid);
			element = grid3;
		}
		DockPanel.SetDock(element, Dock.Top);
		dockPanel.Children.Add(element);
		if (_opt.Chips != null && _opt.Chips.Length != 0)
		{
			_chips.Margin = new Thickness(20.0, 0.0, 20.0, 10.0);
			_chip = _opt.Chips[0];
			string[] chips = _opt.Chips;
			foreach (string label in chips)
			{
				_chips.Children.Add(MakeChip(label));
			}
			DockPanel.SetDock(_chips, Dock.Top);
			dockPanel.Children.Add(_chips);
			UpdateChips();
		}
		Border border2 = new Border
		{
			Height = 1.0,
			Margin = new Thickness(0.0)
		};
		border2.SetResourceReference(Border.BackgroundProperty, "LineBrush");
		DockPanel.SetDock(border2, Dock.Top);
		dockPanel.Children.Add(border2);
		Border border3 = new Border
		{
			Padding = new Thickness(20.0, 10.0, 20.0, 12.0),
			CornerRadius = new CornerRadius(0.0, 0.0, 20.0, 20.0),
			BorderThickness = new Thickness(0.0, 1.0, 0.0, 0.0)
		};
		border3.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		border3.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		Grid grid4 = new Grid();
		grid4.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid4.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel2.Children.Add(KeyCap("↑"));
		stackPanel2.Children.Add(KeyCap("↓"));
		stackPanel2.Children.Add(Hint("chọn"));
		stackPanel2.Children.Add(KeyCap("↵"));
		stackPanel2.Children.Add(Hint("mở"));
		stackPanel2.Children.Add(KeyCap("Tab"));
		stackPanel2.Children.Add(Hint("đổi nhóm"));
		stackPanel2.Children.Add(KeyCap("Esc"));
		stackPanel2.Children.Add(Hint("đóng"));
		grid4.Children.Add(stackPanel2);
		_count.FontSize = 12.0;
		_count.VerticalAlignment = VerticalAlignment.Center;
		_count.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		Grid.SetColumn(_count, 1);
		grid4.Children.Add(_count);
		border3.Child = grid4;
		DockPanel.SetDock(border3, Dock.Bottom);
		dockPanel.Children.Add(border3);
		_scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
		_scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
		_scroll.MaxHeight = 430.0;
		_scroll.Padding = new Thickness(10.0, 8.0, 10.0, 8.0);
		_scroll.Content = _list;
		dockPanel.Children.Add(_scroll);
		_card.Child = dockPanel;
		return _card;
	}

	private static Border KeyCap(string text)
	{
		Border border = new Border();
		border.CornerRadius = new CornerRadius(6.0);
		border.BorderThickness = new Thickness(1.0, 1.0, 1.0, 2.0);
		border.Padding = new Thickness(7.0, 1.0, 7.0, 1.0);
		border.Margin = new Thickness(0.0, 0.0, 4.0, 0.0);
		border.MinWidth = 22.0;
		border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineStrongBrush");
		TextBlock textBlock = new TextBlock
		{
			Text = text,
			FontSize = 11.0,
			FontWeight = FontWeights.SemiBold,
			HorizontalAlignment = HorizontalAlignment.Center
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		border.Child = textBlock;
		return border;
	}

	private static TextBlock Hint(string text)
	{
		TextBlock textBlock = new TextBlock();
		textBlock.Text = LanguageManager.Translate(text);
		textBlock.FontSize = 12.0;
		textBlock.Margin = new Thickness(2.0, 0.0, 14.0, 0.0);
		textBlock.VerticalAlignment = VerticalAlignment.Center;
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		return textBlock;
	}

	private Border MakeChip(string label)
	{
		Border border = new Border();
		border.CornerRadius = new CornerRadius(999.0);
		border.BorderThickness = new Thickness(1.0);
		border.Padding = new Thickness(12.0, 4.0, 12.0, 5.0);
		border.Margin = new Thickness(0.0, 0.0, 6.0, 4.0);
		border.Cursor = Cursors.Hand;
		border.Tag = label;
		TextBlock child = new TextBlock
		{
			Text = LanguageManager.Translate(label),
			FontSize = 12.5,
			FontWeight = FontWeights.SemiBold
		};
		border.Child = child;
		border.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			_chip = label;
			UpdateChips();
			Refresh();
			FocusBox(null);
		};
		return border;
	}

	private void UpdateChips()
	{
		foreach (Border item in _chips.Children.OfType<Border>())
		{
			bool flag = string.Equals(item.Tag as string, _chip, StringComparison.Ordinal);
			TextBlock textBlock = (TextBlock)item.Child;
			if (flag)
			{
				item.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
				item.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
				textBlock.Foreground = Brushes.White;
			}
			else
			{
				item.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
				item.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
				textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
			}
		}
	}

	private void Refresh()
	{
		string q = (_box.Text ?? "").Trim();
		List<SpotlightItem> list;
		try
		{
			list = ((q.Length != 0) ? (_opt.Search?.Invoke(q, _chip) ?? new List<SpotlightItem>()) : (_opt.Suggestions?.Invoke(_chip) ?? new List<SpotlightItem>()));
		}
		catch (Exception ex)
		{
			Diag.Silent("Spotlight.Search", ex);
			list = new List<SpotlightItem>();
		}
		HashSet<SpotlightItem> hashSet = new HashSet<SpotlightItem>();
		if (q.Length > 0 && _opt.AiSource != null && _opt.AiItems != null)
		{
			try
			{
				IReadOnlyList<string> readOnlyList = SemanticSearchService.Instance.Hits(_opt.AiSource, q, () =>
				{
					if (IsVisible && (_box.Text ?? "").Trim() == q)
					{
						Refresh();
					}
				});
				if (readOnlyList != null)
				{
					HashSet<string> have = new HashSet<string>(list.Select((SpotlightItem d) => d.Title ?? ""), StringComparer.OrdinalIgnoreCase);
					List<SpotlightItem> list2 = (from a in _opt.AiItems(readOnlyList, _chip)
						where have.Add(a.Title ?? "")
						select a).ToList();
					foreach (SpotlightItem item in list2)
					{
						hashSet.Add(item);
					}
					list = list.Concat(list2).ToList();
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("Spotlight.Ai", ex2);
			}
		}
		_items.Clear();
		_items.AddRange(list.Take(60));
		_rows.Clear();
		_list.Children.Clear();
		if (q.Length == 0 && _items.Count > 0)
		{
			_list.Children.Add(SectionHeader("GỢI Ý NHANH"));
		}
		string text = null;
		for (int num = 0; num < _items.Count; num++)
		{
			SpotlightItem spotlightItem = _items[num];
			if (q.Length > 0 && !string.IsNullOrEmpty(spotlightItem.Group) && spotlightItem.Group != text)
			{
				_list.Children.Add(hashSet.Contains(spotlightItem) ? AiLook.SectionHeader(LanguageManager.Translate(spotlightItem.Group).ToUpperInvariant()) : SectionHeader(spotlightItem.Group.ToUpperInvariant()));
				text = spotlightItem.Group;
			}
			Border border = BuildRow(spotlightItem, q, num);
			_rows.Add(border);
			_list.Children.Add(border);
		}
		if (_items.Count == 0)
		{
			_list.Children.Add(EmptyState(q));
		}
		_sel = ((_items.Count <= 0) ? (-1) : 0);
		UpdateSelection(scroll: false);
		TextBlock count = _count;
		string text2;
		if (LanguageManager.IsEnglish)
		{
			text2 = ((q.Length == 0) ? "Type to search — accents optional (e.g. \"printer\", \"battery\", \"dns\")" : (_items.Count + " results"));
		}
		else
		{
			text2 = ((q.Length == 0) ? "Gõ để tìm — bỏ dấu cũng được (vd: \"may in\", \"pin\", \"dns\")" : (_items.Count + " kết quả"));
		}
		count.Text = text2;
	}

	private TextBlock SectionHeader(string text)
	{
		TextBlock textBlock = new TextBlock();
		textBlock.Text = LanguageManager.Translate(text);
		textBlock.FontSize = 11.0;
		textBlock.FontWeight = FontWeights.Bold;
		textBlock.Margin = new Thickness(12.0, 8.0, 0.0, 4.0);
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		return textBlock;
	}

	private UIElement EmptyState(string q)
	{
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(14.0, 18.0, 14.0, 18.0),
			HorizontalAlignment = HorizontalAlignment.Center
		};
		TextBlock textBlock = new TextBlock
		{
			Text = LanguageManager.Translate((q.Length == 0) ? "Gõ tên công cụ hoặc việc cần làm" : ("Không thấy “" + q + "”")),
			FontSize = 15.0,
			FontWeight = FontWeights.SemiBold,
			HorizontalAlignment = HorizontalAlignment.Center
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		stackPanel.Children.Add(textBlock);
		List<string> list = ((q.Length <= 0) ? new List<string>() : (_opt.DidYouMean?.Invoke(q) ?? new List<string>()));
		if (list.Count > 0)
		{
			TextBlock textBlock2 = new TextBlock
			{
				Text = LanguageManager.Translate("Thử:"),
				FontSize = 12.5,
				Margin = new Thickness(0.0, 10.0, 0.0, 6.0),
				HorizontalAlignment = HorizontalAlignment.Center
			};
			textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			stackPanel.Children.Add(textBlock2);
			WrapPanel wrapPanel = new WrapPanel
			{
				HorizontalAlignment = HorizontalAlignment.Center
			};
			foreach (string item in list)
			{
				string word = item;
				Border border = new Border
				{
					CornerRadius = new CornerRadius(999.0),
					BorderThickness = new Thickness(1.0),
					Padding = new Thickness(12.0, 4.0, 12.0, 5.0),
					Margin = new Thickness(0.0, 0.0, 6.0, 4.0),
					Cursor = Cursors.Hand
				};
				TextBlock textBlock3 = new TextBlock
				{
					Text = word,
					FontSize = 12.5,
					FontWeight = FontWeights.SemiBold
				};
				textBlock3.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
				border.Child = textBlock3;
				border.MouseLeftButtonUp += (object o, MouseButtonEventArgs e) =>
				{
					e.Handled = true;
					FocusBox(word);
				};
				border.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
				border.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
				wrapPanel.Children.Add(border);
			}
			stackPanel.Children.Add(wrapPanel);
		}
		return stackPanel;
	}

	private Border BuildRow(SpotlightItem it, string q, int index)
	{
		Border border = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(10.0, 8.0, 12.0, 8.0),
			Margin = new Thickness(0.0, 1.0, 0.0, 1.0),
			Cursor = Cursors.Hand,
			Background = Brushes.Transparent,
			Tag = index
		};
		Grid grid = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = GridLength.Auto
				},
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
		Border border2 = new Border
		{
			Width = 38.0,
			Height = 38.0,
			CornerRadius = new CornerRadius(10.0),
			BorderThickness = new Thickness(1.0),
			Margin = new Thickness(0.0, 0.0, 12.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		border2.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		border2.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		border2.Child = new Image
		{
			Width = 22.0,
			Height = 22.0,
			Source = (it.Icon ?? Icons.Get(string.IsNullOrEmpty(it.IconKey) ? "info" : it.IconKey))
		};
		grid.Children.Add(border2);
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		TextBlock textBlock = new TextBlock
		{
			FontSize = 14.5,
			FontWeight = FontWeights.SemiBold,
			TextTrimming = TextTrimming.CharacterEllipsis
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		AddHighlighted(textBlock, LanguageManager.Translate(it.Title ?? ""), q);
		stackPanel.Children.Add(textBlock);
		if (!string.IsNullOrWhiteSpace(it.Subtitle))
		{
			TextBlock textBlock2 = new TextBlock
			{
				Text = LanguageManager.Translate(it.Subtitle),
				FontSize = 12.0,
				Margin = new Thickness(0.0, 1.0, 0.0, 0.0),
				TextTrimming = TextTrimming.CharacterEllipsis
			};
			textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			stackPanel.Children.Add(textBlock2);
		}
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(10.0, 0.0, 0.0, 0.0)
		};
		if (!string.IsNullOrEmpty(it.Badge))
		{
			Border border3 = new Border
			{
				CornerRadius = new CornerRadius(999.0),
				Padding = new Thickness(8.0, 1.0, 8.0, 2.0),
				Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
				BorderThickness = new Thickness(1.0)
			};
			border3.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
			border3.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
			TextBlock textBlock3 = new TextBlock
			{
				Text = LanguageManager.Translate(it.Badge),
				FontSize = 11.0,
				FontWeight = FontWeights.SemiBold
			};
			textBlock3.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			border3.Child = textBlock3;
			stackPanel2.Children.Add(border3);
		}
		Border border4 = KeyCap("↵");
		border4.Visibility = Visibility.Hidden;
		border4.Name = "EnterCap";
		stackPanel2.Children.Add(border4);
		Grid.SetColumn(stackPanel2, 2);
		grid.Children.Add(stackPanel2);
		border.Child = grid;
		border.MouseEnter += (object s, MouseEventArgs e) =>
		{
			_sel = index;
			UpdateSelection(scroll: false);
		};
		border.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			_sel = index;
			Activate(index);
		};
		return border;
	}

	private static void AddHighlighted(TextBlock tb, string text, string q)
	{
		Tuple<int, int> tuple = (string.IsNullOrEmpty(q) ? Tuple.Create(-1, 0) : ToolsSearchCore.FindHighlight(text, q));
		if (tuple.Item1 < 0 || tuple.Item2 <= 0 || tuple.Item1 + tuple.Item2 > text.Length)
		{
			tb.Text = text;
			return;
		}
		if (tuple.Item1 > 0)
		{
			tb.Inlines.Add(new Run(text.Substring(0, tuple.Item1)));
		}
		Run run = new Run(text.Substring(tuple.Item1, tuple.Item2))
		{
			FontWeight = FontWeights.Bold
		};
		run.SetResourceReference(TextElement.ForegroundProperty, "AccentBrush");
		tb.Inlines.Add(run);
		if (tuple.Item1 + tuple.Item2 < text.Length)
		{
			tb.Inlines.Add(new Run(text.Substring(tuple.Item1 + tuple.Item2)));
		}
	}

	private void UpdateSelection(bool scroll)
	{
		for (int i = 0; i < _rows.Count; i++)
		{
			Border border = _rows[i];
			bool flag = i == _sel;
			if (flag)
			{
				border.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
			}
			else
			{
				border.Background = Brushes.Transparent;
			}
			Border border2 = FindCap(border);
			if (border2 != null)
			{
				border2.Visibility = ((!flag) ? Visibility.Hidden : Visibility.Visible);
			}
		}
		if (scroll && _sel >= 0 && _sel < _rows.Count)
		{
			_rows[_sel].BringIntoView();
		}
	}

	private static Border FindCap(Border row)
	{
		if (!(row.Child is Grid grid))
		{
			return null;
		}
		foreach (object child in grid.Children)
		{
			if (!(child is StackPanel stackPanel))
			{
				continue;
			}
			foreach (object child2 in stackPanel.Children)
			{
				if (child2 is Border { Name: "EnterCap" } border)
				{
					return border;
				}
			}
		}
		return null;
	}

	private void Activate(int index)
	{
		if (index < 0 || index >= _items.Count)
		{
			return;
		}
		SpotlightItem it = _items[index];
		CloseSoft();
		if (it.Open == null)
		{
			return;
		}
		Owner?.Dispatcher.BeginInvoke((Action)(() =>
		{
			try
			{
				it.Open();
			}
			catch (Exception ex)
			{
				Diag.Silent("Spotlight.Open", ex);
			}
		}), DispatcherPriority.Background);
	}

	private void OnKey(object sender, KeyEventArgs e)
	{
		switch (e.Key)
		{
		case Key.Escape:
			if (!string.IsNullOrEmpty(_box.Text))
			{
				_box.Text = "";
			}
			else
			{
				CloseSoft();
			}
			e.Handled = true;
			break;
		case Key.Down:
			if (_items.Count > 0)
			{
				_sel = (_sel + 1) % _items.Count;
				UpdateSelection(scroll: true);
			}
			e.Handled = true;
			break;
		case Key.Up:
			if (_items.Count > 0)
			{
				_sel = (_sel - 1 + _items.Count) % _items.Count;
				UpdateSelection(scroll: true);
			}
			e.Handled = true;
			break;
		case Key.Return:
			Activate(_sel);
			e.Handled = true;
			break;
		case Key.Tab:
			if (_opt.Chips != null && _opt.Chips.Length > 1)
			{
				int num = Array.IndexOf(_opt.Chips, _chip);
				num = (((Keyboard.Modifiers & ModifierKeys.Shift) != 0) ? ((num - 1 + _opt.Chips.Length) % _opt.Chips.Length) : ((num + 1) % _opt.Chips.Length));
				_chip = _opt.Chips[num];
				UpdateChips();
				Refresh();
			}
			e.Handled = true;
			break;
		case Key.F:
		case Key.K:
			if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
			{
				_box.SelectAll();
				e.Handled = true;
			}
			break;
		}
	}

	private void FocusBox(string text)
	{
		if (text != null)
		{
			_box.Text = text;
			_box.CaretIndex = text.Length;
		}
		Dispatcher.BeginInvoke((Action)(() =>
		{
			try
			{
				_box.Focus();
				Keyboard.Focus(_box);
			}
			catch
			{
			}
		}), DispatcherPriority.Input);
	}

	private void CloseSoft()
	{
		if (_closing)
		{
			return;
		}
		_closing = true;
		try
		{
			DoubleAnimation doubleAnimation = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(90L));
			doubleAnimation.Completed += (object? s, EventArgs e) =>
			{
				try
				{
					Close();
				}
				catch
				{
				}
			};
			BeginAnimation(UIElement.OpacityProperty, doubleAnimation);
		}
		catch
		{
			try
			{
				Close();
			}
			catch
			{
			}
		}
	}

	private void Animate()
	{
		try
		{
			Opacity = 0.0;
			BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(140L)));
			ScaleTransform scaleTransform = (ScaleTransform)_card.RenderTransform;
			CubicEase easingFunction = new CubicEase
			{
				EasingMode = EasingMode.EaseOut
			};
			scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, 1.0, TimeSpan.FromMilliseconds(170L))
			{
				EasingFunction = easingFunction
			});
			scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, 1.0, TimeSpan.FromMilliseconds(170L))
			{
				EasingFunction = easingFunction
			});
		}
		catch
		{
			Opacity = 1.0;
		}
	}

	private void PositionOverOwner()
	{
		try
		{
			Window owner = Owner;
			if (owner != null && owner.Content is FrameworkElement { IsLoaded: not false } frameworkElement)
			{
				PresentationSource presentationSource = PresentationSource.FromVisual(frameworkElement);
				Point point = frameworkElement.PointToScreen(new Point(0.0, 0.0));
				Point point2 = frameworkElement.PointToScreen(new Point(frameworkElement.ActualWidth, frameworkElement.ActualHeight));
				if (presentationSource?.CompositionTarget != null)
				{
					Matrix transformFromDevice = presentationSource.CompositionTarget.TransformFromDevice;
					point = transformFromDevice.Transform(point);
					point2 = transformFromDevice.Transform(point2);
				}
				double num = (Width = Math.Min(760.0, Math.Max(520.0, point2.X - point.X - 40.0)));
				Left = point.X + (point2.X - point.X - num) / 2.0;
				Top = point.Y + Math.Max(24.0, (point2.Y - point.Y) * 0.12);
				_scroll.MaxHeight = Math.Max(220.0, Math.Min(460.0, (point2.Y - point.Y) * 0.55));
				Rect workAreaDips = DialogSizing.GetWorkAreaDips(this);
				Width = Math.Min(num, Math.Max(200.0, workAreaDips.Width - 16.0));
				Left = TrayPopupPlacement.Clamp(Left, workAreaDips.Left + 8.0, workAreaDips.Right - 8.0 - Width);
				Top = Math.Max(Top, workAreaDips.Top + 8.0);
			}
			else
			{
				WindowStartupLocation = WindowStartupLocation.CenterScreen;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Spotlight.Position", ex);
		}
	}
}
