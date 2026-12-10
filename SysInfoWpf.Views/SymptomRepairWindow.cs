using System;
using System.Collections;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Phien5;

namespace SysInfoWpf.Views;

internal sealed class SymptomRepairWindow : Window
{
	private readonly Brush _fg;

	private readonly Brush _sub;

	private readonly Brush _warn;

	private readonly Brush _ok;

	private readonly Brush _card;

	private readonly Brush _line;

	private readonly Brush _accent;

	private readonly ListBox _list = new ListBox();

	private readonly TextBlock _title = new TextBlock();

	private readonly TextBlock _gate = new TextBlock();

	private readonly TextBlock _status = new TextBlock();

	private readonly StackPanel _detail = new StackPanel();

	private readonly TextBox _log = new TextBox();

	private readonly Button _btnDiag;

	private readonly Button _btnFix;

	private readonly Button _btnWu;

	private RepairPlan _plan;

	private bool _busy;

	private static readonly Symptom[] Order = new Symptom[4]
	{
		Symptom.WindowsUpdate,
		Symptom.WindowsSearch,
		Symptom.MicrosoftStore,
		Symptom.Runtimes
	};

	public Action OpenWindowsUpdatePage { get; set; }

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static string SymptomName(Symptom s)
	{
		return s switch
		{
			Symptom.WindowsUpdate => L("Windows Update lỗi / kẹt tải", "Windows Update fails / stuck downloading"), 
			Symptom.WindowsSearch => L("Tìm kiếm Windows không ra kết quả", "Windows Search finds nothing"), 
			Symptom.MicrosoftStore => L("Microsoft Store không mở / không tải được", "Microsoft Store won't open / download"), 
			_ => L("Game / phần mềm báo thiếu DLL (VC++, DirectX)", "Games / apps report missing DLLs (VC++, DirectX)"), 
		};
	}

	private static string Hint(Symptom s)
	{
		return s switch
		{
			Symptom.WindowsUpdate => L("Đặt lại thành phần Windows Update. Từ chối nếu CA05 đang khoá Windows Update.", "Reset Windows Update components. Refused while CA05 is blocking Windows Update."), 
			Symptom.WindowsSearch => L("Sửa dịch vụ Windows Search và dựng lại chỉ mục.", "Repair the Windows Search service and rebuild the index."), 
			Symptom.MicrosoftStore => L("Chạy wsreset và đăng ký lại gói Store cho tài khoản hiện tại.", "Run wsreset and re-register the Store package for the current account."), 
			_ => L("Tìm VC++ 2015–2022 (x64/x86) và DirectX June 2010; chỉ cài từ máy chủ Microsoft, có kiểm chữ ký.", "Check VC++ 2015–2022 (x64/x86) and DirectX June 2010; installs only from Microsoft servers, signature checked."), 
		};
	}

	public SymptomRepairWindow(Window owner)
	{
		bool isDark = ThemeManager.IsDark;
		Brush background = B(isDark ? "#1E1E2A" : "#FFFFFF");
		_card = B(isDark ? "#262633" : "#F4F5F7");
		_line = B(isDark ? "#3A3A4A" : "#D1D5DB");
		_accent = B(isDark ? "#3B82F6" : "#2563EB");
		_fg = B(isDark ? "#ECECEC" : "#1A1A1A");
		_sub = B(isDark ? "#9AA0AA" : "#6B7280");
		_warn = B(isDark ? "#F59E0B" : "#B45309");
		_ok = B(isDark ? "#34D399" : "#047857");
		Owner = owner;
		Title = L("Sửa theo triệu chứng", "Fix by symptom");
		Width = 900.0;
		Height = 640.0;
		MinWidth = 640.0;
		MinHeight = 480.0;
		WindowStartupLocation = ((owner == null) ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner);
		Background = background;
		ShowInTaskbar = false;
		Grid grid = new Grid
		{
			Margin = new Thickness(16.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(280.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		_list.Background = _card;
		_list.BorderBrush = _line;
		_list.Margin = new Thickness(0.0, 0.0, 12.0, 0.0);
		Symptom[] order = Order;
		foreach (Symptom symptom in order)
		{
			StackPanel stackPanel = new StackPanel
			{
				Margin = new Thickness(4.0, 6.0, 4.0, 6.0)
			};
			stackPanel.Children.Add(new TextBlock
			{
				Text = SymptomName(symptom),
				Foreground = _fg,
				FontWeight = FontWeights.SemiBold,
				FontSize = 13.5,
				TextWrapping = TextWrapping.Wrap
			});
			stackPanel.Children.Add(new TextBlock
			{
				Text = Hint(symptom),
				Foreground = _sub,
				FontSize = 11.5,
				TextWrapping = TextWrapping.Wrap
			});
			_list.Items.Add(new ListBoxItem
			{
				Content = stackPanel,
				Tag = symptom
			});
		}
		ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
		_list.SelectionChanged += (object _, SelectionChangedEventArgs __) =>
		{
			if (!_busy && _list.SelectedItem is ListBoxItem listBoxItem)
			{
				Diagnose((Symptom)listBoxItem.Tag);
			}
		};
		grid.Children.Add(_list);
		Grid grid2 = new Grid
		{
			RowDefinitions = 
			{
				new RowDefinition
				{
					Height = GridLength.Auto
				},
				new RowDefinition
				{
					Height = new GridLength(1.0, GridUnitType.Star)
				},
				new RowDefinition
				{
					Height = new GridLength(150.0)
				}
			}
		};
		_title.Foreground = _fg;
		_title.FontSize = 16.0;
		_title.FontWeight = FontWeights.Bold;
		_title.TextWrapping = TextWrapping.Wrap;
		_title.Text = L("Chọn một triệu chứng bên trái để chẩn đoán (chỉ đọc, chưa thay đổi gì).", "Pick a symptom on the left to diagnose (read-only, nothing changed yet).");
		grid2.Children.Add(_title);
		ScrollViewer element = new ScrollViewer
		{
			Content = _detail,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			Margin = new Thickness(0.0, 8.0, 0.0, 8.0)
		};
		Grid.SetRow(element, 1);
		grid2.Children.Add(element);
		_log.IsReadOnly = true;
		_log.TextWrapping = TextWrapping.Wrap;
		_log.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
		_log.Background = _card;
		_log.Foreground = _fg;
		_log.BorderBrush = _line;
		_log.FontFamily = new FontFamily("Consolas, Segoe UI");
		_log.FontSize = 12.0;
		Grid.SetRow(_log, 2);
		grid2.Children.Add(_log);
		Grid.SetColumn(grid2, 1);
		grid.Children.Add(grid2);
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0),
			LastChildFill = true
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		_btnDiag = Btn(L("Chẩn đoán lại", "Diagnose again"), _card, _line, (object _, RoutedEventArgs __) =>
		{
			if (_plan != null)
			{
				Diagnose(_plan.Kind);
			}
		});
		_btnFix = Btn(L("Sửa…", "Fix…"), _accent, _accent, (object _, RoutedEventArgs __) =>
		{
			Fix();
		});
		_btnFix.Foreground = Brushes.White;
		_btnFix.FontWeight = FontWeights.SemiBold;
		_btnWu = Btn(L("Mở trang Windows Update", "Open Windows Update page"), _card, _line, (object _, RoutedEventArgs __) =>
		{
			OpenWu();
		});
		stackPanel2.Children.Add(_btnDiag);
		stackPanel2.Children.Add(_btnFix);
		stackPanel2.Children.Add(_btnWu);
		stackPanel2.Children.Add(Btn(L("Đóng", "Close"), _card, _line, (object _, RoutedEventArgs __) =>
		{
			Close();
		}));
		DockPanel.SetDock(stackPanel2, Dock.Right);
		dockPanel.Children.Add(stackPanel2);
		_status.Foreground = _sub;
		_status.VerticalAlignment = VerticalAlignment.Center;
		_status.TextWrapping = TextWrapping.Wrap;
		dockPanel.Children.Add(_status);
		Grid.SetRow(dockPanel, 1);
		Grid.SetColumnSpan(dockPanel, 2);
		grid.Children.Add(dockPanel);
		Content = grid;
		Closing += (object? _, CancelEventArgs e) =>
		{
			if (_busy)
			{
				e.Cancel = true;
			}
		};
		UpdateButtons();
	}

	public void Preselect(Symptom s)
	{
		Loaded += (object _, RoutedEventArgs __) =>
		{
			foreach (object item in (IEnumerable)_list.Items)
			{
				if (item is ListBoxItem { Tag: var tag } listBoxItem && tag is Symptom symptom && symptom == s)
				{
					_list.SelectedItem = listBoxItem;
					listBoxItem.BringIntoView();
					break;
				}
			}
		};
	}

	private void UpdateButtons()
	{
		_btnDiag.IsEnabled = !_busy && _plan != null;
		_btnFix.IsEnabled = !_busy && _plan != null && _plan.CanRun;
		bool flag = _plan != null && (_plan.Gate == RepairGate.WuLockedByQa98 || _plan.Gate == RepairGate.WuPausedByQa98 || _plan.Gate == RepairGate.WuServiceDisabled || _plan.Gate == RepairGate.WuLockUnknown || _plan.Gate == RepairGate.StorePolicyBlocked);
		_btnWu.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		_list.IsEnabled = !_busy;
	}

	private async void Diagnose(Symptom kind)
	{
		_busy = true;
		_plan = null;
		UpdateButtons();
		_title.Text = SymptomName(kind);
		_detail.Children.Clear();
		_status.Foreground = _sub;
		_status.Text = L("Đang chẩn đoán (chỉ đọc)…", "Diagnosing (read-only)…");
		AppTelemetryService.TrackFeature("symptom." + kind);
		RepairPlan plan = null;
		string err = null;
		try
		{
			plan = await Task.Run(() => SymptomRepairService.Diagnose(kind));
		}
		catch (Exception ex)
		{
			err = ex.Message;
			Diag.Log("SymptomRepair", "Error", "Diagnose " + kind, ex);
		}
		_busy = false;
		if (plan == null)
		{
			_status.Text = L("Chẩn đoán lỗi: " + err, "Diagnosis failed: " + err);
			UpdateButtons();
			return;
		}
		_plan = plan;
		ShowPlan(plan);
		_status.Text = (plan.CanRun ? L("Đã chẩn đoán. Bấm \"Sửa…\" để xem lại và xác nhận.", "Diagnosed. Press \"Fix…\" to review and confirm.") : SymptomEngine.GateMessage(plan.Gate));
		UpdateButtons();
	}

	private void ShowPlan(RepairPlan p)
	{
		_detail.Children.Clear();
		Section(L("Tình trạng hiện tại", "Current state"));
		foreach (string finding in p.Findings)
		{
			Line("• " + finding, _fg);
		}
		if (!p.CanRun)
		{
			Section(L("Không chạy", "Not run"));
			Line(SymptomEngine.GateMessage(p.Gate), (p.Gate == RepairGate.NothingToDo) ? _ok : _warn);
		}
		if (p.Steps.Count <= 0 || p.Gate == RepairGate.NothingToDo)
		{
			return;
		}
		Section(L("Việc sẽ làm khi bấm Sửa", "What Fix will do"));
		int num = 1;
		foreach (string step in p.Steps)
		{
			Line($"{num++}. {step}", _sub);
		}
	}

	private void Section(string text)
	{
		_detail.Children.Add(new TextBlock
		{
			Text = text,
			Foreground = _accent,
			FontWeight = FontWeights.Bold,
			FontSize = 12.5,
			Margin = new Thickness(0.0, 10.0, 0.0, 4.0)
		});
	}

	private void Line(string text, Brush fg)
	{
		_detail.Children.Add(new TextBlock
		{
			Text = text,
			Foreground = fg,
			FontSize = 12.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(6.0, 1.0, 0.0, 1.0)
		});
	}

	private async void Fix()
	{
		RepairPlan plan = _plan;
		if (plan == null || !plan.CanRun || _busy)
		{
			return;
		}
		string text = string.Join("\n", plan.Steps.Select((string s, int i) => $"{i + 1}. {s}"));
		string message = L(SymptomName(plan.Kind) + "\n\nCA05 sẽ làm:\n" + text + "\n\nTiếp tục?", SymptomName(plan.Kind) + "\n\nCA05 will:\n" + text + "\n\nContinue?");
		if (AppDialog.Show(this, message, Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
		{
			return;
		}
		_busy = true;
		UpdateButtons();
		_log.Clear();
		_status.Text = L("Đang thực hiện…", "Working…");
		RepairReport rep = null;
		string err = null;
		try
		{
			rep = await Task.Run(() => SymptomRepairService.Execute(plan, Append));
		}
		catch (Exception ex)
		{
			err = ex.Message;
			Diag.Log("SymptomRepair", "Error", "Execute " + plan.Kind, ex);
		}
		_busy = false;
		if (rep == null)
		{
			_status.Text = L("Lỗi: " + err, "Error: " + err);
			UpdateButtons();
			return;
		}
		if (rep.After != null)
		{
			_plan = rep.After;
			ShowPlan(rep.After);
		}
		TextBlock status = _status;
		string text2;
		if (rep.Ran)
		{
			if (rep.Verified)
			{
				text2 = (rep.RebootNeeded ? L("Đã sửa và xác minh. Cần khởi động lại máy để hoàn tất.", "Fixed and verified. Restart the PC to finish.") : L("Đã sửa và xác minh lại: ổn.", "Fixed and re-verified: OK."));
			}
			else
			{
				text2 = L("Đã chạy nhưng xác minh chưa ổn. Xem nhật ký bên trên.", "Ran, but verification is not OK. See the log above.");
			}
		}
		else
		{
			text2 = SymptomEngine.GateMessage(rep.After?.Gate ?? RepairGate.Ok);
		}
		status.Text = text2;
		_status.Foreground = (rep.Verified ? _ok : _warn);
		UpdateButtons();
		void Append(string s)
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				_log.AppendText(s + Environment.NewLine);
				_log.ScrollToEnd();
			}));
		}
	}

	private void OpenWu()
	{
		if (OpenWindowsUpdatePage != null)
		{
			OpenWindowsUpdatePage();
		}
		else
		{
			AppDialog.Show(this, L("Mở CA05 → Công cụ → Windows Update để xem và mở khoá Windows Update.", "Open CA05 → Tools → Windows Update to review and unblock Windows Update."), Title, MessageBoxButton.OK, MessageBoxImage.Asterisk);
		}
	}

	private Button Btn(string text, Brush bg, Brush border, RoutedEventHandler click)
	{
		Button button = new Button();
		button.Content = text;
		button.Background = bg;
		button.Foreground = _fg;
		button.BorderBrush = border;
		button.BorderThickness = new Thickness(1.0);
		button.Padding = new Thickness(12.0, 6.0, 12.0, 6.0);
		button.FontSize = 13.0;
		button.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		button.Cursor = Cursors.Hand;
		button.Click += click;
		return button;
	}

	private static SolidColorBrush B(string hex)
	{
		return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
	}
}
