using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace SysInfoWpf.Services.Ai;

internal sealed class AiSearchBox
{
	private static readonly Duration Anim = TimeSpan.FromMilliseconds(230L);

	private readonly TextBox _box;

	private readonly TextBlock _hint;

	private readonly TextBlock _aiHint;

	private readonly Border _ring;

	private readonly DropShadowEffect _glow;

	private readonly RotateTransform _rot = new RotateTransform(0.0, 0.5, 0.5);

	private readonly FrameworkElement _grow;

	private readonly double _baseWidth;

	private readonly double _growBy;

	private readonly DispatcherTimer _typing = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(1400L)
	};

	private bool? _on;

	private bool _spin;

	public AiSearchButton Button { get; } = new AiSearchButton();

	private bool IsOn
	{
		get
		{
			SemanticSearchService instance = SemanticSearchService.Instance;
			if (instance.Enabled)
			{
				return instance.IsReady;
			}
			return false;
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

	public AiSearchBox(TextBox box, TextBlock hint, Grid ringHost, CornerRadius radius, Thickness ringMargin = default(Thickness), FrameworkElement grow = null, double growBy = 56.0, string aiHint = null)
	{
		_box = box ?? throw new ArgumentNullException("box");
		_hint = hint;
		_grow = grow;
		_growBy = growBy;
		_baseWidth = grow?.Width ?? double.NaN;
		if (_grow != null && !double.IsNaN(_baseWidth))
		{
			_grow.Width = FixedWidth(_baseWidth, _growBy);
		}
		_aiHint = new TextBlock
		{
			Text = (aiHint ?? L("Hỏi bằng lời: phần mềm làm ảnh, máy chạy chậm…", "Ask in plain words: photo editor, slow PC…")),
			IsHitTestVisible = false,
			TextTrimming = TextTrimming.CharacterEllipsis,
			Visibility = Visibility.Collapsed,
			VerticalAlignment = VerticalAlignment.Center
		};
		_aiHint.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		if (hint != null && hint.Parent is Panel panel)
		{
			_aiHint.Margin = hint.Margin;
			_aiHint.FontSize = hint.FontSize;
			_aiHint.VerticalAlignment = hint.VerticalAlignment;
			Grid.SetColumn(_aiHint, Grid.GetColumn(hint));
			Grid.SetRow(_aiHint, Grid.GetRow(hint));
			panel.Children.Insert(panel.Children.IndexOf(hint) + 1, _aiHint);
		}
		else if (box.Parent is Panel panel2)
		{
			_aiHint.Margin = new Thickness(box.Padding.Left + box.BorderThickness.Left + 3.0, 0.0, 0.0, 0.0);
			_aiHint.FontSize = box.FontSize;
			Grid.SetColumn(_aiHint, Grid.GetColumn(box));
			Grid.SetRow(_aiHint, Grid.GetRow(box));
			panel2.Children.Insert(panel2.Children.IndexOf(box) + 1, _aiHint);
		}
		_aiHint.Loaded += (object _, RoutedEventArgs __) =>
		{
			if (_aiHint.Margin.Right < 60.0 && Button.Parent == _aiHint.Parent)
			{
				_aiHint.Margin = new Thickness(_aiHint.Margin.Left, _aiHint.Margin.Top, 64.0, _aiHint.Margin.Bottom);
			}
		};
		LinearGradientBrush linearGradientBrush = AiLook.Gradient(1.0, frozen: false);
		linearGradientBrush.RelativeTransform = _rot;
		_glow = new DropShadowEffect
		{
			Color = Color.FromRgb(139, 92, 246),
			BlurRadius = 12.0,
			ShadowDepth = 0.0,
			Opacity = 0.35
		};
		_ring = new Border
		{
			BorderBrush = linearGradientBrush,
			BorderThickness = new Thickness(1.6),
			CornerRadius = radius,
			Margin = ringMargin,
			IsHitTestVisible = false,
			Opacity = 0.0,
			Effect = _glow,
			SnapsToDevicePixels = true
		};
		if (ringHost != null)
		{
			Grid.SetColumnSpan(_ring, Math.Max(1, ringHost.ColumnDefinitions.Count));
			Grid.SetRowSpan(_ring, Math.Max(1, ringHost.RowDefinitions.Count));
			Panel.SetZIndex(_ring, 50);
			ringHost.Children.Add(_ring);
		}
		Button.Toggled += () =>
		{
			if (_box.IsVisible && _box.IsEnabled && !Button.IsKeyboardFocused)
			{
				_box.Focus();
			}
		};
		Button.PreviewMouseLeftButtonDown += (object _, MouseButtonEventArgs __) =>
		{
			Button.Focusable = false;
		};
		Button.PreviewMouseLeftButtonUp += (object _, MouseButtonEventArgs __) =>
		{
			Button.Dispatcher.BeginInvoke((Action)(() =>
			{
				Button.Focusable = true;
			}), DispatcherPriority.Input);
		};
		_box.TextChanged += (object _, TextChangedEventArgs __) =>
		{
			PaintHint();
			if (_on == true)
			{
				StartSpin();
				_typing.Stop();
				_typing.Start();
			}
		};
		_box.GotKeyboardFocus += (object _, KeyboardFocusChangedEventArgs __) =>
		{
			PaintGlow();
		};
		_box.LostKeyboardFocus += (object _, KeyboardFocusChangedEventArgs __) =>
		{
			PaintGlow();
		};
		_typing.Tick += (object? _, EventArgs __) =>
		{
			_typing.Stop();
			StopSpin();
		};
		_box.Loaded += (object _, RoutedEventArgs __) =>
		{
			SemanticSearchService.Instance.Changed -= Update;
			SemanticSearchService.Instance.Changed += Update;
			Update();
		};
		_box.Unloaded += (object _, RoutedEventArgs __) =>
		{
			SemanticSearchService.Instance.Changed -= Update;
			_typing.Stop();
			StopSpin();
		};
		if (_box.IsLoaded)
		{
			SemanticSearchService.Instance.Changed += Update;
			Update();
		}
	}

	internal static double FixedWidth(double baseWidth, double growBy)
	{
		if (!double.IsNaN(baseWidth))
		{
			return baseWidth + Math.Max(0.0, growBy);
		}
		return double.NaN;
	}

	private void Update()
	{
		bool isOn = IsOn;
		bool flag = !_on.HasValue;
		if (_on != isOn)
		{
			_on = isOn;
			Duration duration = (flag ? new Duration(TimeSpan.Zero) : Anim);
			CubicEase easingFunction = new CubicEase
			{
				EasingMode = EasingMode.EaseOut
			};
			_ring.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(isOn ? 1 : 0, duration)
			{
				EasingFunction = easingFunction
			});
			if (_hint != null)
			{
				_hint.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation((!isOn) ? 1 : 0, duration));
			}
			if (!isOn)
			{
				_typing.Stop();
				StopSpin();
			}
			PaintHint();
			PaintGlow();
		}
	}

	private void PaintHint()
	{
		_aiHint.Visibility = ((_on != true || !string.IsNullOrEmpty(_box.Text)) ? Visibility.Collapsed : Visibility.Visible);
	}

	private void PaintGlow()
	{
		DropShadowEffect glow = _glow;
		double opacity;
		if (_spin)
		{
			opacity = 0.75;
		}
		else
		{
			opacity = (_box.IsKeyboardFocused ? 0.5 : 0.3);
		}
		glow.Opacity = opacity;
	}

	private void StartSpin()
	{
		if (!_spin)
		{
			_spin = true;
			double num = _rot.Angle % 360.0;
			_rot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(num, num + 360.0, TimeSpan.FromSeconds(2.4))
			{
				RepeatBehavior = RepeatBehavior.Forever
			});
			PaintGlow();
		}
	}

	private void StopSpin()
	{
		if (_spin)
		{
			_spin = false;
			double angle = _rot.Angle;
			_rot.BeginAnimation(RotateTransform.AngleProperty, null);
			_rot.Angle = angle;
			PaintGlow();
		}
	}
}
