using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using SysInfoWpf.Services;
using SysInfoWpf.Services.NewPc;
using SysInfoWpf.Services.Profiles;

namespace SysInfoWpf.Views;

internal sealed class ProfileRunWindow : Window
{
	private readonly string _path;

	private readonly bool _unattended;

	private readonly ProfileOpenResult _open;

	private readonly CheckBox _restore = new CheckBox
	{
		Margin = new Thickness(0.0, 4.0, 0.0, 4.0)
	};

	private readonly CheckBox _ackModified = new CheckBox
	{
		Margin = new Thickness(0.0, 6.0, 0.0, 2.0),
		FontWeight = FontWeights.SemiBold
	};

	private readonly TextBlock _status = ProfileUi.Text("", 12.5, bold: false, muted: true);

	private readonly Button _run;

	private bool _starting;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static void Show(Window owner, string path, bool unattended)
	{
		ProfileRunWindow profileRunWindow = new ProfileRunWindow(path, unattended);
		if (owner != null && owner.IsVisible)
		{
			profileRunWindow.Owner = owner;
		}
		profileRunWindow.Show();
		profileRunWindow.Activate();
	}

	private ProfileRunWindow(string path, bool unattended)
	{
		_path = path;
		_unattended = unattended;
		_open = ProfileService.Open(path);
		Title = L("Chạy hồ sơ", "Run profile");
		Width = 640.0;
		Height = 640.0;
		MinWidth = 480.0;
		MinHeight = 400.0;
		WindowStartupLocation = WindowStartupLocation.CenterScreen;
		ProfileUi.Style(this);
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(20.0, 16.0, 20.0, 8.0)
		};
		stackPanel.Children.Add(ProfileUi.Text(L("Chạy hồ sơ", "Run profile"), 20.0, bold: true));
		stackPanel.Children.Add(ProfileUi.Text(path ?? "", 12.0, bold: false, muted: true));
		Profile profile = _open.Profile;
		bool flag = false;
		if (profile != null)
		{
			stackPanel.Children.Add(ProfileUi.Text(profile.Name, 16.0, bold: true));
			if (profile.Description.Length > 0)
			{
				stackPanel.Children.Add(ProfileUi.Text(profile.Description));
			}
			stackPanel.Children.Add(ProfileUi.Text(ProfileUi.Counts(profile) + ((profile.CreatedUtc.Year > 2000) ? L($" · tạo {profile.CreatedUtc.ToLocalTime():dd/MM/yyyy}", $" · created {profile.CreatedUtc.ToLocalTime():yyyy-MM-dd}") : ""), 12.5, bold: false, muted: true));
			ProfileRunState profileRunState = ProfileRunState.Load(ProfileRunState.DefaultPath);
			NewPcCheckpoint newPcCheckpoint = NewPcCheckpoint.Load(NewPcCheckpoint.DefaultPath);
			flag = profileRunState != null && profileRunState.Matches(profile) && newPcCheckpoint != null && newPcCheckpoint.HasPending;
			if (flag)
			{
				int value = Enumerable.Count(newPcCheckpoint.Items, (NewPcCheckpoint.Item i) => NewPcRunLogic.IsDone(i.State));
				stackPanel.Children.Add(ProfileUi.Box(ProfileUi.Text(L($"Có phiên dở của hồ sơ này: {value}/{newPcCheckpoint.Items.Count} mục đã xong. Chạy tiếp sẽ không cài lại các mục đã xong.", $"There is an unfinished session of this profile: {value}/{newPcCheckpoint.Items.Count} items done. Continuing will not reinstall finished items."), 13.0, bold: true)));
			}
		}
		StackPanel stackPanel2 = new StackPanel();
		switch (_open.Status)
		{
		case ProfileOpenStatus.Ok:
			stackPanel2.Children.Add(ProfileUi.Text(L("Mã kiểm toàn vẹn khớp: hồ sơ chưa bị thay đổi sau khi tạo.", "Integrity hash matches: the profile has not changed since it was created.")));
			break;
		case ProfileOpenStatus.NoIntegrity:
			stackPanel2.Children.Add(ProfileUi.Text(L(_open.ReasonVi, _open.ReasonEn), 13.0, bold: true));
			break;
		case ProfileOpenStatus.Modified:
			stackPanel2.Children.Add(ProfileUi.Text(L("Hồ sơ đã bị thay đổi sau khi tạo. Các mục khác với lúc tạo:", "The profile was changed after it was created. Items that differ from when it was created:"), 13.0, bold: true));
			foreach (ProfileDiff item in _open.Diff)
			{
				stackPanel2.Children.Add(ProfileUi.Text("• " + L(item.Vi, item.En)));
			}
			if (_open.Diff.Count == 0)
			{
				stackPanel2.Children.Add(ProfileUi.Text(L("(không xác định được mục — mã kiểm từng mục cũng bị sửa)", "(items cannot be identified — the per-item hashes were changed too)"), 13.0, bold: false, muted: true));
			}
			_ackModified.Content = L("Tôi đã xem các thay đổi và vẫn muốn chạy hồ sơ này", "I have reviewed the changes and still want to run this profile");
			_ackModified.Checked += (object _, RoutedEventArgs __) =>
			{
				Refresh();
			};
			_ackModified.Unchecked += (object _, RoutedEventArgs __) =>
			{
				Refresh();
			};
			stackPanel2.Children.Add(_ackModified);
			break;
		default:
			stackPanel2.Children.Add(ProfileUi.Text(L("Không chạy được hồ sơ này", "This profile cannot be run"), 13.0, bold: true));
			stackPanel2.Children.Add(ProfileUi.Text(L(_open.ReasonVi, _open.ReasonEn)));
			break;
		}
		stackPanel.Children.Add(ProfileUi.Box(stackPanel2));
		if (profile != null)
		{
			StackPanel stackPanel3 = new StackPanel
			{
				Children = { (UIElement)ProfileUi.Text(L("Nội dung hồ sơ", "Profile contents"), 13.0, bold: true) }
			};
			foreach (ProfileSoftware item2 in profile.Software)
			{
				stackPanel3.Children.Add(ProfileUi.Text("• " + item2.Id + ((item2.Version == "latest") ? L(" (mới nhất)", " (latest)") : (" (" + item2.Version + ")"))));
			}
			if (profile.Office != null)
			{
				stackPanel3.Children.Add(ProfileUi.Text($"• Office: {profile.Office.Product} · {string.Join(", ", profile.Office.Apps)} · {string.Join(", ", profile.Office.Languages)} · {profile.Office.Arch}"));
				stackPanel3.Children.Add(ProfileUi.Text(L(Profile.OfficeLicense.Vi + ".", Profile.OfficeLicense.En + "."), 13.0, bold: true));
			}
			foreach (ProfileSetting setting in profile.Settings)
			{
				stackPanel3.Children.Add(ProfileUi.Text("• " + setting.Id));
			}
			stackPanel3.Children.Add(ProfileUi.Text(L("Bước tiếp theo đối chiếu từng mục với máy này (Đã có / Sẽ cài / Sẽ cập nhật / Không áp dụng được) và duyệt điều khoản một lần trước khi chạy.", "The next step checks each item against this PC (Already installed / Will install / Will update / Not applicable) and asks you to accept the terms once before running."), 12.0, bold: false, muted: true));
			stackPanel.Children.Add(ProfileUi.Box(stackPanel3));
			StackPanel stackPanel4 = new StackPanel();
			bool flag2 = ProfileService.CreateRestorePoint != null;
			_restore.Content = L("Tạo điểm khôi phục trước khi chạy", "Create a restore point before running");
			_restore.IsChecked = profile.Session.RestorePoint & flag2;
			_restore.IsEnabled = flag2;
			stackPanel4.Children.Add(_restore);
			if (!flag2 && profile.Session.RestorePoint)
			{
				stackPanel4.Children.Add(ProfileUi.Text(L("Bản CA05 này chưa có chức năng tạo điểm khôi phục — bước này sẽ bỏ qua.", "This CA05 version cannot create restore points yet — this step will be skipped."), 12.0, bold: false, muted: true));
			}
			stackPanel4.Children.Add(ProfileUi.Text(profile.Session.AutoRestart ? L("Hồ sơ đề xuất khởi động lại cuối phiên khi cần. CA05 không tự khởi động lại: chỉ hiện nút để bạn bấm.", "The profile suggests restarting at the end when needed. CA05 never restarts on its own: it only shows a button for you to click.") : L("Không tự khởi động lại máy. Cuối phiên, nếu cần, CA05 hiện nút để bạn bấm.", "The PC is never restarted automatically. At the end, if needed, CA05 shows a button for you to click."), 12.0, bold: false, muted: true));
			stackPanel.Children.Add(ProfileUi.Box(stackPanel4));
		}
		DockPanel dockPanel = new DockPanel
		{
			LastChildFill = true,
			Margin = new Thickness(20.0, 8.0, 20.0, 14.0)
		};
		StackPanel stackPanel5 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		_run = ProfileUi.Btn(flag ? L("Chạy tiếp", "Continue") : L("Chạy hồ sơ", "Run profile"), main: true, () =>
		{
			StartAsync();
		});
		stackPanel5.Children.Add(ProfileUi.Btn(L("Đóng", "Close"), main: false, Close));
		stackPanel5.Children.Add(_run);
		DockPanel.SetDock(stackPanel5, Dock.Right);
		dockPanel.Children.Add(stackPanel5);
		dockPanel.Children.Add(_status);
		DockPanel dockPanel2 = new DockPanel();
		DockPanel.SetDock(dockPanel, Dock.Bottom);
		dockPanel2.Children.Add(dockPanel);
		dockPanel2.Children.Add(new ScrollViewer
		{
			Content = stackPanel,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto
		});
		Content = dockPanel2;
		Refresh();
		bool flag3 = _unattended;
		if (flag3)
		{
			ProfileOpenStatus status = _open.Status;
			flag3 = (uint)status <= 1u;
		}
		if (!flag3)
		{
			return;
		}
		Loaded += (object _, RoutedEventArgs __) =>
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				_ = StartAsync();
			}));
		};
	}

	private void Refresh()
	{
		_run.IsEnabled = !_starting && _open.CanRun && (_open.Status != ProfileOpenStatus.Modified || _ackModified.IsChecked == true);
	}

	private async Task StartAsync()
	{
		if (!_run.IsEnabled || _starting)
		{
			return;
		}
		_starting = true;
		Refresh();
		Profile p = _open.Profile;
		try
		{
			if (_restore.IsChecked == true)
			{
				Func<string, Task<(bool, string, string)>> createRestorePoint = ProfileService.CreateRestorePoint;
				if (createRestorePoint != null)
				{
					_status.Text = L("Đang tạo điểm khôi phục…", "Creating a restore point…");
					(bool, string, string) tuple = await createRestorePoint("CA05 - " + p.Name);
					if (!tuple.Item1)
					{
						string message = L("Không tạo được điểm khôi phục: " + tuple.Item2 + "\n\nVẫn chạy hồ sơ?", "Could not create a restore point: " + tuple.Item3 + "\n\nRun the profile anyway?");
						if (AppDialog.Show(this, message, Title, MessageBoxButton.YesNo, MessageBoxImage.Exclamation) != MessageBoxResult.Yes)
						{
							_status.Text = "";
							return;
						}
					}
				}
			}
			ProfileService.SetPending(new ProfileService.PendingRun(p, _path, _unattended));
			Window owner = Owner ?? Application.Current?.MainWindow;
			Close();
			if (!InstallHubWindow.OpenNewPcSetup(owner))
			{
				ProfileService.TakePending();
			}
		}
		catch (Exception ex)
		{
			Diag.Log("Profile", "Error", "start", ex);
			_status.Text = L("Không bắt đầu được: " + Diag.UserReason(ex), "Could not start: " + Diag.UserReason(ex));
		}
		finally
		{
			_starting = false;
			if (IsLoaded)
			{
				Refresh();
			}
		}
	}
}
