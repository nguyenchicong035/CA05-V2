using System;
using System.Collections;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using SysInfoWpf.Services;
using SysInfoWpf.Services.AutoUpdate;

namespace SysInfoWpf.Views;

internal sealed class AutoUpdateSettingsPanel : UserControl
{
	private readonly CheckBox _enabled = new CheckBox
	{
		VerticalAlignment = VerticalAlignment.Center,
		Margin = new Thickness(0.0, 0.0, 14.0, 0.0)
	};

	private readonly ComboBox _time = new ComboBox
	{
		Width = 110.0
	};

	private readonly CheckBox _battery = new CheckBox();

	private readonly ComboBox _restore = new ComboBox
	{
		MinWidth = 260.0
	};

	private readonly TextBlock _status = new TextBlock
	{
		TextWrapping = TextWrapping.Wrap,
		FontSize = 12.5,
		Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
	};

	private bool _init;

	private bool _busy;

	private Window Owner => Window.GetWindow(this);

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public AutoUpdateSettingsPanel()
	{
		StackPanel stackPanel = new StackPanel();
		DockPanel dockPanel = new DockPanel();
		_enabled.SetResourceReference(FrameworkElement.StyleProperty, "Switch");
		_enabled.Click += async (object _, RoutedEventArgs __) =>
		{
			await OnToggle();
		};
		DockPanel.SetDock(_enabled, Dock.Left);
		dockPanel.Children.Add(_enabled);
		StackPanel stackPanel2 = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel2.Children.Add(new TextBlock
		{
			Text = L("Tự cập nhật phần mềm nền", "Background app updates"),
			FontSize = 14.5,
			FontWeight = FontWeights.SemiBold
		});
		stackPanel2.Children.Add(Muted(new TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.5,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0),
			Text = L("Mặc định tắt. Khi bật, Windows Task Scheduler chạy CA05 ở chế độ nền mỗi ngày (và 10 phút sau khi đăng nhập) để cập nhật các phần mềm có trong danh mục CA05 đã duyệt, theo chính sách bạn đặt cho từng app (chuột phải thẻ app ở trang Cài phần mềm). Không cập nhật Windows hay driver; không chạy khi đang cài tay, khi pin yếu hay mạng tính phí.", "Off by default. When on, Windows Task Scheduler runs CA05 in the background every day (and 10 minutes after sign-in) to update apps from CA05's approved catalog, following the policy you set for each app (right-click an app card on the Install Software page). Never updates Windows or drivers; skips while you are installing, on low battery or on metered networks.")
		}));
		dockPanel.Children.Add(stackPanel2);
		stackPanel.Children.Add(dockPanel);
		StackPanel stackPanel3 = new StackPanel
		{
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		};
		for (int num = 0; num < 1440; num += 30)
		{
			_time.Items.Add(new ComboBoxItem
			{
				Content = $"{num / 60:00}:{num % 60:00}",
				Tag = num
			});
		}
		_time.SelectionChanged += async (object _, SelectionChangedEventArgs __) =>
		{
			await OnOptionChanged();
		};
		stackPanel3.Children.Add(Row(L("Giờ chạy hằng ngày", "Daily run time"), _time));
		_battery.Content = L("Cho chạy cả khi máy đang dùng pin (không cắm sạc)", "Also run when the PC is on battery (not plugged in)");
		_battery.Click += async (object _, RoutedEventArgs __) =>
		{
			await OnOptionChanged();
		};
		_battery.Margin = new Thickness(0.0, 8.0, 0.0, 0.0);
		stackPanel3.Children.Add(_battery);
		_restore.Items.Add(new ComboBoxItem
		{
			Content = L("Luôn tạo khi cập nhật từ 3 app trở lên", "Always when updating 3 or more apps"),
			Tag = RestorePointMode.AlwaysWhen3Plus
		});
		_restore.Items.Add(new ComboBoxItem
		{
			Content = L("Hỏi mỗi lần (phiên nền không hỏi được nên bỏ qua)", "Ask each time (skipped in background runs)"),
			Tag = RestorePointMode.AskEachTime
		});
		_restore.Items.Add(new ComboBoxItem
		{
			Content = L("Không bao giờ", "Never"),
			Tag = RestorePointMode.Never
		});
		_restore.SelectionChanged += async (object _, SelectionChangedEventArgs __) =>
		{
			await OnOptionChanged();
		};
		stackPanel3.Children.Add(Row(L("Tạo điểm khôi phục trước khi tự cập nhật", "Create a restore point before updating"), _restore));
		stackPanel.Children.Add(stackPanel3);
		Button button = new Button
		{
			Content = L("Làm mới trạng thái", "Refresh status"),
			Padding = new Thickness(12.0, 4.0, 12.0, 4.0),
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0),
			HorizontalAlignment = HorizontalAlignment.Left
		};
		button.Click += async (object _, RoutedEventArgs __) =>
		{
			await RefreshStatus();
		};
		stackPanel.Children.Add(_status);
		stackPanel.Children.Add(button);
		Content = stackPanel;
		Loaded += async (object _, RoutedEventArgs __) =>
		{
			LoadValues();
			await RefreshStatus();
		};
	}

	private static T Muted<T>(T t) where T : FrameworkElement
	{
		t.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		return t;
	}

	private static FrameworkElement Row(string label, FrameworkElement control)
	{
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		DockPanel.SetDock(control, Dock.Right);
		dockPanel.Children.Add(control);
		dockPanel.Children.Add(new TextBlock
		{
			Text = label,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 12.0, 0.0),
			TextWrapping = TextWrapping.Wrap
		});
		return dockPanel;
	}

	private void LoadValues()
	{
		_init = true;
		try
		{
			AutoUpdateSettings settings = AutoUpdateService.LoadStore().Settings;
			_enabled.IsChecked = settings.Enabled;
			foreach (ComboBoxItem item in (IEnumerable)_time.Items)
			{
				if ((int)item.Tag == settings.DailyMinutes / 30 * 30)
				{
					_time.SelectedItem = item;
				}
			}
			_battery.IsChecked = settings.AllowOnBattery;
			foreach (ComboBoxItem item2 in (IEnumerable)_restore.Items)
			{
				if ((RestorePointMode)item2.Tag == settings.RestoreMode)
				{
					_restore.SelectedItem = item2;
				}
			}
		}
		finally
		{
			_init = false;
		}
	}

	private async Task OnToggle()
	{
		if (_init || _busy)
		{
			return;
		}
		bool valueOrDefault = _enabled.IsChecked == true;
		_busy = true;
		try
		{
			_ = 2;
			try
			{
				if (valueOrDefault)
				{
					if (!ElevationService.IsElevated)
					{
						AppDialog.Show(Owner, L("Cần mở CA05 bằng quyền Admin để bật tự cập nhật nền (tác vụ chạy với quyền cao nhất để cài được phần mềm cho cả máy).", "Run CA05 as administrator to turn on background updates (the task runs with highest privileges to install apps for the whole PC)."), L("Tự cập nhật phần mềm nền", "Background app updates"), MessageBoxButton.OK, MessageBoxImage.Asterisk);
						_enabled.IsChecked = false;
						return;
					}
					if (AppDialog.Show(Owner, L("Bật tự cập nhật nền?\n\n• CA05 tạo tác vụ \"CA05 Auto Update\" trong Task Scheduler, chạy bằng tài khoản của bạn với quyền cao nhất.\n• Chỉ cập nhật phần mềm có trong danh mục CA05 đã duyệt, qua cùng bước kiểm tra như cài tay (mã băm, chữ ký, kiểm chứng sau cài).\n• App đặt \"Tự động\" được cập nhật im lặng — bật nghĩa là bạn đồng ý điều khoản của nhà phát hành cho các bản cập nhật đó. App \"Báo tôi duyệt\" chỉ được báo. App \"Ghim\" không bao giờ bị đụng tới.\n• App đang mở được bỏ qua, CA05 không tự đóng ứng dụng của bạn.\n• Cả phiên chỉ có tối đa 1 thông báo.", "Turn on background updates?\n\n• CA05 creates the task \"CA05 Auto Update\" in Task Scheduler, running under your account with highest privileges.\n• Only apps in CA05's approved catalog are updated, with the same checks as a manual install (hash, signature, post-install verification).\n• Apps set to \"Auto\" are updated silently — turning this on means you accept the publishers' terms for those updates. \"Ask me first\" apps are only reported. \"Pinned\" apps are never touched.\n• Apps that are open are skipped; CA05 never closes your apps.\n• At most one notification per run."), L("Tự cập nhật phần mềm nền", "Background app updates"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
					{
						_enabled.IsChecked = false;
						return;
					}
					var (flag, autoUpdateStore) = await Task.Run(() => AutoUpdateService.TryUpdate((AutoUpdateStore x) =>
					{
						x.Settings.Enabled = true;
						x.Settings.ConsentUtc = DateTime.UtcNow;
					}));
					if (!flag)
					{
						_enabled.IsChecked = false;
						AppDialog.Show(Owner, L("Chưa lưu được cài đặt (tệp cài đặt đang bận hoặc không ghi được). Thử lại sau.", "Could not save the settings (the settings file is busy or not writable). Try again later."), L("Tự cập nhật phần mềm nền", "Background app updates"), MessageBoxButton.OK, MessageBoxImage.Exclamation);
						return;
					}
					AutoUpdateSettings s = autoUpdateStore.Settings;
					(bool, string, string) tuple2 = await Task.Run(() => AutoUpdateService.Register(s));
					if (!tuple2.Item1)
					{
						AutoUpdateService.Update((AutoUpdateStore x) =>
						{
							x.Settings.Enabled = false;
						});
						_enabled.IsChecked = false;
						AppDialog.Show(Owner, L(tuple2.Item2, tuple2.Item3), L("Tự cập nhật phần mềm nền", "Background app updates"), MessageBoxButton.OK, MessageBoxImage.Exclamation);
					}
				}
				else
				{
					AutoUpdateService.Update((AutoUpdateStore x) =>
					{
						x.Settings.Enabled = false;
					});
					if (!(await Task.Run((Func<bool>)AutoUpdateService.Unregister)))
					{
						AppDialog.Show(Owner, L("Đã tắt tính năng nhưng chưa gỡ được tác vụ khỏi Task Scheduler (cần quyền Admin). Tác vụ còn lại sẽ tự thoát vì tính năng đang tắt.", "The feature is off, but the task could not be removed from Task Scheduler (administrator rights needed). The leftover task exits on its own because the feature is off."), L("Tự cập nhật phần mềm nền", "Background app updates"), MessageBoxButton.OK, MessageBoxImage.Asterisk);
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Log("AutoUpdate", "Warn", "bat / tat tinh nang", ex);
			}
		}
		finally
		{
			_busy = false;
			await RefreshStatus();
		}
	}

	private async Task OnOptionChanged()
	{
		if (_init)
		{
			return;
		}
		if (_busy)
		{
			LoadValues();
			return;
		}
		int minutes = (((_time.SelectedItem as ComboBoxItem)?.Tag is int num) ? num : 1200);
		bool battery = _battery.IsChecked == true;
		RestorePointMode mode = ((!((_restore.SelectedItem as ComboBoxItem)?.Tag is RestorePointMode restorePointMode)) ? RestorePointMode.AlwaysWhen3Plus : restorePointMode);
		_busy = true;
		try
		{
			_ = 2;
			try
			{
				AutoUpdateSettings settings = AutoUpdateService.LoadStore().Settings;
				int oldMinutes = settings.DailyMinutes;
				bool oldBattery = settings.AllowOnBattery;
				var (flag, autoUpdateStore) = await Task.Run(() => AutoUpdateService.TryUpdate((AutoUpdateStore x) =>
				{
					x.Settings.DailyMinutes = minutes;
					x.Settings.AllowOnBattery = battery;
					x.Settings.RestoreMode = mode;
				}));
				if (!flag)
				{
					LoadValues();
					AppDialog.Show(Owner, L("Chưa lưu được cài đặt (tệp cài đặt đang bận hoặc không ghi được). Thử lại sau.", "Could not save the settings (the settings file is busy or not writable). Try again later."), L("Tự cập nhật phần mềm nền", "Background app updates"), MessageBoxButton.OK, MessageBoxImage.Exclamation);
					return;
				}
				AutoUpdateSettings s = autoUpdateStore.Settings;
				if (!s.Enabled || (oldMinutes == minutes && oldBattery == battery))
				{
					return;
				}
				(bool Ok, string Vi, string En) r = await Task.Run(() => AutoUpdateService.Register(s));
				if (r.Ok)
				{
					return;
				}
				await Task.Run(() => AutoUpdateService.TryUpdate((AutoUpdateStore x) =>
				{
					x.Settings.DailyMinutes = oldMinutes;
					x.Settings.AllowOnBattery = oldBattery;
				}));
				LoadValues();
				AppDialog.Show(Owner, L(r.Vi + "\n\nĐã giữ nguyên giờ chạy và tùy chọn pin cũ vì tác vụ chưa được cập nhật.", r.En + "\n\nThe previous run time and battery option were kept because the task was not updated."), L("Tự cập nhật phần mềm nền", "Background app updates"), MessageBoxButton.OK, MessageBoxImage.Exclamation);
			}
			catch (Exception ex)
			{
				Diag.Log("AutoUpdate", "Warn", "doi tuy chon", ex);
			}
		}
		finally
		{
			_busy = false;
			await RefreshStatus();
		}
	}

	private async Task RefreshStatus()
	{
		try
		{
			var (taskStatus, autoUpdateStore) = await Task.Run(() => (AutoUpdateService.QueryTask(), AutoUpdateService.LoadStore()));
			string text;
			if (!taskStatus.QueryFailed)
			{
				if (taskStatus.Registered)
				{
					DateTime? lastRun = taskStatus.LastRun;
					if (lastRun.HasValue)
					{
						DateTime valueOrDefault = lastRun.GetValueOrDefault();
						DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(73, 3);
						defaultInterpolatedStringHandler.AppendLiteral("Tác vụ Task Scheduler: đã đăng ký · lần chạy gần nhất ");
						defaultInterpolatedStringHandler.AppendFormatted(F(valueOrDefault));
						defaultInterpolatedStringHandler.AppendLiteral(" (mã 0x");
						defaultInterpolatedStringHandler.AppendFormatted(taskStatus.LastResult.GetValueOrDefault(), "X");
						defaultInterpolatedStringHandler.AppendLiteral(") · lần tới ");
						lastRun = taskStatus.NextRun;
						string value;
						if (lastRun.HasValue)
						{
							DateTime valueOrDefault2 = lastRun.GetValueOrDefault();
							value = F(valueOrDefault2);
						}
						else
						{
							value = "—";
						}
						defaultInterpolatedStringHandler.AppendFormatted(value);
						string vi = defaultInterpolatedStringHandler.ToStringAndClear();
						DefaultInterpolatedStringHandler defaultInterpolatedStringHandler2 = new DefaultInterpolatedStringHandler(61, 3);
						defaultInterpolatedStringHandler2.AppendLiteral("Task Scheduler task: registered · last run ");
						defaultInterpolatedStringHandler2.AppendFormatted(F(valueOrDefault));
						defaultInterpolatedStringHandler2.AppendLiteral(" (code 0x");
						defaultInterpolatedStringHandler2.AppendFormatted(taskStatus.LastResult.GetValueOrDefault(), "X");
						defaultInterpolatedStringHandler2.AppendLiteral(") · next ");
						lastRun = taskStatus.NextRun;
						string value2;
						if (lastRun.HasValue)
						{
							DateTime valueOrDefault3 = lastRun.GetValueOrDefault();
							value2 = F(valueOrDefault3);
						}
						else
						{
							value2 = "—";
						}
						defaultInterpolatedStringHandler2.AppendFormatted(value2);
						text = L(vi, defaultInterpolatedStringHandler2.ToStringAndClear());
					}
					else
					{
						lastRun = taskStatus.NextRun;
						string text2;
						if (lastRun.HasValue)
						{
							DateTime valueOrDefault4 = lastRun.GetValueOrDefault();
							text2 = F(valueOrDefault4);
						}
						else
						{
							text2 = "—";
						}
						string vi2 = "Tác vụ Task Scheduler: đã đăng ký · chưa chạy lần nào · lần tới " + text2;
						lastRun = taskStatus.NextRun;
						string text3;
						if (lastRun.HasValue)
						{
							DateTime valueOrDefault5 = lastRun.GetValueOrDefault();
							text3 = F(valueOrDefault5);
						}
						else
						{
							text3 = "—";
						}
						text = L(vi2, "Task Scheduler task: registered · never run · next " + text3);
					}
				}
				else
				{
					text = L("Tác vụ Task Scheduler: chưa đăng ký.", "Task Scheduler task: not registered.");
				}
			}
			else
			{
				text = L("Tác vụ Task Scheduler: không đọc được trạng thái (có thể cần quyền Admin).", "Task Scheduler task: could not read its status (administrator rights may be needed).");
			}
			string text4 = text;
			SessionSummary lastRun2 = autoUpdateStore.LastRun;
			string text6;
			if (lastRun2 != null)
			{
				string text5 = F(lastRun2.StartedUtc.ToLocalTime());
				int value3 = lastRun2.Count(ItemOutcome.Updated) + lastRun2.Count(ItemOutcome.UpdatedNeedsReboot);
				int value4 = lastRun2.Count(ItemOutcome.Failed) + lastRun2.Count(ItemOutcome.Unverified);
				if (lastRun2.Gate == GateMode.Defer)
				{
					text6 = L("Phiên nền gần nhất " + text5 + ": " + lastRun2.GateVi, "Last background run " + text5 + ": " + lastRun2.GateEn);
				}
				else
				{
					text6 = ((lastRun2.ErrorVi.Length > 0) ? L("Phiên nền gần nhất " + text5 + ": " + lastRun2.ErrorVi, "Last background run " + text5 + ": " + lastRun2.ErrorEn) : L($"Phiên nền gần nhất {text5}: {value3} đã cập nhật · {autoUpdateStore.Pending.Count} chờ duyệt · {value4} lỗi", $"Last background run {text5}: {value3} updated · {autoUpdateStore.Pending.Count} waiting for approval · {value4} failed"));
				}
				string text7 = L(lastRun2.RestoreVi, lastRun2.RestoreEn);
				if (text7.Length > 0)
				{
					text6 = text6 + "\n" + text7;
				}
			}
			else
			{
				text6 = L("Chưa có phiên nền nào.", "No background run yet.");
			}
			_status.Text = text4 + "\n" + text6;
		}
		catch (Exception ex)
		{
			Diag.Silent("AutoUpdateSettings.status", ex);
		}
		static string F(DateTime t)
		{
			return t.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
		}
	}
}
