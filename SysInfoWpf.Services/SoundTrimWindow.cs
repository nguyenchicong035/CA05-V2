using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SysInfoWpf.Services;

internal sealed class SoundTrimWindow : Window
{
	private readonly byte[] _wav;

	private readonly double _len;

	private readonly Slider _from = new Slider();

	private readonly Slider _to = new Slider();

	private readonly TextBlock _fromTb = new TextBlock();

	private readonly TextBlock _toTb = new TextBlock();

	private readonly TextBlock _lenTb = new TextBlock();

	private readonly Canvas _wave = new Canvas
	{
		Height = 96.0,
		ClipToBounds = true
	};

	private readonly Rectangle _sel = new Rectangle
	{
		IsHitTestVisible = false
	};

	private readonly TextBox _name = new TextBox();

	private double[] _peaks = Array.Empty<double>();

	public string SavedName { get; private set; }

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public SoundTrimWindow(byte[] wav, string suggestedName)
	{
		_wav = wav;
		_len = HealthSound.ReadWav(wav)?.Seconds ?? 0.0;
		Title = L("Cắt âm thanh", "Trim sound");
		Width = 640.0;
		SizeToContent = SizeToContent.Height;
		ResizeMode = ResizeMode.NoResize;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		try
		{
			Resources.MergedDictionaries.Add(new ResourceDictionary
			{
				Source = new Uri("pack://application:,,,/Themes/ToolsLook.xaml")
			});
		}
		catch (Exception)
		{
		}
		SetResourceReference(Control.BackgroundProperty, "WindowBgBrush");
		SetResourceReference(Control.ForegroundProperty, "TextBrush");
		if (TryFindResource("UiFont") is FontFamily fontFamily)
		{
			FontFamily = fontFamily;
		}
		FontSize = 14.0;
		Win11Chrome.Apply(this);
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(22.0, 18.0, 22.0, 20.0)
		};
		TextBlock element = new TextBlock
		{
			Text = L("Chọn đoạn muốn dùng làm âm báo", "Pick the part to use as the alert"),
			FontSize = 18.0,
			FontWeight = FontWeights.Bold
		};
		stackPanel.Children.Add(element);
		stackPanel.Children.Add(Muted(L($"Dài {Sec(_len)}. Kéo 2 mốc Từ / Đến, nên chọn 2–10 giây (tối đa {30.0:0} giây).", $"Length {Sec(_len)}. Drag From / To; 2–10 seconds works best (max {30.0:0} seconds)."), new Thickness(0.0, 4.0, 0.0, 12.0)));
		Border border = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(0.0),
			BorderThickness = new Thickness(1.0),
			Child = _wave,
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		_sel.SetResourceReference(Shape.FillProperty, "AccentSoftBrush");
		_wave.SizeChanged += (object s, SizeChangedEventArgs e) =>
		{
			DrawWave();
		};
		_wave.MouseLeftButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			SetNearest(e.GetPosition(_wave).X / Math.Max(1.0, _wave.ActualWidth) * _len);
		};
		stackPanel.Children.Add(border);
		Slider[] array = new Slider[2] { _from, _to };
		foreach (Slider obj in array)
		{
			obj.Minimum = 0.0;
			obj.Maximum = Math.Max(0.1, _len);
			obj.SmallChange = 0.1;
			obj.LargeChange = 1.0;
			obj.IsMoveToPointEnabled = true;
		}
		_from.Value = 0.0;
		_to.Value = Math.Min(_len, 10.0);
		stackPanel.Children.Add(Row(L("Từ", "From"), _from, _fromTb));
		stackPanel.Children.Add(Row(L("Đến", "To"), _to, _toTb));
		_lenTb.FontWeight = FontWeights.SemiBold;
		_lenTb.Margin = new Thickness(0.0, 2.0, 0.0, 12.0);
		_lenTb.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
		stackPanel.Children.Add(_lenTb);
		_from.ValueChanged += (object s, RoutedPropertyChangedEventArgs<double> e) =>
		{
			if (_from.Value > _to.Value - 0.2)
			{
				_from.Value = Math.Max(0.0, _to.Value - 0.2);
			}
			if (_to.Value - _from.Value > 30.0)
			{
				_to.Value = _from.Value + 30.0;
			}
			Update();
		};
		_to.ValueChanged += (object s, RoutedPropertyChangedEventArgs<double> e) =>
		{
			if (_to.Value < _from.Value + 0.2)
			{
				_to.Value = Math.Min(_len, _from.Value + 0.2);
			}
			if (_to.Value - _from.Value > 30.0)
			{
				_from.Value = _to.Value - 30.0;
			}
			Update();
		};
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 16.0)
		};
		TextBlock element2 = new TextBlock
		{
			Text = L("Tên âm thanh", "Name"),
			Width = 110.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		DockPanel.SetDock(element2, Dock.Left);
		dockPanel.Children.Add(element2);
		_name.Text = suggestedName;
		_name.Padding = new Thickness(8.0, 5.0, 8.0, 5.0);
		dockPanel.Children.Add(_name);
		stackPanel.Children.Add(dockPanel);
		DockPanel dockPanel2 = new DockPanel();
		Button element3 = Btn(L("▶  Nghe đoạn đã chọn", "▶  Play selection"), primary: false, () =>
		{
			HealthSound.PlayBytes(HealthSound.TrimWav(_wav, _from.Value, _to.Value));
		});
		Button element4 = Btn(L("■  Dừng", "■  Stop"), primary: false, HealthSound.Stop);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel2.Children.Add(element3);
		stackPanel2.Children.Add(element4);
		DockPanel.SetDock(stackPanel2, Dock.Left);
		dockPanel2.Children.Add(stackPanel2);
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right
		};
		stackPanel3.Children.Add(Btn(L("Huỷ", "Cancel"), primary: false, () =>
		{
			HealthSound.Stop();
			DialogResult = false;
		}));
		stackPanel3.Children.Add(Btn(L("Lưu âm thanh", "Save sound"), primary: true, SaveClip));
		dockPanel2.Children.Add(stackPanel3);
		stackPanel.Children.Add(dockPanel2);
		Content = stackPanel;
		Update();
		PreviewKeyDown += (object s, KeyEventArgs e) =>
		{
			if (e.Key == Key.Escape)
			{
				HealthSound.Stop();
				DialogResult = false;
			}
		};
		Closed += (object? s, EventArgs e) =>
		{
			HealthSound.Stop();
		};
	}

	private void SaveClip()
	{
		try
		{
			HealthSound.Stop();
			string title = (string.IsNullOrWhiteSpace(_name.Text) ? L("Âm thanh của tôi", "My sound") : _name.Text.Trim());
			SavedName = SoundLibrary.Save(title, HealthSound.TrimWav(_wav, _from.Value, _to.Value));
			DialogResult = true;
		}
		catch (Exception ex)
		{
			Diag.Silent("SoundTrim.Save", ex);
			MessageBox.Show(this, L("Không lưu được âm thanh: ", "Couldn't save the sound: ") + ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
	}

	private void SetNearest(double sec)
	{
		if (Math.Abs(sec - _from.Value) <= Math.Abs(sec - _to.Value))
		{
			_from.Value = Math.Max(0.0, sec);
		}
		else
		{
			_to.Value = Math.Min(_len, sec);
		}
	}

	private void Update()
	{
		_fromTb.Text = Sec(_from.Value);
		_toTb.Text = Sec(_to.Value);
		_lenTb.Text = L("Đoạn đã chọn: " + Sec(_to.Value - _from.Value), "Selection: " + Sec(_to.Value - _from.Value));
		PlaceSel();
	}

	private void DrawWave()
	{
		double actualWidth = _wave.ActualWidth;
		double actualHeight = _wave.ActualHeight;
		if (!(actualWidth < 10.0))
		{
			_wave.Children.Clear();
			_wave.Children.Add(_sel);
			int columns = (int)(actualWidth / 3.0);
			_peaks = HealthSound.Peaks(_wav, columns);
			for (int i = 0; i < _peaks.Length; i++)
			{
				double num = Math.Max(2.0, _peaks[i] * (actualHeight - 12.0));
				Rectangle rectangle = new Rectangle
				{
					Width = 2.0,
					Height = num,
					RadiusX = 1.0,
					RadiusY = 1.0,
					IsHitTestVisible = false
				};
				rectangle.SetResourceReference(Shape.FillProperty, "AccentBrush");
				Canvas.SetLeft(rectangle, i * 3);
				Canvas.SetTop(rectangle, (actualHeight - num) / 2.0);
				_wave.Children.Add(rectangle);
			}
			PlaceSel();
		}
	}

	private void PlaceSel()
	{
		double actualWidth = _wave.ActualWidth;
		if (actualWidth < 10.0 || _len <= 0.0)
		{
			return;
		}
		double num = _from.Value / _len * actualWidth;
		double num2 = _to.Value / _len * actualWidth;
		Canvas.SetLeft(_sel, num);
		_sel.Width = Math.Max(1.0, num2 - num);
		_sel.Height = _wave.ActualHeight;
		for (int i = 1; i < _wave.Children.Count; i++)
		{
			if (_wave.Children[i] is Rectangle rectangle)
			{
				double left = Canvas.GetLeft(rectangle);
				rectangle.Opacity = ((left >= num - 1.0 && left <= num2) ? 1.0 : 0.3);
			}
		}
	}

	private static string Sec(double s)
	{
		return s.ToString("0.0", LanguageManager.Culture) + (LanguageManager.IsEnglish ? " s" : " giây");
	}

	private FrameworkElement Row(string label, Slider sl, TextBlock val)
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = new GridLength(110.0)
				},
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = new GridLength(80.0)
				}
			}
		};
		TextBlock element = new TextBlock
		{
			Text = label,
			VerticalAlignment = VerticalAlignment.Center
		};
		grid.Children.Add(element);
		sl.VerticalAlignment = VerticalAlignment.Center;
		Grid.SetColumn(sl, 1);
		grid.Children.Add(sl);
		val.VerticalAlignment = VerticalAlignment.Center;
		val.TextAlignment = TextAlignment.Right;
		val.FontWeight = FontWeights.SemiBold;
		Grid.SetColumn(val, 2);
		grid.Children.Add(val);
		return grid;
	}

	private TextBlock Muted(string text, Thickness m)
	{
		TextBlock textBlock = new TextBlock
		{
			Text = text,
			TextWrapping = TextWrapping.Wrap,
			Margin = m
		};
		if (TryFindResource("Muted") is Style style)
		{
			textBlock.Style = style;
			textBlock.Margin = m;
		}
		return textBlock;
	}

	private Button Btn(string text, bool primary, Action act)
	{
		Button button = new Button
		{
			Content = text,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			MinWidth = 90.0
		};
		if (TryFindResource(primary ? "BtnMain" : "BtnSoft") is Style style)
		{
			button.Style = style;
		}
		button.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
		button.Click += (object s, RoutedEventArgs e) =>
		{
			act();
		};
		return button;
	}
}
