using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;
using SysInfoWpf.Views.Controls;

namespace SysInfoWpf.Views;

public partial class FullCheckWindow : Window, IComponentConnector
{
	private FullCheckSession _session;

	private bool _selectionBusy;

	private bool _loadingHistory;

	private FullCheckStep Selected => StepList.SelectedItem as FullCheckStep;

	public FullCheckWindow()
	{
		InitializeComponent();
		DialogSizing.ClampMaxSize(this);
		_session = FullCheckService.CreateSession();
		ShowSession();
		ReloadHistory();
		Closing += (object? s, CancelEventArgs e) =>
		{
			try
			{
				StoreCurrent();
			}
			catch (Exception ex)
			{
				AppDialog.Show(this, L("Không lưu được lịch sử kiểm tra: ", "Could not save the check history: ") + Diag.UserReason(ex), "CA05", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			}
		};
	}

	private void ShowSession()
	{
		_selectionBusy = true;
		DeviceBox.Text = _session.DeviceLabel;
		TechnicianBox.Text = _session.Technician;
		StepList.ItemsSource = null;
		StepList.ItemsSource = _session.Steps;
		_selectionBusy = false;
		StepList.SelectedIndex = 0;
		RefreshSummary();
		RefreshBatteryTrend();
	}

	private void StoreSelectedNotes()
	{
		if (Selected != null && !_selectionBusy)
		{
			Selected.Notes = NotesBox.Text ?? "";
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

	public static void Open(Window owner)
	{
		try
		{
			FullCheckWindow fullCheckWindow = new FullCheckWindow();
			fullCheckWindow.Owner = owner;
			fullCheckWindow.ShowDialog();
		}
		catch (Exception ex)
		{
			AppDialog.Show(owner, L("Không mở được Kiểm tra tổng thể: ", "Could not open Full Check: ") + Diag.UserReason(ex), "CA05", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	private void SyncFromUi()
	{
		StoreSelectedNotes();
		_session.DeviceLabel = DeviceBox.Text;
		_session.Technician = TechnicianBox.Text;
		CaptureBatteryFromExistingCache();
	}

	private void StoreCurrent()
	{
		SyncFromUi();
		FullCheckStore.Save(_session);
		RefreshBatteryTrend();
		string text = DateTime.Now.ToString("HH:mm:ss");
		TxtSaveInfo.Text = L("Đã lưu trên máy lúc " + text + ". Không đồng bộ lên máy chủ.", "Saved on this PC at " + text + ". Not synced to the server.");
	}

	private void CaptureBatteryFromExistingCache()
	{
		BatterySnapshot latest = BatteryService.Latest;
		if (latest != null && latest.HasBattery && !latest.CapacityRelative && latest.DesignedMWh > 0 && latest.FullChargedMWh > 0)
		{
			double num = 100.0 * (double)latest.FullChargedMWh / (double)latest.DesignedMWh;
			if (!(num < 1.0) && !(num > 150.0))
			{
				_session.BatteryHealth = new BatteryHealthRecord
				{
					CapturedAt = DateTimeOffset.UtcNow,
					DesignedMWh = latest.DesignedMWh,
					FullChargedMWh = latest.FullChargedMWh,
					CycleCount = latest.CycleCount
				};
			}
		}
	}

	private void RefreshBatteryTrend()
	{
		BatteryHealthRecord batteryHealth = _session.BatteryHealth;
		if (batteryHealth == null)
		{
			TxtBatteryTrend.Text = L("Sức khỏe pin: chưa có số đo hợp lệ. Máy bàn hoặc thiết bị không công bố dữ liệu sẽ để trống.", "Battery health: no valid reading. Left blank on desktops or devices that do not report it.");
			return;
		}
		string value = batteryHealth.HealthPercent.ToString("0.0");
		string text = L($"Dung lượng pin: {value}% thiết kế ({batteryHealth.FullChargedMWh} / {batteryHealth.DesignedMWh} mWh).", $"Battery capacity: {value}% of design ({batteryHealth.FullChargedMWh} / {batteryHealth.DesignedMWh} mWh).");
		string device = (_session.DeviceLabel ?? "").Trim();
		if (device.Length > 0 && device != "Laptop / PC")
		{
			FullCheckSession fullCheckSession = (from s in FullCheckStore.Recent(35)
				where s.Id != _session.Id && string.Equals(s.DeviceLabel?.Trim(), device, StringComparison.OrdinalIgnoreCase) && s.BatteryHealth != null
				orderby s.BatteryHealth.CapturedAt descending
				select s).FirstOrDefault();
			if (fullCheckSession != null)
			{
				double num = Math.Round(batteryHealth.HealthPercent - fullCheckSession.BatteryHealth.HealthPercent, 1);
				string text2 = ((num >= 0.0) ? "+" : "") + num.ToString("0.0");
				text += L(" So với phiên trước: " + text2 + " điểm % (cùng nhãn máy).", " Versus previous session: " + text2 + " percentage points (same device label).");
			}
		}
		TxtBatteryTrend.Text = text + L(" Số đo không tự quyết định kết quả kiểm tra.", " The reading does not decide the check result.");
	}

	private void ReloadHistory()
	{
		_loadingHistory = true;
		try
		{
			HistoryCombo.ItemsSource = null;
			HistoryCombo.ItemsSource = FullCheckStore.Recent();
			HistoryCombo.SelectedIndex = -1;
		}
		catch (Exception ex)
		{
			TxtSaveInfo.Text = L("Không đọc được lịch sử: ", "Could not read the history: ") + Diag.UserReason(ex);
		}
		finally
		{
			_loadingHistory = false;
		}
	}

	private void StepList_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (!_selectionBusy)
		{
			if (e.RemovedItems.Count > 0 && e.RemovedItems[0] is FullCheckStep fullCheckStep)
			{
				fullCheckStep.Notes = NotesBox.Text ?? "";
			}
			_selectionBusy = true;
			FullCheckStep selected = Selected;
			TxtCategory.Text = ((selected == null) ? L("HẠNG MỤC", "ITEM") : LanguageManager.Translate(selected.Category).ToUpperInvariant());
			TxtTitle.Text = ((selected == null) ? L("Chọn hạng mục kiểm tra", "Select a check item") : selected.Title);
			TxtGuidance.Text = ((selected == null) ? "" : selected.Guidance);
			TxtStepIndex.Text = ((selected == null) ? "" : ((StepList.SelectedIndex + 1).ToString("00") + " / " + _session.Steps.Count));
			NotesBox.Text = selected?.Notes ?? "";
			UpdateAdvice(selected);
			_selectionBusy = false;
		}
	}

	private void SetVerdict(CheckVerdict outcome)
	{
		FullCheckStep selected = Selected;
		if (selected != null)
		{
			StoreSelectedNotes();
			selected.Verdict = outcome;
			UpdateAdvice(selected);
			try
			{
				StoreCurrent();
			}
			catch (Exception ex)
			{
				TxtSaveInfo.Text = L("Lỗi lưu: ", "Save error: ") + Diag.UserReason(ex);
			}
			int selectedIndex = StepList.SelectedIndex;
			StepList.Items.Refresh();
			StepList.SelectedIndex = selectedIndex;
			RefreshSummary();
		}
	}

	private void UpdateAdvice(FullCheckStep step)
	{
		bool flag = step != null && step.Verdict == CheckVerdict.Failed;
		AdviceBorder.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		TxtAdvice.Text = (flag ? FullCheckService.RecommendationFor(step.Id) : "");
	}

	private void RefreshSummary()
	{
		Progress.Value = ((_session.Steps.Count == 0) ? 0.0 : ((double)_session.Finished * 100.0 / (double)_session.Steps.Count));
		int finished = _session.Finished;
		int count = _session.Steps.Count;
		int passed = _session.Passed;
		int failed = _session.Failed;
		int value = count - finished;
		TxtLeftProgress.Text = L($"{finished} / {count} hạng mục đã đánh giá", $"{finished} / {count} items rated");
		if (HeroFullCheck != null)
		{
			HeroFullCheck.Kind = HeroKitHelper.KindFromProgress(finished, count, failed);
			HeroFullCheck.LiveText = L($"TRỰC TIẾP · {finished} / {count} hạng mục", $"LIVE · {finished} / {count} items");
			HeroFullCheck.StatusLine = L($"{finished} / {count} hạng mục đã đánh giá · Đạt: {passed} · Cần xử lý: {failed}", $"{finished} / {count} items rated · Passed: {passed} · Needs attention: {failed}");
			HeroFullCheck.Percent = ((count == 0) ? 100.0 : ((double)finished * 100.0 / (double)count));
		}
		TxtSummary.Text = L($"Đạt: {passed}   ·   Cần xử lý: {failed}   ·   Chưa đánh giá: {value}", $"Passed: {passed}   ·   Needs attention: {failed}   ·   Not rated: {value}");
	}

	private void Pass_Click(object sender, RoutedEventArgs e)
	{
		SetVerdict(CheckVerdict.Passed);
	}

	private void Fail_Click(object sender, RoutedEventArgs e)
	{
		SetVerdict(CheckVerdict.Failed);
	}

	private void Skip_Click(object sender, RoutedEventArgs e)
	{
		SetVerdict(CheckVerdict.Skipped);
	}

	private void Reset_Click(object sender, RoutedEventArgs e)
	{
		SetVerdict(CheckVerdict.Pending);
	}

	private void Prev_Click(object sender, RoutedEventArgs e)
	{
		if (StepList.SelectedIndex > 0)
		{
			StepList.SelectedIndex--;
		}
	}

	private void Next_Click(object sender, RoutedEventArgs e)
	{
		if (StepList.SelectedIndex < StepList.Items.Count - 1)
		{
			StepList.SelectedIndex++;
		}
	}

	private void NotesBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
	{
		StoreSelectedNotes();
	}

	private void BtnNew_Click(object sender, RoutedEventArgs e)
	{
		if (AppDialog.Show(this, L("Tạo phiên mới? Phiên hiện tại sẽ được lưu vào lịch sử.", "Start a new session? The current session will be saved to history."), L("CA05 - Phiên mới", "CA05 - New Session"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
		{
			return;
		}
		try
		{
			StoreCurrent();
			_session = FullCheckService.CreateSession();
			ShowSession();
			ReloadHistory();
		}
		catch (Exception ex)
		{
			AppDialog.Show(this, Diag.UserReason(ex), L("Không lưu được phiên", "Could Not Save Session"), MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	private void HistoryCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (_loadingHistory || !(HistoryCombo.SelectedItem is FullCheckSession fullCheckSession))
		{
			return;
		}
		try
		{
			StoreCurrent();
			_session = fullCheckSession;
			ShowSession();
			string text = fullCheckSession.StartedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
			TxtSaveInfo.Text = L("Đã mở lịch sử " + text + ".", "Opened history from " + text + ".");
		}
		catch (Exception ex)
		{
			AppDialog.Show(this, L("Không mở được phiên: ", "Could not open the session: ") + Diag.UserReason(ex), "CA05", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
	}

	private void Delete_Click(object sender, RoutedEventArgs e)
	{
		if (AppDialog.Show(this, L("Xóa vĩnh viễn phiên kiểm tra đang xem khỏi máy? Hành động này không thể hoàn tác.", "Permanently delete the session you are viewing from this PC? This cannot be undone."), L("CA05 - Xóa lịch sử", "CA05 - Delete History"), MessageBoxButton.YesNo, MessageBoxImage.Exclamation) != MessageBoxResult.Yes)
		{
			return;
		}
		try
		{
			FullCheckStore.Delete(_session.Id);
			_session = FullCheckService.CreateSession();
			ShowSession();
			ReloadHistory();
			TxtSaveInfo.Text = L("Đã xóa phiên khỏi lịch sử máy này.", "Session deleted from this PC's history.");
		}
		catch (Exception ex)
		{
			AppDialog.Show(this, L("Không xóa được phiên: ", "Could not delete the session: ") + Diag.UserReason(ex), "CA05", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	private void Save_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			StoreCurrent();
			ReloadHistory();
		}
		catch (Exception ex)
		{
			AppDialog.Show(this, L("Lưu thất bại: ", "Save failed: ") + Diag.UserReason(ex), "CA05", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	private void Screen_Click(object sender, RoutedEventArgs e)
	{
		DisplayTestWindow displayTestWindow = new DisplayTestWindow();
		displayTestWindow.Owner = this;
		displayTestWindow.ShowDialog();
	}

	private void Keyboard_Click(object sender, RoutedEventArgs e)
	{
		KeyboardTestWindow keyboardTestWindow = new KeyboardTestWindow();
		keyboardTestWindow.Owner = this;
		keyboardTestWindow.ShowDialog();
	}

	private void Camera_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			Process.Start(new ProcessStartInfo("microsoft.windows.camera:")
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			AppDialog.Show(this, L("Không mở được Camera của Windows: ", "Could not open Windows Camera: ") + Diag.UserReason(ex), "CA05", MessageBoxButton.OK, MessageBoxImage.Asterisk);
		}
	}

}
