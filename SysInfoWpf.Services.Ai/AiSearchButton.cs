using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SysInfoWpf.Services.Ai;

internal sealed class AiSearchButton : Button
{
	private static ControlTemplate _template;

	private readonly Path _star;

	private readonly Grid _ring;

	private readonly Path _arc;

	private readonly RotateTransform _arcRot = new RotateTransform(0.0, 7.0, 7.0);

	private readonly TextBlock _label = new TextBlock
	{
		Text = "AI",
		FontSize = 11.5,
		FontWeight = FontWeights.SemiBold,
		Margin = new Thickness(4.0, 0.0, 0.0, 0.0),
		VerticalAlignment = VerticalAlignment.Center
	};

	private readonly Popup _pop = new Popup
	{
		AllowsTransparency = true,
		PopupAnimation = PopupAnimation.Fade,
		Placement = PlacementMode.Bottom,
		StaysOpen = true,
		VerticalOffset = 6.0
	};

	private readonly DispatcherTimer _popOpen = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(350L)
	};

	private readonly DispatcherTimer _popClose = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(250L)
	};

	private bool _spinning;

	private static ControlTemplate Template0 => _template ?? (_template = (ControlTemplate)XamlReader.Parse("<ControlTemplate TargetType=\"Button\" xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><Grid><Border x:Name=\"Bd\" CornerRadius=\"8\" Background=\"{TemplateBinding Background}\" BorderBrush=\"{TemplateBinding BorderBrush}\" BorderThickness=\"{TemplateBinding BorderThickness}\" Padding=\"{TemplateBinding Padding}\" SnapsToDevicePixels=\"True\"><ContentPresenter HorizontalAlignment=\"Center\" VerticalAlignment=\"Center\"/></Border><Border x:Name=\"Focus\" CornerRadius=\"9\" Margin=\"-2\" BorderThickness=\"2\" BorderBrush=\"{DynamicResource AccentBrush}\" Visibility=\"Collapsed\" IsHitTestVisible=\"False\"/></Grid><ControlTemplate.Triggers><Trigger Property=\"IsKeyboardFocused\" Value=\"True\"><Setter TargetName=\"Focus\" Property=\"Visibility\" Value=\"Visible\"/></Trigger><Trigger Property=\"IsPressed\" Value=\"True\"><Setter TargetName=\"Bd\" Property=\"Opacity\" Value=\"0.8\"/></Trigger></ControlTemplate.Triggers></ControlTemplate>"));

	private static bool IsOn
	{
		get
		{
			SemanticSearchService instance = SemanticSearchService.Instance;
			if (instance.Enabled)
			{
				return instance.State == AiSearchState.Ready;
			}
			return false;
		}
	}

	public event Action Toggled;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public AiSearchButton()
	{
		Template = Template0;
		FocusVisualStyle = null;
		Padding = new Thickness(7.0, 3.0, 8.0, 3.0);
		MinHeight = 24.0;
		BorderThickness = new Thickness(1.0);
		VerticalAlignment = VerticalAlignment.Center;
		Cursor = Cursors.Hand;
		ToolTipService.SetInitialShowDelay(this, 300);
		_star = AiLook.SparkleIcon(12.0);
		Ellipse ellipse = new Ellipse
		{
			Width = 14.0,
			Height = 14.0,
			StrokeThickness = 2.0
		};
		ellipse.SetResourceReference(Shape.StrokeProperty, "LineBrush");
		_arc = new Path
		{
			Width = 14.0,
			Height = 14.0,
			StrokeThickness = 2.0,
			StrokeStartLineCap = PenLineCap.Round,
			StrokeEndLineCap = PenLineCap.Round,
			Stroke = AiLook.Gradient(),
			RenderTransform = _arcRot
		};
		_ring = new Grid
		{
			Width = 14.0,
			Height = 14.0,
			Visibility = Visibility.Collapsed
		};
		_ring.Children.Add(ellipse);
		_ring.Children.Add(_arc);
		Grid grid = new Grid
		{
			Width = 14.0,
			Height = 14.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		grid.Children.Add(_star);
		grid.Children.Add(_ring);
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel.Children.Add(grid);
		stackPanel.Children.Add(_label);
		Content = stackPanel;
		Click += (object _, RoutedEventArgs __) =>
		{
			ClosePop();
			AiSearchDialogs.Toggle(AiLook.DialogOwner(this));
			Toggled?.Invoke();
		};
		Loaded += (object _, RoutedEventArgs __) =>
		{
			SemanticSearchService.Instance.Changed -= Paint;
			SemanticSearchService.Instance.Changed += Paint;
			Paint();
		};
		Unloaded += (object _, RoutedEventArgs __) =>
		{
			SemanticSearchService.Instance.Changed -= Paint;
			ClosePop();
			StopSpin();
		};
		MouseEnter += (object _, MouseEventArgs __) =>
		{
			PaintHover();
			_popClose.Stop();
			if (IsOn)
			{
				_popOpen.Start();
			}
		};
		MouseLeave += (object _, MouseEventArgs __) =>
		{
			PaintHover();
			_popOpen.Stop();
			_popClose.Start();
		};
		_popOpen.Tick += (object? _, EventArgs __) =>
		{
			_popOpen.Stop();
			if (IsOn && IsMouseOver)
			{
				OpenPop();
			}
		};
		_popClose.Tick += (object? _, EventArgs __) =>
		{
			_popClose.Stop();
			if (!IsMouseOver)
			{
				UIElement child = _pop.Child;
				if (child == null || !child.IsMouseOver)
				{
					ClosePop();
				}
			}
		};
		_pop.PlacementTarget = this;
	}

	private void PaintHover()
	{
		if (!IsOn)
		{
			if (IsMouseOver)
			{
				SetResourceReference(Control.BackgroundProperty, "Surface2Brush");
			}
			else
			{
				Background = Brushes.Transparent;
			}
		}
	}

	private void Paint()
	{
		SemanticSearchService instance = SemanticSearchService.Instance;
		bool busy = instance.Busy;
		bool isOn = IsOn;
		string text = ((instance.Progress >= 0.0) ? $"{Math.Round(instance.Progress * 100.0)}" : "");
		_star.Visibility = (busy ? Visibility.Collapsed : Visibility.Visible);
		_ring.Visibility = ((!busy) ? Visibility.Collapsed : Visibility.Visible);
		if (busy)
		{
			PaintProgress(instance.Progress);
		}
		else
		{
			StopSpin();
		}
		if (isOn)
		{
			Background = AiLook.Gradient();
			BorderBrush = Brushes.Transparent;
			_star.Fill = Brushes.White;
			_label.Foreground = Brushes.White;
		}
		else
		{
			PaintHover();
			SetResourceReference(Control.BorderBrushProperty, "LineBrush");
			_star.Fill = ((instance.State == AiSearchState.Error) ? ((Brush)(TryFindResource("WarnBrush") ?? Brushes.Orange)) : AiLook.Gradient());
			_label.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		}
		if (!isOn)
		{
			ClosePop();
		}
		string value;
		string text2;
		switch (instance.State)
		{
		case AiSearchState.Downloading:
			value = ((text.Length > 0) ? L("Tìm bằng AI: đang tải " + text + "%", "AI search: downloading " + text + "%") : L("Tìm bằng AI: đang tải", "AI search: downloading"));
			text2 = ((text.Length > 0) ? L("Đang tải model AI… " + text + "%\nBấm để huỷ (phần đã tải được giữ lại để lần sau tải tiếp).", "Downloading the AI model… " + text + "%\nClick to cancel (the downloaded part is kept to resume later).") : L("Đang tải model AI…\nBấm để huỷ (phần đã tải được giữ lại để lần sau tải tiếp).", "Downloading the AI model…\nClick to cancel (the downloaded part is kept to resume later)."));
			break;
		case AiSearchState.Indexing:
			value = ((text.Length > 0) ? L("Tìm bằng AI: đang chuẩn bị " + text + "%", "AI search: preparing " + text + "%") : L("Tìm bằng AI: đang chuẩn bị", "AI search: preparing"));
			text2 = ((text.Length > 0) ? L("Đang chuẩn bị chỉ mục AI… " + text + "%\nBấm để huỷ (phần đã tính được giữ lại để lần sau làm tiếp).", "Preparing the AI index… " + text + "%\nClick to cancel (finished work is kept to resume later).") : L("Đang chuẩn bị chỉ mục AI…\nBấm để huỷ (phần đã tính được giữ lại để lần sau làm tiếp).", "Preparing the AI index…\nClick to cancel (finished work is kept to resume later)."));
			break;
		case AiSearchState.Ready:
			if (instance.Enabled)
			{
				value = L("Tìm bằng AI: đang bật", "AI search: on");
				text2 = null;
				break;
			}
			goto default;
		case AiSearchState.Error:
			value = L("Tìm bằng AI: lỗi", "AI search: error");
			text2 = instance.Error + "\n" + L("Bấm để thử lại.", "Click to try again.");
			break;
		default:
			value = L("Tìm bằng AI: đang tắt", "AI search: off");
			text2 = L("Tìm bằng AI: gõ theo nghĩa, không cần đúng tên.\nChạy trên máy này, câu tìm không gửi đi đâu. Bấm để bật.", "AI search: type what you mean, no exact name needed.\nRuns on this PC; searches are never sent. Click to turn on.");
			break;
		}
		AutomationProperties.SetName(this, value);
		AutomationProperties.SetHelpText(this, text2 ?? L("Bấm để tắt tìm bằng AI.", "Click to turn off AI search."));
		ToolTip = text2;
	}

	private void PaintProgress(double p)
	{
		if (p < 0.0 || p >= 1.0)
		{
			_arc.Data = Arc(0.28);
			if (!_spinning)
			{
				_spinning = true;
				_arcRot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0.0, 360.0, TimeSpan.FromSeconds(1L))
				{
					RepeatBehavior = RepeatBehavior.Forever
				});
			}
		}
		else
		{
			StopSpin();
			_arc.Data = Arc(Math.Max(0.02, p));
		}
	}

	private void StopSpin()
	{
		if (_spinning)
		{
			_spinning = false;
			_arcRot.BeginAnimation(RotateTransform.AngleProperty, null);
			_arcRot.Angle = 0.0;
		}
	}

	private static Geometry Arc(double frac)
	{
		double num = Math.Min(frac, 0.999) * 2.0 * Math.PI;
		Point point = new Point(7.0 + 6.0 * Math.Sin(num), 7.0 - 6.0 * Math.Cos(num));
		PathFigure pathFigure = new PathFigure
		{
			StartPoint = new Point(7.0, 1.0),
			IsClosed = false,
			IsFilled = false
		};
		pathFigure.Segments.Add(new ArcSegment(point, new Size(6.0, 6.0), 0.0, frac > 0.5, SweepDirection.Clockwise, isStroked: true));
		PathGeometry pathGeometry = new PathGeometry();
		pathGeometry.Figures.Add(pathFigure);
		pathGeometry.Freeze();
		return pathGeometry;
	}

	private void OpenPop()
	{
		_pop.Child = BuildPop();
		_pop.IsOpen = true;
	}

	private void ClosePop()
	{
		_popOpen.Stop();
		_popClose.Stop();
		if (_pop.IsOpen)
		{
			_pop.IsOpen = false;
		}
	}

	private UIElement BuildPop()
	{
		StackPanel stackPanel = new StackPanel
		{
			MaxWidth = 300.0
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		stackPanel2.Children.Add(AiLook.SparkleIcon(14.0));
		TextBlock textBlock = new TextBlock
		{
			Text = L("Tìm bằng AI đang bật", "AI search is on"),
			FontWeight = FontWeights.SemiBold,
			FontSize = 13.5,
			Margin = new Thickness(7.0, 0.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		stackPanel2.Children.Add(textBlock);
		stackPanel.Children.Add(stackPanel2);
		string[] array = new string[3]
		{
			L("Gõ theo nghĩa, không cần đúng tên: \"làm ảnh\" ra phần mềm chỉnh ảnh.", "Type what you mean, no exact name needed: \"photo editing\" finds image editors."),
			L("Kết quả khớp tên luôn đứng trước, gợi ý AI có nhãn ✦ xếp sau.", "Name matches always come first; AI suggestions marked ✦ follow."),
			L("Chạy trên máy này, câu tìm không gửi đi đâu.", "Runs on this PC; your searches are never sent.")
		};
		foreach (string text in array)
		{
			TextBlock textBlock2 = new TextBlock
			{
				Text = text,
				TextWrapping = TextWrapping.Wrap,
				FontSize = 12.5,
				Margin = new Thickness(0.0, 0.0, 0.0, 3.0)
			};
			textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			stackPanel.Children.Add(textBlock2);
		}
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		stackPanel3.Children.Add(Link(L("Tắt AI", "Turn off AI"), () =>
		{
			SemanticSearchService.Instance.TurnOff();
		}));
		stackPanel3.Children.Add(Link(L("Gỡ AI", "Remove AI"), () =>
		{
			SemanticSearchService.Instance.RemoveAsync(AiLook.DialogOwner(this));
		}));
		stackPanel.Children.Add(stackPanel3);
		Border border = new Border
		{
			Child = stackPanel,
			CornerRadius = new CornerRadius(12.0),
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(14.0, 12.0, 14.0, 12.0),
			Margin = new Thickness(10.0, 4.0, 10.0, 14.0),
			Effect = new DropShadowEffect
			{
				BlurRadius = 18.0,
				ShadowDepth = 4.0,
				Direction = 270.0,
				Opacity = 0.25
			}
		};
		border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border.BorderBrush = AiLook.Gradient(0.6);
		border.MouseLeave += (object _, MouseEventArgs __) =>
		{
			_popClose.Start();
		};
		border.MouseEnter += (object _, MouseEventArgs __) =>
		{
			_popClose.Stop();
		};
		Window window = Window.GetWindow(this);
		if (window != null)
		{
			TextElement.SetFontFamily(border, window.FontFamily);
			TextOptions.SetTextFormattingMode(border, TextOptions.GetTextFormattingMode(window));
		}
		return border;
	}

	private Button Link(string text, Action act)
	{
		TextBlock t = new TextBlock
		{
			Text = text,
			FontSize = 12.5,
			FontWeight = FontWeights.SemiBold
		};
		t.SetResourceReference(TextBlock.ForegroundProperty, "LinkBrush");
		Button button = new Button
		{
			Content = t,
			Cursor = Cursors.Hand,
			Margin = new Thickness(0.0, 0.0, 16.0, 0.0),
			Padding = new Thickness(0.0),
			Background = Brushes.Transparent,
			BorderThickness = new Thickness(0.0),
			Template = (ControlTemplate)XamlReader.Parse("<ControlTemplate TargetType=\"Button\" xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"><ContentPresenter/></ControlTemplate>")
		};
		AutomationProperties.SetName(button, text);
		button.MouseEnter += (object _, MouseEventArgs __) =>
		{
			t.TextDecorations = TextDecorations.Underline;
		};
		button.MouseLeave += (object _, MouseEventArgs __) =>
		{
			t.TextDecorations = null;
		};
		button.Click += (object _, RoutedEventArgs __) =>
		{
			ClosePop();
			act();
		};
		return button;
	}
}
