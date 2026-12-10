using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Printers;

namespace SysInfoWpf.Views;

internal sealed class PrinterDriverWindow : Window
{
	private sealed class Row
	{
		public DetectedPrinter P;

		public PrinterModel M;

		public PrinterMatchKind Kind;

		public PrinterDriver D;

		public PrinterDriver Scan;

		public bool Done;

		public bool Busy;

		public TextBlock Title = new TextBlock();

		public TextBlock Sub = new TextBlock();

		public TextBlock Driver = new TextBlock();

		public TextBlock Status = new TextBlock();

		public Button Btn = new Button();

		public Border Card = new Border();
	}

	private readonly List<Row> _rows = new List<Row>();

	private readonly StackPanel _list = new StackPanel();

	private readonly TextBlock _empty = new TextBlock();

	private readonly TextBlock _catalogLine = new TextBlock();

	private readonly TextBlock _status = new TextBlock();

	private readonly ProgressBar _bar = new ProgressBar
	{
		Height = 6.0,
		Minimum = 0.0,
		Maximum = 1.0,
		Visibility = Visibility.Collapsed
	};

	private readonly ComboBox _os = new ComboBox
	{
		MinWidth = 210.0,
		MinHeight = 34.0,
		VerticalContentAlignment = VerticalAlignment.Center
	};

	private readonly ComboBox _model = new ComboBox
	{
		IsEditable = true,
		IsTextSearchEnabled = false,
		StaysOpenOnEdit = true,
		MinWidth = 280.0,
		MinHeight = 34.0,
		VerticalContentAlignment = VerticalAlignment.Center
	};

	private readonly Button _btnAll = new Button();

	private readonly Button _btnStop = new Button();

	private readonly Button _btnRescan = new Button();

	private readonly Button _btnNet = new Button();

	private readonly Button _btnAdd = new Button();

	private readonly Button _btnPrinters = new Button();

	private readonly Button _btnScanners = new Button();

	private TextBlock _modelLabel;

	private PrinterDriverCatalogData _cat;

	private CancellationTokenSource _cts;

	private bool _busy;

	private bool _suppress;

	private bool _scanMode;

	private static readonly (string Os, string Arch, string Label)[] OsChoices = new (string, string, string)[4]
	{
		("win11", "x64", "Windows 11 64-bit"),
		("win10", "x64", "Windows 10 64-bit"),
		("win10", "x86", "Windows 10 32-bit"),
		("win11", "arm64", "Windows 11 ARM64")
	};

	private (string Os, string Arch) Target
	{
		get
		{
			if (_os.SelectedIndex < 0)
			{
				return (Os: PrinterDriverCatalogService.MachineOs, Arch: PrinterDriverCatalogService.MachineArch);
			}
			return (Os: OsChoices[_os.SelectedIndex].Os, Arch: OsChoices[_os.SelectedIndex].Arch);
		}
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public PrinterDriverWindow(Window owner)
	{
		Owner = owner;
		Title = L("Cài driver máy in tự động", "Automatic printer driver install");
		Width = Math.Min(1080.0, SystemParameters.WorkArea.Width - 40.0);
		Height = Math.Min(740.0, SystemParameters.WorkArea.Height - 40.0);
		MinWidth = 760.0;
		MinHeight = 520.0;
		WindowStartupLocation = ((owner == null) ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner);
		ShowInTaskbar = false;
		SetResourceReference(Control.BackgroundProperty, "HubCanvasBrush");
		SetResourceReference(Control.ForegroundProperty, "TextBrush");
		if (Application.Current?.TryFindResource("UiFont") is FontFamily fontFamily)
		{
			FontFamily = fontFamily;
		}
		Resources.MergedDictionaries.Add(InstallHubWindow.LookResources());
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(22.0, 18.0, 22.0, 16.0)
		};
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = L("Cài driver máy in tự động", "Automatic printer driver install"),
			FontSize = 22.0,
			FontWeight = FontWeights.Bold
		});
		TextBlock textBlock = new TextBlock
		{
			Text = L("CA05 đọc model máy in từ máy (USB, mạng, máy in đã cài), tìm đúng driver của hãng rồi cài. Tải thẳng từ trang hãng, kiểm chữ ký số trước khi chạy.", "CA05 reads the printer model from this PC (USB, network, installed printers), finds the vendor driver and installs it. Downloads straight from the vendor and checks the digital signature first."),
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
			FontSize = 13.0
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "HubSubTextBrush");
		stackPanel.Children.Add(textBlock);
		if (!ElevationService.IsElevated)
		{
			Border border = new Border
			{
				CornerRadius = new CornerRadius(8.0),
				Padding = new Thickness(10.0, 6.0, 10.0, 6.0),
				Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
				BorderThickness = new Thickness(1.0)
			};
			border.SetResourceReference(Border.BackgroundProperty, "HubInfoBg");
			border.SetResourceReference(Border.BorderBrushProperty, "HubInfoBorderBrush");
			border.Child = new TextBlock
			{
				Text = PrinterDriverCatalog.ErrorText(PrinterDriverError.NotElevated),
				TextWrapping = TextWrapping.Wrap
			};
			stackPanel.Children.Add(border);
		}
		DockPanel.SetDock(stackPanel, Dock.Top);
		dockPanel.Children.Add(stackPanel);
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Bottom
		};
		Btn(_btnPrinters, L("\ud83d\udda8 Máy in", "\ud83d\udda8 Printers"), "HubBtnMain", (object _, RoutedEventArgs __) =>
		{
			SetMode(scan: false);
		});
		Btn(_btnScanners, L("\ud83d\udce0 Máy scan", "\ud83d\udce0 Scanners"), "HubBtnSoft", (object _, RoutedEventArgs __) =>
		{
			SetMode(scan: true);
		});
		_btnScanners.ToolTip = (_btnPrinters.ToolTip = L("Lọc danh sách và ô gõ model theo loại thiết bị. “Cài tự động” cài cả máy in lẫn máy scan.", "Filter the list and the model box by device type. “Install automatically” installs both printers and scanners."));
		stackPanel2.Children.Add(_btnPrinters);
		stackPanel2.Children.Add(_btnScanners);
		wrapPanel.Children.Add(Labeled(L("Loại thiết bị", "Device type"), stackPanel2));
		string machineOs = PrinterDriverCatalogService.MachineOs;
		string machineArch = PrinterDriverCatalogService.MachineArch;
		int selectedIndex = 0;
		for (int num = 0; num < OsChoices.Length; num++)
		{
			bool flag = OsChoices[num].Os == machineOs && OsChoices[num].Arch == machineArch;
			if (flag)
			{
				selectedIndex = num;
			}
			_os.Items.Add(OsChoices[num].Label + (flag ? (" " + L("(máy này)", "(this PC)")) : ""));
		}
		_os.SelectedIndex = selectedIndex;
		_os.ToolTip = L("Phiên bản Windows tự nhận; đổi nếu cần tìm driver cho máy khác.", "Windows version detected automatically; change it to find drivers for another PC.");
		_os.SelectionChanged += (object _, SelectionChangedEventArgs __) =>
		{
			foreach (Row row in _rows)
			{
				Rematch(row);
			}
		};
		wrapPanel.Children.Add(Labeled(L("Windows", "Windows"), _os));
		_model.ToolTip = L("Gõ model máy in (VD: LBP2900, M404dn, L3110) — chọn trong gợi ý.", "Type the printer model (e.g. LBP2900, M404dn, L3110) — pick a suggestion.");
		_model.AddHandler(TextBoxBase.TextChangedEvent, (TextChangedEventHandler)((object _, TextChangedEventArgs __) =>
		{
			OnModelTyped();
		}));
		_model.KeyDown += (object _, KeyEventArgs e) =>
		{
			if (e.Key == Key.Return)
			{
				AddManual();
			}
		};
		StackPanel stackPanel3 = (StackPanel)Labeled(L("Model máy in", "Printer model"), _model);
		_modelLabel = (TextBlock)stackPanel3.Children[0];
		wrapPanel.Children.Add(stackPanel3);
		Btn(_btnAdd, L("＋ Thêm model", "＋ Add model"), "HubBtnSoft", (object _, RoutedEventArgs __) =>
		{
			AddManual();
		});
		_btnAdd.VerticalAlignment = VerticalAlignment.Bottom;
		wrapPanel.Children.Add(_btnAdd);
		DockPanel.SetDock(wrapPanel, Dock.Top);
		dockPanel.Children.Add(wrapPanel);
		DockPanel dockPanel2 = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		StackPanel stackPanel4 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		Btn(_btnRescan, L("↻ Dò lại", "↻ Detect again"), "HubBtnSoft", async (object _, RoutedEventArgs __) =>
		{
			await DetectAsync();
		});
		Btn(_btnNet, L("\ud83d\udce1 Quét máy in mạng", "\ud83d\udce1 Scan network printers"), "HubBtnSoft", async (object _, RoutedEventArgs __) =>
		{
			await ScanNetworkAsync();
		});
		Btn(_btnStop, L("Dừng", "Stop"), "HubBtnSoft", (object _, RoutedEventArgs __) =>
		{
			_cts?.Cancel();
		});
		Btn(_btnAll, L("Cài tự động", "Install automatically"), "HubBtnMain", async (object _, RoutedEventArgs __) =>
		{
			await InstallAllAsync();
		});
		_btnStop.IsEnabled = false;
		_btnAll.MinWidth = 170.0;
		stackPanel4.Children.Add(_btnRescan);
		stackPanel4.Children.Add(_btnNet);
		stackPanel4.Children.Add(_btnStop);
		stackPanel4.Children.Add(_btnAll);
		DockPanel.SetDock(stackPanel4, Dock.Right);
		dockPanel2.Children.Add(stackPanel4);
		_catalogLine.VerticalAlignment = VerticalAlignment.Center;
		_catalogLine.TextWrapping = TextWrapping.Wrap;
		_catalogLine.FontSize = 12.5;
		_catalogLine.SetResourceReference(TextBlock.ForegroundProperty, "HubSubTextBrush");
		dockPanel2.Children.Add(_catalogLine);
		DockPanel.SetDock(dockPanel2, Dock.Top);
		dockPanel.Children.Add(dockPanel2);
		StackPanel stackPanel5 = new StackPanel
		{
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		stackPanel5.Children.Add(_bar);
		_status.TextWrapping = TextWrapping.Wrap;
		_status.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
		_status.FontSize = 12.5;
		stackPanel5.Children.Add(_status);
		DockPanel.SetDock(stackPanel5, Dock.Bottom);
		dockPanel.Children.Add(stackPanel5);
		_empty.Text = L("Chưa thấy máy in nào. Cắm USB / bật máy in rồi bấm “Dò lại”, quét máy in mạng, hoặc gõ model ở trên.", "No printers found. Connect USB / turn the printer on and click “Detect again”, scan network printers, or type the model above.");
		_empty.TextWrapping = TextWrapping.Wrap;
		_empty.Margin = new Thickness(8.0, 24.0, 8.0, 24.0);
		_empty.HorizontalAlignment = HorizontalAlignment.Center;
		_empty.SetResourceReference(TextBlock.ForegroundProperty, "HubSubTextBrush");
		_list.Children.Add(_empty);
		dockPanel.Children.Add(new ScrollViewer
		{
			Content = _list,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
		});
		Content = dockPanel;
		Loaded += async (object _, RoutedEventArgs __) =>
		{
			await LoadCatalogAsync();
			await DetectAsync();
		};
		Closing += (object? _, CancelEventArgs e) =>
		{
			if (_busy)
			{
				if (MessageBox.Show(this, L("Đang cài driver. Dừng và đóng?", "A driver is being installed. Stop and close?"), Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
				{
					e.Cancel = true;
				}
				else
				{
					_cts?.Cancel();
				}
			}
		};
	}

	private static FrameworkElement Labeled(string label, FrameworkElement c)
	{
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0)
		};
		TextBlock textBlock = new TextBlock
		{
			Text = label,
			FontSize = 12.0,
			FontWeight = FontWeights.SemiBold,
			Margin = new Thickness(0.0, 0.0, 0.0, 3.0)
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "HubSubTextBrush");
		stackPanel.Children.Add(textBlock);
		stackPanel.Children.Add(c);
		return stackPanel;
	}

	private static void Btn(Button b, string text, string style, RoutedEventHandler click)
	{
		b.Content = text;
		b.MinHeight = 34.0;
		b.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
		b.Padding = new Thickness(14.0, 4.0, 14.0, 4.0);
		b.SetResourceReference(FrameworkElement.StyleProperty, style);
		b.Click += click;
	}

	private void SetMode(bool scan)
	{
		_scanMode = scan;
		_btnPrinters.SetResourceReference(FrameworkElement.StyleProperty, scan ? "HubBtnSoft" : "HubBtnMain");
		_btnScanners.SetResourceReference(FrameworkElement.StyleProperty, scan ? "HubBtnMain" : "HubBtnSoft");
		_modelLabel.Text = (scan ? L("Model máy scan", "Scanner model") : L("Model máy in", "Printer model"));
		_model.ToolTip = (scan ? L("Gõ model máy scan (VD: LiDE 300, DS-530) — chọn trong gợi ý.", "Type the scanner model (e.g. LiDE 300, DS-530) — pick a suggestion.") : L("Gõ model máy in (VD: LBP2900, M404dn, L3110) — chọn trong gợi ý.", "Type the printer model (e.g. LBP2900, M404dn, L3110) — pick a suggestion."));
		_btnNet.Visibility = (scan ? Visibility.Collapsed : Visibility.Visible);
		_suppress = true;
		_model.ItemsSource = null;
		_model.Text = "";
		_suppress = false;
		foreach (Row row in _rows)
		{
			row.Card.Visibility = ((row.P.Scanner != scan) ? Visibility.Collapsed : Visibility.Visible);
		}
		UpdateEmpty();
	}

	private async Task LoadCatalogAsync()
	{
		_catalogLine.Text = L("Đang tải danh mục driver…", "Loading the driver catalog…");
		PrinterDriverCatalogStore.Result result = await PrinterDriverCatalogService.LoadAsync();
		_cat = result.Catalog;
		if (_cat == null)
		{
			_catalogLine.Text = L($"Không tải được danh mục driver ({result.Error}). Vẫn dò máy in được; dùng “Mở trang hãng” để tải tay.", $"Could not load the driver catalog ({result.Error}). Printers can still be detected; use “Open vendor page” to download manually.");
		}
		else
		{
			_catalogLine.Text = L($"Danh mục: {_cat.Models.Count} model, {_cat.Drivers.Count} driver (bản {_cat.Revision})", $"Catalog: {_cat.Models.Count} models, {_cat.Drivers.Count} drivers (revision {_cat.Revision})") + (result.FromCache ? (" · " + L("bản đã lưu (không kết nối được máy chủ)", "saved copy (server unreachable)")) : "");
		}
		foreach (Row row in _rows)
		{
			Rematch(row);
		}
	}

	private async Task DetectAsync()
	{
		if (_busy)
		{
			return;
		}
		_btnRescan.IsEnabled = false;
		_status.Text = L("Đang dò máy in trên máy…", "Detecting printers on this PC…");
		List<DetectedPrinter> found = await PrinterDriverCatalogService.DetectAsync();
		List<DetectedPrinter> list = await PrinterDriverCatalogService.DetectScannersAsync();
		foreach (Row item in _rows.Where((Row r) => r.P.Source != DetectedPrinter.Origin.Manual && r.P.Source != DetectedPrinter.Origin.Network && !r.Done).ToList())
		{
			_rows.Remove(item);
			_list.Children.Remove(item.Card);
		}
		foreach (DetectedPrinter item2 in found.Concat(list))
		{
			AddRow(item2);
		}
		_status.Text = L($"Đã dò {found.Count} máy in, {list.Count} máy scan.", $"Detected {found.Count} printers, {list.Count} scanners.");
		_btnRescan.IsEnabled = true;
		UpdateEmpty();
	}

	private async Task ScanNetworkAsync()
	{
		if (_busy)
		{
			return;
		}
		_btnNet.IsEnabled = false;
		_status.Text = L("Đang quét máy in trong mạng LAN…", "Scanning the LAN for printers…");
		try
		{
			List<PrinterNetScanLogic.ExistingQueue> queues = await PrinterFixService.GetExistingQueuesForNetScanAsync();
			List<PrinterNetScanner.FoundPrinter> list = await PrinterNetScanner.ScanAsync(new Progress<PrinterNetScanner.ScanProgress>((PrinterNetScanner.ScanProgress p) =>
			{
				_status.Text = L($"Đang quét mạng… {p.Done}/{p.Total} · thấy {p.Found}", $"Scanning network… {p.Done}/{p.Total} · found {p.Found}");
			}), null, CancellationToken.None);
			int num = 0;
			foreach (PrinterNetScanner.FoundPrinter f in list)
			{
				if (!_rows.Any((Row r) => r.P.Ip == f.Ip) && PrinterNetScanLogic.FindInstalled(f.Ip, f.Manufacturer, f.Model, queues) == null)
				{
					AddRow(PrinterDriverCatalogService.FromNetwork(f));
					num++;
				}
			}
			_status.Text = L($"Quét mạng xong: {list.Count} máy in, thêm {num} máy chưa cài.", $"Network scan done: {list.Count} printers, added {num} not yet installed.");
		}
		catch (Exception ex)
		{
			Diag.Log("PrinterDriver", "Warn", "net scan: " + Diag.Reason(ex), ex);
			_status.Text = L("Quét mạng lỗi: ", "Network scan failed: ") + ex.Message;
		}
		_btnNet.IsEnabled = true;
		UpdateEmpty();
	}

	private void UpdateEmpty()
	{
		_empty.Text = (_scanMode ? L("Chưa thấy máy scan nào. Cắm USB / bật máy scan rồi bấm “Dò lại”, hoặc gõ model ở trên.", "No scanners found. Connect USB / turn the scanner on and click “Detect again”, or type the model above.") : L("Chưa thấy máy in nào. Cắm USB / bật máy in rồi bấm “Dò lại”, quét máy in mạng, hoặc gõ model ở trên.", "No printers found. Connect USB / turn the printer on and click “Detect again”, scan network printers, or type the model above."));
		_empty.Visibility = (_rows.Any((Row r) => r.P.Scanner == _scanMode) ? Visibility.Collapsed : Visibility.Visible);
	}

	private void OnModelTyped()
	{
		if (_suppress || _cat == null)
		{
			return;
		}
		string text = _model.Text ?? "";
		List<string> list = (from m in PrinterDriverCatalog.Suggest(_cat, text, 12, _scanMode)
			select m.Display).ToList();
		_suppress = true;
		try
		{
			TextBox textBox = _model.Template?.FindName("PART_EditableTextBox", _model) as TextBox;
			int val = textBox?.CaretIndex ?? text.Length;
			_model.ItemsSource = list;
			_model.SelectedIndex = -1;
			_model.Text = text;
			if (textBox != null)
			{
				textBox.SelectionLength = 0;
				textBox.CaretIndex = Math.Min(val, text.Length);
			}
			_model.IsDropDownOpen = list.Count > 0 && text.Length > 0 && _model.IsKeyboardFocusWithin;
		}
		finally
		{
			_suppress = false;
		}
	}

	private void AddManual()
	{
		string txt = (_model.Text ?? "").Trim();
		if (txt.Length != 0)
		{
			PrinterModel printerModel = _cat?.Models.FirstOrDefault((PrinterModel m) => m.Scanner == _scanMode && string.Equals(m.Display, txt, StringComparison.OrdinalIgnoreCase));
			string text = printerModel?.Brand ?? PrinterNetScanLogic.ManufacturerFromText(txt);
			DetectedPrinter detectedPrinter = new DetectedPrinter
			{
				Source = DetectedPrinter.Origin.Manual,
				Scanner = _scanMode,
				Brand = text,
				Model = (printerModel?.Model ?? PrinterNetScanLogic.CleanModel(text, txt)),
				Name = txt
			};
			if (detectedPrinter.Model.Length == 0)
			{
				detectedPrinter.Model = txt;
			}
			AddRow(detectedPrinter);
			_model.IsDropDownOpen = false;
			_suppress = true;
			_model.Text = "";
			_suppress = false;
			UpdateEmpty();
		}
	}

	private void AddRow(DetectedPrinter p)
	{
		Row r = new Row
		{
			P = p
		};
		r.Title.FontSize = 15.0;
		r.Title.FontWeight = FontWeights.SemiBold;
		r.Title.TextTrimming = TextTrimming.CharacterEllipsis;
		TextBlock title = r.Title;
		string text;
		if (p.Display.Length > 0)
		{
			text = p.Display;
		}
		else
		{
			text = (p.Scanner ? L("Máy scan chưa rõ model", "Scanner with unknown model") : L("Máy in chưa rõ model", "Printer with unknown model"));
		}
		title.Text = text;
		r.Sub.FontSize = 12.0;
		r.Sub.TextTrimming = TextTrimming.CharacterEllipsis;
		r.Sub.SetResourceReference(TextBlock.ForegroundProperty, "HubSubTextBrush");
		r.Sub.Text = SourceText(p);
		r.Sub.ToolTip = ((p.HardwareIds.Count > 0) ? string.Join("\n", p.HardwareIds) : null);
		r.Driver.TextWrapping = TextWrapping.Wrap;
		r.Driver.FontSize = 13.0;
		r.Status.TextWrapping = TextWrapping.Wrap;
		r.Status.FontSize = 12.5;
		r.Status.Margin = new Thickness(0.0, 3.0, 0.0, 0.0);
		r.Btn.MinWidth = 120.0;
		r.Btn.MinHeight = 32.0;
		r.Btn.Padding = new Thickness(12.0, 3.0, 12.0, 3.0);
		r.Btn.VerticalAlignment = VerticalAlignment.Center;
		r.Btn.Click += async (object _, RoutedEventArgs __) =>
		{
			await OnRowButton(r);
		};
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.3, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(r.Title);
		stackPanel.Children.Add(r.Sub);
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel2.Children.Add(r.Driver);
		stackPanel2.Children.Add(r.Status);
		Grid.SetColumn(stackPanel2, 1);
		Grid.SetColumn(r.Btn, 2);
		grid.Children.Add(stackPanel);
		grid.Children.Add(stackPanel2);
		grid.Children.Add(r.Btn);
		r.Card.Child = grid;
		r.Card.CornerRadius = new CornerRadius(10.0);
		r.Card.BorderThickness = new Thickness(1.0);
		r.Card.Padding = new Thickness(16.0, 12.0, 14.0, 12.0);
		r.Card.Margin = new Thickness(0.0, 0.0, 0.0, 8.0);
		r.Card.SetResourceReference(Border.BackgroundProperty, "HubCardBrush");
		r.Card.SetResourceReference(Border.BorderBrushProperty, "HubCardBorderBrush");
		r.Card.Visibility = ((p.Scanner != _scanMode) ? Visibility.Collapsed : Visibility.Visible);
		_rows.Add(r);
		_list.Children.Add(r.Card);
		Rematch(r);
	}

	private static string SourceText(DetectedPrinter p)
	{
		switch (p.Source)
		{
		case DetectedPrinter.Origin.Usb:
			if (p.Scanner)
			{
				string result = (p.NeedsDriver ? L("Máy scan USB · chưa có driver", "USB scanner · no driver") : ((p.ErrorCode != 0) ? L($"Máy scan USB · lỗi thiết bị (mã {p.ErrorCode})", $"USB scanner · device error (code {p.ErrorCode})") : L("Máy scan USB", "USB scanner")));
				return result;
			}
			return p.NeedsDriver ? L("USB · chưa có driver", "USB · no driver") : L("USB", "USB");
		case DetectedPrinter.Origin.Wsd:
			return p.NeedsDriver ? L("Mạng (WSD) · chưa có driver", "Network (WSD) · no driver") : L("Mạng (WSD)", "Network (WSD)");
		case DetectedPrinter.Origin.Queue:
			return L("Đã cài · driver: " + p.CurrentDriver, "Installed · driver: " + p.CurrentDriver);
		case DetectedPrinter.Origin.Network:
			return L("Máy in mạng " + p.Ip + " · chưa cài", "Network printer " + p.Ip + " · not installed");
		default:
			return L("Gõ tay", "Typed in");
		}
	}

	private void Rematch(Row r)
	{
		if (!r.Busy)
		{
			(string, string) target = Target;
			PrinterDriverAutoPlan.Item item = PrinterDriverAutoPlan.Match(_cat, r.P, target.Item1, target.Item2);
			r.M = item.M;
			r.Kind = item.Kind;
			r.D = item.D;
			r.Scan = item.Scan;
			if (r.D != null)
			{
				r.Driver.Text = ((r.D.Title.Length > 0) ? r.D.Title : r.D.Id) + ((r.D.Version.Length > 0) ? (" · " + r.D.Version) : "") + (r.D.Universal ? (" · " + L("driver chung", "universal")) : "") + ((r.Scan != null) ? (" + " + ((r.Scan.Title.Length > 0) ? r.Scan.Title : r.Scan.Id)) : "");
				r.Driver.ClearValue(TextBlock.ForegroundProperty);
			}
			else
			{
				TextBlock driver = r.Driver;
				string text;
				if (_cat == null)
				{
					text = L("Chưa có danh mục driver", "No driver catalog");
				}
				else if (r.M == null)
				{
					text = L("Model này chưa có trong danh mục", "This model is not in the catalog yet");
				}
				else
				{
					text = ((r.M.Drivers.Count == 0) ? L("Danh mục chưa có driver cho model này — thử Windows Update hoặc trang hãng", "No catalog driver for this model yet — try Windows Update or the vendor page") : L("Chưa có driver cho " + Target.Os + " " + Target.Arch, $"No driver for {Target.Os} {Target.Arch} yet"));
				}
				driver.Text = text;
				r.Driver.SetResourceReference(TextBlock.ForegroundProperty, "WarnBrush");
			}
			if (!r.Done)
			{
				SetStatus(r, MatchText(r), null);
			}
			Button btn = r.Btn;
			string content;
			if (r.D == null)
			{
				content = (((r.P.Scanner || r.P.NeedsDriver) && !r.Done && PrinterWuDriverService.CanTry(r.P)) ? L("Cài (Windows Update)", "Install (Windows Update)") : L("Mở trang hãng", "Open vendor page"));
			}
			else
			{
				content = (r.Done ? L("Cài lại", "Reinstall") : L("Cài", "Install"));
			}
			btn.Content = content;
			r.Btn.SetResourceReference(FrameworkElement.StyleProperty, (r.D != null && !r.Done) ? "HubBtnMain" : "HubBtnSoft");
			r.Btn.IsEnabled = !_busy;
		}
	}

	private static string MatchText(Row r)
	{
		return r.Kind switch
		{
			PrinterMatchKind.HardwareId => L("Khớp theo mã phần cứng", "Matched by hardware ID"), 
			PrinterMatchKind.Mdl => L("Khớp theo mã model của máy in", "Matched by the printer's model ID"), 
			PrinterMatchKind.Name => L("Khớp theo tên model", "Matched by model name"), 
			_ => "", 
		};
	}

	private static void SetStatus(Row r, string text, string brush)
	{
		r.Status.Text = text;
		if (brush == null)
		{
			r.Status.SetResourceReference(TextBlock.ForegroundProperty, "HubSubTextBrush");
		}
		else
		{
			r.Status.SetResourceReference(TextBlock.ForegroundProperty, brush);
		}
	}

	private async Task OnRowButton(Row r)
	{
		if (r.D == null)
		{
			if ((r.P.Scanner || r.P.NeedsDriver) && PrinterWuDriverService.CanTry(r.P))
			{
				await RunAsync(new List<Row> { r });
				if (r.Done)
				{
					return;
				}
			}
			OpenVendor(r);
		}
		else
		{
			await RunAsync(new List<Row> { r });
		}
	}

	private void OpenVendor(Row r)
	{
		string text = ((r.M != null && _cat != null) ? r.M.Drivers.Select((string id) => _cat.Driver(id)?.SourcePage).FirstOrDefault((string s) => !string.IsNullOrEmpty(s)) : null);
		if (text == null)
		{
			text = PrinterNetScanLogic.DriverSearchUrl(r.P.Brand, (r.P.Model.Length > 0) ? r.P.Model : r.P.Name);
		}
		if (!text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
		{
			return;
		}
		try
		{
			Process.Start(new ProcessStartInfo(text)
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			Diag.Silent("PrinterDriver.OpenVendor", ex);
		}
	}

	private async Task InstallAllAsync()
	{
		List<Row> list = _rows.Where((Row r) =>
		{
			if (!r.Done)
			{
				if (r.D == null)
				{
					if (r.P.NeedsDriver)
					{
						return PrinterWuDriverService.CanTry(r.P);
					}
					return false;
				}
				if (!r.P.NeedsDriver)
				{
					return r.P.Source != DetectedPrinter.Origin.Queue;
				}
				return true;
			}
			return false;
		}).ToList();
		if (list.Count == 0)
		{
			_status.Text = L("Không có máy in / máy scan nào cần cài driver.", "No printers / scanners need a driver.");
		}
		else
		{
			await RunAsync(list);
		}
	}

	private async Task RunAsync(List<Row> rows)
	{
		if (_busy)
		{
			return;
		}
		_busy = true;
		_cts = new CancellationTokenSource();
		foreach (Row row in _rows)
		{
			row.Btn.IsEnabled = false;
		}
		Button btnAll = _btnAll;
		Button btnRescan = _btnRescan;
		bool flag = (_btnNet.IsEnabled = false);
		bool isEnabled = (btnRescan.IsEnabled = flag);
		btnAll.IsEnabled = isEnabled;
		_btnStop.IsEnabled = true;
		_bar.Visibility = Visibility.Visible;
		_bar.Value = 0.0;
		int ok = 0;
		int n = 0;
		Dictionary<string, PrinterFixService.DriverInstallResult> done = new Dictionary<string, PrinterFixService.DriverInstallResult>();
		foreach (Row r in rows)
		{
			if (!_cts.IsCancellationRequested)
			{
				r.Busy = true;
				SetStatus(r, L("Đang chuẩn bị…", "Preparing…"), "HubAccentTextBrush");
				_status.Text = L($"Đang cài {n + 1}/{rows.Count}: {r.P.Display}", $"Installing {n + 1}/{rows.Count}: {r.P.Display}");
				Progress<string> prog = new Progress<string>((string s) =>
				{
					SetStatus(r, s, "HubAccentTextBrush");
				});
				PrinterFixService.DriverInstallResult driverInstallResult = ((r.D == null || !done.TryGetValue(r.D.Id, out var value) || !value.Ok || r.P.QueueName.Length != 0 || r.P.Ip.Length != 0) ? (await PrinterFixService.InstallDeviceAsync(r.D, r.P, prog, _cts.Token)) : value);
				if (r.D != null)
				{
					done[r.D.Id] = driverInstallResult;
				}
				bool good = driverInstallResult.Ok;
				string msg = driverInstallResult.Message;
				if (r.Scan != null && !done.ContainsKey(r.Scan.Id) && !_cts.IsCancellationRequested)
				{
					PrinterFixService.DriverInstallResult driverInstallResult2 = await PrinterFixService.InstallPrinterDriverAsync(r.Scan, r.P, prog, _cts.Token);
					done[r.Scan.Id] = driverInstallResult2;
					msg = msg + " " + (driverInstallResult2.Ok ? "✓ " : "✗ ") + L("Máy scan: " + driverInstallResult2.Message, "Scanner: " + driverInstallResult2.Message);
				}
				r.Busy = false;
				if (good)
				{
					r.Done = true;
					ok++;
				}
				Rematch(r);
				SetStatus(r, (good ? "✓ " : "✗ ") + msg, good ? "OkBrush" : "ErrBrush");
				n++;
				_bar.Value = (double)n / (double)rows.Count;
				continue;
			}
			break;
		}
		bool isCancellationRequested = _cts.IsCancellationRequested;
		_status.Text = (isCancellationRequested ? L($"Đã dừng: cài xong {ok}/{rows.Count} thiết bị.", $"Stopped: {ok}/{rows.Count} devices installed.") : L($"Xong: {ok}/{rows.Count} thiết bị cài thành công.", $"Done: {ok}/{rows.Count} devices installed successfully."));
		_busy = false;
		_cts.Dispose();
		_cts = null;
		foreach (Row row2 in _rows)
		{
			row2.Btn.IsEnabled = true;
		}
		Button btnAll2 = _btnAll;
		Button btnRescan2 = _btnRescan;
		flag = (_btnNet.IsEnabled = true);
		isEnabled = (btnRescan2.IsEnabled = flag);
		btnAll2.IsEnabled = isEnabled;
		_btnStop.IsEnabled = false;
		_bar.Visibility = Visibility.Collapsed;
	}
}
