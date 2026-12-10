using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using SysInfoWpf.Controls;
using SysInfoWpf.Services.LunarClock;

namespace SysInfoWpf.Services;

internal sealed class ReminderCard : Window
{
	private static readonly List<ReminderCard> Open = new List<ReminderCard>();

	private TextBox _amount;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static void Show(string title, string body, bool today, string icon = "\ud83d\udd14")
	{
		try
		{
			new ReminderCard(title, body, today, icon).Show();
			HealthSettings health = LunarReminderStore.Cached().Health;
			if (health == null || health.Sound)
			{
				HealthSound.PlayId(health?.DateSound, HealthSound.ToneForIcon(icon));
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("ReminderCard.Show", ex);
		}
	}

	public static void ShowHealth(HealthKind k, HealthCardText t, Action onDone, bool sound, string soundId = null)
	{
		try
		{
			new ReminderCard(t.Title, t.Body, today: false, t.Icon, k, t, onDone, sound).Show();
			if (sound)
			{
				HealthSound.PlayId(soundId ?? HealthSound.IdFor(k, LunarReminderStore.Cached().Health), HealthSound.ToneFor(k));
			}
			HealthSettings health = LunarReminderStore.Cached().Health;
			if (health != null && health.Speak)
			{
				HealthSpeech.Speak(t.Title + ". " + t.Body, LanguageManager.IsEnglish, sound ? 1900 : 0);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("ReminderCard.ShowHealth", ex);
		}
	}

	private ReminderCard(string title, string body, bool today, string icon, HealthKind? health = null, HealthCardText ht = default(HealthCardText), Action onDone = null, bool sound = true)
	{
		ReminderCard reminderCard = this;
		WindowStyle = WindowStyle.None;
		AllowsTransparency = true;
		Background = Brushes.Transparent;
		ResizeMode = ResizeMode.NoResize;
		ShowInTaskbar = false;
		Topmost = true;
		ShowActivated = false;
		SizeToContent = SizeToContent.WidthAndHeight;
		Title = title;
		bool flag = true;
		try
		{
			flag = TrayIconRenderer.IsTaskbarLight();
		}
		catch (Exception)
		{
		}
		Brush brush = new SolidColorBrush(flag ? Color.FromRgb(byte.MaxValue, 253, 248) : Color.FromRgb(43, 43, 43));
		Brush brush2 = new SolidColorBrush(flag ? Color.FromRgb(32, 32, 32) : Color.FromRgb(242, 242, 242));
		Brush brush3 = new SolidColorBrush(flag ? Color.FromRgb(95, 95, 95) : Color.FromRgb(187, 187, 187));
		Brush brush4 = new SolidColorBrush(Color.FromRgb(198, 40, 40));
		Brush brush5 = new SolidColorBrush(flag ? Color.FromRgb(227, 217, 200) : Color.FromRgb(69, 69, 69));
		StackPanel stackPanel = new StackPanel
		{
			Width = 340.0
		};
		TextElement.SetFontFamily(stackPanel, new FontFamily("Segoe UI Variable Text, Segoe UI, Tahoma"));
		DockPanel dockPanel = new DockPanel();
		TextBlock textBlock = new TextBlock
		{
			Text = "✕",
			FontSize = 13.0,
			Foreground = brush3,
			Cursor = Cursors.Hand,
			ToolTip = L("Đóng", "Close"),
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
		};
		textBlock.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			reminderCard.CloseCard();
		};
		DockPanel.SetDock(textBlock, Dock.Right);
		dockPanel.Children.Add(textBlock);
		dockPanel.Children.Add(new TextBlock
		{
			Text = (health.HasValue ? ("\ud83d\udc9a " + L("Nhắc sức khỏe", "Health reminder")) : ((today ? "\ud83d\udd14 " : "\ud83d\udcc5 ") + L("Lịch vạn niên · nhắc ngày", "Calendar reminder"))),
			FontSize = 11.5,
			Foreground = brush3
		});
		stackPanel.Children.Add(dockPanel);
		Brush brush6 = (today ? brush4 : ((health == HealthKind.Water) ? new SolidColorBrush(flag ? Color.FromRgb(21, 101, 192) : Color.FromRgb(100, 181, 246)) : (health.HasValue ? new SolidColorBrush(flag ? Color.FromRgb(46, 125, 50) : Color.FromRgb(129, 199, 132)) : new SolidColorBrush(flag ? Color.FromRgb(224, 106, 0) : Color.FromRgb(byte.MaxValue, 160, 64)))));
		Color color = ((SolidColorBrush)brush6).Color;
		Border element = new Border
		{
			Width = 48.0,
			Height = 48.0,
			CornerRadius = new CornerRadius(12.0),
			BorderBrush = brush6,
			BorderThickness = new Thickness(1.6),
			Background = new SolidColorBrush(Color.FromArgb(42, color.R, color.G, color.B)),
			VerticalAlignment = VerticalAlignment.Top,
			Margin = new Thickness(0.0, 6.0, 12.0, 0.0),
			Child = new TextBlock
			{
				Text = icon,
				FontSize = 24.0,
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			}
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Children = { (UIElement)new TextBlock
			{
				Text = title,
				FontSize = 16.0,
				FontWeight = FontWeights.Bold,
				Foreground = (today ? brush4 : brush2),
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
			} }
		};
		TextBlock bodyTb = new TextBlock
		{
			Text = body,
			FontSize = 13.0,
			Foreground = brush2,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		stackPanel2.Children.Add(bodyTb);
		Border track = new Border
		{
			Height = 6.0,
			CornerRadius = new CornerRadius(3.0),
			Background = brush5,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
			Visibility = Visibility.Collapsed
		};
		Border fill = new Border
		{
			Height = 6.0,
			CornerRadius = new CornerRadius(3.0),
			Background = brush6,
			HorizontalAlignment = HorizontalAlignment.Left,
			Width = 0.0
		};
		track.Child = fill;
		stackPanel2.Children.Add(track);
		Grid grid = new Grid
		{
			ColumnDefinitions = 
			{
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
		Grid.SetColumn(stackPanel2, 1);
		grid.Children.Add(element);
		grid.Children.Add(stackPanel2);
		stackPanel.Children.Add(grid);
		StackPanel btns = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		FrameworkElement panel = null;
		panel = SnoozePanel(SnoozeAt, brush2, brush3, brush5, brush6, brush, TogglePanel);
		panel.Visibility = Visibility.Collapsed;
		Border border = Btn(health.HasValue ? L("Để sau", "Later") : L("Nhắc lại sau 1 giờ", "Remind in 1 hour"), primary: false, () =>
		{
			SnoozeAt(DateTime.Now.AddHours(1.0));
		}, brush2, brush5);
		border.ToolTip = L("Giữ chuột hoặc bấm ▾ để chọn nhắc lại sau bao lâu", "Hold or click ▾ to pick when to remind again");
		DispatcherTimer hold = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(500L)
		};
		bool held = false;
		hold.Tick += (object? s, EventArgs e) =>
		{
			hold.Stop();
			held = true;
			TogglePanel();
		};
		border.PreviewMouseLeftButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			held = false;
			hold.Start();
		};
		border.PreviewMouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			hold.Stop();
			if (held)
			{
				held = false;
				e.Handled = true;
			}
		};
		border.MouseLeave += (object s, MouseEventArgs e) =>
		{
			hold.Stop();
		};
		border.MouseRightButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			e.Handled = true;
			TogglePanel();
		};
		btns.Children.Add(border);
		Border border2 = Btn("▾", primary: false, TogglePanel, brush2, brush5);
		border2.Margin = new Thickness(2.0, 0.0, 0.0, 0.0);
		border2.ToolTip = L("Chọn nhắc lại sau bao lâu", "Pick when to remind again");
		btns.Children.Add(border2);
		Action stopAction = null;
		Border stop = Btn(L("‹ Quay lại", "‹ Back"), primary: false, () =>
		{
			stopAction?.Invoke();
		}, brush2, brush5);
		stop.HorizontalAlignment = HorizontalAlignment.Right;
		stop.Margin = new Thickness(0.0, 10.0, 0.0, 0.0);
		stop.Visibility = Visibility.Collapsed;
		if (health.HasValue)
		{
			HealthKind kind = health.Value;
			btns.Children.Add(Btn(L("Cài đặt", "Settings"), primary: false, () =>
			{
				reminderCard.CloseCard();
				LunarToolsWindow.Open(LunarToolsWindow.Tab.Health);
			}, brush2, brush5));
			btns.Children.Add(Btn(ht.Action ?? L("Đã biết", "Got it"), primary: true, () =>
			{
				if (ht.Countdown <= 0)
				{
					onDone?.Invoke();
					reminderCard.CloseCard();
				}
				else
				{
					btns.Visibility = Visibility.Collapsed;
					panel.Visibility = Visibility.Collapsed;
					track.Visibility = Visibility.Visible;
					stop.Visibility = Visibility.Visible;
					int total = ht.Countdown;
					int left = total;
					bool en = LanguageManager.IsEnglish;
					bodyTb.Text = HealthLogic.CountdownText(kind, left, total, en);
					DispatcherTimer tick = new DispatcherTimer
					{
						Interval = TimeSpan.FromSeconds(1L)
					};
					reminderCard.Closed += (object? s0, EventArgs e0) =>
					{
						tick.Stop();
					};
					stopAction = () =>
					{
						tick.Stop();
						stop.Visibility = Visibility.Collapsed;
						track.Visibility = Visibility.Collapsed;
						fill.Width = 0.0;
						bodyTb.Text = body;
						btns.Visibility = Visibility.Visible;
					};
					tick.Tick += (object? s, EventArgs e) =>
					{
						left--;
						fill.Width = track.ActualWidth * (double)(total - left) / (double)total;
						if (left > 0)
						{
							bodyTb.Text = HealthLogic.CountdownText(kind, left, total, en);
						}
						else
						{
							tick.Stop();
							stop.Visibility = Visibility.Collapsed;
							if (sound)
							{
								HealthSound.Play(HealthSound.Tone.Chime);
							}
							bodyTb.Text = L("Xong! Làm tốt lắm, quay lại làm việc nhé.", "Done! Nice work, back to it.");
							onDone?.Invoke();
							DispatcherTimer bye = new DispatcherTimer
							{
								Interval = TimeSpan.FromSeconds(2.5)
							};
							bye.Tick += (object? obj, EventArgs e2) =>
							{
								bye.Stop();
								reminderCard.CloseCard();
							};
							bye.Start();
						}
					};
					tick.Start();
				}
			}, Brushes.White, brush6));
		}
		else
		{
			btns.Children.Add(Btn(L("Mở lịch", "Open calendar"), primary: false, () =>
			{
				reminderCard.CloseCard();
				try
				{
					LunarCalendarWindow.ShowFor(null);
				}
				catch (Exception ex2)
				{
					Diag.Silent("ReminderCard.Open", ex2);
				}
			}, brush2, brush5));
			btns.Children.Add(Btn(L("Đã biết", "Got it"), primary: true, CloseCard, Brushes.White, brush4));
		}
		stackPanel.Children.Add(btns);
		stackPanel.Children.Add(stop);
		stackPanel.Children.Add(panel);
		Content = new Border
		{
			Background = brush,
			BorderBrush = brush6,
			BorderThickness = new Thickness(5.0, 1.5, 1.5, 1.5),
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(16.0, 12.0, 16.0, 12.0),
			Margin = new Thickness(12.0),
			Child = stackPanel,
			Effect = new DropShadowEffect
			{
				BlurRadius = 16.0,
				ShadowDepth = 2.0,
				Opacity = 0.35,
				Color = Colors.Black
			}
		};
		Loaded += (object s, RoutedEventArgs e) =>
		{
			Open.Add(reminderCard);
			reminderCard.Place();
			DoubleAnimation animation = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(180L));
			reminderCard.BeginAnimation(UIElement.OpacityProperty, animation);
		};
		if (health.HasValue)
		{
			HealthSettings health2 = LunarReminderStore.Cached().Health;
			if (health2 != null && health2.AutoClose)
			{
				DispatcherTimer auto = new DispatcherTimer
				{
					Interval = TimeSpan.FromSeconds(60L)
				};
				auto.Tick += (object? s, EventArgs e) =>
				{
					if (!reminderCard.IsMouseOver && panel.Visibility != Visibility.Visible && stop.Visibility != Visibility.Visible)
					{
						auto.Stop();
						reminderCard.CloseCard();
					}
				};
				MouseLeave += (object s, MouseEventArgs e) =>
				{
					auto.Stop();
					auto.Start();
				};
				Closed += (object? s, EventArgs e) =>
				{
					auto.Stop();
				};
				auto.Start();
			}
		}
		Closed += (object? s, EventArgs e) =>
		{
			Open.Remove(reminderCard);
			foreach (ReminderCard item in Open)
			{
				item.Place();
			}
		};
		SizeChanged += (object s, SizeChangedEventArgs e) =>
		{
			if (reminderCard.IsLoaded)
			{
				foreach (ReminderCard item2 in Open)
				{
					item2.Place();
				}
			}
		};
		void SnoozeAt(DateTime at)
		{
			LunarReminderStore.AddSnooze(new ReminderSnooze
			{
				At = at,
				Title = title,
				Body = body,
				Today = today,
				Icon = icon,
				Health = health
			});
			try
			{
				LunarClockHost.EnsureForReminders();
			}
			catch (Exception ex2)
			{
				Diag.Silent("ReminderCard.Ensure", ex2);
			}
			reminderCard.CloseCard();
		}
		void TogglePanel()
		{
			bool flag2 = panel.Visibility != Visibility.Visible;
			panel.Visibility = ((!flag2) ? Visibility.Collapsed : Visibility.Visible);
			btns.Visibility = (flag2 ? Visibility.Collapsed : Visibility.Visible);
			if (flag2)
			{
				try
				{
					reminderCard.Activate();
				}
				catch (Exception)
				{
				}
				reminderCard._amount?.Focus();
				reminderCard._amount?.SelectAll();
			}
		}
	}

	private Border Btn(string text, bool primary, Action act, Brush fg, Brush bgOrBorder)
	{
		Border b = new Border
		{
			CornerRadius = new CornerRadius(6.0),
			Padding = new Thickness(12.0, 5.0, 12.0, 6.0),
			Margin = new Thickness(6.0, 0.0, 0.0, 0.0),
			Cursor = Cursors.Hand,
			Background = (primary ? bgOrBorder : Brushes.Transparent),
			BorderBrush = bgOrBorder,
			BorderThickness = new Thickness(1.0),
			Child = new TextBlock
			{
				Text = text,
				FontSize = 12.5,
				FontWeight = FontWeights.SemiBold,
				Foreground = fg
			}
		};
		b.MouseEnter += (object s, MouseEventArgs e) =>
		{
			b.Opacity = 0.85;
		};
		b.MouseLeave += (object s, MouseEventArgs e) =>
		{
			b.Opacity = 1.0;
		};
		b.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			e.Handled = true;
			act();
		};
		return b;
	}

	private FrameworkElement SnoozePanel(Action<DateTime> snoozeAt, Brush fg, Brush muted, Brush border, Brush accent, Brush bg, Action back)
	{
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		stackPanel.Children.Add(new Border
		{
			Height = 1.0,
			Background = border,
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		});
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		Border border2 = Btn(L("‹ Quay lại", "‹ Back"), primary: false, back, fg, border);
		border2.Margin = new Thickness(0.0);
		DockPanel.SetDock(border2, Dock.Right);
		dockPanel.Children.Add(border2);
		dockPanel.Children.Add(new TextBlock
		{
			Text = L("Nhắc lại sau", "Remind me again in"),
			FontSize = 12.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = muted,
			VerticalAlignment = VerticalAlignment.Center
		});
		stackPanel.Children.Add(dockPanel);
		WrapPanel quick = new WrapPanel();
		Quick(L("15 phút", "15 min"), 15, SnoozeUnit.Minutes);
		Quick(L("30 phút", "30 min"), 30, SnoozeUnit.Minutes);
		Quick(L("3 giờ", "3 hours"), 3, SnoozeUnit.Hours);
		Quick(L("1 ngày", "1 day"), 1, SnoozeUnit.Days);
		Quick(L("3 ngày", "3 days"), 3, SnoozeUnit.Days);
		Quick(L("1 tuần", "1 week"), 7, SnoozeUnit.Days);
		stackPanel.Children.Add(quick);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		stackPanel2.Children.Add(new TextBlock
		{
			Text = L("Sau", "In"),
			FontSize = 13.0,
			Foreground = fg,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		});
		_amount = new TextBox
		{
			Text = "2",
			Width = 54.0,
			FontSize = 13.5,
			Padding = new Thickness(6.0, 3.0, 6.0, 3.0),
			Background = bg,
			Foreground = fg,
			BorderBrush = border,
			CaretBrush = fg,
			VerticalContentAlignment = VerticalAlignment.Center,
			HorizontalContentAlignment = HorizontalAlignment.Center,
			MaxLength = 5
		};
		_amount.PreviewTextInput += (object s, TextCompositionEventArgs e) =>
		{
			e.Handled = !e.Text.All(char.IsDigit);
		};
		stackPanel2.Children.Add(_amount);
		SnoozeUnit unit = SnoozeUnit.Hours;
		List<(SnoozeUnit U, Border B)> units = new List<(SnoozeUnit, Border)>();
		(SnoozeUnit, string)[] array = new (SnoozeUnit, string)[3]
		{
			(SnoozeUnit.Minutes, L("phút", "min")),
			(SnoozeUnit.Hours, L("giờ", "hours")),
			(SnoozeUnit.Days, L("ngày", "days"))
		};
		for (int num = 0; num < array.Length; num++)
		{
			(SnoozeUnit, string) tuple = array[num];
			SnoozeUnit item = tuple.Item1;
			string item2 = tuple.Item2;
			Border border3 = Chip(item2, fg, border, primary: false);
			border3.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);
			SnoozeUnit uu = item;
			border3.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
			{
				e.Handled = true;
				unit = uu;
				Paint();
			};
			units.Add((item, border3));
			stackPanel2.Children.Add(border3);
		}
		Paint();
		TextBlock msg = new TextBlock
		{
			FontSize = 12.0,
			Foreground = new SolidColorBrush(Color.FromRgb(198, 40, 40)),
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
			Visibility = Visibility.Collapsed
		};
		Border border4 = Btn(L("Nhắc", "Remind"), primary: true, Go, Brushes.White, accent);
		border4.Margin = new Thickness(10.0, 0.0, 0.0, 0.0);
		stackPanel2.Children.Add(border4);
		_amount.KeyDown += (object s, KeyEventArgs e) =>
		{
			if (e.Key == Key.Return)
			{
				e.Handled = true;
				Go();
			}
		};
		stackPanel.Children.Add(stackPanel2);
		stackPanel.Children.Add(msg);
		return stackPanel;
		void Go()
		{
			int.TryParse(_amount.Text.Trim(), out var result);
			DateTime? dateTime = ReminderSnoozeLogic.At(DateTime.Now, result, unit);
			if (!dateTime.HasValue)
			{
				msg.Text = L("Nhập số lớn hơn 0, tối đa 60 ngày.", "Enter a number above 0, up to 60 days.");
				msg.Visibility = Visibility.Visible;
			}
			else
			{
				snoozeAt(dateTime.Value);
			}
		}
		void Paint()
		{
			foreach (var item5 in units)
			{
				SnoozeUnit item3 = item5.U;
				Border item4 = item5.B;
				bool flag = item3 == unit;
				item4.Background = (flag ? accent : Brushes.Transparent);
				((TextBlock)item4.Child).Foreground = (flag ? Brushes.White : fg);
				item4.BorderBrush = (flag ? accent : border);
			}
		}
		void Quick(string text, int n, SnoozeUnit u)
		{
			Border border5 = Chip(text, fg, border, primary: false);
			border5.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
			{
				e.Handled = true;
				DateTime? dateTime = ReminderSnoozeLogic.At(DateTime.Now, n, u);
				if (dateTime.HasValue)
				{
					snoozeAt(dateTime.Value);
				}
			};
			quick.Children.Add(border5);
		}
	}

	private static Border Chip(string text, Brush fg, Brush border, bool primary)
	{
		Border b = new Border
		{
			CornerRadius = new CornerRadius(12.0),
			Padding = new Thickness(10.0, 3.0, 10.0, 4.0),
			Margin = new Thickness(0.0, 0.0, 6.0, 6.0),
			Cursor = Cursors.Hand,
			BorderBrush = border,
			BorderThickness = new Thickness(1.0),
			Background = Brushes.Transparent,
			VerticalAlignment = VerticalAlignment.Center,
			Child = new TextBlock
			{
				Text = text,
				FontSize = 12.5,
				FontWeight = FontWeights.SemiBold,
				Foreground = fg
			}
		};
		b.MouseEnter += (object s, MouseEventArgs e) =>
		{
			b.Opacity = 0.8;
		};
		b.MouseLeave += (object s, MouseEventArgs e) =>
		{
			b.Opacity = 1.0;
		};
		return b;
	}

	private void CloseCard()
	{
		try
		{
			Close();
		}
		catch (Exception)
		{
		}
	}

	private void Place()
	{
		Rect workAreaDips = DialogSizing.GetWorkAreaDips(this);
		bool flag = TaskbarDock.GetEdge() == TaskbarEdge.Top;
		double num = 0.0;
		foreach (ReminderCard item in Open)
		{
			if (item == this)
			{
				break;
			}
			num += item.ActualHeight;
		}
		Left = Math.Max(workAreaDips.Left, workAreaDips.Right - ActualWidth);
		Top = (flag ? Math.Min(workAreaDips.Top + num, Math.Max(workAreaDips.Top, workAreaDips.Bottom - ActualHeight)) : Math.Max(workAreaDips.Top, workAreaDips.Bottom - num - ActualHeight));
	}
}
