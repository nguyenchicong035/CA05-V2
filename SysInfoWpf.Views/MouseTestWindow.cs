using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public sealed class MouseTestWindow : Window
{
	private readonly Border _leftBox;

	private readonly Border _midBox;

	private readonly Border _rightBox;

	private readonly Border _x1Box;

	private readonly Border _x2Box;

	private readonly Border _dblBox;

	private readonly TextBlock _lblLeft;

	private readonly TextBlock _lblMid;

	private readonly TextBlock _lblRight;

	private readonly TextBlock _lblX1;

	private readonly TextBlock _lblX2;

	private readonly TextBlock _lblDbl;

	private readonly TextBlock _lblWheel;

	private readonly TextBlock _lblDoubleClick;

	private readonly TextBlock _lblPos;

	private readonly TextBlock _lblStatus;

	private readonly Border _taskDragBadge;

	private readonly Border _taskRightBadge;

	private readonly Border _taskScrollBadge;

	private readonly TextBlock _taskDragIcon;

	private readonly TextBlock _taskRightIcon;

	private readonly TextBlock _taskScrollIcon;

	private readonly Canvas _drawCanvas;

	private readonly Border _dragBlock;

	private readonly Border _dropTargetZone;

	private readonly Border _rightClickZone;

	private readonly TextBlock _dropTargetText;

	private readonly TextBlock _rightClickText;

	private int _cLeft;

	private int _cMid;

	private int _cRight;

	private int _cX1;

	private int _cX2;

	private int _cDbl;

	private int _wheelUp;

	private int _wheelDown;

	private int _doubleAlerts;

	private readonly Stopwatch _leftWatch = new Stopwatch();

	private readonly Stopwatch _rightWatch = new Stopwatch();

	private bool _drawing;

	private bool _draggingBlock;

	private bool _dragOk;

	private bool _rightOk;

	private Point _lastPt;

	private Point _dragOffset;

	private static readonly Brush IdleBrush = new SolidColorBrush(Color.FromRgb(241, 245, 249));

	private static readonly Brush ActiveBrush = new SolidColorBrush(Color.FromRgb(2, 132, 199));

	private static readonly Brush SeenBrush = new SolidColorBrush(Color.FromRgb(209, 250, 229));

	private static readonly Brush WarnBrush = new SolidColorBrush(Color.FromRgb(254, 215, 170));

	public int ChatterCount => _doubleAlerts;

	public int TotalClicks => _cLeft + _cMid + _cRight + _cX1 + _cX2;

	public bool AllTasksDone
	{
		get
		{
			if (_dragOk && _rightOk && _wheelUp > 0)
			{
				return _wheelDown > 0;
			}
			return false;
		}
	}

	public MouseTestWindow()
	{
		Title = "CA05 Tools — Kiểm tra Chuột & Touchpad (Kéo thả, Cuộn & Chống nháy đúp)";
		Width = 1040.0;
		Height = 680.0;
		MinWidth = 840.0;
		MinHeight = 560.0;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		ResizeMode = ResizeMode.CanResize;
		SetResourceReference(Control.BackgroundProperty, "WindowBgBrush");
		SetResourceReference(Control.ForegroundProperty, "TextBrush");
		FontFamily = new FontFamily("Segoe UI");
		FontSize = 14.0;
		Grid grid = new Grid
		{
			Margin = new Thickness(24.0, 20.0, 24.0, 20.0)
		};
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		Content = grid;
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 14.0)
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Top
		};
		Button button = new Button
		{
			Content = "↺ Làm lại",
			Padding = new Thickness(14.0, 8.0, 14.0, 8.0),
			Margin = new Thickness(12.0, 0.0, 8.0, 0.0),
			FontWeight = FontWeights.SemiBold,
			Focusable = false
		};
		Button button2 = new Button
		{
			Content = "✕ Đóng (Esc)",
			Padding = new Thickness(14.0, 8.0, 14.0, 8.0),
			FontWeight = FontWeights.SemiBold,
			Focusable = false
		};
		button2.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButton");
		button.Click += (object s, RoutedEventArgs e) =>
		{
			ResetStats();
		};
		button2.Click += (object s, RoutedEventArgs e) =>
		{
			Close();
		};
		stackPanel.Children.Add(button);
		stackPanel.Children.Add(button2);
		DockPanel.SetDock(stackPanel, Dock.Right);
		dockPanel.Children.Add(stackPanel);
		StackPanel element = new StackPanel
		{
			Children = 
			{
				(UIElement)new TextBlock
				{
					Text = "Kiểm tra Touchpad & Chuột (Chuẩn 3 bài thực hành)",
					FontSize = 22.0,
					FontWeight = FontWeights.Bold
				},
				(UIElement)new TextBlock
				{
					Text = "Thực hiện 3 bài thử bên dưới: (1) Giữ & kéo khối xanh thả vào ô đích, (2) Bấm chuột phải vào ô vàng, (3) Cuộn 2 ngón lên và xuống. Hệ thống tự động phát hiện công tắc chuột tự nháy đúp (< 80 ms).",
					TextWrapping = TextWrapping.Wrap,
					Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
					Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
					FontSize = 13.0
				}
			}
		};
		dockPanel.Children.Add(element);
		Grid.SetRow(dockPanel, 0);
		grid.Children.Add(dockPanel);
		UniformGrid uniformGrid = new UniformGrid
		{
			Columns = 6,
			Margin = new Thickness(0.0, 0.0, 0.0, 14.0)
		};
		(_leftBox, _lblLeft) = MakeButtonCard("Nút Trái (LMB)", "0 lần");
		(_rightBox, _lblRight) = MakeButtonCard("Nút Phải (RMB)", "0 lần");
		(_midBox, _lblMid) = MakeButtonCard("Nút Giữa (MMB)", "0 lần");
		(_dblBox, _lblDbl) = MakeButtonCard("Nháy đúp", "0 lần");
		(_x1Box, _lblX1) = MakeButtonCard("Nút Cạnh (Back)", "0 lần");
		(_x2Box, _lblX2) = MakeButtonCard("Nút Cạnh (Fwd)", "0 lần");
		uniformGrid.Children.Add(_leftBox);
		uniformGrid.Children.Add(_rightBox);
		uniformGrid.Children.Add(_midBox);
		uniformGrid.Children.Add(_dblBox);
		uniformGrid.Children.Add(_x1Box);
		uniformGrid.Children.Add(_x2Box);
		Grid.SetRow(uniformGrid, 1);
		grid.Children.Add(uniformGrid);
		Grid grid2 = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = new GridLength(285.0)
				}
			}
		};
		Grid.SetRow(grid2, 2);
		grid.Children.Add(grid2);
		Border border = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			BorderThickness = new Thickness(1.5),
			BorderBrush = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
			Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
			Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
			ClipToBounds = true
		};
		Grid grid3 = new Grid();
		_drawCanvas = new Canvas
		{
			Background = Brushes.Transparent,
			Cursor = Cursors.Cross
		};
		TextBlock element2 = new TextBlock
		{
			Text = "KHUNG THỬ RÊ TOUCHPAD, KÉO THẢ & BẤM PHẢI\n(Di chuyển chuột để vẽ vệt kiểm tra đứt nét; kéo khối xanh ở góc dưới trái thả vào ô đích ở góc trên phải)",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			TextAlignment = TextAlignment.Center,
			Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
			FontWeight = FontWeights.SemiBold,
			FontSize = 13.0,
			IsHitTestVisible = false
		};
		_dropTargetZone = new Border
		{
			Width = 175.0,
			Height = 76.0,
			CornerRadius = new CornerRadius(10.0),
			BorderThickness = new Thickness(2.0),
			BorderBrush = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
			Background = new SolidColorBrush(Color.FromArgb(25, 100, 116, 139))
		};
		_dropTargetText = new TextBlock
		{
			Text = "Thả khối xanh vào đây",
			FontWeight = FontWeights.Bold,
			FontSize = 13.0,
			Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			TextAlignment = TextAlignment.Center
		};
		_dropTargetZone.Child = _dropTargetText;
		_rightClickZone = new Border
		{
			Width = 190.0,
			Height = 64.0,
			CornerRadius = new CornerRadius(10.0),
			BorderThickness = new Thickness(2.0),
			BorderBrush = new SolidColorBrush(Color.FromRgb(217, 119, 6)),
			Background = new SolidColorBrush(Color.FromArgb(35, 245, 158, 11)),
			Cursor = Cursors.Hand
		};
		_rightClickText = new TextBlock
		{
			Text = "Bấm chuột phải vào đây",
			FontWeight = FontWeights.Bold,
			FontSize = 13.0,
			Foreground = new SolidColorBrush(Color.FromRgb(180, 83, 9)),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		_rightClickZone.Child = _rightClickText;
		_dragBlock = new Border
		{
			Width = 145.0,
			Height = 60.0,
			CornerRadius = new CornerRadius(10.0),
			BorderThickness = new Thickness(2.0),
			BorderBrush = new SolidColorBrush(Color.FromRgb(2, 132, 199)),
			Background = new SolidColorBrush(Color.FromRgb(224, 242, 254)),
			Cursor = Cursors.SizeAll
		};
		_dragBlock.Child = new TextBlock
		{
			Text = "✥ Giữ & kéo tôi",
			FontWeight = FontWeights.Bold,
			FontSize = 13.5,
			Foreground = new SolidColorBrush(Color.FromRgb(3, 105, 161)),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		grid3.Children.Add(element2);
		grid3.Children.Add(_drawCanvas);
		_drawCanvas.Children.Add(_dropTargetZone);
		_drawCanvas.Children.Add(_rightClickZone);
		_drawCanvas.Children.Add(_dragBlock);
		border.Child = grid3;
		Grid.SetColumn(border, 0);
		grid2.Children.Add(border);
		Border border2 = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(16.0, 14.0, 16.0, 14.0)
		};
		border2.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border2.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		StackPanel stackPanel2 = (StackPanel)(border2.Child = new StackPanel());
		stackPanel2.Children.Add(new TextBlock
		{
			Text = "3 BÀI THỬ CẦN HOÀN THÀNH",
			FontSize = 12.0,
			FontWeight = FontWeights.Bold,
			Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		});
		stackPanel2.Children.Add(MakeTaskRow("1. Kéo khối xanh vào ô đích", out _taskDragBadge, out _taskDragIcon));
		stackPanel2.Children.Add(MakeTaskRow("2. Bấm chuột phải vào ô vàng", out _taskRightBadge, out _taskRightIcon));
		stackPanel2.Children.Add(MakeTaskRow("3. Cuộn lên & xuống (2 ngón)", out _taskScrollBadge, out _taskScrollIcon));
		stackPanel2.Children.Add(new Border
		{
			Height = 1.0,
			Background = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
			Margin = new Thickness(0.0, 10.0, 0.0, 10.0)
		});
		_lblWheel = new TextBlock
		{
			Text = "Cuộn lên: 0   ·   Cuộn xuống: 0",
			FontWeight = FontWeights.SemiBold,
			FontSize = 13.0,
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		_lblDoubleClick = new TextBlock
		{
			Text = "✓ Chống nháy đúp (< 80ms): Ổn định (0 lỗi)",
			FontWeight = FontWeights.Bold,
			FontSize = 13.0,
			Foreground = new SolidColorBrush(Color.FromRgb(4, 120, 87)),
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		_lblPos = new TextBlock
		{
			Text = "Tọa độ con trỏ: —",
			FontSize = 12.5,
			Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139))
		};
		stackPanel2.Children.Add(_lblWheel);
		stackPanel2.Children.Add(_lblDoubleClick);
		stackPanel2.Children.Add(_lblPos);
		Grid.SetColumn(border2, 1);
		grid2.Children.Add(border2);
		Border border3 = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(12.0, 8.0, 12.0, 8.0),
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		};
		border3.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border3.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		border3.BorderThickness = new Thickness(1.0);
		_lblStatus = new TextBlock
		{
			Text = "Sẵn sàng kiểm tra. Hãy rê chuột, kéo khối xanh, bấm phải vào ô vàng và cuộn 2 ngón.",
			FontWeight = FontWeights.SemiBold,
			FontSize = 13.0
		};
		border3.Child = _lblStatus;
		Grid.SetRow(border3, 3);
		grid.Children.Add(border3);
		_drawCanvas.SizeChanged += (object s, SizeChangedEventArgs e) =>
		{
			LayoutInteractiveBoxes(!_dragOk);
		};
		_dragBlock.MouseLeftButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			_draggingBlock = true;
			_dragOffset = e.GetPosition(_dragBlock);
			_dragBlock.CaptureMouse();
			e.Handled = false;
		};
		_dragBlock.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			if (_draggingBlock)
			{
				_draggingBlock = false;
				_dragBlock.ReleaseMouseCapture();
			}
		};
		_rightClickZone.MouseRightButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			_rightOk = true;
			_rightClickZone.Background = new SolidColorBrush(Color.FromRgb(209, 250, 229));
			_rightClickZone.BorderBrush = new SolidColorBrush(Color.FromRgb(16, 185, 129));
			_rightClickText.Text = LanguageManager.Translate("✓ Chuột phải OK!");
			_rightClickText.Foreground = new SolidColorBrush(Color.FromRgb(4, 120, 87));
			UpdateTaskChecklist();
		};
		PreviewMouseDown += OnAnyMouseDown;
		PreviewMouseUp += OnAnyMouseUp;
		PreviewMouseWheel += OnAnyMouseWheel;
		MouseDoubleClick += (object s, MouseButtonEventArgs e) =>
		{
			_cDbl++;
			_lblDbl.Text = $"{_cDbl} lần";
			_dblBox.Background = SeenBrush;
		};
		_drawCanvas.MouseLeftButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			_drawing = true;
			_lastPt = e.GetPosition(_drawCanvas);
		};
		_drawCanvas.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			_drawing = false;
		};
		_drawCanvas.MouseMove += (object s, MouseEventArgs e) =>
		{
			Point position = e.GetPosition(_drawCanvas);
			_lblPos.Text = (LanguageManager.IsEnglish ? $"Cursor position: {(int)position.X}, {(int)position.Y} px" : $"Tọa độ con trỏ: {(int)position.X}, {(int)position.Y} px");
			if (_draggingBlock && e.LeftButton == MouseButtonState.Pressed)
			{
				double num = Math.Max(0.0, Math.Min(_drawCanvas.ActualWidth - _dragBlock.Width, position.X - _dragOffset.X));
				double num2 = Math.Max(0.0, Math.Min(_drawCanvas.ActualHeight - _dragBlock.Height, position.Y - _dragOffset.Y));
				Canvas.SetLeft(_dragBlock, num);
				Canvas.SetTop(_dragBlock, num2);
				double left = Canvas.GetLeft(_dropTargetZone);
				double top = Canvas.GetTop(_dropTargetZone);
				Rect rect = new Rect(num, num2, _dragBlock.Width, _dragBlock.Height);
				Rect rect2 = new Rect(left, top, _dropTargetZone.Width, _dropTargetZone.Height);
				if (rect.IntersectsWith(rect2) && !_dragOk)
				{
					_dragOk = true;
					_dropTargetZone.Background = new SolidColorBrush(Color.FromRgb(209, 250, 229));
					_dropTargetZone.BorderBrush = new SolidColorBrush(Color.FromRgb(16, 185, 129));
					_dropTargetText.Text = LanguageManager.Translate("✓ Kéo thả OK!");
					_dropTargetText.Foreground = new SolidColorBrush(Color.FromRgb(4, 120, 87));
					UpdateTaskChecklist();
				}
			}
			if ((_drawing || _draggingBlock) && e.LeftButton == MouseButtonState.Pressed)
			{
				Line element3 = new Line
				{
					X1 = _lastPt.X,
					Y1 = _lastPt.Y,
					X2 = position.X,
					Y2 = position.Y,
					Stroke = (_draggingBlock ? new SolidColorBrush(Color.FromRgb(16, 185, 129)) : new SolidColorBrush(Color.FromRgb(2, 132, 199))),
					StrokeThickness = (_draggingBlock ? 3.0 : 2.2),
					StrokeStartLineCap = PenLineCap.Round,
					StrokeEndLineCap = PenLineCap.Round,
					IsHitTestVisible = false
				};
				_drawCanvas.Children.Insert(0, element3);
				if (_drawCanvas.Children.Count > 650)
				{
					_drawCanvas.Children.RemoveAt(_drawCanvas.Children.Count - 4);
				}
				_lastPt = position;
			}
		};
		PreviewKeyDown += (object s, KeyEventArgs e) =>
		{
			if (e.Key == Key.Escape)
			{
				Close();
				e.Handled = true;
			}
		};
	}

	private void LayoutInteractiveBoxes(bool resetDragPos)
	{
		double actualWidth = _drawCanvas.ActualWidth;
		double actualHeight = _drawCanvas.ActualHeight;
		if (!(actualWidth < 200.0) && !(actualHeight < 160.0))
		{
			Canvas.SetLeft(_dropTargetZone, actualWidth - _dropTargetZone.Width - 20.0);
			Canvas.SetTop(_dropTargetZone, 20.0);
			Canvas.SetLeft(_rightClickZone, actualWidth - _rightClickZone.Width - 20.0);
			Canvas.SetTop(_rightClickZone, actualHeight - _rightClickZone.Height - 20.0);
			if (resetDragPos)
			{
				Canvas.SetLeft(_dragBlock, 20.0);
				Canvas.SetTop(_dragBlock, actualHeight - _dragBlock.Height - 20.0);
			}
		}
	}

	private static DockPanel MakeTaskRow(string text, out Border badge, out TextBlock iconTxt)
	{
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		badge = new Border
		{
			Width = 22.0,
			Height = 22.0,
			CornerRadius = new CornerRadius(11.0),
			BorderThickness = new Thickness(1.5),
			BorderBrush = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
			Background = Brushes.Transparent,
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		iconTxt = new TextBlock
		{
			Text = "",
			FontSize = 12.0,
			FontWeight = FontWeights.Bold,
			Foreground = Brushes.White,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		badge.Child = iconTxt;
		DockPanel.SetDock(badge, Dock.Left);
		dockPanel.Children.Add(badge);
		dockPanel.Children.Add(new TextBlock
		{
			Text = text,
			FontSize = 13.0,
			FontWeight = FontWeights.SemiBold,
			VerticalAlignment = VerticalAlignment.Center,
			TextWrapping = TextWrapping.Wrap
		});
		return dockPanel;
	}

	private void SetTaskBadgeState(Border badge, TextBlock iconTxt, bool done)
	{
		if (done)
		{
			badge.Background = new SolidColorBrush(Color.FromRgb(16, 185, 129));
			badge.BorderBrush = new SolidColorBrush(Color.FromRgb(16, 185, 129));
			iconTxt.Text = "✓";
		}
		else
		{
			badge.Background = Brushes.Transparent;
			badge.BorderBrush = new SolidColorBrush(Color.FromRgb(148, 163, 184));
			iconTxt.Text = "";
		}
	}

	private void UpdateTaskChecklist()
	{
		SetTaskBadgeState(_taskDragBadge, _taskDragIcon, _dragOk);
		SetTaskBadgeState(_taskRightBadge, _taskRightIcon, _rightOk);
		SetTaskBadgeState(_taskScrollBadge, _taskScrollIcon, _wheelUp > 0 && _wheelDown > 0);
		if (AllTasksDone && _doubleAlerts == 0)
		{
			_lblStatus.Text = LanguageManager.Translate("✓ ĐÃ HOÀN TẤT CẢ 3 BÀI THỬ! Kéo thả, chuột phải và cuộn 2 chiều đều hoạt động tốt, không phát hiện lỗi dội công tắc.");
			_lblStatus.Foreground = new SolidColorBrush(Color.FromRgb(4, 120, 87));
		}
	}

	private static (Border box, TextBlock countTxt) MakeButtonCard(string label, string count)
	{
		Border border = new Border
		{
			CornerRadius = new CornerRadius(10.0),
			BorderThickness = new Thickness(1.0),
			BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
			Background = IdleBrush,
			Padding = new Thickness(10.0, 10.0, 10.0, 10.0),
			Margin = new Thickness(3.0)
		};
		StackPanel stackPanel = new StackPanel
		{
			HorizontalAlignment = HorizontalAlignment.Center
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = label,
			FontWeight = FontWeights.SemiBold,
			FontSize = 12.5,
			Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
			HorizontalAlignment = HorizontalAlignment.Center
		});
		TextBlock textBlock = new TextBlock
		{
			Text = count,
			FontSize = 15.0,
			FontWeight = FontWeights.Bold,
			Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
			HorizontalAlignment = HorizontalAlignment.Center
		};
		stackPanel.Children.Add(textBlock);
		border.Child = stackPanel;
		return (box: border, countTxt: textBlock);
	}

	private void OnAnyMouseDown(object sender, MouseButtonEventArgs e)
	{
		switch (e.ChangedButton)
		{
		case MouseButton.Left:
			_cLeft++;
			_lblLeft.Text = $"{_cLeft} lần";
			_leftBox.Background = ActiveBrush;
			if (_leftWatch.IsRunning)
			{
				long elapsedMilliseconds2 = _leftWatch.ElapsedMilliseconds;
				if (elapsedMilliseconds2 > 0 && elapsedMilliseconds2 < 80)
				{
					_doubleAlerts++;
					_leftBox.Background = WarnBrush;
					_lblDoubleClick.Text = $"⚠ Phát hiện tự nháy đúp ({elapsedMilliseconds2} ms < 80ms) — {_doubleAlerts} lần!";
					_lblDoubleClick.Foreground = new SolidColorBrush(Color.FromRgb(220, 38, 38));
					_lblStatus.Text = $"Cảnh báo: 2 lần nhấn chuột trái cách nhau chỉ {elapsedMilliseconds2} ms (dấu hiệu công tắc chuột bị mòn / tự nháy đúp).";
				}
				else if (!AllTasksDone)
				{
					_lblStatus.Text = $"Đã nhận Chuột Trái (khoảng cách giữa 2 lần nhấn: {elapsedMilliseconds2} ms).";
				}
			}
			_leftWatch.Restart();
			break;
		case MouseButton.Middle:
			_cMid++;
			_lblMid.Text = $"{_cMid} lần";
			_midBox.Background = ActiveBrush;
			_lblStatus.Text = "Đã nhận nút giữa (Middle Click).";
			break;
		case MouseButton.Right:
			_cRight++;
			_lblRight.Text = $"{_cRight} lần";
			_rightBox.Background = ActiveBrush;
			if (_rightWatch.IsRunning)
			{
				long elapsedMilliseconds = _rightWatch.ElapsedMilliseconds;
				if (elapsedMilliseconds > 0 && elapsedMilliseconds < 80)
				{
					_doubleAlerts++;
					_rightBox.Background = WarnBrush;
					_lblDoubleClick.Text = $"⚠ Nút phải tự nháy đúp ({elapsedMilliseconds} ms) — {_doubleAlerts} lần!";
					_lblDoubleClick.Foreground = new SolidColorBrush(Color.FromRgb(220, 38, 38));
				}
			}
			_rightWatch.Restart();
			if (!AllTasksDone)
			{
				_lblStatus.Text = "Đã nhận chuột phải (Right Click).";
			}
			break;
		case MouseButton.XButton1:
			_cX1++;
			_lblX1.Text = $"{_cX1} lần";
			_x1Box.Background = ActiveBrush;
			_lblStatus.Text = "Đã nhận nút cạnh 1 (XButton1 / Back).";
			break;
		case MouseButton.XButton2:
			_cX2++;
			_lblX2.Text = $"{_cX2} lần";
			_x2Box.Background = ActiveBrush;
			_lblStatus.Text = "Đã nhận nút cạnh 2 (XButton2 / Forward).";
			break;
		}
	}

	private void OnAnyMouseUp(object sender, MouseButtonEventArgs e)
	{
		switch (e.ChangedButton)
		{
		case MouseButton.Left:
			_leftBox.Background = ((_doubleAlerts > 0) ? WarnBrush : SeenBrush);
			break;
		case MouseButton.Middle:
			_midBox.Background = SeenBrush;
			break;
		case MouseButton.Right:
			_rightBox.Background = SeenBrush;
			break;
		case MouseButton.XButton1:
			_x1Box.Background = SeenBrush;
			break;
		case MouseButton.XButton2:
			_x2Box.Background = SeenBrush;
			break;
		}
	}

	private void OnAnyMouseWheel(object sender, MouseWheelEventArgs e)
	{
		if (e.Delta > 0)
		{
			_wheelUp++;
		}
		else if (e.Delta < 0)
		{
			_wheelDown++;
		}
		_lblWheel.Text = (LanguageManager.IsEnglish ? $"Scroll up: {_wheelUp}   ·   Scroll down: {_wheelDown}" : $"Cuộn lên: {_wheelUp}   ·   Cuộn xuống: {_wheelDown}");
		UpdateTaskChecklist();
		if (!AllTasksDone)
		{
			_lblStatus.Text = ((e.Delta > 0) ? "Đang cuộn LÊN." : "Đang cuộn XUỐNG.");
		}
	}

	private void ResetStats()
	{
		_cLeft = (_cMid = (_cRight = (_cX1 = (_cX2 = (_cDbl = (_wheelUp = (_wheelDown = (_doubleAlerts = 0))))))));
		_dragOk = (_rightOk = false);
		_leftWatch.Reset();
		_rightWatch.Reset();
		for (int num = _drawCanvas.Children.Count - 1; num >= 0; num--)
		{
			if (_drawCanvas.Children[num] is Line)
			{
				_drawCanvas.Children.RemoveAt(num);
			}
		}
		_dropTargetZone.Background = new SolidColorBrush(Color.FromArgb(25, 100, 116, 139));
		_dropTargetZone.BorderBrush = new SolidColorBrush(Color.FromRgb(100, 116, 139));
		_dropTargetText.Text = "Thả khối xanh vào đây";
		_dropTargetText.Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105));
		_rightClickZone.Background = new SolidColorBrush(Color.FromArgb(35, 245, 158, 11));
		_rightClickZone.BorderBrush = new SolidColorBrush(Color.FromRgb(217, 119, 6));
		_rightClickText.Text = "Bấm chuột phải vào đây";
		_rightClickText.Foreground = new SolidColorBrush(Color.FromRgb(180, 83, 9));
		LayoutInteractiveBoxes(resetDragPos: true);
		UpdateTaskChecklist();
		Border leftBox = _leftBox;
		Border midBox = _midBox;
		Border rightBox = _rightBox;
		Border x1Box = _x1Box;
		Border x2Box = _x2Box;
		Brush brush = (_dblBox.Background = IdleBrush);
		Brush brush2 = (x2Box.Background = brush);
		Brush brush4 = (x1Box.Background = brush2);
		Brush brush6 = (rightBox.Background = brush4);
		Brush background = (midBox.Background = brush6);
		leftBox.Background = background;
		TextBlock lblLeft = _lblLeft;
		TextBlock lblMid = _lblMid;
		TextBlock lblRight = _lblRight;
		TextBlock lblX = _lblX1;
		TextBlock lblX2 = _lblX2;
		string text = (_lblDbl.Text = "0 lần");
		string text3 = (lblX2.Text = text);
		string text5 = (lblX.Text = text3);
		string text7 = (lblRight.Text = text5);
		string text9 = (lblMid.Text = text7);
		lblLeft.Text = text9;
		_lblWheel.Text = "Cuộn lên: 0   ·   Cuộn xuống: 0";
		_lblDoubleClick.Text = "✓ Chống nháy đúp (< 80ms): Ổn định (0 lỗi)";
		_lblDoubleClick.Foreground = new SolidColorBrush(Color.FromRgb(4, 120, 87));
		_lblStatus.Text = "Đã đặt lại toàn bộ bài thử Chuột & Touchpad.";
		_lblStatus.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
	}
}
