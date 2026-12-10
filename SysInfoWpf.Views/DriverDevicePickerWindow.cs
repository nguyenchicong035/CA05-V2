using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Ai;
using SysInfoWpf.Services.AiSearch;

namespace SysInfoWpf.Views;

public sealed class DriverDevicePickerWindow : Window
{
	private sealed class Row : INotifyPropertyChanged
	{
		public PnpDeviceItem Device { get; }

		public string Name => Device.Name;

		public string ClassDisplay => Device.DeviceClassDisplay;

		public string Manufacturer
		{
			get
			{
				if (!string.IsNullOrWhiteSpace(Device.Manufacturer))
				{
					return Device.Manufacturer;
				}
				return "—";
			}
		}

		public string DriverInfo
		{
			get
			{
				if (!string.IsNullOrWhiteSpace(Device.DriverVersion))
				{
					return Manufacturer + " · v" + Device.DriverVersion;
				}
				return Manufacturer;
			}
		}

		public string HardwareId => Device.HardwareId;

		public ImageSource Icon => Icons.Get(Device.IconKey);

		public bool IsBlocked => Device.IsBlocked;

		public string StatusText
		{
			get
			{
				if (!Device.IsBlocked)
				{
					return "Đang mở";
				}
				return "ĐÃ CHẶN UPDATE";
			}
		}

		public Brush StatusBrush
		{
			get
			{
				if (!Device.IsBlocked)
				{
					return new SolidColorBrush(Color.FromRgb(16, 185, 129));
				}
				return new SolidColorBrush(Color.FromRgb(239, 68, 68));
			}
		}

		public string ActionText
		{
			get
			{
				if (!Device.IsBlocked)
				{
					return "Chặn update";
				}
				return "Bỏ chặn";
			}
		}

		public event PropertyChangedEventHandler PropertyChanged;

		public Row(PnpDeviceItem d)
		{
			Device = d;
		}

		public void Refresh()
		{
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
		}
	}

	private readonly List<PnpDeviceItem> _all;

	private readonly Func<PnpDeviceItem, Task> _block;

	private readonly Func<PnpDeviceItem, Task> _unblock;

	private readonly TextBox _search;

	private readonly ComboBox _category;

	private readonly CheckBox _chkHideSystem;

	private readonly RadioButton _rbTreeMode;

	private readonly RadioButton _rbListMode;

	private readonly Button _scan;

	private readonly TextBlock _status;

	private readonly TreeView _tree;

	private readonly ListView _list;

	private readonly TextBlock _empty;

	private readonly List<Row> _rows = new List<Row>();

	private readonly AiListAssist<Row> _ai = new AiListAssist<Row>("driver.devices", (Row r) => r.Device.HardwareId + "|" + r.Device.Name, (Row r) => SemanticRank.Text(r.Device.Name, r.Device.Manufacturer, r.Device.DeviceClassDisplay));

	private bool _busy;

	private bool _startInTreeMode;

	private static bool _opening;

	public List<PnpDeviceItem> Devices => _all;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static async void ShowDialogOn(Window owner, bool startInTreeMode = true, Action onChanged = null)
	{
		if (_opening)
		{
			return;
		}
		_opening = true;
		try
		{
			Cursor prev = owner?.Cursor;
			if (owner != null)
			{
				owner.Cursor = Cursors.Wait;
			}
			List<PnpDeviceItem> devices;
			try
			{
				devices = await DriverBlockService.ScanInstalledDevicesAsync();
			}
			finally
			{
				if (owner != null)
				{
					owner.Cursor = prev;
				}
			}
			bool changed = false;
			new DriverDevicePickerWindow(owner, devices, async (PnpDeviceItem d) =>
			{
				if (!ElevationService.RequireAdmin())
				{
					throw new UnauthorizedAccessException("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
				}
				await Task.Run(() =>
				{
					DriverBlockService.BlockDeviceHardwareId(d.HardwareId, d.Name, d.DeviceClassDisplay);
				});
				changed = true;
			}, async (PnpDeviceItem d) =>
			{
				if (!ElevationService.RequireAdmin())
				{
					throw new UnauthorizedAccessException("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
				}
				await Task.Run(() =>
				{
					DriverBlockService.UnblockDeviceHardwareId(d.HardwareId);
				});
				changed = true;
			}, startInTreeMode).ShowDialog();
			if (changed)
			{
				onChanged?.Invoke();
			}
		}
		catch (Exception ex)
		{
			AppDialog.Show(owner, L("Không mở được trình quản lý thiết bị: ", "Could not open the device manager: ") + Diag.UserReason(ex), "Driver", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
		finally
		{
			_opening = false;
		}
	}

	public DriverDevicePickerWindow(Window owner, List<PnpDeviceItem> devices, Func<PnpDeviceItem, Task> blockAsync, Func<PnpDeviceItem, Task> unblockAsync, bool startInDeviceManagerMode = true)
	{
		Owner = owner;
		_all = devices ?? new List<PnpDeviceItem>();
		_block = blockAsync;
		_unblock = unblockAsync;
		_startInTreeMode = startInDeviceManagerMode;
		Title = "CA05 — Trình quản lý thiết bị & Chặn cập nhật Driver (Device Manager)";
		Width = 1020.0;
		Height = 680.0;
		MinWidth = 780.0;
		MinHeight = 480.0;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		if (Application.Current?.TryFindResource("UiFont") is FontFamily fontFamily)
		{
			FontFamily = fontFamily;
		}
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(18.0, 6.0, 18.0, 14.0)
		};
		Border border = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(14.0, 10.0, 14.0, 10.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		StackPanel stackPanel = new StackPanel();
		DockPanel dockPanel2 = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		Button button = new Button
		{
			Content = "Mở Device Manager của Windows (devmgmt.msc)",
			Padding = new Thickness(12.0, 5.0, 12.0, 5.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		if (Application.Current?.TryFindResource("BtnSoft") is Style style)
		{
			button.Style = style;
		}
		button.Click += (object s, RoutedEventArgs e) =>
		{
			try
			{
				Process.Start(new ProcessStartInfo("devmgmt.msc")
				{
					UseShellExecute = true
				});
			}
			catch (Exception ex)
			{
				AppDialog.Show(this, L("Không mở được Trình quản lý thiết bị của Windows: ", "Could not open Windows Device Manager: ") + Diag.UserReason(ex), "Driver", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			}
		};
		DockPanel.SetDock(button, Dock.Right);
		dockPanel2.Children.Add(button);
		WrapPanel wrapPanel = new WrapPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		TextBlock textBlock = new TextBlock
		{
			Text = "Chế độ hiển thị:",
			FontWeight = FontWeights.Bold,
			FontSize = 13.0,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0)
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		_rbTreeMode = new RadioButton
		{
			Content = "\ud83c\udf33 Giả lập Device Manager (Cây phân cấp thiết bị)",
			IsChecked = _startInTreeMode,
			FontWeight = FontWeights.SemiBold,
			Margin = new Thickness(0.0, 0.0, 16.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center,
			Cursor = Cursors.Hand
		};
		_rbListMode = new RadioButton
		{
			Content = "\ud83d\udccb Xem theo bảng danh sách phẳng (List View)",
			IsChecked = !_startInTreeMode,
			FontWeight = FontWeights.SemiBold,
			Margin = new Thickness(0.0, 0.0, 16.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center,
			Cursor = Cursors.Hand
		};
		_chkHideSystem = new CheckBox
		{
			Content = "Ẩn nhánh Thiết bị hệ thống cơ bản (chỉ hiện GPU, Audio, Mạng, Ngoại vi...)",
			IsChecked = false,
			VerticalAlignment = VerticalAlignment.Center,
			Cursor = Cursors.Hand
		};
		_rbTreeMode.Checked += (object s, RoutedEventArgs e) =>
		{
			SwitchViewMode();
		};
		_rbListMode.Checked += (object s, RoutedEventArgs e) =>
		{
			SwitchViewMode();
		};
		_chkHideSystem.Click += (object s, RoutedEventArgs e) =>
		{
			ApplyFilter();
		};
		wrapPanel.Children.Add(textBlock);
		wrapPanel.Children.Add(_rbTreeMode);
		wrapPanel.Children.Add(_rbListMode);
		wrapPanel.Children.Add(_chkHideSystem);
		dockPanel2.Children.Add(wrapPanel);
		stackPanel.Children.Add(dockPanel2);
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
				},
				new ColumnDefinition
				{
					Width = GridLength.Auto
				}
			}
		};
		_search = new TextBox
		{
			Height = 34.0,
			Padding = new Thickness(10.0, 6.0, 10.0, 6.0),
			FontSize = 12.5,
			VerticalContentAlignment = VerticalAlignment.Center,
			ToolTip = "Nhập tên thiết bị (VD: NVIDIA, Realtek, Intel Wi-Fi, Touchpad) hoặc mã Hardware ID để lọc nhanh"
		};
		_search.TextChanged += (object s, TextChangedEventArgs e) =>
		{
			ApplyFilter();
		};
		_category = new ComboBox
		{
			Height = 34.0,
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
			MinWidth = 210.0,
			SelectedIndex = 0,
			VerticalContentAlignment = VerticalAlignment.Center
		};
		string[] array = new string[8] { "Tất cả nhóm thiết bị", "Card màn hình (Display / GPU)", "Âm thanh (Sound & Audio)", "Mạng & Wi-Fi (Network)", "Touchpad, Chuột & Bàn phím", "Bluetooth & Không dây", "Camera & Bảo mật vân tay", "Chỉ hiện thiết bị ĐANG CHẶN" };
		foreach (string newItem in array)
		{
			_category.Items.Add(newItem);
		}
		_category.SelectedIndex = 0;
		_category.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			ApplyFilter();
		};
		_scan = new Button
		{
			Content = "Quét lại thiết bị",
			Height = 34.0,
			MinWidth = 120.0,
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
			Padding = new Thickness(14.0, 6.0, 14.0, 6.0)
		};
		if (Application.Current?.TryFindResource("BtnMain") is Style style2)
		{
			_scan.Style = style2;
		}
		_scan.Click += async (object s, RoutedEventArgs e) =>
		{
			await ScanAsync();
		};
		Grid.SetColumn(_category, 1);
		Grid.SetColumn(_scan, 2);
		grid.Children.Add(_search);
		grid.Children.Add(_category);
		grid.Children.Add(_scan);
		stackPanel.Children.Add(grid);
		border.Child = stackPanel;
		DockPanel.SetDock(border, Dock.Top);
		dockPanel.Children.Add(border);
		DockPanel dockPanel3 = new DockPanel
		{
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		Button button2 = new Button
		{
			Content = "Chặn / Bỏ chặn thiết bị đang chọn",
			MinHeight = 36.0,
			Padding = new Thickness(18.0, 6.0, 18.0, 6.0),
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
		};
		if (Application.Current?.TryFindResource("BtnMain") is Style style3)
		{
			button2.Style = style3;
		}
		button2.Click += async (object s, RoutedEventArgs e) =>
		{
			await ToggleActiveSelectionAsync();
		};
		Button button3 = new Button
		{
			Content = "Chép Hardware ID",
			MinHeight = 36.0,
			Padding = new Thickness(14.0, 6.0, 14.0, 6.0),
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
		};
		if (Application.Current?.TryFindResource("BtnSoft") is Style style4)
		{
			button3.Style = style4;
		}
		button3.Click += (object s, RoutedEventArgs e) =>
		{
			CopyActiveHardwareId();
		};
		Button button4 = new Button
		{
			Content = "Chi tiết Driver",
			MinHeight = 36.0,
			Padding = new Thickness(14.0, 6.0, 14.0, 6.0)
		};
		if (Application.Current?.TryFindResource("BtnSoft") is Style style5)
		{
			button4.Style = style5;
		}
		button4.Click += (object s, RoutedEventArgs e) =>
		{
			ShowActiveDeviceProperties();
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right
		};
		stackPanel2.Children.Add(button4);
		stackPanel2.Children.Add(button3);
		stackPanel2.Children.Add(button2);
		DockPanel.SetDock(stackPanel2, Dock.Right);
		dockPanel3.Children.Add(stackPanel2);
		_status = new TextBlock
		{
			FontSize = 12.5,
			FontWeight = FontWeights.SemiBold,
			VerticalAlignment = VerticalAlignment.Center,
			TextTrimming = TextTrimming.CharacterEllipsis
		};
		_status.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		dockPanel3.Children.Add(_status);
		DockPanel.SetDock(dockPanel3, Dock.Bottom);
		dockPanel.Children.Add(dockPanel3);
		Border border2 = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			BorderThickness = new Thickness(1.0),
			ClipToBounds = true
		};
		border2.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border2.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		_tree = new TreeView
		{
			BorderThickness = new Thickness(0.0),
			Background = Brushes.Transparent,
			Padding = new Thickness(8.0, 8.0, 8.0, 8.0)
		};
		_tree.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		ScrollViewer.SetHorizontalScrollBarVisibility(_tree, ScrollBarVisibility.Auto);
		GridView gridView = new GridView
		{
			AllowsColumnReorder = true
		};
		gridView.Columns.Add(new GridViewColumn
		{
			Header = "Trạng thái",
			Width = 125.0,
			CellTemplate = BuildStatusCellTemplate()
		});
		gridView.Columns.Add(new GridViewColumn
		{
			Header = "Tên thiết bị phần cứng",
			Width = 300.0,
			CellTemplate = BuildNameCellTemplate()
		});
		gridView.Columns.Add(new GridViewColumn
		{
			Header = "Nhóm",
			Width = 155.0,
			DisplayMemberBinding = new Binding("ClassDisplay")
		});
		gridView.Columns.Add(new GridViewColumn
		{
			Header = "Hãng & Phiên bản Driver",
			Width = 200.0,
			DisplayMemberBinding = new Binding("DriverInfo")
		});
		gridView.Columns.Add(new GridViewColumn
		{
			Header = "Mã Hardware ID",
			Width = 220.0,
			DisplayMemberBinding = new Binding("HardwareId")
		});
		_list = new ListView
		{
			View = gridView,
			SelectionMode = SelectionMode.Extended,
			BorderThickness = new Thickness(0.0),
			Background = Brushes.Transparent,
			HorizontalContentAlignment = HorizontalAlignment.Stretch,
			Visibility = Visibility.Collapsed
		};
		_list.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Auto);
		VirtualizingPanel.SetIsVirtualizing(_list, value: true);
		ContextMenu contextMenu = BuildSharedContextMenu();
		_tree.ContextMenu = contextMenu;
		_list.ContextMenu = contextMenu;
		_list.PreviewMouseRightButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			ListViewItem listViewItem = FindAncestor<ListViewItem>(e.OriginalSource as DependencyObject);
			if (listViewItem != null)
			{
				if (!listViewItem.IsSelected)
				{
					_list.SelectedItems.Clear();
					listViewItem.IsSelected = true;
				}
				listViewItem.Focus();
			}
		};
		_list.MouseDoubleClick += async (object s, MouseButtonEventArgs e) =>
		{
			if (FindAncestor<ListViewItem>(e.OriginalSource as DependencyObject) != null)
			{
				await ToggleSelectedRowsAsync();
			}
		};
		_tree.PreviewMouseRightButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			TreeViewItem treeViewItem = FindAncestor<TreeViewItem>(e.OriginalSource as DependencyObject);
			if (treeViewItem != null)
			{
				treeViewItem.IsSelected = true;
				treeViewItem.Focus();
			}
		};
		_empty = new TextBlock
		{
			Text = "Không tìm thấy thiết bị nào khớp bộ lọc. Hãy thử đổi từ khóa hoặc bấm 'Quét lại thiết bị'.",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			FontSize = 13.0,
			Visibility = Visibility.Collapsed
		};
		_empty.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		border2.Child = new Grid
		{
			Children = 
			{
				(UIElement)_tree,
				(UIElement)_list,
				(UIElement)_empty
			}
		};
		dockPanel.Children.Add(border2);
		Content = dockPanel;
		FluentShell.Apply(this, "\ue72e", "Trình quản lý thiết bị & Chặn cập nhật Driver (Device Manager)", "Bấm trực tiếp nút trên dòng, nhấp đúp hoặc Chuột phải vào thiết bị để Chặn / Mở khóa cập nhật driver tức thì.", resizable: true);
		Loaded += async (object s, RoutedEventArgs e) =>
		{
			SwitchViewMode();
			_search.Focus();
			if (_all.Count == 0)
			{
				await ScanAsync();
			}
			else
			{
				BuildRows();
				ApplyFilter();
			}
		};
	}

	private static DataTemplate BuildNameCellTemplate()
	{
		DataTemplate dataTemplate = new DataTemplate();
		FrameworkElementFactory frameworkElementFactory = new FrameworkElementFactory(typeof(StackPanel));
		frameworkElementFactory.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
		frameworkElementFactory.SetValue(FrameworkElement.MarginProperty, new Thickness(2.0, 3.0, 2.0, 3.0));
		FrameworkElementFactory frameworkElementFactory2 = new FrameworkElementFactory(typeof(Image));
		frameworkElementFactory2.SetValue(FrameworkElement.WidthProperty, 18.0);
		frameworkElementFactory2.SetValue(FrameworkElement.HeightProperty, 18.0);
		frameworkElementFactory2.SetValue(FrameworkElement.MarginProperty, new Thickness(0.0, 0.0, 8.0, 0.0));
		frameworkElementFactory2.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
		frameworkElementFactory2.SetBinding(Image.SourceProperty, new Binding("Icon"));
		frameworkElementFactory.AppendChild(frameworkElementFactory2);
		FrameworkElementFactory frameworkElementFactory3 = new FrameworkElementFactory(typeof(TextBlock));
		frameworkElementFactory3.SetBinding(TextBlock.TextProperty, new Binding("Name"));
		frameworkElementFactory3.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
		frameworkElementFactory3.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
		frameworkElementFactory.AppendChild(frameworkElementFactory3);
		dataTemplate.VisualTree = frameworkElementFactory;
		return dataTemplate;
	}

	private static DataTemplate BuildStatusCellTemplate()
	{
		DataTemplate dataTemplate = new DataTemplate();
		FrameworkElementFactory frameworkElementFactory = new FrameworkElementFactory(typeof(TextBlock));
		frameworkElementFactory.SetBinding(TextBlock.TextProperty, new Binding("StatusText"));
		frameworkElementFactory.SetBinding(TextBlock.ForegroundProperty, new Binding("StatusBrush"));
		frameworkElementFactory.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
		frameworkElementFactory.SetValue(TextBlock.FontSizeProperty, 11.5);
		frameworkElementFactory.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
		dataTemplate.VisualTree = frameworkElementFactory;
		return dataTemplate;
	}

	private ContextMenu BuildSharedContextMenu()
	{
		ContextMenu contextMenu = new ContextMenu();
		MenuItem miToggle = new MenuItem
		{
			Header = "\ud83d\uded1 Chặn cập nhật driver cho thiết bị này",
			FontWeight = FontWeights.SemiBold
		};
		MenuItem miProps = new MenuItem
		{
			Header = "\ud83d\udd0e Xem thuộc tính chi tiết Driver (Properties)..."
		};
		MenuItem miCopyId = new MenuItem
		{
			Header = "\ud83d\udccb Sao chép mã Hardware ID"
		};
		MenuItem miCopyAllIds = new MenuItem
		{
			Header = "\ud83d\udccb Sao chép toàn bộ danh sách Hardware IDs"
		};
		miToggle.Click += async (object s, RoutedEventArgs e) =>
		{
			await ToggleActiveSelectionAsync();
		};
		miProps.Click += (object s, RoutedEventArgs e) =>
		{
			ShowActiveDeviceProperties();
		};
		miCopyId.Click += (object s, RoutedEventArgs e) =>
		{
			CopyActiveHardwareId();
		};
		miCopyAllIds.Click += (object s, RoutedEventArgs e) =>
		{
			PnpDeviceItem primarySelectedDevice = GetPrimarySelectedDevice();
			if (primarySelectedDevice != null && primarySelectedDevice.AllHardwareIds != null && primarySelectedDevice.AllHardwareIds.Count > 0)
			{
				try
				{
					Clipboard.SetText(string.Join(Environment.NewLine, primarySelectedDevice.AllHardwareIds));
					_status.Text = $"Đã sao chép {primarySelectedDevice.AllHardwareIds.Count} mã Hardware ID của {primarySelectedDevice.Name}.";
				}
				catch
				{
				}
			}
		};
		contextMenu.Items.Add(miToggle);
		contextMenu.Items.Add(new Separator());
		contextMenu.Items.Add(miProps);
		contextMenu.Items.Add(miCopyId);
		contextMenu.Items.Add(miCopyAllIds);
		contextMenu.Opened += (object s, RoutedEventArgs e) =>
		{
			PnpDeviceItem primarySelectedDevice = GetPrimarySelectedDevice();
			if (primarySelectedDevice == null)
			{
				miToggle.Header = "Hãy bấm chọn một thiết bị phần cứng";
				MenuItem menuItem = miToggle;
				MenuItem menuItem2 = miProps;
				MenuItem menuItem3 = miCopyId;
				bool flag = (miCopyAllIds.IsEnabled = false);
				bool flag3 = (menuItem3.IsEnabled = flag);
				bool isEnabled = (menuItem2.IsEnabled = flag3);
				menuItem.IsEnabled = isEnabled;
			}
			else
			{
				MenuItem menuItem4 = miToggle;
				MenuItem menuItem5 = miProps;
				MenuItem menuItem6 = miCopyId;
				bool flag = (miCopyAllIds.IsEnabled = true);
				bool flag3 = (menuItem6.IsEnabled = flag);
				bool isEnabled = (menuItem5.IsEnabled = flag3);
				menuItem4.IsEnabled = isEnabled;
				miToggle.Header = (primarySelectedDevice.IsBlocked ? ("✅ Mở khóa cập nhật driver cho: " + primarySelectedDevice.Name) : ("\ud83d\uded1 Chặn cập nhật driver cho: " + primarySelectedDevice.Name));
			}
		};
		return contextMenu;
	}

	private void SwitchViewMode()
	{
		if (_tree != null && _list != null)
		{
			bool valueOrDefault = _rbTreeMode.IsChecked == true;
			_tree.Visibility = ((!valueOrDefault) ? Visibility.Collapsed : Visibility.Visible);
			_list.Visibility = (valueOrDefault ? Visibility.Collapsed : Visibility.Visible);
		}
	}

	private static T FindAncestor<T>(DependencyObject d) where T : DependencyObject
	{
		while (d != null && !(d is T))
		{
			d = VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d);
		}
		return d as T;
	}

	private PnpDeviceItem GetPrimarySelectedDevice()
	{
		if (_rbTreeMode.IsChecked == true)
		{
			if (_tree.SelectedItem is TreeViewItem { Tag: PnpDeviceItem tag })
			{
				return tag;
			}
			return null;
		}
		return (_list.SelectedItem as Row)?.Device;
	}

	private List<Row> SelectedRows()
	{
		return _list.SelectedItems.Cast<Row>().ToList();
	}

	private void BuildRows()
	{
		_rows.Clear();
		foreach (PnpDeviceItem item in _all)
		{
			_rows.Add(new Row(item));
		}
	}

	private async Task ScanAsync()
	{
		if (_busy)
		{
			return;
		}
		_busy = true;
		_scan.IsEnabled = false;
		_status.Text = "Đang quét cây thiết bị phần cứng & thông tin chữ ký Driver qua WMI PnP...";
		try
		{
			List<PnpDeviceItem> list = await DriverBlockService.ScanInstalledDevicesAsync();
			_all.Clear();
			if (list != null)
			{
				_all.AddRange(list);
			}
			BuildRows();
			ApplyFilter();
		}
		catch (Exception ex)
		{
			_status.Text = L("Lỗi khi quét thiết bị: ", "Could not scan devices: ") + Diag.UserReason(ex);
		}
		finally
		{
			_busy = false;
			_scan.IsEnabled = true;
		}
	}

	private void ApplyFilter()
	{
		if (_list == null || _tree == null || _category == null || _search == null)
		{
			return;
		}
		string q = (_search.Text ?? "").Trim().ToLowerInvariant();
		int cat = _category.SelectedIndex;
		bool hideSys = _chkHideSystem.IsChecked == true;
		IEnumerable<Row> candidates = _rows.Where((Row r) =>
		{
			PnpDeviceItem device = r.Device;
			string text = device.DeviceClass ?? "";
			if (hideSys)
			{
				switch (text)
				{
				case "System":
				case "Volume":
				case "VolumeSnapshot":
				case "SoftwareDevice":
				case "Computer":
					return false;
				}
			}
			if (cat == 1 && text != "Display")
			{
				return false;
			}
			if (cat == 2 && text != "Audio")
			{
				return false;
			}
			if (cat == 3 && text != "Network")
			{
				return false;
			}
			if (cat == 4 && text != "Touchpad" && text != "Mouse" && text != "Keyboard" && text != "HIDClass")
			{
				return false;
			}
			if (cat == 5 && text != "Bluetooth")
			{
				return false;
			}
			if (cat == 6 && text != "Camera" && text != "Biometric")
			{
				return false;
			}
			return (cat != 7 || device.IsBlocked) ? true : false;
		});
		List<Row> list = _ai.Apply(_rows, candidates, (Row r) =>
		{
			PnpDeviceItem device = r.Device;
			return q.Length == 0 || (device.Name ?? "").ToLowerInvariant().Contains(q) || (device.Manufacturer ?? "").ToLowerInvariant().Contains(q) || (device.HardwareId ?? "").ToLowerInvariant().Contains(q) || (device.DeviceClassDisplay ?? "").ToLowerInvariant().Contains(q) || (device.DriverVersion ?? "").ToLowerInvariant().Contains(q);
		}, _search.Text, ApplyFilter);
		_list.ItemsSource = list;
		BuildDeviceManagerTree(list.Select((Row r) => r.Device).ToList(), q.Length > 0 || cat > 0);
		_empty.Visibility = ((list.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
		int value = Enumerable.Count(_all, (PnpDeviceItem d) => d.IsBlocked);
		_status.Text = $"Đang hiển thị {list.Count}/{_all.Count} thiết bị phần cứng  ·  Đang chặn cập nhật: {value} thiết bị  ·  Chuột phải hoặc bấm nút để Chặn / Bỏ chặn.";
	}

	private void BuildDeviceManagerTree(List<PnpDeviceItem> devices, bool expandAll)
	{
		_tree.Items.Clear();
		if (devices == null || devices.Count == 0)
		{
			return;
		}
		string machineName = Environment.MachineName;
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(2.0, 3.0, 2.0, 3.0)
		};
		stackPanel.Children.Add(new Image
		{
			Width = 20.0,
			Height = 20.0,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			Source = Icons.Get("pc")
		});
		TextBlock element = new TextBlock
		{
			Text = $"{machineName} (Máy tính của bạn — {devices.Count} thiết bị)",
			FontWeight = FontWeights.Bold,
			FontSize = 13.5,
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(element);
		TreeViewItem treeViewItem = new TreeViewItem
		{
			Header = stackPanel,
			IsExpanded = true
		};
		foreach (IGrouping<string, PnpDeviceItem> item in from d in devices
			group d by d.DeviceManagerCategory ?? "Other devices" into g
			orderby CategorySortOrder(g.Key), g.Key
			select g)
		{
			PnpDeviceItem pnpDeviceItem = item.First();
			int num = item.Count((PnpDeviceItem d) => d.IsBlocked);
			StackPanel stackPanel2 = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				Margin = new Thickness(2.0, 3.0, 2.0, 3.0)
			};
			stackPanel2.Children.Add(new Image
			{
				Width = 18.0,
				Height = 18.0,
				Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
				Source = Icons.Get(pnpDeviceItem.IconKey)
			});
			TextBlock element2 = new TextBlock
			{
				Text = $"{item.Key} ({item.Count()})",
				FontWeight = FontWeights.SemiBold,
				FontSize = 13.0,
				VerticalAlignment = VerticalAlignment.Center
			};
			stackPanel2.Children.Add(element2);
			if (num > 0)
			{
				Border border = new Border
				{
					CornerRadius = new CornerRadius(4.0),
					Padding = new Thickness(6.0, 1.0, 6.0, 1.0),
					Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
					Background = new SolidColorBrush(Color.FromArgb(40, 239, 68, 68)),
					VerticalAlignment = VerticalAlignment.Center
				};
				border.Child = new TextBlock
				{
					Text = $"Đã chặn {num}",
					FontSize = 11.0,
					FontWeight = FontWeights.Bold,
					Foreground = new SolidColorBrush(Color.FromRgb(239, 68, 68))
				};
				stackPanel2.Children.Add(border);
			}
			bool isExpanded = expandAll || num > 0 || pnpDeviceItem.DeviceClass == "Display" || pnpDeviceItem.DeviceClass == "Audio" || pnpDeviceItem.DeviceClass == "Network" || pnpDeviceItem.DeviceClass == "Touchpad" || pnpDeviceItem.DeviceClass == "Bluetooth";
			TreeViewItem treeViewItem2 = new TreeViewItem
			{
				Header = stackPanel2,
				IsExpanded = isExpanded
			};
			foreach (PnpDeviceItem item2 in item.OrderBy((PnpDeviceItem d) => d.Name))
			{
				treeViewItem2.Items.Add(CreateDeviceTreeNode(item2));
			}
			treeViewItem.Items.Add(treeViewItem2);
		}
		_tree.Items.Add(treeViewItem);
	}

	private TreeViewItem CreateDeviceTreeNode(PnpDeviceItem dev)
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(2.0, 2.0, 6.0, 2.0)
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
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		Image element = new Image
		{
			Width = 17.0,
			Height = 17.0,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center,
			Source = Icons.Get(dev.IconKey)
		};
		Grid.SetColumn(element, 0);
		grid.Children.Add(element);
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		TextBlock textBlock = new TextBlock
		{
			Text = dev.Name,
			FontWeight = (dev.IsBlocked ? FontWeights.Bold : FontWeights.Normal),
			FontSize = 12.8,
			VerticalAlignment = VerticalAlignment.Center
		};
		if (dev.IsBlocked)
		{
			textBlock.Foreground = new SolidColorBrush(Color.FromRgb(239, 68, 68));
		}
		stackPanel.Children.Add(textBlock);
		string text;
		if (string.IsNullOrWhiteSpace(dev.DriverVersion))
		{
			text = ((!string.IsNullOrWhiteSpace(dev.Manufacturer)) ? ("  ·  " + dev.Manufacturer) : "");
		}
		else
		{
			text = "  ·  v" + dev.DriverVersion;
		}
		if (!string.IsNullOrEmpty(text))
		{
			TextBlock textBlock2 = new TextBlock
			{
				Text = text,
				FontSize = 11.5,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(4.0, 0.0, 10.0, 0.0)
			};
			textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			stackPanel.Children.Add(textBlock2);
		}
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		Border border = new Border
		{
			CornerRadius = new CornerRadius(4.0),
			Padding = new Thickness(7.0, 2.0, 7.0, 2.0),
			Margin = new Thickness(8.0, 0.0, 8.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center,
			Background = (dev.IsBlocked ? new SolidColorBrush(Color.FromArgb(40, 239, 68, 68)) : new SolidColorBrush(Color.FromArgb(32, 16, 185, 129)))
		};
		border.Child = new TextBlock
		{
			Text = (dev.IsBlocked ? "\ud83d\uded1 ĐÃ CHẶN UPDATE" : "Đang mở"),
			FontSize = 11.0,
			FontWeight = FontWeights.Bold,
			Foreground = (dev.IsBlocked ? new SolidColorBrush(Color.FromRgb(239, 68, 68)) : new SolidColorBrush(Color.FromRgb(16, 185, 129)))
		};
		Grid.SetColumn(border, 2);
		grid.Children.Add(border);
		Button button = new Button
		{
			Content = (dev.IsBlocked ? "Bỏ chặn" : "Chặn driver"),
			Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
			MinHeight = 25.0,
			FontSize = 11.5,
			VerticalAlignment = VerticalAlignment.Center,
			Cursor = Cursors.Hand
		};
		if (Application.Current?.TryFindResource(dev.IsBlocked ? "BtnSoft" : "BtnMain") is Style style)
		{
			button.Style = style;
		}
		button.Click += async (object s, RoutedEventArgs e) =>
		{
			e.Handled = true;
			await ToggleSingleDeviceAsync(dev);
		};
		Grid.SetColumn(button, 3);
		grid.Children.Add(button);
		TreeViewItem treeViewItem = new TreeViewItem();
		treeViewItem.Header = grid;
		treeViewItem.Tag = dev;
		treeViewItem.ToolTip = $"{dev.Name}\n{dev.ManufacturerAndDriver}\n{dev.HardwareIdDisplay}\n(Nhấp đúp hoặc Chuột phải để Chặn / Mở khóa cập nhật driver)";
		treeViewItem.MouseDoubleClick += async (object s, MouseButtonEventArgs e) =>
		{
			e.Handled = true;
			await ToggleSingleDeviceAsync(dev);
		};
		return treeViewItem;
	}

	private static int CategorySortOrder(string cat)
	{
		if (cat.StartsWith("Display", StringComparison.OrdinalIgnoreCase))
		{
			return 1;
		}
		if (cat.StartsWith("Sound", StringComparison.OrdinalIgnoreCase))
		{
			return 2;
		}
		if (cat.StartsWith("Network", StringComparison.OrdinalIgnoreCase))
		{
			return 3;
		}
		if (cat.StartsWith("Mice", StringComparison.OrdinalIgnoreCase))
		{
			return 4;
		}
		if (cat.StartsWith("Keyboards", StringComparison.OrdinalIgnoreCase))
		{
			return 5;
		}
		if (cat.StartsWith("Bluetooth", StringComparison.OrdinalIgnoreCase))
		{
			return 6;
		}
		if (cat.StartsWith("Cameras", StringComparison.OrdinalIgnoreCase))
		{
			return 7;
		}
		if (cat.StartsWith("Biometric", StringComparison.OrdinalIgnoreCase))
		{
			return 8;
		}
		if (cat.StartsWith("Monitors", StringComparison.OrdinalIgnoreCase))
		{
			return 9;
		}
		if (cat.StartsWith("Disk", StringComparison.OrdinalIgnoreCase))
		{
			return 10;
		}
		if (cat.StartsWith("Processors", StringComparison.OrdinalIgnoreCase))
		{
			return 11;
		}
		if (cat.StartsWith("Batteries", StringComparison.OrdinalIgnoreCase))
		{
			return 12;
		}
		if (cat.StartsWith("Universal", StringComparison.OrdinalIgnoreCase))
		{
			return 13;
		}
		if (cat.StartsWith("Human", StringComparison.OrdinalIgnoreCase))
		{
			return 14;
		}
		if (cat.StartsWith("System", StringComparison.OrdinalIgnoreCase))
		{
			return 25;
		}
		return 20;
	}

	private async Task ToggleActiveSelectionAsync()
	{
		if (_rbTreeMode.IsChecked == true)
		{
			PnpDeviceItem primarySelectedDevice = GetPrimarySelectedDevice();
			if (primarySelectedDevice == null)
			{
				_status.Text = "Hãy bấm chọn một thiết bị trong cây Device Manager trước.";
			}
			else
			{
				await ToggleSingleDeviceAsync(primarySelectedDevice);
			}
		}
		else
		{
			await ToggleSelectedRowsAsync();
		}
	}

	private async Task ToggleSingleDeviceAsync(PnpDeviceItem dev)
	{
		if (_busy || dev == null)
		{
			return;
		}
		if (string.IsNullOrWhiteSpace(dev.HardwareId))
		{
			ToolsWindow.ShowFluentAlert(this, "Không có Hardware ID", "Thiết bị ảo", "Thiết bị này không có mã Hardware ID vật lý để chặn.");
			return;
		}
		bool doBlock = !dev.IsBlocked;
		_busy = true;
		try
		{
			if (!doBlock)
			{
				await _unblock(dev);
			}
			else
			{
				await _block(dev);
			}
			dev.IsBlocked = doBlock;
			foreach (Row item in _rows.Where((Row x) => x.Device == dev || string.Equals(x.HardwareId, dev.HardwareId, StringComparison.OrdinalIgnoreCase)))
			{
				item.Device.IsBlocked = doBlock;
				item.Refresh();
			}
			ApplyFilter();
			_status.Text = (doBlock ? $"✓ Đã CHẶN cập nhật driver cho: {dev.Name} ({dev.HardwareId})" : ("✓ Đã MỞ KHÓA cập nhật driver cho: " + dev.Name));
		}
		catch (Exception ex)
		{
			ToolsWindow.ShowFluentAlert(this, "Không thể ghi chính sách chặn Driver", "Cần quyền Administrator", ex.Message);
		}
		finally
		{
			_busy = false;
		}
	}

	private async Task ToggleSelectedRowsAsync()
	{
		if (_busy)
		{
			return;
		}
		List<Row> list = SelectedRows();
		if (list.Count == 0)
		{
			_status.Text = "Hãy chọn ít nhất 1 thiết bị trong danh sách.";
			return;
		}
		bool doBlock = list.Any((Row row) => !row.IsBlocked);
		List<Row> targets = (doBlock ? list.Where((Row row) => !row.IsBlocked) : list.Where((Row row) => row.IsBlocked)).Where((Row row) => !string.IsNullOrWhiteSpace(row.HardwareId)).ToList();
		if (targets.Count == 0)
		{
			return;
		}
		_busy = true;
		try
		{
			foreach (Row r in targets)
			{
				if (doBlock)
				{
					await _block(r.Device);
				}
				else
				{
					await _unblock(r.Device);
				}
				r.Device.IsBlocked = doBlock;
				r.Refresh();
			}
			ApplyFilter();
			_status.Text = (doBlock ? $"✓ Đã CHẶN cập nhật driver cho {targets.Count} thiết bị." : $"✓ Đã MỞ KHÓA cập nhật driver cho {targets.Count} thiết bị.");
		}
		catch (Exception ex)
		{
			ToolsWindow.ShowFluentAlert(this, "Lỗi khi ghi chính sách", "Quyền Administrator", ex.Message);
		}
		finally
		{
			_busy = false;
		}
	}

	private void CopyActiveHardwareId()
	{
		PnpDeviceItem primarySelectedDevice = GetPrimarySelectedDevice();
		if (primarySelectedDevice == null || string.IsNullOrWhiteSpace(primarySelectedDevice.HardwareId))
		{
			_status.Text = "Hãy chọn một thiết bị để sao chép Hardware ID.";
			return;
		}
		try
		{
			Clipboard.SetText(primarySelectedDevice.HardwareId);
			_status.Text = "Đã sao chép Hardware ID: " + primarySelectedDevice.HardwareId;
		}
		catch
		{
		}
	}

	private void ShowActiveDeviceProperties()
	{
		PnpDeviceItem primarySelectedDevice = GetPrimarySelectedDevice();
		if (primarySelectedDevice == null)
		{
			_status.Text = "Hãy chọn một thiết bị để xem thuộc tính chi tiết.";
			return;
		}
		string value = ((primarySelectedDevice.AllHardwareIds != null && primarySelectedDevice.AllHardwareIds.Count > 0) ? string.Join("\n  • ", primarySelectedDevice.AllHardwareIds) : primarySelectedDevice.HardwareId);
		string bodyText = $"• Tên thiết bị: {primarySelectedDevice.Name}\n• Nhóm phần cứng: {primarySelectedDevice.DeviceManagerCategory}\n• Nhà sản xuất / Cung cấp: {(string.IsNullOrWhiteSpace(primarySelectedDevice.Manufacturer) ? "Không rõ" : primarySelectedDevice.Manufacturer)}\n• Phiên bản Driver hiện tại: {(string.IsNullOrWhiteSpace(primarySelectedDevice.DriverVersion) ? "Mặc định Windows" : primarySelectedDevice.DriverVersion)}\n• Ngày phát hành Driver: {(string.IsNullOrWhiteSpace(primarySelectedDevice.DriverDate) ? "—" : primarySelectedDevice.DriverDate)}\n• Trạng thái hoạt động PnP: {primarySelectedDevice.DeviceStatus}\n• Trạng thái khóa cập nhật: {(primarySelectedDevice.IsBlocked ? "ĐANG CHẶN CẬP NHẬT (DenyDeviceIDs = 1, Retroactive = 0)" : "Đang cho phép Windows Update cập nhật")}\n\nDanh sách mã định danh phần cứng (Hardware IDs):\n  • {value}";
		ToolsWindow.ShowFluentAlert(this, "Thuộc tính Thiết bị & Driver (Properties)", primarySelectedDevice.Name, bodyText, isWarning: false);
	}
}
