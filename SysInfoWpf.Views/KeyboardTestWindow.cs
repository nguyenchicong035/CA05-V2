using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public sealed class KeyboardTestWindow : Window
{
	private sealed class KeySlot
	{
		public string Code;

		public string Label;

		public string SubLabel;

		public bool IsFnInfo;

		public bool IsNumpad;

		public Border Face;

		public TextBlock MainText;

		public TextBlock SubText;
	}

	private static readonly PropertyInfo PropIsExtendedKey = typeof(KeyEventArgs).GetProperty("IsExtendedKey", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

	private static readonly HashSet<string> SystemKeyCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "LWin", "RWin", "PrintScreen", "Apps" };

	private readonly Dictionary<string, KeySlot> _slots = new Dictionary<string, KeySlot>(StringComparer.OrdinalIgnoreCase);

	private readonly HashSet<string> _seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private readonly HashSet<string> _held = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private readonly HashSet<string> _excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private readonly Queue<string> _recent = new Queue<string>();

	private readonly TextBlock _countBig;

	private readonly TextBlock _countSub;

	private readonly ProgressBar _progressBar;

	private readonly TextBlock _lastKeyBadge;

	private readonly TextBlock _rolloverText;

	private readonly TextBlock _recentTrailText;

	private readonly TextBlock _missingKeysText;

	private readonly Button _btnFullscreen;

	private readonly Ellipse _ledNum;

	private readonly Ellipse _ledCaps;

	private readonly Ellipse _ledScroll;

	private readonly DispatcherTimer _ledTimer;

	private bool _isFullscreen;

	private WindowStyle _savedStyle;

	private WindowState _savedState;

	private ResizeMode _savedResize;

	private int _maxRollover;

	private const string KeyIdleBg = "SurfaceBrush";

	private const string KeyIdleBorder = "LineStrongBrush";

	private const string KeyIdleFg = "TextBrush";

	private const string KeySubFg = "TextMutedBrush";

	private static readonly Brush KeyDownBg = Freeze(new SolidColorBrush(Color.FromRgb(2, 132, 199)));

	private static readonly Brush KeyDownBorder = Freeze(new SolidColorBrush(Color.FromRgb(3, 105, 161)));

	private static readonly Brush KeyDownFg = Brushes.White;

	private const string KeyTestedBg = "OkBgBrush";

	private const string KeyTestedBorder = "OkBrush";

	private const string KeyTestedFg = "OkBrush";

	private const string KeyExcludedBg = "NaBgBrush";

	private const string KeyExcludedBorder = "LineStrongBrush";

	private const string KeyExcludedFg = "TextDisabledBrush";

	private const double UnitPx = 54.0;

	private const double KeyGap = 6.0;

	private const double RowH = 52.0;

	public int TestedCount => Enumerable.Count(_slots.Values, (KeySlot s) => !s.IsFnInfo && !_excluded.Contains(s.Code) && _seen.Contains(s.Code));

	public int TotalCounted => Enumerable.Count(_slots.Values, (KeySlot s) => !s.IsFnInfo && !_excluded.Contains(s.Code));

	public int MaxRollover => _maxRollover;

	private static Brush Freeze(Brush b)
	{
		if (b.CanFreeze)
		{
			b.Freeze();
		}
		return b;
	}

	private static void Res(FrameworkElement el, DependencyProperty prop, string key)
	{
		el.SetResourceReference(prop, key);
	}

	private static void PaintFace(Border face, string bgKey, string borderKey)
	{
		face.SetResourceReference(Border.BackgroundProperty, bgKey);
		face.SetResourceReference(Border.BorderBrushProperty, borderKey);
	}

	public KeyboardTestWindow()
	{
		Title = "CA05 Tools — Kiểm tra bàn phím (Full 104 phím)";
		Width = 1320.0;
		Height = 800.0;
		MinWidth = 1020.0;
		MinHeight = 640.0;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		ResizeMode = ResizeMode.CanResize;
		SetResourceReference(Control.BackgroundProperty, "WindowBgBrush");
		SetResourceReference(Control.ForegroundProperty, "TextBrush");
		FontFamily = new FontFamily("Segoe UI");
		FontSize = 14.0;
		Focusable = true;
		DockPanel dockPanel = (DockPanel)(Content = new DockPanel
		{
			Margin = new Thickness(24.0, 18.0, 24.0, 18.0)
		});
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 14.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		DockPanel.SetDock(grid, Dock.Top);
		dockPanel.Children.Add(grid);
		StackPanel stackPanel = new StackPanel();
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel2.Children.Add(new TextBlock
		{
			Text = "Kiểm tra bàn phím & Độ nhạy phím (Rollover)",
			FontSize = 22.0,
			FontWeight = FontWeights.Bold
		});
		stackPanel2.Children.Add(new HelpDot
		{
			Key = "tools.kbwin",
			Margin = new Thickness(10.0, 4.0, 0.0, 0.0)
		});
		stackPanel.Children.Add(stackPanel2);
		TextBlock textBlock = new TextBlock
		{
			Text = "Bấm lần lượt từng phím trên máy: phím đang nhấn sáng xanh dương đậm, thả ra giữ màu xanh lá (đã nhận). Phím Esc cũng được tính điểm — bấm nút Đóng ở góc phải khi kiểm tra xong.",
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
			TextWrapping = TextWrapping.Wrap,
			FontSize = 13.0
		};
		Res(textBlock, TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel.Children.Add(textBlock);
		grid.Children.Add(stackPanel);
		WrapPanel wrapPanel = new WrapPanel
		{
			VerticalAlignment = VerticalAlignment.Top,
			Margin = new Thickness(14.0, 0.0, 0.0, 0.0)
		};
		Grid.SetColumn(wrapPanel, 1);
		grid.Children.Add(wrapPanel);
		_btnFullscreen = MakeTopButton("⛶ Toàn màn hình");
		Button button = MakeTopButton("↺ Làm lại");
		Button button2 = MakeTopButton("✕ Đóng", isPrimary: true);
		_btnFullscreen.Click += (object s, RoutedEventArgs e) =>
		{
			ToggleFullscreen();
		};
		button.Click += (object s, RoutedEventArgs e) =>
		{
			ResetTest();
		};
		button2.Click += (object s, RoutedEventArgs e) =>
		{
			Close();
		};
		wrapPanel.Children.Add(_btnFullscreen);
		wrapPanel.Children.Add(button);
		wrapPanel.Children.Add(button2);
		Border border = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(18.0, 12.0, 18.0, 12.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		DockPanel.SetDock(border, Dock.Top);
		dockPanel.Children.Add(border);
		Grid grid2 = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = GridLength.Auto
				},
				new ColumnDefinition
				{
					Width = new GridLength(220.0)
				},
				new ColumnDefinition
				{
					Width = GridLength.Auto
				},
				new ColumnDefinition
				{
					Width = GridLength.Auto
				},
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				}
			}
		};
		border.Child = grid2;
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 16.0, 0.0)
		};
		_countBig = new TextBlock
		{
			Text = "0/104",
			FontSize = 24.0,
			FontWeight = FontWeights.Bold,
			VerticalAlignment = VerticalAlignment.Bottom
		};
		_countSub = new TextBlock
		{
			Text = " phím đã nhận",
			FontSize = 13.0,
			VerticalAlignment = VerticalAlignment.Bottom,
			Margin = new Thickness(4.0, 0.0, 0.0, 0.0)
		};
		_countBig.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		_countSub.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel3.Children.Add(_countBig);
		stackPanel3.Children.Add(_countSub);
		grid2.Children.Add(stackPanel3);
		_progressBar = new ProgressBar
		{
			Minimum = 0.0,
			Maximum = 100.0,
			Value = 0.0,
			Height = 10.0,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 22.0, 0.0),
			Foreground = new SolidColorBrush(Color.FromRgb(16, 185, 129))
		};
		Grid.SetColumn(_progressBar, 1);
		grid2.Children.Add(_progressBar);
		StackPanel stackPanel4 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 22.0, 0.0)
		};
		TextBlock textBlock2 = new TextBlock
		{
			Text = "Phím vừa bấm: ",
			FontSize = 13.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel4.Children.Add(textBlock2);
		Border border2 = new Border
		{
			CornerRadius = new CornerRadius(6.0),
			Padding = new Thickness(10.0, 4.0, 10.0, 4.0),
			BorderThickness = new Thickness(1.0)
		};
		PaintFace(border2, "AccentSoftBrush", "AccentBrush");
		_lastKeyBadge = new TextBlock
		{
			Text = "—",
			FontFamily = new FontFamily("Consolas, Segoe UI"),
			FontWeight = FontWeights.Bold,
			FontSize = 13.5
		};
		Res(_lastKeyBadge, TextBlock.ForegroundProperty, "AccentDarkBrush");
		border2.Child = _lastKeyBadge;
		stackPanel4.Children.Add(border2);
		Grid.SetColumn(stackPanel4, 2);
		grid2.Children.Add(stackPanel4);
		_rolloverText = new TextBlock
		{
			Text = "Đang giữ: 0 phím (Tối đa: 0)",
			FontSize = 13.0,
			FontWeight = FontWeights.SemiBold,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 22.0, 0.0)
		};
		Grid.SetColumn(_rolloverText, 3);
		grid2.Children.Add(_rolloverText);
		_recentTrailText = new TextBlock
		{
			Text = "Lịch sử: —",
			FontSize = 12.5,
			VerticalAlignment = VerticalAlignment.Center,
			TextTrimming = TextTrimming.CharacterEllipsis
		};
		Res(_recentTrailText, TextBlock.ForegroundProperty, "TextMutedBrush");
		Grid.SetColumn(_recentTrailText, 4);
		grid2.Children.Add(_recentTrailText);
		Border border3 = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(18.0, 12.0, 18.0, 12.0),
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		};
		border3.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border3.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		DockPanel.SetDock(border3, Dock.Bottom);
		dockPanel.Children.Add(border3);
		StackPanel stackPanel5 = (StackPanel)(border3.Child = new StackPanel());
		_missingKeysText = new TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			FontSize = 13.0,
			LineHeight = 20.0
		};
		stackPanel5.Children.Add(_missingKeysText);
		DockPanel dockPanel3 = new DockPanel
		{
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		Border border4 = new Border
		{
			CornerRadius = new CornerRadius(6.0),
			Padding = new Thickness(8.0, 3.0, 8.0, 3.0),
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
			BorderThickness = new Thickness(1.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		PaintFace(border4, "SectionBgBrush", "LineBrush");
		TextBlock textBlock3 = new TextBlock
		{
			Text = "Fn: xử lý nội bộ trong mạch phím (không gửi mã phím lên HĐH)",
			FontSize = 11.5,
			FontWeight = FontWeights.SemiBold
		};
		Res(textBlock3, TextBlock.ForegroundProperty, "TextMutedBrush");
		border4.Child = textBlock3;
		DockPanel.SetDock(border4, Dock.Left);
		dockPanel3.Children.Add(border4);
		TextBlock textBlock4 = new TextBlock
		{
			Text = "Mẹo: Kể cả khi tắt NumLock, CA05 vẫn tự phân biệt đúng cụm phím số Numpad và cụm điều hướng. Phím PrtSc được ghi nhận ngay khi nhả phím.",
			FontSize = 12.0,
			VerticalAlignment = VerticalAlignment.Center,
			TextWrapping = TextWrapping.Wrap
		};
		Res(textBlock4, TextBlock.ForegroundProperty, "TextMutedBrush");
		dockPanel3.Children.Add(textBlock4);
		stackPanel5.Children.Add(dockPanel3);
		Viewbox viewbox = new Viewbox
		{
			Stretch = Stretch.Uniform,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		dockPanel.Children.Add(viewbox);
		Border border5 = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(18.0, 16.0, 18.0, 18.0),
			BorderThickness = new Thickness(1.5, 1.5, 1.5, 4.0)
		};
		PaintFace(border5, "TrackBrush", "LineStrongBrush");
		viewbox.Child = border5;
		StackPanel stackPanel6 = (StackPanel)(border5.Child = new StackPanel
		{
			Orientation = Orientation.Horizontal
		});
		stackPanel6.Children.Add(BuildMainBlock());
		Border border6 = BuildNavBlock();
		border6.Margin = new Thickness(16.0, 0.0, 0.0, 0.0);
		stackPanel6.Children.Add(border6);
		Border border7 = BuildNumpadBlock(out _ledNum, out _ledCaps, out _ledScroll);
		border7.Margin = new Thickness(16.0, 0.0, 0.0, 0.0);
		stackPanel6.Children.Add(border7);
		PreviewKeyDown += KeyWasPressed;
		PreviewKeyUp += KeyWasReleased;
		Deactivated += (object? s, EventArgs e) =>
		{
			ReleaseAllHeld();
		};
		_ledTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(250L)
		};
		_ledTimer.Tick += (object? s, EventArgs e) =>
		{
			UpdateLockLeds();
		};
		Loaded += (object s, RoutedEventArgs e) =>
		{
			UpdateLockLeds();
			_ledTimer.Start();
			RefreshStatsUi();
			Activate();
			Keyboard.Focus(this);
		};
		Closed += (object? s, EventArgs e) =>
		{
			_ledTimer.Stop();
		};
	}

	private static Button MakeTopButton(string content, bool isPrimary = false)
	{
		Button button = new Button
		{
			Content = content,
			Padding = new Thickness(13.0, 8.0, 13.0, 8.0),
			MinHeight = 36.0,
			Margin = new Thickness(0.0, 0.0, 8.0, 6.0),
			FontWeight = FontWeights.SemiBold,
			FontSize = 13.0,
			Focusable = false,
			Cursor = Cursors.Hand
		};
		if (isPrimary)
		{
			button.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButton");
		}
		return button;
	}

	private static double CalcWidth(double units)
	{
		return Math.Round(units * 54.0 + (units - 1.0) * 6.0);
	}

	private FrameworkElement BuildMainBlock()
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		stackPanel.Children.Add(BuildFlexRow(new (string, string, string, double)[16]
		{
			("Escape", "Esc", "", 1.0),
			("", "", "", 1.0),
			("F1", "F1", "", 1.0),
			("F2", "F2", "", 1.0),
			("F3", "F3", "", 1.0),
			("F4", "F4", "", 1.0),
			("", "", "", 0.5),
			("F5", "F5", "", 1.0),
			("F6", "F6", "", 1.0),
			("F7", "F7", "", 1.0),
			("F8", "F8", "", 1.0),
			("", "", "", 0.5),
			("F9", "F9", "", 1.0),
			("F10", "F10", "", 1.0),
			("F11", "F11", "", 1.0),
			("F12", "F12", "", 1.0)
		}, isFunctionRow: true));
		stackPanel.Children.Add(BuildFlexRow(new (string, string, string, double)[14]
		{
			("Oem3", "`", "~", 1.0),
			("D1", "1", "!", 1.0),
			("D2", "2", "@", 1.0),
			("D3", "3", "#", 1.0),
			("D4", "4", "$", 1.0),
			("D5", "5", "%", 1.0),
			("D6", "6", "^", 1.0),
			("D7", "7", "&", 1.0),
			("D8", "8", "*", 1.0),
			("D9", "9", "(", 1.0),
			("D0", "0", ")", 1.0),
			("OemMinus", "-", "_", 1.0),
			("OemPlus", "=", "+", 1.0),
			("Back", "⌫ Backspace", "", 2.0)
		}));
		stackPanel.Children.Add(BuildFlexRow(new (string, string, string, double)[14]
		{
			("Tab", "Tab ⇥", "", 1.5),
			("Q", "Q", "", 1.0),
			("W", "W", "", 1.0),
			("E", "E", "", 1.0),
			("R", "R", "", 1.0),
			("T", "T", "", 1.0),
			("Y", "Y", "", 1.0),
			("U", "U", "", 1.0),
			("I", "I", "", 1.0),
			("O", "O", "", 1.0),
			("P", "P", "", 1.0),
			("OemOpenBrackets", "[", "{", 1.0),
			("Oem6", "]", "}", 1.0),
			("Oem5", "\\", "|", 1.5)
		}));
		stackPanel.Children.Add(BuildFlexRow(new (string, string, string, double)[13]
		{
			("Capital", "Caps Lock", "", 1.75),
			("A", "A", "", 1.0),
			("S", "S", "", 1.0),
			("D", "D", "", 1.0),
			("F", "F", "_", 1.0),
			("G", "G", "", 1.0),
			("H", "H", "", 1.0),
			("J", "J", "_", 1.0),
			("K", "K", "", 1.0),
			("L", "L", "", 1.0),
			("Oem1", ";", ":", 1.0),
			("Oem7", "'", "\"", 1.0),
			("Enter", "↵ Enter", "", 2.25)
		}));
		stackPanel.Children.Add(BuildFlexRow(new (string, string, string, double)[12]
		{
			("LeftShift", "⇧ Shift", "", 2.25),
			("Z", "Z", "", 1.0),
			("X", "X", "", 1.0),
			("C", "C", "", 1.0),
			("V", "V", "", 1.0),
			("B", "B", "", 1.0),
			("N", "N", "", 1.0),
			("M", "M", "", 1.0),
			("OemComma", ",", "<", 1.0),
			("OemPeriod", ".", ">", 1.0),
			("Oem2", "/", "?", 1.0),
			("RightShift", "⇧ Shift", "", 2.75)
		}));
		stackPanel.Children.Add(BuildFlexRow(new (string, string, string, double)[9]
		{
			("LeftCtrl", "Ctrl", "", 1.25),
			("__Fn", "Fn", "", 1.0),
			("LWin", "Win", "", 1.15),
			("LeftAlt", "Alt", "", 1.15),
			("Space", "Space", "", 5.7),
			("RightAlt", "Alt", "", 1.15),
			("RWin", "Win", "", 1.15),
			("Apps", "Menu", "", 1.15),
			("RightCtrl", "Ctrl", "", 1.3)
		}, isFunctionRow: false, isLastRow: true));
		return stackPanel;
	}

	private Border BuildNavBlock()
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		stackPanel.Children.Add(BuildFlexRow(new (string, string, string, double)[3]
		{
			("PrintScreen", "PrtSc", "", 1.0),
			("Scroll", "ScrLk", "", 1.0),
			("Pause", "Pause", "", 1.0)
		}, isFunctionRow: true));
		stackPanel.Children.Add(BuildFlexRow(new (string, string, string, double)[3]
		{
			("Insert", "Ins", "", 1.0),
			("Home", "Home", "", 1.0),
			("PageUp", "PgUp", "", 1.0)
		}));
		stackPanel.Children.Add(BuildFlexRow(new (string, string, string, double)[3]
		{
			("Delete", "Del", "", 1.0),
			("End", "End", "", 1.0),
			("PageDown", "PgDn", "", 1.0)
		}));
		stackPanel.Children.Add(new Border
		{
			Height = 52.0,
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		});
		stackPanel.Children.Add(BuildFlexRow(new (string, string, string, double)[3]
		{
			("", "", "", 1.0),
			("Up", "↑", "", 1.0),
			("", "", "", 1.0)
		}));
		stackPanel.Children.Add(BuildFlexRow(new (string, string, string, double)[3]
		{
			("Left", "←", "", 1.0),
			("Down", "↓", "", 1.0),
			("Right", "→", "", 1.0)
		}, isFunctionRow: false, isLastRow: true));
		return new Border
		{
			Child = stackPanel
		};
	}

	private Border BuildNumpadBlock(out Ellipse ledNum, out Ellipse ledCaps, out Ellipse ledScroll)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		Border border = new Border
		{
			Height = 52.0,
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
			CornerRadius = new CornerRadius(8.0),
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(12.0, 0.0, 12.0, 0.0)
		};
		PaintFace(border, "Surface2Brush", "LineStrongBrush");
		UniformGrid uniformGrid = (UniformGrid)(border.Child = new UniformGrid
		{
			Columns = 3,
			VerticalAlignment = VerticalAlignment.Center
		});
		uniformGrid.Children.Add(MakeLedIndicator("NUM", out ledNum));
		uniformGrid.Children.Add(MakeLedIndicator("CAPS", out ledCaps));
		uniformGrid.Children.Add(MakeLedIndicator("SCR", out ledScroll));
		stackPanel.Children.Add(border);
		Grid grid = new Grid();
		for (int i = 0; i < 5; i++)
		{
			grid.RowDefinitions.Add(new RowDefinition
			{
				Height = new GridLength((i < 4) ? 58.0 : 52.0)
			});
		}
		for (int j = 0; j < 4; j++)
		{
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength((j < 3) ? 60.0 : 54.0)
			});
		}
		AddGridKey(grid, "NumLock", "Num", "Lock", 0, 0, 1, 1, isNumpad: true);
		AddGridKey(grid, "Divide", "/", "", 0, 1, 1, 1, isNumpad: true);
		AddGridKey(grid, "Multiply", "*", "", 0, 2, 1, 1, isNumpad: true);
		AddGridKey(grid, "Subtract", "−", "", 0, 3, 1, 1, isNumpad: true);
		AddGridKey(grid, "NumPad7", "7", "Home", 1, 0, 1, 1, isNumpad: true);
		AddGridKey(grid, "NumPad8", "8", "↑", 1, 1, 1, 1, isNumpad: true);
		AddGridKey(grid, "NumPad9", "9", "PgUp", 1, 2, 1, 1, isNumpad: true);
		AddGridKey(grid, "Add", "+", "", 1, 3, 2, 1, isNumpad: true);
		AddGridKey(grid, "NumPad4", "4", "←", 2, 0, 1, 1, isNumpad: true);
		AddGridKey(grid, "NumPad5", "5", "_", 2, 1, 1, 1, isNumpad: true);
		AddGridKey(grid, "NumPad6", "6", "→", 2, 2, 1, 1, isNumpad: true);
		AddGridKey(grid, "NumPad1", "1", "End", 3, 0, 1, 1, isNumpad: true);
		AddGridKey(grid, "NumPad2", "2", "↓", 3, 1, 1, 1, isNumpad: true);
		AddGridKey(grid, "NumPad3", "3", "PgDn", 3, 2, 1, 1, isNumpad: true);
		AddGridKey(grid, "NumpadEnter", "Enter", "↵", 3, 3, 2, 1, isNumpad: true);
		AddGridKey(grid, "NumPad0", "0", "Ins", 4, 0, 1, 2, isNumpad: true);
		AddGridKey(grid, "Decimal", ".", "Del", 4, 2, 1, 1, isNumpad: true);
		stackPanel.Children.Add(grid);
		return new Border
		{
			Child = stackPanel
		};
	}

	private static StackPanel MakeLedIndicator(string label, out Ellipse dot)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Center
		};
		dot = new Ellipse
		{
			Width = 8.0,
			Height = 8.0,
			Fill = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 5.0, 0.0)
		};
		stackPanel.Children.Add(dot);
		TextBlock textBlock = new TextBlock
		{
			Text = label,
			FontSize = 10.5,
			FontWeight = FontWeights.Bold,
			VerticalAlignment = VerticalAlignment.Center
		};
		Res(textBlock, TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel.Children.Add(textBlock);
		return stackPanel;
	}

	private StackPanel BuildFlexRow((string code, string label, string sub, double u)[] items, bool isFunctionRow = false, bool isLastRow = false)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 0.0, isLastRow ? 0.0 : (isFunctionRow ? 10.0 : 6.0))
		};
		for (int i = 0; i < items.Length; i++)
		{
			(string, string, string, double) tuple = items[i];
			double width = CalcWidth(tuple.Item4);
			Thickness margin = new Thickness(0.0, 0.0, (i < items.Length - 1) ? 6.0 : 0.0, 0.0);
			if (string.IsNullOrEmpty(tuple.Item1))
			{
				stackPanel.Children.Add(new Border
				{
					Width = width,
					Height = 52.0,
					Margin = margin
				});
			}
			else
			{
				KeySlot keySlot = CreateKeySlot(tuple.Item1, tuple.Item2, tuple.Item3, width, 52.0, margin, isNumpad: false);
				stackPanel.Children.Add(keySlot.Face);
			}
		}
		return stackPanel;
	}

	private void AddGridKey(Grid grid, string code, string label, string sub, int row, int col, int rowSpan, int colSpan, bool isNumpad)
	{
		double width = ((colSpan == 1) ? 54.0 : CalcWidth(colSpan));
		double height = ((rowSpan == 1) ? 52.0 : (52.0 * (double)rowSpan + 6.0 * (double)(rowSpan - 1)));
		Thickness margin = new Thickness(0.0, 0.0, (col + colSpan < 4) ? 6.0 : 0.0, (row + rowSpan < 5) ? 6.0 : 0.0);
		KeySlot keySlot = CreateKeySlot(code, label, sub, width, height, margin, isNumpad);
		Grid.SetRow(keySlot.Face, row);
		Grid.SetColumn(keySlot.Face, col);
		if (rowSpan > 1)
		{
			Grid.SetRowSpan(keySlot.Face, rowSpan);
		}
		if (colSpan > 1)
		{
			Grid.SetColumnSpan(keySlot.Face, colSpan);
		}
		grid.Children.Add(keySlot.Face);
	}

	private KeySlot CreateKeySlot(string code, string label, string sub, double width, double height, Thickness margin, bool isNumpad)
	{
		bool flag = code == "__Fn";
		Border border = new Border
		{
			Width = width,
			Height = height,
			Margin = margin,
			CornerRadius = new CornerRadius(7.0),
			BorderThickness = (flag ? new Thickness(1.5) : new Thickness(1.0, 1.0, 1.0, 3.0)),
			Cursor = (flag ? Cursors.Arrow : Cursors.Hand),
			SnapsToDevicePixels = true,
			ToolTip = (flag ? "Phím Fn được xử lý trực tiếp bên trong vi điều khiển bàn phím, không gửi mã phím lên hệ điều hành." : $"Phím {label} (Mã: {code}) — Bấm phím thật trên bàn phím để kiểm tra")
		};
		if (flag)
		{
			PaintFace(border, "NaBgBrush", "LineStrongBrush");
		}
		else
		{
			PaintFace(border, "SurfaceBrush", "LineStrongBrush");
		}
		StackPanel stackPanel = new StackPanel
		{
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		TextBlock textBlock = null;
		if (!string.IsNullOrEmpty(sub) && sub != "_")
		{
			textBlock = new TextBlock
			{
				Text = sub,
				FontSize = 10.0,
				FontWeight = FontWeights.Medium,
				HorizontalAlignment = HorizontalAlignment.Center,
				Margin = new Thickness(0.0, -1.0, 0.0, 1.0)
			};
			Res(textBlock, TextBlock.ForegroundProperty, "TextMutedBrush");
			stackPanel.Children.Add(textBlock);
		}
		TextBlock textBlock2 = new TextBlock
		{
			Text = label,
			FontSize = ((label.Length > 7) ? 11.5 : ((label.Length > 3) ? 12.5 : 14.0)),
			FontWeight = FontWeights.SemiBold,
			HorizontalAlignment = HorizontalAlignment.Center,
			TextAlignment = TextAlignment.Center
		};
		Res(textBlock2, TextBlock.ForegroundProperty, flag ? "TextDisabledBrush" : "TextBrush");
		stackPanel.Children.Add(textBlock2);
		if (sub == "_")
		{
			Border border2 = new Border
			{
				Width = 12.0,
				Height = 2.0,
				CornerRadius = new CornerRadius(1.0),
				HorizontalAlignment = HorizontalAlignment.Center,
				Margin = new Thickness(0.0, 2.0, 0.0, -2.0)
			};
			Res(border2, Border.BackgroundProperty, "TextMutedBrush");
			stackPanel.Children.Add(border2);
		}
		border.Child = stackPanel;
		KeySlot slot = new KeySlot
		{
			Code = code,
			Label = label,
			SubLabel = sub,
			IsFnInfo = flag,
			IsNumpad = isNumpad,
			Face = border,
			MainText = textBlock2,
			SubText = textBlock
		};
		if (!flag)
		{
			border.MouseLeftButtonDown += (object s, MouseButtonEventArgs e) =>
			{
				OnVirtualKeyClicked(slot);
				e.Handled = true;
			};
		}
		_slots[code] = slot;
		return slot;
	}

	private void OnVirtualKeyClicked(KeySlot slot)
	{
		if (slot != null && !slot.IsFnInfo)
		{
			_lastKeyBadge.Text = "Hãy bấm phím [" + slot.Label + "] thật trên bàn phím";
		}
	}

	private void ToggleFullscreen()
	{
		if (!_isFullscreen)
		{
			_savedStyle = WindowStyle;
			_savedState = WindowState;
			_savedResize = ResizeMode;
			WindowStyle = WindowStyle.None;
			ResizeMode = ResizeMode.NoResize;
			WindowState = WindowState.Maximized;
			_isFullscreen = true;
			_btnFullscreen.Content = "❐ Thoát toàn màn hình";
		}
		else
		{
			WindowStyle = _savedStyle;
			ResizeMode = _savedResize;
			WindowState = _savedState;
			_isFullscreen = false;
			_btnFullscreen.Content = "⛶ Toàn màn hình";
		}
	}

	private void UpdateLockLeds()
	{
		try
		{
			Brush brush = Freeze(new SolidColorBrush(Color.FromRgb(16, 185, 129)));
			Brush brush2 = Freeze(new SolidColorBrush(Color.FromRgb(148, 163, 184)));
			if (_ledNum != null)
			{
				_ledNum.Fill = (Keyboard.IsKeyToggled(Key.NumLock) ? brush : brush2);
			}
			if (_ledCaps != null)
			{
				_ledCaps.Fill = (Keyboard.IsKeyToggled(Key.Capital) ? brush : brush2);
			}
			if (_ledScroll != null)
			{
				_ledScroll.Fill = (Keyboard.IsKeyToggled(Key.Scroll) ? brush : brush2);
			}
		}
		catch
		{
		}
	}

	private void PaintSlot(KeySlot slot)
	{
		if (slot == null || slot.IsFnInfo)
		{
			return;
		}
		if (_held.Contains(slot.Code))
		{
			slot.Face.Background = KeyDownBg;
			slot.Face.BorderBrush = KeyDownBorder;
			slot.MainText.Foreground = KeyDownFg;
			if (slot.SubText != null)
			{
				slot.SubText.Foreground = KeyDownFg;
			}
		}
		else if (_excluded.Contains(slot.Code))
		{
			PaintFace(slot.Face, "NaBgBrush", "LineStrongBrush");
			Res(slot.MainText, TextBlock.ForegroundProperty, "TextDisabledBrush");
			if (slot.SubText != null)
			{
				Res(slot.SubText, TextBlock.ForegroundProperty, "TextDisabledBrush");
			}
		}
		else if (_seen.Contains(slot.Code))
		{
			PaintFace(slot.Face, "OkBgBrush", "OkBrush");
			Res(slot.MainText, TextBlock.ForegroundProperty, "OkBrush");
			if (slot.SubText != null)
			{
				Res(slot.SubText, TextBlock.ForegroundProperty, "OkBrush");
			}
		}
		else
		{
			PaintFace(slot.Face, "SurfaceBrush", "LineStrongBrush");
			Res(slot.MainText, TextBlock.ForegroundProperty, "TextBrush");
			if (slot.SubText != null)
			{
				Res(slot.SubText, TextBlock.ForegroundProperty, "TextMutedBrush");
			}
		}
	}

	private static bool IsExtended(KeyEventArgs e)
	{
		try
		{
			if (PropIsExtendedKey != null)
			{
				object value = PropIsExtendedKey.GetValue(e);
				if (value is bool)
				{
					return (bool)value;
				}
			}
		}
		catch
		{
		}
		return false;
	}

	private static string ResolvePhysicalCode(KeyEventArgs e)
	{
		Key key = ((e.Key == Key.System) ? e.SystemKey : e.Key);
		bool flag = IsExtended(e);
		switch (key)
		{
		case Key.Return:
			if (!flag)
			{
				return "Enter";
			}
			return "NumpadEnter";
		case Key.Insert:
			if (!flag)
			{
				return "NumPad0";
			}
			return "Insert";
		case Key.Delete:
			if (!flag)
			{
				return "Decimal";
			}
			return "Delete";
		case Key.Home:
			if (!flag)
			{
				return "NumPad7";
			}
			return "Home";
		case Key.End:
			if (!flag)
			{
				return "NumPad1";
			}
			return "End";
		case Key.Prior:
			if (!flag)
			{
				return "NumPad9";
			}
			return "PageUp";
		case Key.Next:
			if (!flag)
			{
				return "NumPad3";
			}
			return "PageDown";
		case Key.Up:
			if (!flag)
			{
				return "NumPad8";
			}
			return "Up";
		case Key.Down:
			if (!flag)
			{
				return "NumPad2";
			}
			return "Down";
		case Key.Left:
			if (!flag)
			{
				return "NumPad4";
			}
			return "Left";
		case Key.Right:
			if (!flag)
			{
				return "NumPad6";
			}
			return "Right";
		case Key.Clear:
		case Key.OemClear:
			return "NumPad5";
		case Key.Snapshot:
			return "PrintScreen";
		case Key.OemPlus:
			return "OemPlus";
		case Key.OemMinus:
			return "OemMinus";
		case Key.Oem2:
			return "Oem2";
		case Key.Oem7:
			return "Oem7";
		case Key.Oem1:
			return "Oem1";
		case Key.Oem4:
			return "OemOpenBrackets";
		case Key.Oem6:
			return "Oem6";
		case Key.Oem5:
			return "Oem5";
		case Key.Oem3:
			return "Oem3";
		default:
			return key.ToString();
		}
	}

	private void RecordKeyEvent(string code, bool isDown, bool isRepeat)
	{
		if (string.IsNullOrEmpty(code))
		{
			return;
		}
		if (_slots.TryGetValue(code, out var value) && !value.IsFnInfo)
		{
			if (isDown)
			{
				_held.Add(code);
				_seen.Add(code);
				if (_excluded.Contains(code))
				{
					_excluded.Remove(code);
				}
				if (_held.Count > _maxRollover)
				{
					_maxRollover = _held.Count;
				}
			}
			else
			{
				_held.Remove(code);
			}
			PaintSlot(value);
			if (isDown && (_recent.Count == 0 || !string.Equals(_recent.Last(), value.Label, StringComparison.Ordinal)))
			{
				_recent.Enqueue(value.Label);
				while (_recent.Count > 12)
				{
					_recent.Dequeue();
				}
			}
			_lastKeyBadge.Text = $"{value.Label} ({code}){(isRepeat ? " ⟳" : "")}";
		}
		else if (isDown)
		{
			_lastKeyBadge.Text = code + (isRepeat ? " ⟳" : "");
		}
		UpdateLockLeds();
		RefreshStatsUi();
	}

	private void KeyWasPressed(object sender, KeyEventArgs e)
	{
		string code = ResolvePhysicalCode(e);
		RecordKeyEvent(code, isDown: true, e.IsRepeat);
		e.Handled = true;
	}

	private void KeyWasReleased(object sender, KeyEventArgs e)
	{
		string text = ResolvePhysicalCode(e);
		if (string.Equals(text, "PrintScreen", StringComparison.OrdinalIgnoreCase))
		{
			RecordKeyEvent("PrintScreen", isDown: true, isRepeat: false);
			DispatcherTimer timer = new DispatcherTimer
			{
				Interval = TimeSpan.FromMilliseconds(180L)
			};
			timer.Tick += (object? s, EventArgs args) =>
			{
				timer.Stop();
				RecordKeyEvent("PrintScreen", isDown: false, isRepeat: false);
			};
			timer.Start();
			e.Handled = true;
			return;
		}
		if (text == "LeftShift" || text == "RightShift")
		{
			if (!Keyboard.IsKeyDown(Key.LeftShift) && _slots.TryGetValue("LeftShift", out var value))
			{
				_held.Remove("LeftShift");
				PaintSlot(value);
			}
			if (!Keyboard.IsKeyDown(Key.RightShift) && _slots.TryGetValue("RightShift", out var value2))
			{
				_held.Remove("RightShift");
				PaintSlot(value2);
			}
		}
		RecordKeyEvent(text, isDown: false, isRepeat: false);
		e.Handled = true;
	}

	private void ReleaseAllHeld()
	{
		foreach (string item in _held.ToList())
		{
			_held.Remove(item);
			if (_slots.TryGetValue(item, out var value))
			{
				PaintSlot(value);
			}
		}
		RefreshStatsUi();
	}

	private void RefreshStatsUi()
	{
		List<KeySlot> list = _slots.Values.Where((KeySlot s) => !s.IsFnInfo && !_excluded.Contains(s.Code)).ToList();
		int count = list.Count;
		int num = Enumerable.Count(list, (KeySlot s) => _seen.Contains(s.Code));
		_countBig.Text = $"{num}/{count}";
		if (num == count && count > 0)
		{
			_countBig.SetResourceReference(TextBlock.ForegroundProperty, "OkBrush");
		}
		else
		{
			_countBig.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		}
		_progressBar.Value = ((count > 0) ? ((double)num * 100.0 / (double)count) : 0.0);
		_rolloverText.Text = $"Đang giữ: {_held.Count} phím  (Tối đa: {_maxRollover} NKRO)";
		_recentTrailText.Text = ((_recent.Count > 0) ? ("Lịch sử: " + string.Join("  →  ", _recent)) : "Lịch sử: —");
		List<KeySlot> list2 = list.Where((KeySlot s) => !_seen.Contains(s.Code)).ToList();
		if (list2.Count == 0 && count > 0)
		{
			_missingKeysText.Text = $"✓ ĐÃ NHẬN ĐỦ TẤT CẢ {count}/{count} PHÍM! Bàn phím hoạt động tốt, không phát hiện phím liệt.";
			_missingKeysText.SetResourceReference(TextBlock.ForegroundProperty, "OkBrush");
			_missingKeysText.FontWeight = FontWeights.Bold;
			return;
		}
		string value = string.Join("   ", from s in list2.Take(32)
			select s.Label);
		bool isEnglish = LanguageManager.IsEnglish;
		int value2 = list2.Count - 32;
		string value3;
		if (list2.Count <= 32)
		{
			value3 = "";
		}
		else
		{
			value3 = (isEnglish ? $"   … (+{value2} more keys)" : $"   … (+{value2} phím nữa)");
		}
		string value4;
		if (list2.Any((KeySlot s) => SystemKeyCodes.Contains(s.Code)))
		{
			value4 = (isEnglish ? "\n(Note: Win / PrtSc / Menu keys may be held by Windows or only reported on release; if still not detected, press them again or skip them)." : "\n(Lưu ý: Phím Win / PrtSc / Menu có thể được Windows giữ lại hoặc chỉ báo khi nhả phím; nếu vẫn không nhận, hãy thử bấm lại hoặc bỏ qua các phím này).");
		}
		else
		{
			value4 = "";
		}
		_missingKeysText.Text = (isEnglish ? $"{list2.Count} keys not detected yet:   {value}{value3}{value4}" : $"Còn {list2.Count} phím chưa nhận:   {value}{value3}{value4}");
		_missingKeysText.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		_missingKeysText.FontWeight = FontWeights.SemiBold;
	}

	private void ResetTest()
	{
		_seen.Clear();
		_held.Clear();
		_recent.Clear();
		_maxRollover = 0;
		_lastKeyBadge.Text = "—";
		foreach (KeySlot value in _slots.Values)
		{
			PaintSlot(value);
		}
		RefreshStatsUi();
	}
}
