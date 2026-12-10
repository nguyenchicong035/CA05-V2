using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Uninstall;

namespace SysInfoWpf.Views;

internal sealed class DeepCleanWindow : Window
{
	private sealed class ToggleButton : Button
	{
		public ToggleButton(string text, bool on)
		{
			Content = text;
			Padding = new Thickness(12.0, 3.0, 12.0, 4.0);
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
			FontSize = 12.5;
			SetResourceReference(FrameworkElement.StyleProperty, on ? "HubBtnMain" : "HubBtnSoft");
		}
	}

	private readonly string _app;

	private readonly Func<LeftoverLevel, List<DeepItem>> _scan;

	private readonly Func<Task> _beforeDelete;

	private LeftoverLevel _level;

	private List<DeepItem> _items = new List<DeepItem>();

	private readonly StackPanel _tree = new StackPanel();

	private readonly TextBlock _status = new TextBlock
	{
		TextWrapping = TextWrapping.Wrap,
		FontSize = 13.0,
		Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
	};

	private readonly WrapPanel _levels = new WrapPanel
	{
		Margin = new Thickness(0.0, 8.0, 0.0, 8.0)
	};

	private readonly Button _del = new Button
	{
		Padding = new Thickness(16.0, 6.0, 16.0, 6.0),
		Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
	};

	private readonly Button _undo = new Button
	{
		Padding = new Thickness(12.0, 5.0, 12.0, 5.0),
		Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
		Visibility = Visibility.Collapsed
	};

	private readonly Button _close = new Button
	{
		Padding = new Thickness(12.0, 5.0, 12.0, 5.0),
		Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
		IsCancel = true
	};

	private bool _busy;

	private string _backup = "";

	private static readonly (LeftoverLevel, string, string, string, string)[] Levels = new (LeftoverLevel, string, string, string, string)[3]
	{
		(LeftoverLevel.Safe, "An toàn", "Safe", "Chỉ thư mục cài và những gì trỏ vào nó.", "Only the install folder and what points into it."),
		(LeftoverLevel.Moderate, "Vừa", "Moderate", "Thêm khớp đúng tên phần mềm / nhà phát hành (khuyên dùng).", "Also exact app / publisher name matches (recommended)."),
		(LeftoverLevel.Advanced, "Nâng cao", "Advanced", "Thêm khớp một từ của tên — không tick sẵn, kiểm tra kỹ.", "Also single-word name matches — not pre-ticked, review carefully.")
	};

	public DeepTally Deleted { get; private set; }

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static string L((string Vi, string En) t)
	{
		return L(t.Vi, t.En);
	}

	public DeepCleanWindow(Window owner, string title, string sub, string appName, Func<LeftoverLevel, List<DeepItem>> scan, LeftoverLevel level = LeftoverLevel.Moderate, Func<Task> beforeDelete = null)
	{
		Owner = owner;
		_app = appName ?? "";
		_scan = scan;
		_level = level;
		_beforeDelete = beforeDelete;
		Title = title;
		Width = 860.0;
		Height = 640.0;
		MinWidth = 560.0;
		MinHeight = 420.0;
		WindowStartupLocation = ((owner == null) ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner);
		if (Application.Current?.TryFindResource("UiFont") is FontFamily fontFamily)
		{
			FontFamily = fontFamily;
		}
		SetResourceReference(Control.BackgroundProperty, "SurfaceBrush");
		SetResourceReference(Control.ForegroundProperty, "TextBrush");
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(20.0, 16.0, 20.0, 16.0)
		};
		StackPanel stackPanel = new StackPanel
		{
			Children = { (UIElement)new TextBlock
			{
				Text = title,
				FontSize = 18.0,
				FontWeight = FontWeights.SemiBold,
				TextWrapping = TextWrapping.Wrap
			} }
		};
		TextBlock textBlock = new TextBlock
		{
			Text = (sub ?? ""),
			FontSize = 12.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel.Children.Add(textBlock);
		stackPanel.Children.Add(_levels);
		DockPanel.SetDock(stackPanel, Dock.Top);
		dockPanel.Children.Add(stackPanel);
		StackPanel stackPanel2 = new StackPanel
		{
			Children = { (UIElement)_status }
		};
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		_undo.Content = L("Hoàn tác", "Undo");
		_undo.ToolTip = L("Trả lại tệp / thư mục, registry, dịch vụ, tác vụ và quy tắc tường lửa vừa xoá (mục trong Thùng rác khôi phục ở đó).", "Puts back the files / folders, registry, services, tasks and firewall rules just deleted (items in the Recycle Bin are restored there).");
		_close.Content = L("Đóng", "Close");
		Button[] array = new Button[2] { _undo, _close };
		for (int i = 0; i < array.Length; i++)
		{
			array[i].SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		}
		_del.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnDangerMain");
		_del.Click += async (object _, RoutedEventArgs __) =>
		{
			await DeleteAsync();
		};
		_undo.Click += async (object _, RoutedEventArgs __) =>
		{
			await UndoAsync();
		};
		_close.Click += (object _, RoutedEventArgs __) =>
		{
			Close();
		};
		stackPanel3.Children.Add(_undo);
		stackPanel3.Children.Add(_close);
		stackPanel3.Children.Add(_del);
		stackPanel2.Children.Add(stackPanel3);
		DockPanel.SetDock(stackPanel2, Dock.Bottom);
		dockPanel.Children.Add(stackPanel2);
		Border border = new Border
		{
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(10.0, 4.0, 10.0, 8.0),
			Child = new ScrollViewer
			{
				Content = _tree,
				VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
				HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
			}
		};
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		dockPanel.Children.Add(border);
		Content = dockPanel;
		Closing += (object? _, CancelEventArgs e) =>
		{
			if (_busy)
			{
				e.Cancel = true;
			}
		};
		Loaded += async (object _, RoutedEventArgs __) =>
		{
			await RescanAsync();
		};
	}

	private void PaintLevels()
	{
		_levels.Children.Clear();
		TextBlock textBlock = new TextBlock
		{
			Text = L("Mức quét:", "Scan mode:"),
			FontSize = 12.5,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		_levels.Children.Add(textBlock);
		(LeftoverLevel, string, string, string, string)[] levels = Levels;
		for (int i = 0; i < levels.Length; i++)
		{
			(LeftoverLevel, string, string, string, string) tuple = levels[i];
			LeftoverLevel item = tuple.Item1;
			string item2 = tuple.Item2;
			string item3 = tuple.Item3;
			string item4 = tuple.Item4;
			string item5 = tuple.Item5;
			LeftoverLevel key = item;
			ToggleButton toggleButton = new ToggleButton(L(item2, item3), _level == key)
			{
				ToolTip = L(item4, item5)
			};
			toggleButton.Click += async (object _, RoutedEventArgs __) =>
			{
				if (!_busy && _level != key)
				{
					_level = key;
					await RescanAsync();
				}
			};
			_levels.Children.Add(toggleButton);
		}
	}

	private async Task RescanAsync()
	{
		_busy = true;
		Paint();
		_status.Text = L("Đang quét tàn dư…", "Scanning for leftovers…");
		LeftoverLevel lv = _level;
		try
		{
			_items = (await Task.Run(() => _scan(lv))) ?? new List<DeepItem>();
		}
		catch (Exception ex)
		{
			Diag.Log("Uninstall", "Warn", "deep window scan", ex);
			_items = new List<DeepItem>();
		}
		_busy = false;
		_status.Text = ((_items.Count == 0) ? L("Không thấy tàn dư nào.", "No leftovers found.") : L($"Tìm thấy {_items.Count} mục. Mục in đậm là chắc chắn thuộc phần mềm (đã tick sẵn).", $"Found {_items.Count} items. Bold items surely belong to the app (pre-ticked)."));
		Paint();
	}

	private void Paint()
	{
		PaintLevels();
		Fill(_tree, _items, Sync);
		Sync();
	}

	private void Sync()
	{
		int num = Enumerable.Count(_items, (DeepItem i) => i.Checked);
		_del.Content = L($"Xoá {num} mục đã chọn", $"Delete {num} selected");
		_del.IsEnabled = num > 0 && !_busy;
		_close.IsEnabled = !_busy;
		_undo.IsEnabled = !_busy;
		_tree.IsEnabled = !_busy;
		foreach (Button item in _levels.Children.OfType<Button>())
		{
			item.IsEnabled = !_busy;
		}
	}

	internal static string KindLabel(DeepKind k, int n)
	{
		return k switch
		{
			DeepKind.Folder => L($"Thư mục ({n})", $"Folders ({n})"), 
			DeepKind.File => L($"Tệp ({n})", $"Files ({n})"), 
			DeepKind.Shortcut => L($"Lối tắt ({n})", $"Shortcuts ({n})"), 
			DeepKind.Registry => L($"Khóa registry ({n})", $"Registry keys ({n})"), 
			DeepKind.RegValue => L($"Giá trị registry ({n})", $"Registry values ({n})"), 
			DeepKind.Startup => L($"Khởi động cùng Windows ({n})", $"Startup entries ({n})"), 
			DeepKind.Service => L($"Dịch vụ Windows ({n})", $"Windows services ({n})"), 
			DeepKind.Driver => L($"Driver ({n})", $"Drivers ({n})"), 
			DeepKind.Task => L($"Tác vụ hẹn giờ ({n})", $"Scheduled tasks ({n})"), 
			_ => L($"Quy tắc tường lửa ({n})", $"Firewall rules ({n})"), 
		};
	}

	internal static void Fill(StackPanel host, List<DeepItem> items, Action changed)
	{
		host.Children.Clear();
		List<(bool, DeepKind, List<DeepItem>)> list = (from i in items
			where !i.Personal
			group i by i.Kind into grouping
			orderby grouping.Key
			select (Personal: false, Kind: grouping.Key, Items: grouping.ToList())).ToList();
		List<DeepItem> list2 = items.Where((DeepItem i) => i.Personal).ToList();
		if (list2.Count > 0)
		{
			list.Add((true, DeepKind.Folder, list2));
		}
		foreach (var item5 in list)
		{
			bool item = item5.Item1;
			DeepKind item2 = item5.Item2;
			List<DeepItem> item3 = item5.Item3;
			List<DeepItem> g = item3;
			TextBlock content = new TextBlock
			{
				Text = (item ? L($"Dữ liệu cá nhân ({g.Count})", $"Personal data ({g.Count})") : KindLabel(item2, g.Count)),
				FontSize = 13.0,
				FontWeight = FontWeights.SemiBold
			};
			CheckBox head = new CheckBox
			{
				Content = content,
				Margin = new Thickness(0.0, 10.0, 0.0, 2.0),
				IsThreeState = false
			};
			host.Children.Add(head);
			if (item)
			{
				TextBlock textBlock = new TextBlock
				{
					Text = L("Xoá sẽ mất đăng nhập / dữ liệu của bạn trong ứng dụng này.", "Deleting removes your sign-in / data for this app."),
					FontSize = 12.0,
					TextWrapping = TextWrapping.Wrap,
					Margin = new Thickness(24.0, 0.0, 0.0, 2.0)
				};
				textBlock.SetResourceReference(TextBlock.ForegroundProperty, "WarnBrush");
				host.Children.Add(textBlock);
			}
			List<(CheckBox Box, DeepItem It)> boxes = new List<(CheckBox, DeepItem)>();
			foreach (DeepItem item6 in g)
			{
				StackPanel stackPanel = new StackPanel
				{
					Orientation = Orientation.Horizontal
				};
				stackPanel.Children.Add(new TextBlock
				{
					Text = item6.Display,
					FontFamily = new FontFamily("Consolas, Segoe UI"),
					FontSize = 12.5,
					FontWeight = (item6.Sure ? FontWeights.Bold : FontWeights.Normal),
					TextTrimming = TextTrimming.CharacterEllipsis,
					MaxWidth = 640.0
				});
				if (!item6.Sure)
				{
					stackPanel.Children.Add(Pill((item6.SharedWith.Length > 0) ? L("phần mềm khác còn dùng", "used by another app") : L("chưa chắc — kiểm tra", "unsure — review")));
				}
				CheckBox checkBox = new CheckBox
				{
					IsChecked = item6.Checked,
					Margin = new Thickness(24.0, 2.0, 4.0, 2.0),
					Content = stackPanel,
					ToolTip = L(DeepText.Why(item6)) + "\n" + item6.Display
				};
				DeepItem item4 = item6;
				checkBox.Checked += (object _, RoutedEventArgs __) =>
				{
					item4.Checked = true;
					SyncHead();
					changed?.Invoke();
				};
				checkBox.Unchecked += (object _, RoutedEventArgs __) =>
				{
					item4.Checked = false;
					SyncHead();
					changed?.Invoke();
				};
				boxes.Add((checkBox, item6));
				host.Children.Add(checkBox);
			}
			head.Click += (object _, RoutedEventArgs __) =>
			{
				bool flag = g.Any((DeepItem i) => !i.Checked);
				foreach (var item7 in boxes)
				{
					var (checkBox2, _) = item7;
					item7.It.Checked = flag;
					checkBox2.IsChecked = flag;
				}
				SyncHead();
				changed?.Invoke();
			};
			SyncHead();
			void SyncHead()
			{
				CheckBox checkBox2 = head;
				bool? isChecked;
				if (g.All((DeepItem i) => i.Checked))
				{
					isChecked = true;
				}
				else
				{
					isChecked = (g.Any((DeepItem i) => i.Checked) ? ((bool?)null) : new bool?(false));
				}
				checkBox2.IsChecked = isChecked;
			}
		}
	}

	private static Border Pill(string text)
	{
		TextBlock textBlock = new TextBlock
		{
			Text = text,
			FontSize = 11.5
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "WarnBrush");
		Border border = new Border();
		border.CornerRadius = new CornerRadius(8.0);
		border.Padding = new Thickness(8.0, 1.0, 8.0, 2.0);
		border.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		border.Child = textBlock;
		border.VerticalAlignment = VerticalAlignment.Center;
		border.SetResourceReference(Border.BackgroundProperty, "WarnBgBrush");
		return border;
	}

	private async Task DeleteAsync()
	{
		List<DeepItem> pick = _items.Where((DeepItem i) => i.Checked).ToList();
		if (pick.Count == 0 || _busy || AppDialog.Show(this, L($"Xoá {pick.Count} mục đã chọn?\n\nTệp / thư mục chuyển vào thư mục sao lưu của CA05 (khác ổ thì vào Thùng rác); registry, dịch vụ, tác vụ, quy tắc tường lửa được sao lưu — bấm Hoàn tác để trả lại.", $"Delete the {pick.Count} selected items?\n\nFiles / folders are moved to CA05's backup folder (to the Recycle Bin if on another drive); registry, services, tasks and firewall rules are backed up — press Undo to put them back."), L("Xoá tàn dư", "Delete leftovers"), MessageBoxButton.OKCancel, MessageBoxImage.Exclamation, MessageBoxResult.Cancel) != MessageBoxResult.OK)
		{
			return;
		}
		_busy = true;
		Sync();
		_status.Text = L("Đang xoá…", "Deleting…");
		try
		{
			if (_beforeDelete != null)
			{
				await _beforeDelete();
			}
			DeepCleaner.Result result = await Task.Run(() => DeepCleaner.Clean(pick, _app));
			Deleted = Deleted.Add(result.Done);
			if (result.BackupDir.Length > 0)
			{
				_backup = result.BackupDir;
				_undo.Visibility = Visibility.Visible;
			}
			string text = L(result.Done.Text());
			text = ((result.Failed.Count <= 0) ? (text + ".") : (text + L($". {result.Failed.Count} mục không xoá được (đang dùng / bị chặn / thiếu quyền) — còn trong danh sách.", $". {result.Failed.Count} items could not be deleted (in use / blocked / no permission) — still listed.")));
			if (result.Reboot)
			{
				text = text + " " + L("Cần khởi động lại máy để xoá nốt tệp đang bị khoá.", "Restart the PC to finish deleting locked files.");
			}
			HashSet<DeepItem> failed = new HashSet<DeepItem>(result.Failed);
			_items = _items.Where((DeepItem i) => !i.Checked || failed.Contains(i)).ToList();
			_status.Text = text;
		}
		catch (Exception ex)
		{
			Diag.Log("Uninstall", "Error", "deep window clean", ex);
			_status.Text = L("Xoá dừng giữa chừng do lỗi ngoài dự kiến — chi tiết đã ghi vào nhật ký chẩn đoán.", "Deleting stopped due to an unexpected error — details were written to the diagnostic log.");
		}
		finally
		{
			_busy = false;
			Fill(_tree, _items, Sync);
			Sync();
		}
	}

	private async Task UndoAsync()
	{
		if (_busy || _backup.Length == 0)
		{
			return;
		}
		_busy = true;
		Sync();
		try
		{
			string dir = _backup;
			var (value, num, num2) = await Task.Run(() => DeepCleaner.Restore(dir));
			_status.Text = L($"Đã hoàn tác {value} mục" + ((num > 0) ? $", {num} mục lỗi" : "") + ((num2 > 0) ? $"; {num2} mục nằm trong Thùng rác, khôi phục ở đó" : "") + ".", $"Restored {value} items" + ((num > 0) ? $", {num} failed" : "") + ((num2 > 0) ? $"; {num2} items are in the Recycle Bin, restore them there" : "") + ".");
			if (num == 0)
			{
				_backup = "";
				_undo.Visibility = Visibility.Collapsed;
			}
		}
		catch (Exception ex)
		{
			Diag.Log("Uninstall", "Error", "deep window undo", ex);
		}
		finally
		{
			_busy = false;
			Sync();
		}
		string msg = _status.Text;
		await RescanAsync();
		_status.Text = msg;
	}
}
