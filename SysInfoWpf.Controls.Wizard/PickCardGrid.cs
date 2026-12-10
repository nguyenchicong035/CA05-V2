using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SysInfoWpf.Services.Phien5;
using SysInfoWpf.Services.Wizard;

namespace SysInfoWpf.Controls.Wizard;

public sealed class PickCardGrid : UserControl
{
	public readonly WrapPanel Panel = new WrapPanel
	{
		Margin = new Thickness(22.0, 0.0, 14.0, 12.0)
	};

	public readonly ScrollViewer Scroll;

	public readonly Border EmptyBox;

	public readonly TextBlock EmptyText = new TextBlock
	{
		TextWrapping = TextWrapping.Wrap,
		TextAlignment = TextAlignment.Center,
		FontSize = 14.0
	};

	public readonly StackPanel EmptyExtras = new StackPanel
	{
		HorizontalAlignment = HorizontalAlignment.Center
	};

	public readonly Button ClearSearch;

	public PickMode Mode;

	public int Chunk = 60;

	public double MinCell = 172.0;

	public bool Rows;

	public Func<PickCardItem, PickCard> CardFactory;

	private int _total;

	private Func<int, FrameworkElement> _build;

	private Action<int> _paint;

	private List<PickCardItem> _all = new List<PickCardItem>();

	private List<PickCardItem> _shown = new List<PickCardItem>();

	private Func<PickCardItem, bool> _filter = (PickCardItem _) => true;

	private Func<IEnumerable<PickCardItem>, IEnumerable<PickCardItem>> _order;

	private readonly Dictionary<PickCardItem, PickCard> _cardOf = new Dictionary<PickCardItem, PickCard>();

	public int Built => Panel.Children.Count;

	public int Total => _total;

	public IReadOnlyList<PickCardItem> Items => _all;

	public IReadOnlyList<PickCardItem> Shown => _shown;

	public event Action SelectionChanged;

	public event Action<PickCardItem> CardInvoked;

	public event Action ClearSearchRequested;

	public PickCardGrid()
	{
		Scroll = new ScrollViewer
		{
			Content = Panel,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
		};
		Scroll.SizeChanged += (object _, SizeChangedEventArgs __) =>
		{
			FitCards();
		};
		Scroll.ScrollChanged += (object _, ScrollChangedEventArgs e) =>
		{
			if (e.VerticalChange != 0.0 || e.HorizontalChange != 0.0)
			{
				CloseCardToolTips();
			}
			if (HubListLogic.NeedMore(Panel.Children.Count, _total, e.VerticalOffset, e.ViewportHeight, e.ExtentHeight))
			{
				Dispatcher.BeginInvoke((Action)(() =>
				{
					MoreCards(paint: true);
				}), DispatcherPriority.Background);
			}
		};
		Loaded += (object _, RoutedEventArgs __) =>
		{
			WheelRouter.AttachTo(this);
		};
		Scroll.PreviewMouseWheel += OnWheel;
		KeyboardNavigation.SetTabNavigation(Panel, KeyboardNavigationMode.Continue);
		StackPanel stackPanel = new StackPanel
		{
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			MaxWidth = 520.0,
			Margin = new Thickness(16.0)
		};
		WizardLook.Muted(EmptyText);
		stackPanel.Children.Add(EmptyText);
		stackPanel.Children.Add(EmptyExtras);
		ClearSearch = new Button
		{
			Content = WizardText.ClearSearch,
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0),
			Padding = new Thickness(14.0, 6.0, 14.0, 6.0),
			HorizontalAlignment = HorizontalAlignment.Center,
			Visibility = Visibility.Collapsed
		};
		ClearSearch.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		ClearSearch.Click += (object _, RoutedEventArgs __) =>
		{
			ClearSearchRequested?.Invoke();
		};
		stackPanel.Children.Add(ClearSearch);
		EmptyBox = new Border
		{
			Child = stackPanel,
			Visibility = Visibility.Collapsed
		};
		Content = new Grid
		{
			Children = 
			{
				(UIElement)Scroll,
				(UIElement)EmptyBox
			}
		};
	}

	private void CloseCardToolTips()
	{
		try
		{
			foreach (PresentationSource item in PresentationSource.CurrentSources.OfType<PresentationSource>().ToList())
			{
				Visual rootVisual = item.RootVisual;
				if (rootVisual == null || !(rootVisual.GetType().Name == "PopupRoot"))
				{
					continue;
				}
				ToolTip toolTip = FindToolTip(rootVisual, 0);
				if (toolTip != null && toolTip.IsOpen)
				{
					Visual placementTarget = toolTip.PlacementTarget;
					if (placementTarget == null || Panel.IsAncestorOf(placementTarget))
					{
						toolTip.IsOpen = false;
					}
				}
			}
		}
		catch (InvalidOperationException)
		{
		}
	}

	private static ToolTip FindToolTip(DependencyObject d, int depth)
	{
		if (d is ToolTip result)
		{
			return result;
		}
		if (depth >= 6 || !(d is Visual))
		{
			return null;
		}
		int childrenCount = VisualTreeHelper.GetChildrenCount(d);
		for (int i = 0; i < childrenCount; i++)
		{
			ToolTip toolTip = FindToolTip(VisualTreeHelper.GetChild(d, i), depth + 1);
			if (toolTip != null)
			{
				return toolTip;
			}
		}
		return null;
	}

	private void OnWheel(object sender, MouseWheelEventArgs e)
	{
		if (e.Handled || e.Delta == 0 || (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0)
		{
			return;
		}
		DependencyObject dependencyObject = e.OriginalSource as DependencyObject;
		while (dependencyObject != null && dependencyObject != Scroll)
		{
			if (dependencyObject is ComboBox { IsDropDownOpen: not false })
			{
				return;
			}
			dependencyObject = ((dependencyObject is Visual) ? VisualTreeHelper.GetParent(dependencyObject) : LogicalTreeHelper.GetParent(dependencyObject));
		}
		if (WheelRoute.CanScroll(verticalDisabled: false, Scroll.ScrollableHeight, Scroll.VerticalOffset, e.Delta))
		{
			WheelRouter.ScrollBy(Scroll, e.Delta);
			e.Handled = true;
		}
	}

	public void SetSource(int count, Func<int, FrameworkElement> build, Action<int> paint, bool paintNow = false)
	{
		_total = Math.Max(0, count);
		_build = build;
		_paint = paint;
		Panel.Children.Clear();
		Scroll.Visibility = Visibility.Visible;
		MoreCards(paintNow);
		Scroll.ScrollToTop();
	}

	public void RestoreOffset(double offset)
	{
		if (offset <= 0.0 || _build == null)
		{
			return;
		}
		for (int i = 0; i < 200; i++)
		{
			Scroll.UpdateLayout();
			if (Scroll.ScrollableHeight >= offset || Panel.Children.Count >= _total)
			{
				break;
			}
			int count = Panel.Children.Count;
			Scroll.ScrollToVerticalOffset(Scroll.ScrollableHeight);
			Scroll.UpdateLayout();
			MoreCards(paint: true);
			if (Panel.Children.Count == count)
			{
				break;
			}
		}
		Scroll.ScrollToVerticalOffset(Math.Min(offset, Scroll.ScrollableHeight));
	}

	public void Clear()
	{
		_total = 0;
		Panel.Children.Clear();
	}

	public void MoreCards(bool paint)
	{
		if (_build == null || (paint && !HubListLogic.NeedMore(Panel.Children.Count, _total, Scroll.VerticalOffset, Scroll.ViewportHeight, Scroll.ExtentHeight)))
		{
			return;
		}
		int num = HubListLogic.NextChunkEnd(Panel.Children.Count, _total, Chunk);
		for (int i = Panel.Children.Count; i < num; i++)
		{
			Panel.Children.Add(_build(i));
			if (paint)
			{
				_paint?.Invoke(i);
			}
		}
		FitCards();
	}

	public void FitCards()
	{
		double num = Scroll.ActualWidth - SystemParameters.VerticalScrollBarWidth;
		num -= Panel.Margin.Left + Panel.Margin.Right + 1.0;
		if (num < 150.0)
		{
			return;
		}
		double width = (Rows ? (num - 10.0) : WizardLogic.Columns(num, MinCell, 10.0).CardWidth);
		foreach (FrameworkElement child in Panel.Children)
		{
			child.Width = width;
		}
	}

	public void ShowEmpty(bool empty, string text, bool showClear)
	{
		EmptyBox.Visibility = ((!empty) ? Visibility.Collapsed : Visibility.Visible);
		if (text != null)
		{
			EmptyText.Text = text;
		}
		ClearSearch.Visibility = ((!(empty & showClear)) ? Visibility.Collapsed : Visibility.Visible);
	}

	public List<PickCardItem> Selected()
	{
		return _all.Where((PickCardItem i) => i.Selected).ToList();
	}

	public void SetItems(IReadOnlyList<PickCardItem> items)
	{
		string focusedId = FocusedItemId(_shown, Panel.Children.Count);
		_all = (items ?? Array.Empty<PickCardItem>()).ToList();
		_cardOf.Clear();
		Apply(searching: false, null, focusedId);
	}

	public void SetFilter(Func<PickCardItem, bool> filter, bool searching = false, string emptyText = null, Func<IEnumerable<PickCardItem>, IEnumerable<PickCardItem>> order = null)
	{
		_filter = filter ?? ((Func<PickCardItem, bool>)((PickCardItem _) => true));
		_order = order;
		Apply(searching, emptyText);
	}

	private void Apply(bool searching = false, string emptyText = null, string focusedId = null)
	{
		List<PickCardItem> shown = _shown;
		int count = Panel.Children.Count;
		double verticalOffset = Scroll.VerticalOffset;
		if (focusedId == null)
		{
			focusedId = FocusedItemId(shown, count);
		}
		_shown = ((_order != null) ? _order(_all.Where(_filter)) : _all.Where(_filter)).ToList();
		if (WizardLogic.SameShown(shown.Select((PickCardItem i) => i.Id).ToList(), _shown.Select((PickCardItem i) => i.Id).ToList()))
		{
			RebuildInPlace(WizardLogic.RebuildCount(count, _shown.Count, Chunk), verticalOffset, focusedId);
		}
		else
		{
			SetSource(_shown.Count, (int i) => CardFor(_shown[i]), (int i) =>
			{
				PaintItem(_shown[i]);
			}, paintNow: true);
		}
		ShowEmpty(_shown.Count == 0, emptyText ?? WizardText.NoMatch, searching);
	}

	private void RebuildInPlace(int count, double offset, string focusedId)
	{
		_total = _shown.Count;
		_build = (int i) => CardFor(_shown[i]);
		_paint = (int i) =>
		{
			PaintItem(_shown[i]);
		};
		Panel.Children.Clear();
		Scroll.Visibility = Visibility.Visible;
		for (int num = 0; num < count; num++)
		{
			Panel.Children.Add(_build(num));
			_paint(num);
		}
		FitCards();
		Scroll.UpdateLayout();
		Scroll.ScrollToVerticalOffset(Math.Min(offset, Scroll.ScrollableHeight));
		if (focusedId != null)
		{
			PickCardItem pickCardItem = _shown.FirstOrDefault((PickCardItem i) => i.Id == focusedId);
			if (pickCardItem != null && _cardOf.TryGetValue(pickCardItem, out var value) && Panel.Children.Contains(value))
			{
				value.Focus();
			}
		}
	}

	private string FocusedItemId(List<PickCardItem> shown, int built)
	{
		if (!(Keyboard.FocusedElement is DependencyObject dependencyObject) || !Panel.IsAncestorOf(dependencyObject))
		{
			return null;
		}
		foreach (PickCardItem item in shown.Take(built))
		{
			if (_cardOf.TryGetValue(item, out var value) && (value == dependencyObject || value.IsAncestorOf(dependencyObject)))
			{
				return item.Id;
			}
		}
		return null;
	}

	public void RefreshCards()
	{
		foreach (PickCardItem item in _shown.Take(Built))
		{
			PaintItem(item);
		}
	}

	private PickCard CardFor(PickCardItem it)
	{
		if (_cardOf.TryGetValue(it, out var c))
		{
			return c;
		}
		c = CardFactory?.Invoke(it) ?? PickCard.ForItem(it, Mode);
		c.IsOn = () => it.Selected;
		c.CanToggle = CanToggle;
		c.Toggle = () =>
		{
			Invoke(it);
		};
		c.MouseLeftButtonDown += (object _, MouseButtonEventArgs __) =>
		{
			c.Focus();
		};
		c.MouseLeftButtonUp += (object _, MouseButtonEventArgs __) =>
		{
			Invoke(it);
		};
		c.KeyDown += (object _, KeyEventArgs e) =>
		{
			bool flag = e.OriginalSource == c;
			if (flag)
			{
				Key key = e.Key;
				bool flag2 = ((key == Key.Return || key == Key.Space) ? true : false);
				flag = flag2;
			}
			if (flag)
			{
				Invoke(it);
				e.Handled = true;
			}
		};
		c.GotKeyboardFocus += (object _, KeyboardFocusChangedEventArgs __) =>
		{
			PaintItem(it);
		};
		c.LostKeyboardFocus += (object _, KeyboardFocusChangedEventArgs __) =>
		{
			PaintItem(it);
		};
		c.MouseEnter += (object _, MouseEventArgs __) =>
		{
			if (it.Enabled && !it.Selected)
			{
				c.SetResourceReference(Border.BorderBrushProperty, "LineStrongBrush");
			}
		};
		c.MouseLeave += (object _, MouseEventArgs __) =>
		{
			PaintItem(it);
		};
		_cardOf[it] = c;
		return c;
		bool CanToggle()
		{
			if (it.Enabled)
			{
				return Mode != PickMode.Action;
			}
			return false;
		}
	}

	private void PaintItem(PickCardItem it)
	{
		if (_cardOf.TryGetValue(it, out var value))
		{
			value.PaintFrame(it.Selected, running: false, it.Selected && Mode != PickMode.Action);
			value.Cursor = (it.Enabled ? Cursors.Hand : Cursors.Arrow);
			value.Opacity = (it.Enabled ? 1.0 : 0.72);
			value.NotifyToggle();
		}
	}

	private void Invoke(PickCardItem it)
	{
		if (!it.Enabled)
		{
			return;
		}
		if (Mode == PickMode.Action)
		{
			CardInvoked?.Invoke(it);
			return;
		}
		bool flag = !it.Selected;
		if ((Mode == PickMode.Single) & flag)
		{
			foreach (PickCardItem item in _all.Where((PickCardItem x) => x.Selected))
			{
				item.Selected = false;
			}
		}
		it.Selected = flag;
		RefreshCards();
		SelectionChanged?.Invoke();
	}
}
