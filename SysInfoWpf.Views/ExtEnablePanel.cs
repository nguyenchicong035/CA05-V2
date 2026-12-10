using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using SysInfoWpf.Services;
using SysInfoWpf.Services.BrowserExt;

namespace SysInfoWpf.Views;

internal sealed class ExtEnablePanel : Border
{
	public sealed record Item(BrowserExtension E, IReadOnlyList<BrowserKind> Browsers);

	private List<Item> _items;

	private BrowserExtSnapshot _snap;

	private readonly Grid _body = new Grid();

	private readonly TextBlock _note = new TextBlock
	{
		TextWrapping = TextWrapping.Wrap,
		FontSize = 12.5,
		Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
		Visibility = Visibility.Collapsed
	};

	private bool _busy;

	private bool _collapsed;

	private bool _collapsible = true;

	public bool Collapsible
	{
		get
		{
			return _collapsible;
		}
		set
		{
			_collapsible = value;
			Paint();
		}
	}

	public bool HasItems => _items.Count > 0;

	public IReadOnlyList<Item> Items => _items;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public ExtEnablePanel(IEnumerable<Item> items, BrowserExtSnapshot snap)
	{
		_items = (items ?? Enumerable.Empty<Item>()).Where((Item i) => i?.E != null && i.Browsers.Count > 0).ToList();
		_snap = snap;
		PruneOn();
		CornerRadius = new CornerRadius(10.0);
		BorderThickness = new Thickness(1.0);
		Padding = new Thickness(14.0, 8.0, 14.0, 10.0);
		Margin = new Thickness(0.0, 0.0, 0.0, 10.0);
		SetResourceReference(Border.BackgroundProperty, "HubOkPanelBg");
		SetResourceReference(Border.BorderBrushProperty, "HubOkPanelBorderBrush");
		AutomationProperties.SetName(this, L("Bật tiện ích vừa cài", "Enable the extensions you just installed"));
		_body.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		_body.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		_body.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		_body.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		Child = _body;
		Paint();
	}

	public static ExtEnablePanel Accumulate(ExtEnablePanel current, IEnumerable<Item> added, BrowserExtSnapshot snap)
	{
		List<(BrowserExtension, IReadOnlyList<BrowserKind>)> items = ExtEnableLogic.Merge((current?.Items ?? Array.Empty<Item>()).Select((Item i) => (E: i.E, Browsers: i.Browsers)), from i in added ?? Enumerable.Empty<Item>()
			where i != null
			select (E: i.E, Browsers: i.Browsers));
		return Make(current, items, snap);
	}

	public static ExtEnablePanel Without(ExtEnablePanel current, IEnumerable<(BrowserKind Browser, string Id)> removed, BrowserExtSnapshot snap)
	{
		if (current == null)
		{
			return null;
		}
		return Make(current, ExtEnableLogic.Remove(current.Items.Select((Item i) => (E: i.E, Browsers: i.Browsers)), removed), snap);
	}

	private static ExtEnablePanel Make(ExtEnablePanel current, IEnumerable<(BrowserExtension E, IReadOnlyList<BrowserKind> Browsers)> items, BrowserExtSnapshot snap)
	{
		ExtEnablePanel extEnablePanel = new ExtEnablePanel(items.Select(((BrowserExtension E, IReadOnlyList<BrowserKind> Browsers) m) => new Item(m.E, m.Browsers)), snap);
		if (current != null && current._collapsed)
		{
			extEnablePanel._collapsed = true;
			extEnablePanel.Paint();
		}
		if (!extEnablePanel.HasItems)
		{
			return null;
		}
		return extEnablePanel;
	}

	private void PruneOn()
	{
		if (_snap != null)
		{
			_items = (from m in ExtEnableLogic.Prune(_items.Select((Item i) => (E: i.E, Browsers: i.Browsers)), (BrowserKind b, BrowserExtension e) => On(b, e))
				select new Item(m.E, m.Browsers)).ToList();
		}
	}

	private Button SoftButton(string text)
	{
		Button button = new Button();
		button.Content = text;
		button.Padding = new Thickness(10.0, 3.0, 10.0, 3.0);
		button.Margin = new Thickness(0.0, 0.0, 6.0, 4.0);
		button.FontSize = 12.5;
		button.MinHeight = 0.0;
		button.VerticalAlignment = VerticalAlignment.Center;
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		return button;
	}

	private void Paint()
	{
		_body.Children.Clear();
		bool flag = _collapsible && _collapsed;
		WrapPanel wrapPanel = new WrapPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		wrapPanel.Children.Add(new TextBlock
		{
			Text = L($"Bật tiện ích vừa cài ({_items.Count})", $"Enable the extensions you just installed ({_items.Count})"),
			FontWeight = FontWeights.SemiBold,
			FontSize = 14.5,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 12.0, 4.0)
		});
		if (!flag)
		{
			foreach (BrowserKind item in BrowserExtSnapshot.Browsers.Where((BrowserKind b) => _items.Any((Item i) => i.Browsers.Contains(b))))
			{
				string text = Name(item);
				Button button = SoftButton(L("Mở trang tiện ích của " + text, "Open " + text + " extensions page"));
				AutomationProperties.SetName(button, L("Mở trang tiện ích của " + text + " để bật tất cả", "Open the " + text + " extensions page to enable them all"));
				BrowserKind kind = item;
				button.Click += (object _, RoutedEventArgs __) =>
				{
					Open(kind, BrowserExtLogic.ExtensionsPageUrl(kind));
				};
				wrapPanel.Children.Add(button);
			}
			Button button2 = SoftButton(L("Kiểm tra lại", "Check again"));
			button2.IsEnabled = !_busy;
			button2.ToolTip = L("Đọc lại tiện ích nào đã bật.", "Re-read which extensions are on.");
			button2.Click += async (object _, RoutedEventArgs __) =>
			{
				await RecheckAsync();
			};
			wrapPanel.Children.Add(button2);
		}
		if (_collapsible)
		{
			Button button3 = SoftButton(flag ? L("Hiện", "Show") : L("Ẩn", "Hide"));
			button3.ToolTip = (flag ? L("Mở rộng khung bật tiện ích.", "Expand the enable panel.") : L("Thu gọn khung để danh sách tiện ích rộng hơn.", "Collapse the panel to give the extension list more room."));
			AutomationProperties.SetName(button3, flag ? L("Hiện khung bật tiện ích", "Show the enable panel") : L("Ẩn khung bật tiện ích", "Hide the enable panel"));
			button3.Click += (object _, RoutedEventArgs __) =>
			{
				_collapsed = !_collapsed;
				Paint();
			};
			wrapPanel.Children.Add(button3);
		}
		_body.Children.Add(wrapPanel);
		if (flag)
		{
			return;
		}
		TextBlock textBlock = new TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.5,
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0),
			Text = L("Trình duyệt tắt sẵn tiện ích cài từ ngoài. Trình duyệt có thể hiện thông báo \"Đã thêm tiện ích mới\" — bấm \"Bật tiện ích\"; hoặc trên trang tiện ích, gạt công tắc của từng tiện ích.", "The browser turns off extensions added from outside. It may show \"New extension added\" — click \"Enable extension\"; or on the extensions page, flip each extension's switch.")
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		Grid.SetRow(textBlock, 1);
		_body.Children.Add(textBlock);
		StackPanel stackPanel = new StackPanel();
		foreach (Item item2 in _items)
		{
			stackPanel.Children.Add(Row(item2));
		}
		ScrollViewer element = new ScrollViewer
		{
			Content = stackPanel,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
			Focusable = false
		};
		Grid.SetRow(element, 2);
		_body.Children.Add(element);
		Grid.SetRow(_note, 3);
		_body.Children.Add(_note);
	}

	private new static string Name(BrowserKind b)
	{
		if (b != BrowserKind.Chrome)
		{
			return "Edge";
		}
		return "Chrome";
	}

	private bool On(BrowserKind b, BrowserExtension e)
	{
		if (_snap != null && _snap.InProfile(b, e.IdFor(b)))
		{
			return _snap.EnableOf(b, e.IdFor(b)) == ExtEnableState.Enabled;
		}
		return false;
	}

	private FrameworkElement Row(Item it)
	{
		BrowserExtension e = it.E;
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		TextBlock textBlock = new TextBlock
		{
			TextWrapping = TextWrapping.Wrap
		};
		textBlock.Inlines.Add(new Run(e.DisplayName)
		{
			FontWeight = FontWeights.SemiBold
		});
		stackPanel.Children.Add(textBlock);
		foreach (BrowserKind browser in it.Browsers)
		{
			string text = Name(browser);
			textBlock.Inlines.Add(new Run("   "));
			Run run = new Run(On(browser, e) ? L("Đang bật trong " + text, "On in " + text) : L(text + ": chờ bật", text + ": waiting to be enabled"))
			{
				FontSize = 12.5
			};
			run.SetResourceReference(TextElement.ForegroundProperty, "TextMutedBrush");
			textBlock.Inlines.Add(run);
			if (!On(browser, e))
			{
				BrowserKind kind = browser;
				FrameworkElement frameworkElement = ExtBrowserOpen.AddressRow(kind, e, () => ExeOf(kind), (string s, bool err) =>
				{
					Say(s, err);
				});
				if (frameworkElement != null)
				{
					stackPanel.Children.Add(frameworkElement);
				}
			}
		}
		DockPanel dockPanel = InstallHubWindow.WithIcon(InstallHubWindow.ExtIcon(e.IconUrl, 26.0), stackPanel);
		dockPanel.Margin = new Thickness(0.0, 3.0, 0.0, 3.0);
		return dockPanel;
	}

	private void Open(BrowserKind b, string url)
	{
		string exe = ExeOf(b);
		ExtBrowserOpen.Result result = ExtBrowserOpen.Open(b, exe, url);
		Say(ExtBrowserOpen.Hint(result, b, url), result == ExtBrowserOpen.Result.Failed);
	}

	private string ExeOf(BrowserKind b)
	{
		if (_snap == null || !_snap.Exe.TryGetValue(b, out var value))
		{
			return BrowserExtSnapshot.FindBrowserExe(b);
		}
		return value;
	}

	private void Say(string text, bool warn = true)
	{
		_note.Text = text;
		_note.Visibility = ((text.Length <= 0) ? Visibility.Collapsed : Visibility.Visible);
		_note.SetResourceReference(TextBlock.ForegroundProperty, warn ? "WarnBrush" : "TextMutedBrush");
	}

	public async Task RecheckAsync()
	{
		if (_busy)
		{
			return;
		}
		_busy = true;
		Paint();
		Say(L("Đang kiểm tra tiện ích đã bật…", "Checking which extensions are on…"), warn: false);
		List<BrowserExtension> cat = _items.Select((Item i) => i.E).ToList();
		try
		{
			_snap = await Task.Run(() => BrowserExtSnapshot.TakeMachine(cat));
		}
		catch (Exception ex)
		{
			Diag.Silent("ExtEnablePanel.recheck", ex);
		}
		_busy = false;
		PruneOn();
		Paint();
		int num = ExtEnableLogic.PendingCount(_items.Select((Item i) => (E: i.E, Browsers: i.Browsers)), (BrowserKind b, BrowserExtension e) => On(b, e));
		Say((num == 0) ? "" : L($"Còn {num} tiện ích chưa bật.", $"{num} extension(s) still off."));
		if (num == 0)
		{
			_note.Text = L("Đã bật hết.", "All are on.");
			_note.Visibility = Visibility.Visible;
			_note.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		}
	}

	public static void ShowDialog(Window owner, IEnumerable<Item> items)
	{
		ExtEnablePanel panel = new ExtEnablePanel(items, null)
		{
			Margin = new Thickness(0.0),
			Collapsible = false
		};
		Button button = new Button
		{
			Content = L("Đóng", "Close"),
			Padding = new Thickness(16.0, 6.0, 16.0, 6.0),
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0),
			HorizontalAlignment = HorizontalAlignment.Right,
			IsCancel = true
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(18.0)
		};
		stackPanel.Children.Add(panel);
		stackPanel.Children.Add(button);
		Window w = new Window
		{
			Title = L("Bật tiện ích trình duyệt", "Enable browser extensions"),
			Owner = owner,
			Width = 620.0,
			SizeToContent = SizeToContent.Height,
			MaxHeight = Math.Min(720.0, SystemParameters.WorkArea.Height - 16.0),
			WindowStartupLocation = ((owner == null) ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner),
			ShowInTaskbar = false,
			ResizeMode = ResizeMode.NoResize,
			Content = new ScrollViewer
			{
				Content = stackPanel,
				VerticalScrollBarVisibility = ScrollBarVisibility.Auto
			}
		};
		w.SetResourceReference(Control.BackgroundProperty, "SurfaceBrush");
		w.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		button.Click += (object _, RoutedEventArgs __) =>
		{
			w.Close();
		};
		w.Loaded += async (object _, RoutedEventArgs __) =>
		{
			await panel.RecheckAsync();
		};
		w.ShowDialog();
	}
}
