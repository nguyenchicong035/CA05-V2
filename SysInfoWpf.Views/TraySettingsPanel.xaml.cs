using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public partial class TraySettingsPanel : UserControl, IComponentConnector
{
	private sealed class IconCard
	{
		public CheckBox Chk;

		public ComboBox Kind;

		public ComboBox M1;

		public ComboBox M2;

		public ComboBox Bg;

		public Button Pick;

		public TrayIconKind LastKind;

		public System.Windows.Controls.Image Preview;

		public FrameworkElement Row;

		public TextBlock Num;
	}

	private sealed class DropLineAdorner : Adorner
	{
		private readonly bool _lower;

		private readonly System.Windows.Media.Brush _brush;

		public DropLineAdorner(UIElement el, bool lower, System.Windows.Media.Brush brush)
			: base(el)
		{
			_lower = lower;
			_brush = brush;
			IsHitTestVisible = false;
		}

		protected override void OnRender(DrawingContext dc)
		{
			Rect rect = new Rect(AdornedElement.RenderSize);
			double y = (_lower ? (rect.Bottom - 1.5) : (rect.Top + 1.5));
			dc.DrawLine(new System.Windows.Media.Pen(_brush, 3.0), new System.Windows.Point(rect.Left, y), new System.Windows.Point(rect.Right, y));
		}
	}

	private bool _init;

	private bool _built;

	private bool _dirty = true;

	private bool _hooked;

	private string _pinNote;

	private string _designNote;

	private readonly IconCard[] _cards = new IconCard[6];

	private bool _syncQueued;

	private static readonly float[] SampleHist = new float[30]
	{
		0.1f, 0.14f, 0.12f, 0.25f, 0.4f, 0.33f, 0.52f, 0.47f, 0.61f, 0.58f,
		0.72f, 0.66f, 0.8f, 0.74f, 0.62f, 0.68f, 0.55f, 0.6f, 0.78f, 0.86f,
		0.7f, 0.64f, 0.75f, 0.9f, 0.82f, 0.77f, 0.69f, 0.84f, 0.92f, 0.88f
	};

	private readonly List<(TrayMetric Metric, CheckBox Switch)> _quick = new List<(TrayMetric, CheckBox)>();

	private DockPanel _dropRow;

	private DropLineAdorner _dropAdorner;

	private bool _dropLower;

	private Window Host => Window.GetWindow(this);

	public TraySettingsPanel()
	{
		InitializeComponent();
		Loaded += (object s, RoutedEventArgs e) =>
		{
			if (!_hooked)
			{
				_hooked = true;
				LanguageManager.LanguageChanged += OnLanguageChanged;
				AppSettings.Changed += OnAppSettingsChanged;
			}
			if (_built)
			{
				_dirty = true;
			}
			EnsureBuilt();
		};
		Unloaded += (object s, RoutedEventArgs e) =>
		{
			if (_hooked)
			{
				_hooked = false;
				LanguageManager.LanguageChanged -= OnLanguageChanged;
				AppSettings.Changed -= OnAppSettingsChanged;
				ClearDropMarker();
			}
		};
	}

	private void EnsureBuilt()
	{
		if (_dirty && IsLoaded)
		{
			_dirty = false;
			_built = true;
			ApplyTrayTexts();
		}
	}

	private void OnLanguageChanged()
	{
		Post(() =>
		{
			_dirty = true;
			EnsureBuilt();
		});
	}

	private void Post(Action a)
	{
		try
		{
			Dispatcher.BeginInvoke(a);
		}
		catch (Exception ex)
		{
			Diag.Silent("TraySettingsPanel.Post", ex);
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

	private void ApplyTrayTexts()
	{
		TxtTrayTitle.Text = L("Khay hệ thống", "System tray");
		TxtTraySub.Text = L("Cách nhanh nhất: bật công tắc, chọn 1 Mẫu nhanh là xong. Các phần thu gọn bên dưới chỉ dành cho ai muốn tự chỉnh.", "Quickest way: turn the switch on and pick a Quick preset. The collapsed sections below are only for fine-tuning.");
		TxtGrpPresets.Text = L("Mẫu nhanh - bấm 1 lần là xong", "Quick presets - one click");
		TxtGrpQuick.Text = L("Hiện gì trên thanh tác vụ? - gạt để bật / tắt", "What to show on the taskbar? - flip to turn on / off");
		BtnTrayFactory.Content = L("↺  Khôi phục mặc định", "↺  Restore defaults");
		SetSwitchText(TxtTrayFactoryTitle, TxtTrayFactoryDesc, L("Khôi phục cài đặt gốc", "Restore factory settings"), L("Mặc định bật: Lịch âm + Pin và % pin + Tốc độ mạng ↑/↓; tắt các mục khác, đưa thứ tự / chữ / màu / vị trí về mặc định.", "Default enabled: Lunar calendar + Battery & % + Network speed ↑/↓; turns other items off and resets order / text / colour / position."));
		BuildQuickToggles();
		TxtGrpTaskbar.Text = L("Kiểu hiển thị pin", "Battery display style");
		TxtTrayBatDesc.Text = L("Pin + số % như Windows 11, nằm thẳng trên thanh tác vụ.", "Windows 11-style battery + %, right on the taskbar.");
		SetSwitchText(TxtNetWidgetTitle, TxtNetWidgetDesc, L("Tốc độ mạng ↑ / ↓", "Network speed ↑ / ↓"), L("2 dòng tải lên / tải xuống hiện thẳng trên thanh tác vụ, cập nhật mỗi giây.", "Upload / download shown on two lines on the taskbar, updated every second."));
		ChkNetWidget.IsChecked = AppSettings.NetWidgetEnabled;
		TxtTaskbarHint.Text = L("Pin + % và tốc độ mạng nằm chung MỘT khung, luôn dính sát nút ^ của khay hệ thống và căn giữa thanh tác vụ (tự theo khi khay co giãn / đổi DPI). Lăn chuột để đổi cỡ, chuột phải để mở menu.", "Battery + % and network speed share ONE block that always sits right next to the ^ tray button, vertically centred (it follows tray resizing / DPI changes). Wheel to resize, right-click for the menu.");
		TxtGrpBehavior.Text = L("Cách hoạt động", "Behaviour");
		TxtGrpAdvanced.Text = L("Nâng cao: ghim biểu tượng, xuất / nhập thiết kế", "Advanced: pin icons, export / import design");
		SetSwitchText(TxtTrayPinTitle, TxtTrayPinRowDesc, L("Đưa biểu tượng ra khỏi nút ^", "Move icons out of the ^ overflow"), L("Biểu tượng nằm trong nút ^ thì bấm nút bên cạnh để ghim ra thanh tác vụ (Windows 11).", "If icons are hidden in the ^ overflow, press the button to pin them to the taskbar (Windows 11)."));
		TxtTrayDesignTitle.Text = L("Thiết kế riêng", "Your own design");
		if (string.IsNullOrEmpty(_designNote))
		{
			TxtTrayDesignNote.Text = L("Kiểu \"Ảnh của bạn\": tải ảnh PNG / JPG / ICO làm nền biểu tượng. Xuất thiết kế ra tệp .qa98tray để dùng lại hoặc gửi cho máy khác.", "\"Your own image\" style: upload a PNG / JPG / ICO as the icon background. Export the design to a .qa98tray file to reuse it or share it.");
		}
		BtnTrayExport.Content = L("Xuất thiết kế...", "Export design...");
		BtnTrayImport.Content = L("Nhập thiết kế...", "Import design...");
		TxtTrayMasterTitle.Text = L("Hiện biểu tượng ở khay hệ thống", "Show tray icons");
		TxtTrayMasterTitle.ToolTip = L("Mặc định bật ngay khi mở CA05. Tắt để ẩn mọi biểu tượng số liệu.", "On by default when CA05 starts. Turn off to hide all metric icons.");
		BtnTrayPin.Content = L("Ghim ra thanh tác vụ", "Pin to taskbar");
		TxtGrpIcons.Text = L("Tùy chỉnh từng biểu tượng trên khay (6 ô)", "Customize each tray icon (6 slots)");
		TxtColOn.Text = L("Bật", "On");
		TxtColKind.Text = L("Kiểu", "Style");
		TxtColM1.Text = L("Thông số", "Value");
		TxtColM2.Text = L("Thông số 2", "Value 2");
		TxtColBg.Text = L("Nền / Ảnh", "Background / Image");
		TxtColShow.Text = L("Xem", "View");
		TxtGrpText.Text = L("Chữ & màu", "Text & colour");
		TxtTrayFontTitle.Text = L("Phông chữ", "Font");
		CboTrayFont.ToolTip = L("Tahoma sắc nét nhất ở cỡ rất nhỏ; Bahnschrift Condensed hẹp nên số cao hơn.", "Tahoma is the crispest at tiny sizes; Bahnschrift Condensed is narrow so digits are taller.");
		TxtTraySizeTitle.Text = L("Cỡ chữ trên biểu tượng", "Icon text size");
		TxtTrayBatTitle.Text = L("Pin", "Battery");
		CboTraySize.ToolTip = L("\"Lớn nhất\" = chữ lấp đầy ô biểu tượng.", "\"Maximum\" = digits fill the icon cell.");
		TxtTrayColorTitle.Text = L("Màu số", "Number color");
		CboTrayColor.ToolTip = L("Ngưỡng: tải CPU / GPU ≥ 60 % cam, ≥ 85 % đỏ · CPU ≥ 70 / 85 °C · GPU ≥ 75 / 87 °C · RAM ≥ 70 / 90 % · pin < 30 / 15 %. Download xanh ngọc, Upload cam.", "Thresholds: CPU / GPU load ≥ 60 % orange, ≥ 85 % red · CPU ≥ 70 / 85 °C · GPU ≥ 75 / 87 °C · RAM ≥ 70 / 90 % · battery < 30 / 15 %. Download cyan, upload orange.");
		TxtTraySpeedTitle.Text = L("Tốc độ mạng", "Network speed");
		CboTraySpeed.ToolTip = L("Mbps = megabit/giây, như nhà mạng công bố (100 Mbps ≈ 12,5 MB/s). Biểu tượng chỉ vẽ con số cho to; đơn vị đầy đủ xem ở tooltip.", "Mbps = megabits per second, as ISPs advertise (100 Mbps ≈ 12.5 MB/s). Icons draw just the number so it stays big; the full unit is in the tooltip.");
		TxtTrayRefreshTitle.Text = L("Cập nhật mỗi", "Refresh every");
		CboTrayRefresh.ToolTip = L("0,5 - 1 giây: tốc độ mạng gần như thời gian thực. Pin còn cập nhật ngay khi cắm / rút sạc.", "0.5 - 1 s: near real-time network speed. Battery also updates instantly on plug / unplug.");
		SetSwitchText(TxtMinTrayTitle, TxtMinTrayDesc, L("Bấm nút X: tắt phần mềm, chỉ giữ khay hệ thống (ít RAM nhất)", "Close button (X): exit the app, keep only the tray (lowest RAM)"), L("Bật (mặc định): bấm X đóng toàn bộ CA05, chỉ còn khay chạy trong tiến trình nhẹ; bấm vào khay để mở lại. Muốn thoát hẳn thì chuột phải biểu tượng → Thoát. Tắt: bấm X thoát hẳn, mất cả khay.", "On (default): X closes all of CA05 and only the tray keeps running in a light process; click the tray to reopen. To exit completely, right-click the icon → Exit. Off: X exits completely, tray included."));
		SetSwitchText(TxtTrayAutoPinTitle, TxtTrayAutoPinDesc, L("Luôn hiện biểu tượng trên thanh tác vụ (Windows 11)", "Always show icons on the taskbar (Windows 11)"), L("Biểu tượng nằm thẳng cạnh đồng hồ, không bị giấu trong nút ^.", "Icons sit right next to the clock instead of hiding in the ^ overflow."));
		SetSwitchText(TxtTrayUnitsTitle, TxtTrayUnitsDesc, L("Hiện ký hiệu đơn vị (°, %, G, W) khi biểu tượng đủ lớn", "Show unit symbols (°, %, G, W) when icons are big enough"), L("Biểu tượng 16 - 20 px luôn chỉ vẽ con số cho to. Mạng: Download màu xanh ngọc, Upload màu cam.", "16 - 20 px icons always draw just the number so it stays big. Network: download cyan, upload orange."));
		SetSwitchText(TxtTrayDockLeftTitle, TxtTrayDockLeftDesc, L("Khung khay luôn nằm bên trái (Windows 11)", "Always keep the tray strip on the left (Windows 11)"), L("Tắt (mặc định): khung nằm bên phải, sát khay; chỉ khi không đủ chỗ mới sang trái. Bật: luôn ở vùng trống bên trái nút Start (thanh tác vụ căn giữa).", "Off (default): the strip sits on the right, next to the tray, and moves left only when there is no room. On: always in the free space left of Start (centered taskbar)."));
		SetSwitchText(TxtTraySingleTitle, TxtTraySingleDesc, L("Bấm 1 lần vào biểu tượng để mở CA05", "Single-click an icon to open CA05"), L("Tắt: phải bấm đúp như mặc định của Windows.", "Off: double-click like the Windows default."));
		SetSwitchText(TxtTrayTooltipTitle, TxtTrayTooltipDesc, L("Rê chuột vào 1 biểu tượng thấy đủ mọi thông số", "Hover one icon to see every value"), L("Tắt: mỗi biểu tượng chỉ hiện thông số của chính nó.", "Off: each icon only shows its own values."));
		TxtTraySizeHint.Text = L("Windows cố định cỡ ô biểu tượng khay (16 px ở 100 %, 20 px ở 125 %, 24 px ở 150 %). Số to nhất: \"Ô màu + số to\" hoặc \"Luân phiên 2 số to\". \"Chữ 2 dòng\" chỉ nên dùng khi tỉ lệ hiển thị từ 150 %.", "Windows fixes the tray icon cell (16 px at 100 %, 20 px at 125 %, 24 px at 150 %). Biggest digits: \"Color tile\" or \"Alternate 2 big values\". Use \"Text, 2 lines\" only at 150 % display scale or more.");
		DateTime now = DateTime.Now;
		TextBlock txtMockTimeDark = TxtMockTimeDark;
		string text = (TxtMockTimeLight.Text = now.ToString("HH:mm", CultureInfo.InvariantCulture));
		txtMockTimeDark.Text = text;
		TextBlock txtMockDateDark = TxtMockDateDark;
		text = (TxtMockDateLight.Text = now.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
		txtMockDateDark.Text = text;
		LoadTrayGlobals();
		BuildTrayIconCards();
		BuildPresetButtons();
		RefreshPinNote();
		RenderTrayPreview();
	}

	private static void SetSwitchText(TextBlock title, TextBlock desc, string text, string description)
	{
		title.Text = text;
		desc.Text = description;
	}

	private void RefreshPinNote()
	{
		bool supported = TrayPin.Supported;
		BtnTrayPin.Visibility = ((!supported) ? Visibility.Collapsed : Visibility.Visible);
		BtnTrayPin.ToolTip = L("Đưa mọi biểu tượng của CA05 ra thẳng thanh tác vụ (không nằm trong nút ^).", "Move all CA05 icons out of the ^ overflow onto the taskbar.");
		TextBlock txtTrayPinDesc = TxtTrayPinDesc;
		string text;
		if (string.IsNullOrEmpty(_pinNote))
		{
			text = (supported ? L("Xem trước phóng to 2 lần với số mẫu. Biểu tượng vẫn nằm trong nút ^ thì bấm \"Ghim ra thanh tác vụ\".", "Preview at 2x zoom with sample values. If icons are still in the ^ overflow, press \"Pin to taskbar\".") : L("Xem trước phóng to 2 lần. Windows 10 không cho phần mềm tự ghim: kéo biểu tượng từ nút ^ thả ra thanh tác vụ (1 lần).", "Preview at 2x zoom. Windows 10 doesn't let apps pin icons: drag them from the ^ overflow onto the taskbar (once)."));
		}
		else
		{
			text = _pinNote;
		}
		txtTrayPinDesc.Text = text;
	}

	private void BtnTrayPin_Click(object sender, RoutedEventArgs e)
	{
		int num = SystemTrayService.PinNow();
		_pinNote = ((num > 0) ? L("Đã ghim " + num + " biểu tượng ra thanh tác vụ.", "Pinned " + num + ((num == 1) ? " icon" : " icons") + " to the taskbar.") : L("Mọi biểu tượng của CA05 đã được ghim (biểu tượng vừa bật sẽ được ghim sau vài giây).", "All CA05 icons are already pinned (newly enabled icons get pinned within seconds)."));
		RefreshPinNote();
	}

	private void LoadTrayGlobals()
	{
		bool init = _init;
		_init = true;
		try
		{
			ChkTrayMaster.IsChecked = AppSettings.TrayEnabled;
			ChkTrayUnits.IsChecked = AppSettings.TrayShowUnits;
			ChkTrayAutoPin.IsChecked = AppSettings.TrayAutoPin;
			ChkTraySingle.IsChecked = AppSettings.TraySingleClick;
			ChkTrayDockLeft.IsChecked = AppSettings.TrayDockLeft;
			ChkTrayTooltip.IsChecked = AppSettings.TrayTooltipAll;
			ChkMinTray.IsChecked = AppSettings.MinimizeToTray;
			Fill(CboTrayFont, AppSettings.TrayFont, (TrayFont.Tahoma, L("Tahoma (rõ nhất)", "Tahoma (clearest)")), (TrayFont.SegoeUi, L("Segoe UI", "Segoe UI")), (TrayFont.Bahnschrift, L("Bahnschrift (chữ hẹp)", "Bahnschrift (narrow)")), (TrayFont.Consolas, "Consolas"), (TrayFont.Arial, "Arial"));
			Fill(CboTraySize, AppSettings.TrayTextSize, (TrayTextSize.Normal, L("Thường", "Normal")), (TrayTextSize.Large, L("Lớn", "Large")), (TrayTextSize.Max, L("Rất lớn (mặc định)", "Maximum (default)")));
			Fill(CboTrayBattery, AppSettings.TrayBatteryStyle, (TrayBatteryStyle.Windows, L("Pin kiểu Windows + số % LÀ MỘT KHỐI, dính sát nút ^ (mặc định)", "Windows-style battery + % as ONE unit, docked next to the ^ button (default)")), (TrayBatteryStyle.Block, L("Khối màu số to (kiểu cũ)", "Colour block, big number (classic)")));
			string selected = ((AppSettings.TrayColorMode == TrayColorMode.Threshold) ? "T" : ("F:" + AppSettings.TrayFixedColor));
			Fill(CboTrayColor, selected, ("T", L("Tự đổi theo mức (xanh/cam/đỏ)", "By level (green/orange/red)")), ("F:" + TrayFixedColor.Auto, L("Trắng / Đen", "White / Black")), ("F:" + TrayFixedColor.Cyan, L("Xanh ngọc", "Cyan")), ("F:" + TrayFixedColor.Green, L("Xanh lá", "Green")), ("F:" + TrayFixedColor.Yellow, L("Vàng", "Yellow")), ("F:" + TrayFixedColor.Orange, L("Cam", "Orange")), ("F:" + TrayFixedColor.Pink, L("Hồng", "Pink")), ("F:" + TrayFixedColor.Blue, L("Xanh dương", "Blue")));
			Fill(CboTraySpeed, AppSettings.TraySpeedBits, (true, L("Mbps (mặc định)", "Mbps (default)")), (false, "MB/s"));
			Fill(CboTrayRefresh, AppSettings.TrayRefreshMs, (500, L("0,5 giây (thời gian thực)", "0.5 s (real time)")), (1000, L("1 giây (mặc định)", "1 s (default)")), (2000, L("2 giây", "2 s")), (3000, L("3 giây", "3 s")), (5000, L("5 giây (tiết kiệm pin)", "5 s (saves battery)")));
		}
		catch (Exception ex)
		{
			Diag.Silent("TraySettingsPanel.LoadTrayGlobals", ex);
		}
		finally
		{
			_init = init;
		}
	}

	private static void Fill<T>(ComboBox cbo, T selected, params (T Value, string Text)[] items)
	{
		cbo.Items.Clear();
		for (int i = 0; i < items.Length; i++)
		{
			(T, string) tuple = items[i];
			ComboBoxItem comboBoxItem = new ComboBoxItem
			{
				Content = tuple.Item2,
				Tag = tuple.Item1
			};
			cbo.Items.Add(comboBoxItem);
			if (object.Equals(tuple.Item1, selected))
			{
				cbo.SelectedItem = comboBoxItem;
			}
		}
		if (cbo.SelectedIndex < 0 && cbo.Items.Count > 0)
		{
			cbo.SelectedIndex = 0;
		}
	}

	private static bool TryTag<T>(ComboBox cbo, out T value)
	{
		if (cbo.SelectedItem is ComboBoxItem { Tag: var tag } && tag is T val)
		{
			value = val;
			return true;
		}
		value = default;
		return false;
	}

	private void TrayGlobalCombo_Changed(object sender, SelectionChangedEventArgs e)
	{
		SaveTrayGlobals();
	}

	private void TrayGlobal_Changed(object sender, RoutedEventArgs e)
	{
		SaveTrayGlobals();
	}

	private void ChkNetWidget_Click(object sender, RoutedEventArgs e)
	{
		AppSettings.NetWidgetEnabled = ChkNetWidget.IsChecked == true;
	}

	private void SaveTrayGlobals()
	{
		if (_init || !_built)
		{
			return;
		}
		try
		{
			AppSettings.TrayEnabled = ChkTrayMaster.IsChecked == true;
			AppSettings.TrayShowUnits = ChkTrayUnits.IsChecked == true;
			AppSettings.TrayAutoPin = ChkTrayAutoPin.IsChecked == true;
			AppSettings.TraySingleClick = ChkTraySingle.IsChecked == true;
			AppSettings.TrayDockLeft = ChkTrayDockLeft.IsChecked == true;
			AppSettings.TrayTooltipAll = ChkTrayTooltip.IsChecked == true;
			AppSettings.MinimizeToTray = ChkMinTray.IsChecked == true;
			if (TryTag<TrayFont>(CboTrayFont, out var value))
			{
				AppSettings.TrayFont = value;
			}
			if (TryTag<TrayTextSize>(CboTraySize, out var value2))
			{
				AppSettings.TrayTextSize = value2;
			}
			if (TryTag<TrayBatteryStyle>(CboTrayBattery, out var value3))
			{
				AppSettings.TrayBatteryStyle = value3;
			}
			if (TryTag<bool>(CboTraySpeed, out var value4))
			{
				AppSettings.TraySpeedBits = value4;
			}
			if (TryTag<int>(CboTrayRefresh, out var value5))
			{
				AppSettings.TrayRefreshMs = value5;
			}
			if (TryTag<string>(CboTrayColor, out var value6))
			{
				if (value6 == "T")
				{
					AppSettings.TrayColorMode = TrayColorMode.Threshold;
				}
				else
				{
					AppSettings.TrayFixedColor = AppSettings.ParseEnum(value6.Substring(2), TrayFixedColor.Auto);
					AppSettings.TrayColorMode = TrayColorMode.Fixed;
				}
			}
			if (AppSettings.TrayAutoPin)
			{
				Task.Run(() => TrayPin.PromoteOwnIcons(force: false));
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("TraySettingsPanel.SaveTrayGlobals", ex);
		}
		RenderTrayPreview();
	}

	private static Grid NewIconGrid()
	{
		return new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = new GridLength(30.0)
				},
				new ColumnDefinition
				{
					Width = new GridLength(56.0)
				},
				new ColumnDefinition
				{
					Width = new GridLength(1.35, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = new GridLength(1.3, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = new GridLength(1.3, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = new GridLength(0.95, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = new GridLength(44.0)
				}
			}
		};
	}

	private void BuildTrayIconCards()
	{
		bool init = _init;
		_init = true;
		try
		{
			PanelTrayIcons.Children.Clear();
			for (int i = 0; i < _cards.Length; i++)
			{
				int idx = i;
				TrayIconSlot trayIcon = AppSettings.GetTrayIcon(i);
				IconCard iconCard = new IconCard();
				Border border = new Border
				{
					Padding = new Thickness(0.0, 6.0, 0.0, 6.0)
				};
				if (i < _cards.Length - 1)
				{
					border.BorderThickness = new Thickness(0.0, 0.0, 0.0, 1.0);
					border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
				}
				Grid grid = NewIconGrid();
				iconCard.Num = new TextBlock
				{
					Text = (i + 1).ToString(CultureInfo.InvariantCulture),
					FontWeight = FontWeights.Bold,
					FontSize = 14.0,
					VerticalAlignment = VerticalAlignment.Center
				};
				iconCard.Num.SetResourceReference(TextBlock.ForegroundProperty, "AccentDarkBrush");
				iconCard.Chk = new CheckBox
				{
					Style = (Style)FindResource("Switch"),
					IsChecked = trayIcon.Enabled,
					HorizontalAlignment = HorizontalAlignment.Left
				};
				AutomationProperties.SetName(iconCard.Chk, L($"Bật ô {i + 1}", $"Enable slot {i + 1}"));
				iconCard.Kind = new ComboBox
				{
					Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
					VerticalAlignment = VerticalAlignment.Center,
					MaxDropDownHeight = 420.0
				};
				Fill(iconCard.Kind, trayIcon.Kind, TrayMetricReader.KindOrder.Select((TrayIconKind k) => (k: k, TrayMetricReader.KindLabel(k))).ToArray());
				iconCard.Kind.ToolTip = L("Ô màu / Luân phiên: số to nhất · Thanh mức, Vòng tròn: thêm mức % · Biểu đồ: 30 giây gần nhất (hợp tốc độ mạng) · Ảnh của bạn: tải ảnh nền riêng.", "Color tile / Alternate: biggest digits · Bar, Gauge: add a level meter · Graph: last 30 samples (great for network speed) · Your own image: upload a background.");
				iconCard.LastKind = trayIcon.Kind;
				iconCard.M1 = MetricCombo(trayIcon.Metric1);
				iconCard.M2 = MetricCombo((trayIcon.Metric2 == TrayMetric.None) ? TrayMetricReader.DefaultPartner(trayIcon.Metric1) : trayIcon.Metric2);
				iconCard.Bg = new ComboBox
				{
					Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
					VerticalAlignment = VerticalAlignment.Center
				};
				Fill(iconCard.Bg, trayIcon.Background, (TrayBackground.None, L("Trong suốt", "None")), (TrayBackground.Dark, L("Ô tối", "Dark tile")), (TrayBackground.Light, L("Ô sáng", "Light tile")));
				iconCard.Pick = new Button
				{
					Content = L("Chọn ảnh...", "Choose image..."),
					Padding = new Thickness(8.0, 3.0, 8.0, 3.0),
					Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
					VerticalAlignment = VerticalAlignment.Center,
					HorizontalAlignment = HorizontalAlignment.Stretch,
					ToolTip = L("PNG / JPG / BMP / GIF / ICO tối đa 8 MB; ảnh được cắt vuông ở giữa.", "PNG / JPG / BMP / GIF / ICO up to 8 MB; the image is center-cropped to a square.")
				};
				Border border2 = new Border
				{
					Width = 40.0,
					Height = 40.0,
					CornerRadius = new CornerRadius(6.0),
					HorizontalAlignment = HorizontalAlignment.Center,
					Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(31, 31, 31))
				};
				iconCard.Preview = new System.Windows.Controls.Image
				{
					Width = 32.0,
					Height = 32.0,
					Stretch = Stretch.Fill,
					SnapsToDevicePixels = true
				};
				RenderOptions.SetBitmapScalingMode(iconCard.Preview, BitmapScalingMode.NearestNeighbor);
				border2.Child = iconCard.Preview;
				Place(grid, iconCard.Num, 0, 0);
				Place(grid, iconCard.Chk, 0, 1);
				Place(grid, iconCard.Kind, 0, 2);
				Place(grid, iconCard.M1, 0, 3);
				Place(grid, iconCard.M2, 0, 4);
				Place(grid, iconCard.Bg, 0, 5);
				Place(grid, iconCard.Pick, 0, 5);
				Place(grid, border2, 0, 6);
				border.Child = grid;
				PanelTrayIcons.Children.Add(border);
				iconCard.Row = grid;
				iconCard.Chk.Click += (object s, RoutedEventArgs e) =>
				{
					SaveIcon(idx);
				};
				iconCard.Kind.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
				{
					KindChanged(idx);
				};
				iconCard.Pick.Click += (object s, RoutedEventArgs e) =>
				{
					PickImage(idx);
				};
				iconCard.M1.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
				{
					SaveIcon(idx);
				};
				iconCard.M2.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
				{
					SaveIcon(idx);
				};
				iconCard.Bg.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
				{
					SaveIcon(idx);
				};
				_cards[i] = iconCard;
				UpdateCardLayout(i, trayIcon);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("TraySettingsPanel.BuildTrayIconCards", ex);
		}
		finally
		{
			_init = init;
		}
	}

	private static ComboBox MetricCombo(TrayMetric selected)
	{
		ComboBox comboBox = new ComboBox
		{
			MaxDropDownHeight = 420.0,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		Fill(comboBox, selected, TrayMetricReader.MetricOrder.Select((TrayMetric m) => (m: m, TrayMetricReader.Label(m))).ToArray());
		return comboBox;
	}

	private static void Place(Grid g, UIElement e, int row, int col)
	{
		Grid.SetRow(e, row);
		Grid.SetColumn(e, col);
		g.Children.Add(e);
	}

	private void UpdateCardLayout(int i, TrayIconSlot slot)
	{
		IconCard iconCard = _cards[i];
		if (iconCard != null)
		{
			bool flag = slot.Kind == TrayIconKind.Battery;
			iconCard.M1.Visibility = (flag ? Visibility.Hidden : Visibility.Visible);
			iconCard.M2.Visibility = ((!slot.HasMetric2) ? Visibility.Hidden : Visibility.Visible);
			iconCard.Bg.Visibility = ((slot.Kind != TrayIconKind.Text1 && slot.Kind != TrayIconKind.Text2) ? Visibility.Collapsed : Visibility.Visible);
			iconCard.Pick.Visibility = ((slot.Kind != TrayIconKind.Custom) ? Visibility.Collapsed : Visibility.Visible);
			iconCard.Pick.Content = (string.IsNullOrEmpty(slot.CustomImage) ? L("Chọn ảnh...", "Choose image...") : L("Đổi ảnh...", "Change image..."));
			if (iconCard.Bg.Visibility != Visibility.Visible && iconCard.Pick.Visibility != Visibility.Visible)
			{
				iconCard.Bg.Visibility = Visibility.Hidden;
			}
			double num = (slot.Enabled ? 1.0 : 0.5);
			ComboBox kind = iconCard.Kind;
			ComboBox m = iconCard.M1;
			ComboBox m2 = iconCard.M2;
			ComboBox bg = iconCard.Bg;
			double num2 = (iconCard.Pick.Opacity = num);
			double num4 = (bg.Opacity = num2);
			double num6 = (m2.Opacity = num4);
			double opacity = (m.Opacity = num6);
			kind.Opacity = opacity;
			TextBlock num9 = iconCard.Num;
			object toolTip = (iconCard.Chk.ToolTip = "Icon " + (i + 1).ToString(CultureInfo.InvariantCulture) + ":  " + TrayMetricReader.Describe(slot) + (flag ? L("  (máy không có pin thì biểu tượng tự ẩn)", "  (hidden automatically on machines without a battery)") : ""));
			num9.ToolTip = toolTip;
		}
	}

	private TrayIconSlot ReadCard(int i)
	{
		IconCard iconCard = _cards[i];
		TrayIconSlot trayIcon = AppSettings.GetTrayIcon(i);
		trayIcon.Enabled = iconCard.Chk.IsChecked == true;
		if (TryTag<TrayIconKind>(iconCard.Kind, out var value))
		{
			trayIcon.Kind = value;
		}
		if (TryTag<TrayMetric>(iconCard.M1, out var value2))
		{
			trayIcon.Metric1 = value2;
		}
		if (TryTag<TrayMetric>(iconCard.M2, out var value3))
		{
			trayIcon.Metric2 = value3;
		}
		if (!trayIcon.HasMetric2)
		{
			trayIcon.Metric2 = TrayMetric.None;
		}
		else if (trayIcon.Metric2 == trayIcon.Metric1)
		{
			trayIcon.Metric2 = TrayMetricReader.DefaultPartner(trayIcon.Metric1);
		}
		if (TryTag<TrayBackground>(iconCard.Bg, out var value4))
		{
			trayIcon.Background = value4;
		}
		if (trayIcon.Kind == TrayIconKind.Battery)
		{
			trayIcon.Metric1 = TrayMetric.BatteryPercent;
		}
		return trayIcon;
	}

	private void SaveIcon(int i)
	{
		if (_init || _cards[i] == null)
		{
			return;
		}
		try
		{
			TrayIconSlot trayIconSlot = ReadCard(i);
			if (trayIconSlot.Enabled && !AppSettings.TrayEnabled)
			{
				AppSettings.TrayEnabled = true;
				bool init = _init;
				_init = true;
				ChkTrayMaster.IsChecked = true;
				_init = init;
			}
			AppSettings.SetTrayIcon(i, trayIconSlot);
			_cards[i].LastKind = trayIconSlot.Kind;
			UpdateCardLayout(i, trayIconSlot);
		}
		catch (Exception ex)
		{
			Diag.Silent("TraySettingsPanel.SaveIcon", ex);
		}
		RenderTrayPreview();
	}

	private void KindChanged(int i)
	{
		if (_init || _cards[i] == null)
		{
			return;
		}
		IconCard iconCard = _cards[i];
		if (TryTag<TrayIconKind>(iconCard.Kind, out var value) && value == TrayIconKind.Custom && string.IsNullOrEmpty(AppSettings.GetTrayIcon(i).CustomImage))
		{
			if (PickImage(i))
			{
				return;
			}
			bool init = _init;
			_init = true;
			foreach (ComboBoxItem item in (IEnumerable)iconCard.Kind.Items)
			{
				if (item.Tag is TrayIconKind trayIconKind && trayIconKind == iconCard.LastKind)
				{
					iconCard.Kind.SelectedItem = item;
					break;
				}
			}
			_init = init;
		}
		else
		{
			SaveIcon(i);
		}
	}

	private bool PickImage(int i)
	{
		try
		{
			OpenFileDialog openFileDialog = new OpenFileDialog
			{
				Title = L("Chọn ảnh cho biểu tượng ", "Choose an image for icon ") + (i + 1).ToString(CultureInfo.InvariantCulture),
				Filter = L("Ảnh", "Images") + " (*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.ico)|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.ico",
				CheckFileExists = true,
				Multiselect = false
			};
			if (openFileDialog.ShowDialog(Host) != true)
			{
				return false;
			}
			string text = TrayDesignStore.ImportImage(i, openFileDialog.FileName, out var error);
			if (text == null)
			{
				SetDesignNote("⚠ " + error);
				return false;
			}
			TrayIconSlot trayIconSlot = ReadCard(i);
			trayIconSlot.Kind = TrayIconKind.Custom;
			trayIconSlot.CustomImage = text;
			trayIconSlot.Enabled = true;
			if (!AppSettings.TrayEnabled)
			{
				AppSettings.TrayEnabled = true;
			}
			AppSettings.SetTrayIcon(i, trayIconSlot);
			TrayDesignStore.CleanupUnused();
			SetDesignNote(L("✔ Đã đặt ảnh cho biểu tượng ", "✔ Image set for icon ") + (i + 1).ToString(CultureInfo.InvariantCulture) + ".");
			BuildTrayIconCards();
			RenderTrayPreview();
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("TraySettingsPanel.PickImage", ex);
			return false;
		}
	}

	private void SetDesignNote(string text)
	{
		_designNote = text;
		TxtTrayDesignNote.Text = text;
	}

	private static string PresetShortName(TrayPreset p)
	{
		return p switch
		{
			TrayPreset.Network => L("Mạng realtime", "Live network"), 
			TrayPreset.Performance => L("Hiệu năng", "Performance"), 
			TrayPreset.Compact => L("Gọn - luân phiên", "Compact"), 
			TrayPreset.Gauges => L("Vòng tròn", "Gauges"), 
			TrayPreset.Full => L("Đầy đủ 6 biểu tượng", "All 6 icons"), 
			_ => L("Mặc định", "Default"), 
		};
	}

	private void BuildPresetButtons()
	{
		try
		{
			PanelPresets.Children.Clear();
			TrayPreset[] array = (TrayPreset[])Enum.GetValues(typeof(TrayPreset));
			foreach (TrayPreset trayPreset in array)
			{
				TrayPreset pp = trayPreset;
				StackPanel stackPanel = new StackPanel
				{
					Orientation = Orientation.Horizontal,
					HorizontalAlignment = HorizontalAlignment.Center
				};
				TrayIconSlot[] array2 = TrayIconSlot.Preset(trayPreset);
				foreach (TrayIconSlot trayIconSlot in array2)
				{
					if (trayIconSlot.Enabled)
					{
						using Bitmap bitmap = RenderSlot(trayIconSlot, light: false);
						System.Windows.Controls.Image image = new System.Windows.Controls.Image
						{
							Source = ToSource(bitmap),
							Width = (double)bitmap.Width * 1.5,
							Height = (double)bitmap.Height * 1.5,
							Margin = new Thickness(2.0, 0.0, 2.0, 0.0),
							Stretch = Stretch.Fill,
							SnapsToDevicePixels = true
						};
						RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
						stackPanel.Children.Add(image);
					}
				}
				Border element = new Border
				{
					Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(31, 31, 31)),
					CornerRadius = new CornerRadius(6.0),
					Padding = new Thickness(6.0, 5.0, 6.0, 5.0),
					Child = stackPanel
				};
				TextBlock element2 = new TextBlock
				{
					Text = PresetShortName(trayPreset),
					FontSize = 12.0,
					FontWeight = FontWeights.SemiBold,
					Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
					HorizontalAlignment = HorizontalAlignment.Center
				};
				StackPanel stackPanel2 = new StackPanel();
				stackPanel2.Children.Add(element);
				stackPanel2.Children.Add(element2);
				Button button = new Button
				{
					Content = stackPanel2,
					Padding = new Thickness(8.0, 8.0, 8.0, 6.0),
					Margin = new Thickness(0.0, 0.0, 8.0, 8.0),
					MinWidth = 120.0,
					ToolTip = TrayMetricReader.PresetLabel(trayPreset),
					Cursor = Cursors.Hand
				};
				button.Click += (object s, RoutedEventArgs e) =>
				{
					AppSettings.ApplyTrayPreset(pp);
					TrayDesignStore.CleanupUnused();
					SetDesignNote(L("✔ Đã áp mẫu \"", "✔ Applied preset \"") + PresetShortName(pp) + "\".");
					bool init = _init;
					_init = true;
					ChkTrayMaster.IsChecked = true;
					_init = init;
					BuildTrayIconCards();
					RenderTrayPreview();
				};
				PanelPresets.Children.Add(button);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("TraySettingsPanel.BuildPresets", ex);
		}
	}

	private void BtnTrayExport_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			SaveFileDialog saveFileDialog = new SaveFileDialog
			{
				Title = L("Xuất thiết kế khay hệ thống", "Export tray design"),
				Filter = L("Thiết kế khay CA05", "CA05 tray design") + " (*.qa98tray)|*.qa98tray",
				FileName = "CA05_KhayHeThong_" + DateTime.Now.ToString("yyyyMMdd_HHmm", CultureInfo.InvariantCulture) + ".qa98tray",
				AddExtension = true,
				DefaultExt = ".qa98tray"
			};
			if (saveFileDialog.ShowDialog(Host) == true)
			{
				SetDesignNote(TrayDesignStore.Export(saveFileDialog.FileName, out var error) ? (L("✔ Đã xuất: ", "✔ Exported: ") + Path.GetFileName(saveFileDialog.FileName)) : (L("⚠ Không xuất được: ", "⚠ Export failed: ") + error));
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("TraySettingsPanel.Export", ex);
		}
	}

	private void BtnTrayImport_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			OpenFileDialog openFileDialog = new OpenFileDialog
			{
				Title = L("Nhập thiết kế khay hệ thống", "Import tray design"),
				Filter = L("Thiết kế khay CA05", "CA05 tray design") + " (*.qa98tray)|*.qa98tray",
				CheckFileExists = true
			};
			if (openFileDialog.ShowDialog(Host) == true)
			{
				if (TrayDesignStore.Import(openFileDialog.FileName, out var error))
				{
					AppSettings.EnsureStartupTrayIcons(forceOn: true);
					SetDesignNote(L("✔ Đã nhập: ", "✔ Imported: ") + Path.GetFileName(openFileDialog.FileName));
					LoadTrayGlobals();
					BuildTrayIconCards();
					RenderTrayPreview();
				}
				else
				{
					SetDesignNote(L("⚠ Không nhập được: ", "⚠ Import failed: ") + error);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("TraySettingsPanel.Import", ex);
		}
	}

	private void OnAppSettingsChanged()
	{
		if (!_syncQueued)
		{
			_syncQueued = true;
			Post(() =>
			{
				_syncQueued = false;
				SyncTrayFromSettings();
			});
		}
	}

	private void SyncTrayFromSettings()
	{
		if (!IsLoaded || !_built)
		{
			return;
		}
		bool init = _init;
		_init = true;
		try
		{
			if (ChkTrayMaster.IsChecked == true != AppSettings.TrayEnabled)
			{
				ChkTrayMaster.IsChecked = AppSettings.TrayEnabled;
			}
			if (ChkMinTray.IsChecked == true != AppSettings.MinimizeToTray)
			{
				ChkMinTray.IsChecked = AppSettings.MinimizeToTray;
			}
			if (ChkNetWidget.IsChecked == true != AppSettings.NetWidgetEnabled)
			{
				ChkNetWidget.IsChecked = AppSettings.NetWidgetEnabled;
			}
			RefreshQuickToggles();
			if (GlobalsDiffer())
			{
				LoadTrayGlobals();
			}
			bool flag = false;
			for (int i = 0; i < _cards.Length; i++)
			{
				if (flag)
				{
					break;
				}
				if (_cards[i] != null && !SameCard(ReadCard(i), AppSettings.GetTrayIcon(i)))
				{
					flag = true;
				}
			}
			if (flag)
			{
				BuildTrayIconCards();
			}
			else
			{
				for (int j = 0; j < _cards.Length; j++)
				{
					if (_cards[j] != null)
					{
						UpdateCardLayout(j, AppSettings.GetTrayIcon(j));
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("TraySettingsPanel.SyncTray", ex);
		}
		finally
		{
			_init = init;
		}
		RenderTrayPreview();
	}

	private bool GlobalsDiffer()
	{
		if (!TryTag<bool>(CboTraySpeed, out var value) || value != AppSettings.TraySpeedBits)
		{
			return true;
		}
		if (!TryTag<int>(CboTrayRefresh, out var value2) || value2 != AppSettings.TrayRefreshMs)
		{
			return true;
		}
		if (!TryTag<TrayTextSize>(CboTraySize, out var value3) || value3 != AppSettings.TrayTextSize)
		{
			return true;
		}
		if (!TryTag<TrayBatteryStyle>(CboTrayBattery, out var value4) || value4 != AppSettings.TrayBatteryStyle)
		{
			return true;
		}
		if (!TryTag<TrayFont>(CboTrayFont, out var value5) || value5 != AppSettings.TrayFont)
		{
			return true;
		}
		return false;
	}

	private static bool SameCard(TrayIconSlot a, TrayIconSlot b)
	{
		if (a == null || b == null)
		{
			return false;
		}
		if (a.Enabled != b.Enabled || a.Kind != b.Kind || a.Metric1 != b.Metric1)
		{
			return false;
		}
		if (a.HasMetric2 && a.Metric2 != b.Metric2)
		{
			return false;
		}
		if ((a.Kind == TrayIconKind.Text1 || a.Kind == TrayIconKind.Text2) && a.Background != b.Background)
		{
			return false;
		}
		return string.Equals(a.CustomImage ?? "", b.CustomImage ?? "", StringComparison.Ordinal);
	}

	private void RenderTrayPreview()
	{
		try
		{
			PreviewDark.Children.Clear();
			PreviewLight.Children.Clear();
			bool trayEnabled = AppSettings.TrayEnabled;
			if (trayEnabled && AppSettings.IsTrayItemShown(TrayMetric.LunarDate))
			{
				PreviewDark.Children.Add(LunarPreview(light: false));
				PreviewLight.Children.Add(LunarPreview(light: true));
			}
			if (trayEnabled && AppSettings.IsTrayItemShown(TrayMetric.NetTotal))
			{
				PreviewDark.Children.Add(NetPreview(light: false));
				PreviewLight.Children.Add(NetPreview(light: true));
			}
			for (int i = 0; i < _cards.Length; i++)
			{
				TrayIconSlot trayIcon = AppSettings.GetTrayIcon(i);
				if (_cards[i] != null)
				{
					using (Bitmap bmp = RenderSlot(trayIcon, light: false))
					{
						_cards[i].Preview.Source = ToSource(bmp);
					}
					_cards[i].Preview.Opacity = (trayIcon.Enabled ? 1.0 : 0.45);
				}
				if (trayEnabled && trayIcon.Enabled)
				{
					using (Bitmap bmp2 = RenderSlot(trayIcon, light: false))
					{
						PreviewDark.Children.Add(PreviewImage(bmp2));
					}
					using Bitmap bmp3 = RenderSlot(trayIcon, light: true);
					PreviewLight.Children.Add(PreviewImage(bmp3));
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("TraySettingsPanel.TrayPreview", ex);
		}
	}

	private static FrameworkElement NetPreview(bool light)
	{
		bool traySpeedBits = AppSettings.TraySpeedBits;
		SolidColorBrush foreground = new SolidColorBrush(light ? System.Windows.Media.Color.FromRgb(27, 27, 27) : System.Windows.Media.Color.FromRgb(242, 242, 242));
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		CultureInfo culture = LanguageManager.Culture;
		stackPanel.Children.Add(new TextBlock
		{
			Text = "↑ " + (traySpeedBits ? (5.4.ToString("0.0", culture) + " Mb/s") : (0.7.ToString("0.0", culture) + " MB/s")),
			FontSize = 10.0,
			Foreground = foreground,
			HorizontalAlignment = HorizontalAlignment.Right
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = "↓ " + (traySpeedBits ? "96 Mb/s" : "12 MB/s"),
			FontSize = 10.0,
			Foreground = foreground,
			HorizontalAlignment = HorizontalAlignment.Right
		});
		return stackPanel;
	}

	private FrameworkElement LunarPreview(bool light)
	{
		LunarDate l = VietLunarCalendar.ToLunar(DateTime.Today);
		bool flag = VietLunarCalendar.IsNewOrFullMoonDay(l) || VietLunarCalendar.Holidays(DateTime.Today, l).Count > 0;
		TrayMetricBadge trayMetricBadge = new TrayMetricBadge(L("Âm lịch", "Lunar"), "30/12")
		{
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			Cursor = Cursors.Hand
		};
		(string, string) tuple = VietLunarCalendar.TrayLines(l, AppSettings.TrayLunarFormat, LanguageManager.IsEnglish);
		trayMetricBadge.SetLines(tuple.Item1, tuple.Item2, flag ? 1 : (-1), light, AppSettings.NetWidgetSize);
		trayMetricBadge.ToolTip = VietLunarCalendar.Describe(DateTime.Today, LanguageManager.IsEnglish);
		trayMetricBadge.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			LunarCalendarWindow.ShowFor(Host);
		};
		return trayMetricBadge;
	}

	private static Bitmap RenderSlot(TrayIconSlot s, bool light)
	{
		if (s.Kind == TrayIconKind.Battery)
		{
			return TrayIconRenderer.DrawBattery(76, charging: true, light, TrayIconRenderer.BatteryLevelColor(76, charging: true, WindowsBatteryLevels.Defaults));
		}
		TrayMetricValue v = Sample(s.Metric1);
		TrayMetricValue v2 = (s.HasMetric2 ? Sample(s.Metric2) : null);
		return TrayIconRenderer.Face(s, v, v2, (s.Kind == TrayIconKind.Graph) ? SampleHist : null, light, 0L).Draw();
	}

	private static TrayMetricValue Sample(TrayMetric m)
	{
		bool u = AppSettings.TrayShowUnits;
		bool traySpeedBits = AppSettings.TraySpeedBits;
		return m switch
		{
			TrayMetric.CpuLoad => V("37" + U("%"), 0, 37.0, 0.37f), 
			TrayMetric.CpuTemp => V("72" + U("°"), 1, 72.0, 0.6f), 
			TrayMetric.CpuClock => V("3.4" + U("G"), -1, 3.4, 0.68f), 
			TrayMetric.CpuPower => V("28" + U("W"), 0, 28.0, 0.5f), 
			TrayMetric.GpuLoad => V("21" + U("%"), 0, 21.0, 0.21f), 
			TrayMetric.NpuLoad => V("12" + U("%"), 0, 12.0, 0.12f), 
			TrayMetric.GpuTemp => V("88" + U("°"), 2, 88.0, 0.83f), 
			TrayMetric.DiskTemp => V("41" + U("°"), 0, 41.0, 0.16f), 
			TrayMetric.RamUsage => V("64" + U("%"), 0, 64.0, 0.64f), 
			TrayMetric.RamUsedGb => V("9.8" + U("G"), 0, 9.8, 0.61f), 
			TrayMetric.RamFree => V("5.8" + U("G"), 0, 5.8, 0.36f), 
			TrayMetric.NetDown => V(traySpeedBits ? "96" : "12", -1, traySpeedBits ? 96 : 12, 0.88f, TrayMetricReader.Arrow("↓")), 
			TrayMetric.NetUp => V(traySpeedBits ? "5.4" : "0.7", -1, traySpeedBits ? 5.4 : 0.7, 0.3f, TrayMetricReader.Arrow("↑")), 
			TrayMetric.NetTotal => V(traySpeedBits ? "101" : "13", -1, traySpeedBits ? 101 : 13, 0.9f, TrayMetricReader.Arrow("⇅")), 
			TrayMetric.DiskRead => V("12", -1, 12.0, 0.5f, TrayMetricReader.Arrow("R")), 
			TrayMetric.DiskWrite => V("3.4", -1, 3.4, 0.2f, TrayMetricReader.Arrow("W")), 
			TrayMetric.BatteryPercent => V("26" + U("%"), 1, 26.0, 0.26f), 
			TrayMetric.BatteryPower => V("14" + U("W"), 0, 14.0, 0.5f), 
			TrayMetric.BatteryTime => V("2:35", 0, 155.0, 0.5f), 
			TrayMetric.FanRpm => V("2.4" + U("k"), -1, 2400.0, 0.6f), 
			TrayMetric.Clock => V(DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture), -1, double.NaN, -1f), 
			_ => V("--", -1, double.NaN, -1f), 
		};
		string U(string x)
		{
			if (!u)
			{
				return "";
			}
			return x;
		}
		TrayMetricValue V(string shortText, int level, double raw, float frac, string prefix = "")
		{
			return new TrayMetricValue
			{
				Short = shortText,
				Level = level,
				Raw = raw,
				Frac = frac,
				Metric = m,
				Prefix = prefix
			};
		}
	}

	private static BitmapImage ToSource(Bitmap bmp)
	{
		BitmapImage bitmapImage = new BitmapImage();
		using (MemoryStream memoryStream = new MemoryStream())
		{
			bmp.Save(memoryStream, ImageFormat.Png);
			memoryStream.Position = 0L;
			bitmapImage.BeginInit();
			bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
			bitmapImage.StreamSource = memoryStream;
			bitmapImage.EndInit();
		}
		bitmapImage.Freeze();
		return bitmapImage;
	}

	private static System.Windows.Controls.Image PreviewImage(Bitmap bmp)
	{
		System.Windows.Controls.Image image = new System.Windows.Controls.Image
		{
			Source = ToSource(bmp),
			Width = bmp.Width * 2,
			Height = bmp.Height * 2,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			Stretch = Stretch.Fill,
			SnapsToDevicePixels = true,
			VerticalAlignment = VerticalAlignment.Center
		};
		RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
		return image;
	}

	private void BuildQuickToggles()
	{
		_quick.Clear();
		QuickToggles.Children.Clear();
		(TrayMetric, string, string, string, string, string)[] source = new (TrayMetric, string, string, string, string, string)[9]
		{
			(TrayMetric.BatteryPercent, "bat", "Pin và % pin", "Battery and %", "Biểu tượng pin như Windows 11 kèm số %. Máy bàn không có pin thì tự ẩn.", "Windows 11-style battery with %. Hidden on desktops without a battery."),
			(TrayMetric.DiskTemp, "disk", "Nhiệt độ ổ cứng", "Drive temperature", "Ổ nóng nhất trong máy (°C), đọc từ S.M.A.R.T của ổ.", "Hottest drive in the PC (°C), read from the drive's S.M.A.R.T."),
			(TrayMetric.NetTotal, "net", "Tốc độ mạng ↑ / ↓", "Network speed ↑ / ↓", "2 dòng tải lên / tải xuống ngay trên thanh tác vụ.", "Upload / download on two lines right on the taskbar."),
			(TrayMetric.CpuTemp, "temp", "Nhiệt độ CPU", "CPU temperature", "Độ nóng của chip xử lý (°C).", "Processor temperature (°C)."),
			(TrayMetric.CpuLoad, "cpu", "CPU đang dùng (%)", "CPU usage (%)", "Chip xử lý đang làm việc bao nhiêu phần trăm.", "How busy the processor is."),
			(TrayMetric.RamUsage, "ram", "RAM đang dùng (%)", "RAM usage (%)", "Bộ nhớ RAM đã dùng bao nhiêu phần trăm.", "How much memory is in use."),
			(TrayMetric.GpuTemp, "gpu", "Nhiệt độ card đồ họa", "Graphics card temperature", "Độ nóng của GPU (°C).", "GPU temperature (°C)."),
			(TrayMetric.LunarDate, "moon", "Lịch âm", "Lunar calendar", "Ngày âm lịch Việt Nam (VD 26 hoặc 26/9). Bấm vào ô để xem lịch tháng, Can Chi, tiết khí, ngày lễ.", "Vietnamese lunar date (e.g. 26 or 26/9). Click the cell for the month calendar, stem-branch names, solar terms and holidays."),
			(TrayMetric.Weather, "sun", "Thời tiết và chất lượng không khí", "Weather and air quality", "Nhiệt độ (°C) và chỉ số AQI nơi bạn ở, cùng nguồn với thẻ thời tiết của Lịch âm. Bấm vào ô để xem chi tiết.", "Temperature (°C) and AQI where you are, from the same source as the lunar calendar's weather card. Click the cell for details.")
		};
		List<string> order = (from i in TrayDockLayout.Parse(AppSettings.TrayDock)
			select i.Key).ToList();
		source = source.OrderBy(((TrayMetric m, string iconKey, string vi, string en, string dvi, string den) x) =>
		{
			int num2 = order.IndexOf(x.m.ToString());
			return (num2 >= 0) ? num2 : 999;
		}).ToArray();
		TextBlock textBlock = new TextBlock
		{
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0),
			Text = L("Thứ tự trên thanh tác vụ: hàng TRÊN CÙNG nằm ngoài cùng BÊN PHẢI (sát nút ^). Giữ ⋮⋮ rồi kéo lên / xuống để đổi chỗ.", "Taskbar order: the TOP row sits at the far RIGHT (next to ^). Hold ⋮⋮ and drag up / down to reorder.")
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		QuickToggles.Children.Add(textBlock);
		Style style = TryFindResource("Switch") as Style;
		Style style2 = TryFindResource("RowIcon") as Style;
		for (int num = 0; num < source.Length; num++)
		{
			(TrayMetric, string, string, string, string, string) tuple = source[num];
			CheckBox chk = new CheckBox
			{
				Margin = new Thickness(16.0, 0.0, 0.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center,
				IsChecked = AppSettings.IsTrayItemShown(tuple.Item1)
			};
			AutomationProperties.SetName(chk, L(tuple.Item3, tuple.Item4));
			if (style != null)
			{
				chk.Style = style;
			}
			var (metric, _, _, _, _, _) = tuple;
			chk.Click += (object s, RoutedEventArgs e) =>
			{
				bool valueOrDefault = chk.IsChecked == true;
				if (!AppSettings.SetTrayItemShown(metric, valueOrDefault))
				{
					chk.IsChecked = false;
					AppDialog.Show(Host, L("Đã dùng đủ 6 biểu tượng trên khay. Hãy tắt bớt 1 mục rồi bật lại mục này.", "All 6 tray icons are in use. Turn one item off, then turn this one on."), AppTelemetryService.DefaultAppName, MessageBoxButton.OK, MessageBoxImage.Asterisk);
				}
			};
			Border element = new Border
			{
				Style = style2,
				Child = new System.Windows.Controls.Image
				{
					Width = 20.0,
					Height = 20.0,
					Source = Icons.Get(tuple.Item2)
				}
			};
			TextBlock textBlock2 = new TextBlock
			{
				FontSize = 13.8,
				FontWeight = FontWeights.SemiBold,
				Text = L(tuple.Item3, tuple.Item4)
			};
			textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
			TextBlock textBlock3 = new TextBlock
			{
				FontSize = 12.0,
				TextWrapping = TextWrapping.Wrap,
				Text = L(tuple.Item5, tuple.Item6),
				Margin = new Thickness(0.0, 1.5, 0.0, 0.0)
			};
			textBlock3.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			string popIconKey = tuple.Item2;
			string popTitle = L(tuple.Item3, tuple.Item4);
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				VerticalAlignment = VerticalAlignment.Center
			};
			stackPanel.Children.Add(new System.Windows.Controls.Image
			{
				Width = 14.0,
				Height = 14.0,
				Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
				Source = Icons.Get("gear"),
				VerticalAlignment = VerticalAlignment.Center
			});
			stackPanel.Children.Add(new TextBlock
			{
				Text = L("Tùy chỉnh", "Customize"),
				VerticalAlignment = VerticalAlignment.Center
			});
			Button button = new Button
			{
				Content = stackPanel,
				Padding = new Thickness(11.0, 5.0, 11.0, 5.0),
				Margin = new Thickness(12.0, 0.0, 0.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center,
				ToolTip = L("Kích cỡ, kiểu hiển thị, vị trí...", "Size, style, position...")
			};
			button.Click += (object s, RoutedEventArgs e) =>
			{
				TrayItemPopup.Open(Host, metric, popIconKey, popTitle);
			};
			AutomationProperties.SetName(button, L("Tùy chỉnh: " + popTitle, "Customize: " + popTitle));
			bool flag = AppSettings.IsDockMetric(metric) && metric != TrayMetric.LunarDate;
			if (flag)
			{
				button.Visibility = Visibility.Collapsed;
			}
			TextBlock textBlock4 = new TextBlock
			{
				Text = "⋮⋮",
				FontSize = 16.0,
				FontWeight = FontWeights.Bold,
				Width = 22.0,
				Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center,
				TextAlignment = TextAlignment.Center,
				Cursor = Cursors.SizeNS,
				Background = System.Windows.Media.Brushes.Transparent,
				ToolTip = L("Giữ chuột và kéo lên / xuống để đổi thứ tự trên thanh tác vụ", "Hold and drag up / down to reorder on the taskbar")
			};
			textBlock4.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			DockPanel row = new DockPanel
			{
				Margin = new Thickness(0.0, 4.0, 0.0, 4.0),
				Background = System.Windows.Media.Brushes.Transparent,
				AllowDrop = true,
				Tag = metric
			};
			DockPanel.SetDock(chk, Dock.Right);
			DockPanel.SetDock(button, Dock.Right);
			DockPanel.SetDock(textBlock4, Dock.Left);
			DockPanel.SetDock(element, Dock.Left);
			row.Children.Add(chk);
			row.Children.Add(button);
			row.Children.Add(textBlock4);
			row.Children.Add(element);
			StackPanel stackPanel2 = new StackPanel
			{
				VerticalAlignment = VerticalAlignment.Center,
				Children = 
				{
					(UIElement)textBlock2,
					(UIElement)textBlock3
				},
				Cursor = (flag ? Cursors.Arrow : Cursors.Hand),
				Background = System.Windows.Media.Brushes.Transparent,
				Margin = new Thickness(0.0, 4.0, 0.0, 4.0)
			};
			if (!flag)
			{
				stackPanel2.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
				{
					TrayItemPopup.Open(Host, metric, popIconKey, popTitle);
				};
			}
			row.Children.Add(stackPanel2);
			textBlock4.MouseMove += (object s, MouseEventArgs e) =>
			{
				if (e.LeftButton != MouseButtonState.Pressed)
				{
					return;
				}
				row.Opacity = 0.5;
				try
				{
					DragDrop.DoDragDrop(row, new DataObject("CA05TrayRow", metric.ToString()), DragDropEffects.Move);
				}
				finally
				{
					row.Opacity = 1.0;
				}
			};
			row.DragOver += (object s, DragEventArgs e) =>
			{
				e.Effects = (e.Data.GetDataPresent("CA05TrayRow") ? DragDropEffects.Move : DragDropEffects.None);
				bool lower = e.GetPosition(row).Y > row.ActualHeight / 2.0;
				ShowDropMarker(row, lower);
				e.Handled = true;
			};
			row.DragLeave += (object s, DragEventArgs e) =>
			{
				ClearDropMarker();
			};
			row.Drop += (object s, DragEventArgs e) =>
			{
				ClearDropMarker();
				if (e.Data.GetData("CA05TrayRow") is string value && Enum.TryParse<TrayMetric>(value, out var dragged))
				{
					List<DockPanel> list = QuickToggles.Children.OfType<DockPanel>().ToList();
					int num2 = list.FindIndex((DockPanel r) => r.Tag is TrayMetric trayMetric && trayMetric == dragged);
					int num3 = list.IndexOf(row) + ((e.GetPosition(row).Y > row.ActualHeight / 2.0) ? 1 : 0);
					if (num2 >= 0)
					{
						if (num3 > num2)
						{
							num3--;
						}
						if (num3 != num2)
						{
							AppSettings.MoveTrayItem(dragged, num3);
							BuildQuickToggles();
							e.Handled = true;
						}
					}
				}
			};
			QuickToggles.Children.Add(row);
			_quick.Add((tuple.Item1, chk));
		}
	}

	private void ShowDropMarker(DockPanel row, bool lower)
	{
		if (_dropRow != row || _dropLower != lower || _dropAdorner == null)
		{
			ClearDropMarker();
			AdornerLayer adornerLayer = AdornerLayer.GetAdornerLayer(row);
			if (adornerLayer != null)
			{
				_dropRow = row;
				_dropLower = lower;
				System.Windows.Media.Brush brush = (TryFindResource("AccentBrush") as System.Windows.Media.Brush) ?? System.Windows.Media.Brushes.DodgerBlue;
				adornerLayer.Add(_dropAdorner = new DropLineAdorner(row, lower, brush));
			}
		}
	}

	private void ClearDropMarker()
	{
		if (_dropRow != null && _dropAdorner != null)
		{
			AdornerLayer.GetAdornerLayer(_dropRow)?.Remove(_dropAdorner);
		}
		_dropAdorner = null;
		_dropRow = null;
	}

	private void RefreshQuickToggles()
	{
		List<string> first = (from i in TrayDockLayout.Parse(AppSettings.TrayDock)
			select i.Key into k
			where _quick.Any(((TrayMetric Metric, CheckBox Switch) q) => q.Metric.ToString() == k)
			select k).ToList();
		List<string> second = _quick.Select(((TrayMetric Metric, CheckBox Switch) q) => q.Metric.ToString()).ToList();
		if (!first.SequenceEqual(second))
		{
			BuildQuickToggles();
			return;
		}
		foreach (var item in _quick)
		{
			bool flag = AppSettings.IsTrayItemShown(item.Metric);
			if (item.Switch.IsChecked == true != flag)
			{
				item.Switch.IsChecked = flag;
			}
		}
	}

	private void BtnTrayFactory_Click(object sender, RoutedEventArgs e)
	{
		if (AppDialog.Show(Host, L("Khôi phục cài đặt mặc định của khay hệ thống?\n\nSẽ bật Pin và % pin + Tốc độ mạng ↑/↓ + Lịch âm (phải → trái); tắt các mục khác.", "Restore tray factory settings?\n\nBattery % + Network speed ↑/↓ + Lunar calendar (right → left) will be enabled; other items will be turned off."), AppTelemetryService.DefaultAppName, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
		{
			AppSettings.ResetTrayToFactory();
		}
	}
}
