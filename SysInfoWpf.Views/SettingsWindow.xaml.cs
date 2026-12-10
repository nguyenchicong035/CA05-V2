using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Ai;
using SysInfoWpf.Services.Licensing;
using SysInfoWpf.Services.Prefs;
using SysInfoWpf.Services.SettingsFile;

namespace SysInfoWpf.Views;

public partial class SettingsWindow : Window, IComponentConnector
{
	private CheckBox _aiSwitch;

	private TextBlock _aiDesc;

	private ProgressBar _aiBar;

	private Button _aiCancel;

	private Button _aiRemove;

	private bool _aiPainting;

	private TextBlock _pfStatus;

	private TextBlock _pfAutoDesc;

	private TextBlock _pfAccountDesc;

	private TextBlock _pfUndoDesc;

	private TextBlock _pfSeedNote;

	private CheckBox _pfAutoSwitch;

	private CheckBox _pfAccountSwitch;

	private Button _pfOpen;

	private Button _pfUndo;

	private Button _pfSyncNow;

	private Button _pfSignIn;

	private Button _pfReset;

	private Border _pfUndoRow;

	private TextBox _pfDir;

	private bool _pfPainting;

	private const string FileFilterVi = "Hồ sơ cài đặt CA05 (*.qa98settings)|*.qa98settings|Mọi tệp (*.*)|*.*";

	private const string FileFilterEn = "CA05 settings profile (*.qa98settings)|*.qa98settings|All files (*.*)|*.*";

	private const string ProfileDirKey = "settings.profile_dir";

	private const int CheckTimeoutMs = 8000;

	private bool _init;

	private bool _busy;

	private bool _checking;

	private bool _launched;

	private string _notice;

	private readonly CancellationTokenSource _cts = new CancellationTokenSource();

	private readonly DispatcherTimer _checkTimer = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(8000L)
	};

	private TextBlock _cacheDesc;

	private Button _cacheClean;

	private DispatcherTimer _licTick;

	private bool _licAutoRefreshed;

	private bool _keyBusy;

	private bool _shopLicHooked;

	private bool _shopLicChecking;

	private string _stepMsg;

	private static string DocsDir => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "CA05");

	private static string ProfileDir
	{
		get
		{
			string text = null;
			try
			{
				text = UserPrefs.Current?.Get<string>("settings.profile_dir");
			}
			catch (Exception ex)
			{
				Diag.Silent("Settings.profileDir", ex);
			}
			if (string.IsNullOrWhiteSpace(text) || !Directory.Exists(text))
			{
				return AppContext.BaseDirectory.TrimEnd('\\');
			}
			return text;
		}
	}

	public static SettingsWindow Current { get; private set; }

	private void BuildAiSearchSettings()
	{
		if (!(InstallSettingsHost.Parent is Panel panel))
		{
			return;
		}
		int val = panel.Children.IndexOf(InstallSettingsHost);
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(new TextBlock
		{
			Text = L("TÌM KIẾM AI", "AI SEARCH"),
			Style = (Style)FindResource("GroupLabel")
		});
		_aiSwitch = new CheckBox
		{
			Style = (Style)FindResource("Switch"),
			Margin = new Thickness(16.0, 0.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		AutomationProperties.SetName(_aiSwitch, L("Tìm kiếm AI", "AI search"));
		_aiSwitch.Click += (object _, RoutedEventArgs __) =>
		{
			if (!_aiPainting)
			{
				SemanticSearchService instance = SemanticSearchService.Instance;
				if (_aiSwitch.IsChecked == true)
				{
					_ = instance.TurnOnAsync(this);
				}
				else if (instance.Busy)
				{
					instance.Cancel();
				}
				else
				{
					instance.TurnOff();
				}
				PaintAi();
			}
		};
		_aiDesc = new TextBlock
		{
			Style = (Style)FindResource("RowDesc")
		};
		new StackPanel();
		_aiBar = new ProgressBar
		{
			Height = 4.0,
			Maximum = 1.0,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
			Visibility = Visibility.Collapsed
		};
		stackPanel.Children.Add(SetRowOf("search", L("Tìm theo nghĩa ở mọi ô tìm", "Search by meaning in every search box"), _aiDesc, _aiSwitch));
		stackPanel.Children.Add(_aiBar);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 8.0, 0.0, 4.0),
			HorizontalAlignment = HorizontalAlignment.Right
		};
		_aiCancel = new Button
		{
			Content = L("Huỷ", "Cancel"),
			Padding = new Thickness(14.0, 6.0, 14.0, 6.0),
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0)
		};
		_aiCancel.Click += (object _, RoutedEventArgs __) =>
		{
			SemanticSearchService.Instance.Cancel();
		};
		_aiRemove = new Button
		{
			Content = L("Gỡ AI", "Remove AI"),
			Padding = new Thickness(14.0, 6.0, 14.0, 6.0)
		};
		_aiRemove.Click += async (object _, RoutedEventArgs __) =>
		{
			await SemanticSearchService.Instance.RemoveAsync(this);
			PaintAi();
		};
		stackPanel2.Children.Add(_aiCancel);
		stackPanel2.Children.Add(_aiRemove);
		stackPanel.Children.Add(stackPanel2);
		panel.Children.Insert(Math.Max(0, val), stackPanel);
		SemanticSearchService.Instance.Initialize();
		SemanticSearchService.Instance.Changed += PaintAi;
		Closed += (object? _, EventArgs __) =>
		{
			SemanticSearchService.Instance.Changed -= PaintAi;
		};
		PaintAi();
	}

	private void PaintAi()
	{
		if (_aiSwitch == null)
		{
			return;
		}
		SemanticSearchService instance = SemanticSearchService.Instance;
		_aiPainting = true;
		try
		{
			_aiSwitch.IsChecked = instance.Enabled || instance.Busy;
			bool flag = AiModelManifest.Installed();
			long num = AiModelManifest.DiskBytes();
			TextBlock aiDesc = _aiDesc;
			aiDesc.Text = instance.State switch
			{
				AiSearchState.Downloading => L("Đang tải model AI… " + Pct(instance.Progress), "Downloading the AI model… " + Pct(instance.Progress)), 
				AiSearchState.Indexing => L("Đang cài Tìm bằng AI (chuẩn bị chỉ mục)… " + Pct(instance.Progress), "Installing AI search (preparing the index)… " + Pct(instance.Progress)), 
				AiSearchState.Ready => L("Đang bật. Kết quả khớp chữ luôn đứng trước, sau đó là gợi ý AI. Chạy trên máy, câu tìm không gửi đi đâu. Đang dùng " + AiSearchDialogs.Size(num) + " ổ đĩa.", "On. Text matches always come first, then AI suggestions. Runs on this PC; searches are never sent. Using " + AiSearchDialogs.Size(num) + " of disk."), 
				AiSearchState.Error => instance.Error, 
				_ => flag ? L("Đang tắt (model vẫn còn trên máy, " + AiSearchDialogs.Size(num) + "; bật lại không cần tải).", "Off (the model is still on this PC, " + AiSearchDialogs.Size(num) + "; turning it on needs no download).") : L($"Đang tắt. Bật để tải model khoảng {AiModelManifest.DownloadBytes >> 20} MB và hiểu câu tìm theo nghĩa (VD \"làm ảnh\", \"máy chạy chậm\").", $"Off. Turn on to download a model of about {AiModelManifest.DownloadBytes >> 20} MB and understand searches by meaning (e.g. \"photo editing\", \"slow PC\")."), 
			};
			_aiBar.Visibility = ((!instance.Busy) ? Visibility.Collapsed : Visibility.Visible);
			_aiBar.IsIndeterminate = instance.Progress < 0.0;
			if (instance.Progress >= 0.0)
			{
				_aiBar.Value = instance.Progress;
			}
			_aiCancel.Visibility = ((!instance.Busy) ? Visibility.Collapsed : Visibility.Visible);
			_aiRemove.IsEnabled = !instance.Busy && num > 0;
		}
		finally
		{
			_aiPainting = false;
		}
	}

	private static string Pct(double p)
	{
		if (!(p >= 0.0))
		{
			return "";
		}
		return $"{Math.Round(p * 100.0)}%";
	}

	private TextBlock Desc(string text = "")
	{
		return new TextBlock
		{
			Style = (Style)FindResource("RowDesc"),
			Text = text,
			TextWrapping = TextWrapping.Wrap
		};
	}

	private Button PfBtn(string text, Action click)
	{
		Button button = new Button();
		button.Content = text;
		button.Padding = new Thickness(14.0, 6.0, 14.0, 6.0);
		button.Margin = new Thickness(10.0, 0.0, 0.0, 0.0);
		button.VerticalAlignment = VerticalAlignment.Center;
		button.MinWidth = 96.0;
		button.Click += (object _, RoutedEventArgs __) =>
		{
			try
			{
				click();
			}
			catch (Exception ex)
			{
				Diag.Silent("SettingsProfile.click", ex);
				PfStatus(ex.Message, ex.Message);
			}
		};
		return button;
	}

	private void BuildProfilePage()
	{
		StackPanel profileHost = ProfileHost;
		SettingsFileService svc = SettingsFileApp.Service;
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(new TextBlock
		{
			Style = (Style)FindResource("PageTitle"),
			Text = L("Hồ sơ cài đặt", "Settings Profile")
		});
		stackPanel.Children.Add(new TextBlock
		{
			Style = (Style)FindResource("PageSub"),
			TextWrapping = TextWrapping.Wrap,
			Text = L("Lưu toàn bộ cài đặt và tinh chỉnh của bạn trong CA05 vào một tệp. Mở tệp đó trên máy này hoặc máy khác để dùng lại y như cũ.", "Save all your CA05 settings and preferences to one file. Open that file on this PC or another to get them back exactly.")
		});
		DockPanel dockPanel = new DockPanel();
		Border element = new Border
		{
			Style = (Style)FindResource("HeroIconBadge"),
			Child = IconImage("folder", 24.0)
		};
		DockPanel.SetDock(element, Dock.Left);
		dockPanel.Children.Add(element);
		dockPanel.Children.Add(stackPanel);
		profileHost.Children.Add(new Border
		{
			Style = (Style)FindResource("HeroHeaderCard"),
			Child = dockPanel
		});
		_pfStatus = Desc();
		_pfStatus.Margin = new Thickness(4.0, 2.0, 4.0, 6.0);
		_pfStatus.Visibility = Visibility.Collapsed;
		profileHost.Children.Add(_pfStatus);
		_pfSeedNote = Desc();
		_pfSeedNote.Margin = new Thickness(4.0, 0.0, 4.0, 6.0);
		profileHost.Children.Add(_pfSeedNote);
		profileHost.Children.Add(new TextBlock
		{
			Text = L("TỆP HỒ SƠ", "PROFILE FILE"),
			Style = (Style)FindResource("GroupLabel")
		});
		_pfDir = new TextBox
		{
			Width = 230.0,
			MinHeight = 32.0,
			VerticalContentAlignment = VerticalAlignment.Center,
			IsReadOnly = true,
			Text = ProfileDir
		};
		_pfDir.ToolTip = _pfDir.Text;
		AutomationProperties.SetName(_pfDir, L("Thư mục lưu hồ sơ", "Profile save folder"));
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(16.0, 0.0, 0.0, 0.0)
		};
		stackPanel2.Children.Add(_pfDir);
		stackPanel2.Children.Add(PfBtn(L("Chọn…", "Browse…"), PickProfileDir));
		stackPanel2.Children.Add(PfBtn(L("Lưu", "Save"), SaveProfile));
		profileHost.Children.Add(SetRowOf("folder", L("Lưu hồ sơ cài đặt", "Save settings profile"), Desc(L("Gồm giao diện, khay hệ thống, cài phần mềm, máy mới, Office, Tools, các bài test.", "Includes appearance, system tray, software install, new PC setup, Office, Tools and tests.")), stackPanel2));
		_pfOpen = PfBtn(L("Mở…", "Open…"), OpenProfile);
		profileHost.Children.Add(SetRowOf("folder", L("Mở hồ sơ cài đặt", "Open settings profile"), Desc(L("Xem trước rồi mới áp. Bản hiện tại được sao lưu trước.", "Preview before applying. The current settings are backed up first.")), Wrap(_pfOpen)));
		_pfAutoSwitch = new CheckBox
		{
			Style = (Style)FindResource("Switch"),
			VerticalAlignment = VerticalAlignment.Center
		};
		AutomationProperties.SetName(_pfAutoSwitch, L("Tự lưu vào tệp", "Auto-save to file"));
		_pfAutoSwitch.Click += (object _, RoutedEventArgs __) =>
		{
			ToggleAutoSave();
		};
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(16.0, 0.0, 0.0, 0.0)
		};
		stackPanel3.Children.Add(PfBtn(L("Đổi…", "Change…"), () =>
		{
			PickAutoSavePath(change: true);
		}));
		stackPanel3.Children.Add(new Border
		{
			Width = 10.0
		});
		stackPanel3.Children.Add(_pfAutoSwitch);
		_pfAutoDesc = Desc();
		profileHost.Children.Add(SetRowOf("refresh", L("Tự lưu vào tệp", "Auto-save to file"), _pfAutoDesc, stackPanel3));
		profileHost.Children.Add(new TextBlock
		{
			Text = L("TÀI KHOẢN", "ACCOUNT"),
			Style = (Style)FindResource("GroupLabel")
		});
		_pfAccountSwitch = new CheckBox
		{
			Style = (Style)FindResource("Switch"),
			VerticalAlignment = VerticalAlignment.Center
		};
		AutomationProperties.SetName(_pfAccountSwitch, L("Tự lưu vào tài khoản", "Auto-save to account"));
		_pfAccountSwitch.Click += (object _, RoutedEventArgs __) =>
		{
			PrefsSyncService current = PrefsSyncService.Current;
			if (current != null)
			{
				current.Enabled = _pfAccountSwitch.IsChecked == true;
			}
			PaintProfile();
		};
		_pfSyncNow = PfBtn(L("Đồng bộ ngay", "Sync Now"), async () =>
		{
			PrefsSyncService current = PrefsSyncService.Current;
			if (current != null)
			{
				_pfSyncNow.IsEnabled = false;
				try
				{
					await current.SyncNowAsync();
				}
				catch (Exception ex)
				{
					Diag.Silent("SettingsProfile.syncNow", ex);
					PfStatus(ex.Message, ex.Message);
				}
				finally
				{
					PaintProfile();
				}
			}
		});
		_pfSignIn = PfBtn(L("Đăng nhập", "Sign In"), () =>
		{
			AccountWindow.ShowFor(this);
		});
		StackPanel stackPanel4 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(16.0, 0.0, 0.0, 0.0)
		};
		stackPanel4.Children.Add(_pfSyncNow);
		stackPanel4.Children.Add(_pfSignIn);
		stackPanel4.Children.Add(new Border
		{
			Width = 10.0
		});
		stackPanel4.Children.Add(_pfAccountSwitch);
		_pfAccountDesc = Desc();
		profileHost.Children.Add(SetRowOf("logo", L("Tự lưu vào tài khoản", "Save to account automatically"), _pfAccountDesc, stackPanel4));
		profileHost.Children.Add(new TextBlock
		{
			Text = L("KHÔI PHỤC", "RESTORE"),
			Style = (Style)FindResource("GroupLabel")
		});
		_pfUndo = PfBtn(L("Hoàn tác", "Undo"), () =>
		{
			RunApply(() => svc.Undo());
		});
		_pfUndoDesc = Desc();
		_pfUndoRow = SetRowOf("refresh", L("Hoàn tác lần áp gần nhất", "Undo last apply"), _pfUndoDesc, Wrap(_pfUndo));
		profileHost.Children.Add(_pfUndoRow);
		profileHost.Children.Add(SetRowOf("folder", L("Các bản sao lưu tự động", "Automatic backups"), Desc(L($"Giữ {10} bản gần nhất, tạo trước mỗi lần áp và trước khi cập nhật CA05.", $"The latest {10} are kept, made before each apply and before CA05 updates.")), Wrap(PfBtn(L("Xem…", "View…"), OpenBackup))));
		_pfReset = PfBtn(L("Đặt lại…", "Reset…"), ResetDefaults);
		profileHost.Children.Add(SetRowOf("gear", L("Đặt lại về mặc định", "Reset to defaults"), Desc(L("Chọn nhóm cần đặt lại.", "Choose the groups to reset.")), Wrap(_pfReset)));
		TextBlock textBlock = Desc(L("Không nằm trong hồ sơ: bản quyền, lựa chọn gửi số liệu, lịch sử và kết quả kiểm tra, các thay đổi đã làm trên Windows. Muốn mang thiết lập Windows sang máy khác, dùng Hồ sơ bộ app ở Thiết lập máy mới.", "Not in the profile: license, the usage data choice, history and test results, changes made to Windows. To carry Windows setup to another PC, use an app set profile in New PC Setup."));
		textBlock.Margin = new Thickness(4.0, 14.0, 4.0, 8.0);
		profileHost.Children.Add(textBlock);
		svc.AutoSaveChanged += OnProfileAutoSave;
		PrefsSyncService sync = PrefsSyncService.Current;
		if (sync != null)
		{
			sync.StateChanged += OnProfileSyncState;
		}
		Closed += (object? _, EventArgs __) =>
		{
			svc.AutoSaveChanged -= OnProfileAutoSave;
			if (sync != null)
			{
				sync.StateChanged -= OnProfileSyncState;
			}
		};
		PaintProfile();
	}

	private Image IconImage(string icon, double size)
	{
		Image image = new Image
		{
			Width = size,
			Height = size
		};
		try
		{
			image.Source = (ImageSource)((IValueConverter)FindResource("Icon")).Convert(icon, typeof(ImageSource), null, CultureInfo.InvariantCulture);
		}
		catch (Exception ex)
		{
			Diag.Silent("SettingsProfile.icon", ex);
		}
		return image;
	}

	private static FrameworkElement Wrap(Button b)
	{
		return new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(6.0, 0.0, 0.0, 0.0),
			Children = { (UIElement)b }
		};
	}

	private void OnProfileAutoSave()
	{
		Dispatcher.BeginInvoke(new Action(PaintProfile));
	}

	private void OnProfileSyncState()
	{
		Dispatcher.BeginInvoke(new Action(PaintProfile));
	}

	private void PfStatus(string vi, string en)
	{
		_pfStatus.Text = L(vi, en);
		_pfStatus.Visibility = (string.IsNullOrEmpty(_pfStatus.Text) ? Visibility.Collapsed : Visibility.Visible);
	}

	private void PaintProfile()
	{
		if (_pfAutoSwitch == null)
		{
			return;
		}
		_pfPainting = true;
		try
		{
			SettingsFileService service = SettingsFileApp.Service;
			_pfAutoSwitch.IsChecked = service.AutoSaveOn;
			string autoSavePath = service.AutoSavePath;
			string text = L("Mỗi khi bạn đổi cài đặt, tệp đã chọn được cập nhật.", "Whenever you change a setting, the chosen file is updated.");
			if (autoSavePath.Length > 0)
			{
				text += L(" Tệp: " + autoSavePath, " File: " + autoSavePath);
			}
			if (service.AutoSaveNote.Length > 0)
			{
				text = text + "\n" + service.AutoSaveNote;
			}
			_pfAutoDesc.Text = text;
			PrefsSyncService current = PrefsSyncService.Current;
			bool flag = current == null || current.State == SyncState.SignedOut;
			_pfSignIn.Visibility = ((!((current != null) & flag)) ? Visibility.Collapsed : Visibility.Visible);
			_pfAccountSwitch.Visibility = (flag ? Visibility.Collapsed : Visibility.Visible);
			_pfSyncNow.Visibility = (flag ? Visibility.Collapsed : Visibility.Visible);
			if (current == null)
			{
				_pfAccountDesc.Text = L("Tính năng lưu vào tài khoản chưa mở. Phần tệp hồ sơ vẫn dùng đủ.", "Saving to your account is not available yet. The profile file still works fully.");
			}
			else
			{
				_pfAccountSwitch.IsChecked = current.Enabled && current.State != SyncState.Disabled;
				_pfAccountSwitch.IsEnabled = current.State != SyncState.Disabled;
				Button pfSyncNow = _pfSyncNow;
				bool flag2 = current.Enabled;
				if (flag2)
				{
					SyncState state = current.State;
					bool flag3 = ((state == SyncState.Syncing || state == SyncState.Disabled) ? true : false);
					flag2 = !flag3;
				}
				pfSyncNow.IsEnabled = flag2;
				_pfAccountDesc.Text = ((current.State == SyncState.Disabled) ? L("Tính năng lưu vào tài khoản chưa mở. Phần tệp hồ sơ vẫn dùng đủ.", "Saving to your account is not available yet. The profile file still works fully.") : (L("Đăng nhập trên máy khác là có lại cài đặt.", "Sign in on another PC to get your settings back.") + " " + current.StatusText + (flag ? "" : (" " + current.LastSyncText)) + BlockedNote()));
			}
			List<string> list = service.Backups();
			_pfUndoRow.Visibility = ((list.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
			DateTime? lastApplyLocal = service.LastApplyLocal;
			if (lastApplyLocal.HasValue)
			{
				DateTime valueOrDefault = lastApplyLocal.GetValueOrDefault();
				_pfUndoDesc.Text = ((service.LastApplyLabel.Length > 0) ? L($"Áp lúc {valueOrDefault.ToString("dd/MM HH:mm", CultureInfo.InvariantCulture)} từ \"{service.LastApplyLabel}\".", $"Applied {valueOrDefault.ToString("MMM d h:mm tt", CultureInfo.InvariantCulture)} from \"{service.LastApplyLabel}\".") : L("Áp lúc " + valueOrDefault.ToString("dd/MM HH:mm", CultureInfo.InvariantCulture) + ".", "Applied " + valueOrDefault.ToString("MMM d h:mm tt", CultureInfo.InvariantCulture) + "."));
			}
			else if (list.Count > 0)
			{
				DateTime lastWriteTime = File.GetLastWriteTime(list[0]);
				_pfUndoDesc.Text = L("Về bản sao lưu lúc " + lastWriteTime.ToString("dd/MM HH:mm", CultureInfo.InvariantCulture) + ".", "Back to the backup from " + lastWriteTime.ToString("MMM d h:mm tt", CultureInfo.InvariantCulture) + ".");
			}
			TextBlock pfSeedNote = _pfSeedNote;
			pfSeedNote.Text = service.LastSeed switch
			{
				SeedOutcome.Applied => L("Đã nạp hồ sơ cài đặt cạnh phần mềm (CA05.qa98settings) lúc mở app.", "Loaded the settings profile next to the app (CA05.qa98settings) at startup."), 
				SeedOutcome.Error => L("Tệp CA05.qa98settings cạnh phần mềm không dùng được: " + service.LastSeedErrorVi, "The CA05.qa98settings file next to the app could not be used: " + service.LastSeedErrorEn), 
				_ => "", 
			};
			_pfSeedNote.Visibility = ((_pfSeedNote.Text.Length <= 0) ? Visibility.Collapsed : Visibility.Visible);
		}
		catch (Exception ex)
		{
			Diag.Silent("SettingsProfile.paint", ex);
		}
		finally
		{
			_pfPainting = false;
		}
	}

	private static string BlockedNote()
	{
		int num = Enumerable.Count(UserPrefs.Current.Snapshot().Items, (KeyValuePair<string, PrefItem> kv) => kv.Value.Blocked);
		if (num != 0)
		{
			return L($" Tài khoản đã đầy, {num} mục chỉ lưu trên máy.", $" The account is full; {num} items are saved on this PC only.");
		}
		return "";
	}

	private static bool CanWrite(string dir)
	{
		try
		{
			string path = System.IO.Path.Combine(dir, ".qa98w" + Guid.NewGuid().ToString("N"));
			File.WriteAllText(path, "");
			File.Delete(path);
			return true;
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
			return false;
		}
	}

	private void PickProfileDir()
	{
		OpenFolderDialog openFolderDialog = new OpenFolderDialog
		{
			InitialDirectory = ProfileDir,
			Title = L("Chọn thư mục lưu hồ sơ cài đặt", "Choose where to save the settings profile")
		};
		if (openFolderDialog.ShowDialog(this) == true)
		{
			UserPrefs.Current?.Set("settings.profile_dir", openFolderDialog.FolderName);
			_pfDir.Text = openFolderDialog.FolderName;
			_pfDir.ToolTip = openFolderDialog.FolderName;
		}
	}

	private void SaveProfile()
	{
		string text = ProfileDir;
		if (!CanWrite(text))
		{
			Directory.CreateDirectory(DocsDir);
			text = DocsDir;
		}
		string text2 = System.IO.Path.Combine(text, SettingsFileFormat.SuggestedFileName(DateTime.Now));
		(string, string)? tuple = SettingsFileApp.Service.Save(text2);
		if (tuple.HasValue)
		{
			(string, string) valueOrDefault = tuple.GetValueOrDefault();
			PfStatus(valueOrDefault.Item1, valueOrDefault.Item2);
		}
		else
		{
			PfStatus("Đã lưu hồ sơ cài đặt: " + text2, "Settings profile saved: " + text2);
		}
	}

	private string PickFile(string dir)
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Filter = L("Hồ sơ cài đặt CA05 (*.qa98settings)|*.qa98settings|Mọi tệp (*.*)|*.*", "CA05 settings profile (*.qa98settings)|*.qa98settings|All files (*.*)|*.*"),
			CheckFileExists = true
		};
		if (dir != null && Directory.Exists(dir))
		{
			openFileDialog.InitialDirectory = dir;
		}
		else
		{
			openFileDialog.InitialDirectory = ProfileDir;
		}
		if (openFileDialog.ShowDialog(this) != true)
		{
			return null;
		}
		return openFileDialog.FileName;
	}

	private void OpenProfile()
	{
		OpenAndApply(PickFile(null), SettingsSource.File);
	}

	private void OpenBackup()
	{
		OpenAndApply(PickFile(SettingsFileApp.Service.BackupDir), SettingsSource.Backup);
	}

	private void OpenAndApply(string path, SettingsSource source)
	{
		if (path == null)
		{
			return;
		}
		SettingsFileOpen o = SettingsFileService.Open(path);
		if (o.Model == null)
		{
			PfStatus(o.ReasonVi, o.ReasonEn);
			return;
		}
		SettingsFileService svc = SettingsFileApp.Service;
		SettingsPreview pv = svc.Preview(o.Model, source);
		PrefsSyncService current = PrefsSyncService.Current;
		SettingsFilePreviewDialog settingsFilePreviewDialog = new SettingsFilePreviewDialog(pv, current != null && current.Enabled && current.State != SyncState.SignedOut)
		{
			Owner = this,
			WindowStartupLocation = WindowStartupLocation.CenterOwner
		};
		if (settingsFilePreviewDialog.ShowDialog() == true)
		{
			HashSet<string> groups = settingsFilePreviewDialog.SelectedGroups;
			string label = ((o.Model.Label.Length > 0) ? o.Model.Label : System.IO.Path.GetFileName(path));
			RunApply(() => svc.Apply(o.Model, groups, source, label));
		}
	}

	private void ResetDefaults()
	{
		SettingsFileService svc = SettingsFileApp.Service;
		SettingsPreview settingsPreview = svc.Preview(new SettingsFileModel
		{
			Device = svc.Machine
		}, SettingsSource.Defaults);
		foreach (PreviewGroup group in settingsPreview.Groups)
		{
			group.DefaultChecked = false;
		}
		SettingsFilePreviewDialog settingsFilePreviewDialog = new SettingsFilePreviewDialog(settingsPreview, syncOn: false, "Đặt lại về mặc định", "Reset to Defaults")
		{
			Owner = this,
			WindowStartupLocation = WindowStartupLocation.CenterOwner
		};
		if (settingsFilePreviewDialog.ShowDialog() == true)
		{
			HashSet<string> groups = settingsFilePreviewDialog.SelectedGroups;
			RunApply(() => svc.ResetDefaults(groups));
		}
	}

	private void RunApply(Func<ApplyResult> apply)
	{
		ApplyResult applyResult = apply();
		if (!applyResult.Ok)
		{
			PfStatus(applyResult.ErrorVi, applyResult.ErrorEn);
			PaintProfile();
			return;
		}
		int applied = applyResult.Applied;
		int count = applyResult.NotApplied.Count;
		if (count > 0)
		{
			PfStatus($"Đã áp {applied} mục. {count} mục chưa áp (cần quyền Admin hoặc đồng ý lại trên máy này).", $"Applied {applied} items. {count} items not applied (need Admin rights or consent on this PC).");
		}
		else
		{
			PfStatus($"Đã áp {applied} mục.", $"Applied {applied} items.");
		}
		Button[] array = new Button[3] { _pfOpen, _pfUndo, _pfReset };
		for (int i = 0; i < array.Length; i++)
		{
			array[i].IsEnabled = false;
		}
		DispatcherTimer t = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(5L)
		};
		t.Tick += (object? _, EventArgs __) =>
		{
			t.Stop();
			Button[] array2 = new Button[3] { _pfOpen, _pfUndo, _pfReset };
			for (int j = 0; j < array2.Length; j++)
			{
				array2[j].IsEnabled = true;
			}
		};
		t.Start();
		PaintProfile();
		if (applyResult.LanguageChangedTo != null && applyResult.LanguageChangedTo != LanguageManager.CurrentLanguage)
		{
			LanguageSwitch.Request(applyResult.LanguageChangedTo);
		}
	}

	private void ToggleAutoSave()
	{
		if (!_pfPainting)
		{
			SettingsFileService service = SettingsFileApp.Service;
			if (_pfAutoSwitch.IsChecked != true)
			{
				service.DisableAutoSave();
				PaintProfile();
			}
			else
			{
				PickAutoSavePath(change: false);
			}
		}
	}

	private void PickAutoSavePath(bool change)
	{
		SettingsFileService service = SettingsFileApp.Service;
		string autoSavePath = service.AutoSavePath;
		Directory.CreateDirectory(DocsDir);
		SaveFileDialog saveFileDialog = new SaveFileDialog
		{
			InitialDirectory = ((autoSavePath.Length > 0 && Directory.Exists(System.IO.Path.GetDirectoryName(autoSavePath))) ? System.IO.Path.GetDirectoryName(autoSavePath) : DocsDir),
			FileName = ((autoSavePath.Length > 0) ? System.IO.Path.GetFileName(autoSavePath) : "CA05.qa98settings"),
			DefaultExt = ".qa98settings",
			Filter = L("Hồ sơ cài đặt CA05 (*.qa98settings)|*.qa98settings|Mọi tệp (*.*)|*.*", "CA05 settings profile (*.qa98settings)|*.qa98settings|All files (*.*)|*.*"),
			AddExtension = true,
			OverwritePrompt = false
		};
		if (saveFileDialog.ShowDialog(this) != true)
		{
			PaintProfile();
			return;
		}
		if (change && !service.AutoSaveOn)
		{
			UserPrefs.Current.Set("settingsfile.path", saveFileDialog.FileName);
			PaintProfile();
			return;
		}
		(string, string)? tuple = service.EnableAutoSave(saveFileDialog.FileName);
		if (tuple.HasValue)
		{
			(string, string) valueOrDefault = tuple.GetValueOrDefault();
			PfStatus("Chưa bật tự lưu: " + valueOrDefault.Item1, "Auto-save not turned on: " + valueOrDefault.Item2);
		}
		else
		{
			PfStatus("Đã bật tự lưu vào " + saveFileDialog.FileName, "Auto-save turned on: " + saveFileDialog.FileName);
		}
		PaintProfile();
	}

	public SettingsWindow()
		: this(null)
	{
	}

	public SettingsWindow(string initialSection)
	{
		InitializeComponent();
		DialogSizing.ClampMaxSize(this);
		DialogSizing.ClampMinSize(this);
		Current = this;
		_init = true;
		try
		{
			ChkStartup.IsChecked = AppSettings.StartWithWindowsCached == true;
			ChkStartup.IsEnabled = AppSettings.StartWithWindowsCached.HasValue;
			RefreshStartupAsync();
			ChkAutoUpdate.IsChecked = AppSettings.AutoCheckUpdates;
			SyncThemeButtons();
			RbEn.IsChecked = LanguageManager.IsEnglish;
			RbVi.IsChecked = !LanguageManager.IsEnglish;
			SyncScale();
			TxtInstallId.Text = AppTelemetryService.InstallationId;
		}
		catch (Exception ex)
		{
			Diag.Silent("SettingsWindow.Init", ex);
		}
		_init = false;
		ApplyTexts();
		BuildInstallSettings();
		try
		{
			BuildAiSearchSettings();
		}
		catch (Exception ex2)
		{
			Diag.Silent("SettingsWindow.AiSearch", ex2);
		}
		BuildProfilePage();
		BuildAboutAuthCard();
		SelectSection(initialSection);
		LanguageManager.LanguageChanged += ApplyTexts;
		AppSettings.Changed += OnAppSettingsChanged;
		AppTelemetryService.LegalChanged += OnLegalChanged;
		AppTelemetryService.ConfigReceived += OnConfigReceived;
		UpdateService.UpdateAvailable += OnUpdateAvailable;
		UpdateService.UpdateWithdrawn += OnUpdateWithdrawn;
		_checkTimer.Tick += CheckTimer_Tick;
		Closed += (object? s, EventArgs e) =>
		{
			if (Current == this)
			{
				Current = null;
			}
			LanguageManager.LanguageChanged -= ApplyTexts;
			AppSettings.Changed -= OnAppSettingsChanged;
			AppTelemetryService.LegalChanged -= OnLegalChanged;
			AppTelemetryService.ConfigReceived -= OnConfigReceived;
			UpdateService.UpdateAvailable -= OnUpdateAvailable;
			UpdateService.UpdateWithdrawn -= OnUpdateWithdrawn;
			_checkTimer.Stop();
			if (!_launched)
			{
				try
				{
					_cts.Cancel();
				}
				catch (Exception ex3)
				{
					Diag.Silent("SettingsWindow.Catch", ex3);
				}
			}
		};
		if (AppTelemetryService.Current == null)
		{
			_ = CheckGitHubFromSettingsAsync(manual: false);
		}
	}

	private void BuildAboutAuthCard()
	{
		if (AboutHost == null)
		{
			return;
		}
		var (devId, devDesc) = SharedLicenseService.GetDeviceId();
		StackPanel body = new StackPanel();
		body.Children.Add(new TextBlock
		{
			Text = L("Bản quyền & Bảo mật đăng nhập", "License & Login Security"),
			Style = (Style)FindResource("SecTitle")
		});

		TextBlock txtLic = new TextBlock
		{
			Style = (Style)FindResource("BodyText"),
			Margin = new Thickness(0.0, 2.0, 0.0, 8.0)
		};
		void RefreshLicText()
		{
			SharedLicenseInfo info = SharedLicenseService.CurrentInfo;
			string licDesc = (info != null) ? SharedLicenseService.Describe(info) : L("Chưa kích hoạt", "Not activated");
			txtLic.Text = L("Mã thiết bị: ", "Device ID: ") + devId + "  (" + devDesc + ")\n" + L("Bản quyền: ", "License: ") + licDesc;
		}
		RefreshLicText();
		body.Children.Add(txtLic);

		StackPanel licBtns = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
		};
		Button btnCopyDev = new Button
		{
			Content = L("Sao chép mã thiết bị", "Copy device ID"),
			Padding = new Thickness(12.0, 6.0, 12.0, 6.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		btnCopyDev.Click += (object s, RoutedEventArgs e) =>
		{
			try
			{
				Clipboard.SetText(devId);
				btnCopyDev.Content = L("✓ Đã sao chép", "✓ Copied");
			}
			catch (Exception)
			{
			}
		};
		licBtns.Children.Add(btnCopyDev);

		Button btnKey = new Button
		{
			Content = L("Đổi / Nhập key mới…", "Change / Enter key…"),
			Padding = new Thickness(12.0, 6.0, 12.0, 6.0)
		};
		btnKey.Click += (object s, RoutedEventArgs e) =>
		{
			if (LicenseActivationWindow.ShowActivation(devId, "", devDesc, this))
			{
				RefreshLicText();
			}
		};
		licBtns.Children.Add(btnKey);
		body.Children.Add(licBtns);

		DockPanel lockRow = new DockPanel
		{
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		CheckBox chkLock = new CheckBox
		{
			Style = (Style)FindResource("Switch"),
			IsChecked = AppLockService.IsLoginRequiredOnStartup(),
			VerticalAlignment = VerticalAlignment.Center
		};
		chkLock.Click += (object s, RoutedEventArgs e) =>
		{
			bool want = chkLock.IsChecked == true;
			if (want && !AppLockService.IsConfigured())
			{
				if (!AppLoginWindow.ShowLogin(this, forceSetupMode: true))
				{
					chkLock.IsChecked = false;
					return;
				}
			}
			AppLockService.SetLoginEnabled(want);
		};
		DockPanel.SetDock(chkLock, Dock.Right);
		lockRow.Children.Add(chkLock);

		Button btnChangePw = new Button
		{
			Content = L("Đổi mật khẩu…", "Change password…"),
			Padding = new Thickness(12.0, 5.0, 12.0, 5.0),
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		btnChangePw.Click += (object s, RoutedEventArgs e) =>
		{
			if (AppLoginWindow.ShowLogin(this, forceSetupMode: true))
			{
				chkLock.IsChecked = true;
			}
		};
		DockPanel.SetDock(btnChangePw, Dock.Right);
		lockRow.Children.Add(btnChangePw);

		StackPanel lockDesc = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
		lockDesc.Children.Add(new TextBlock
		{
			Text = L("Yêu cầu mật khẩu khi mở phần mềm", "Require password at startup"),
			Style = (Style)FindResource("RowTitle")
		});
		lockDesc.Children.Add(new TextBlock
		{
			Text = L("Khóa truy cập theo thiết bị; khóa tạm thời nếu nhập sai quá 5 lần.", "Device-bound password lock; temporary lockout after 5 wrong attempts."),
			Style = (Style)FindResource("RowDesc")
		});
		lockRow.Children.Add(lockDesc);
		body.Children.Add(lockRow);

		Border card = new Border
		{
			Style = (Style)FindResource("Card"),
			Child = body
		};
		int insertIdx = Math.Min(2, AboutHost.Children.Count);
		AboutHost.Children.Insert(insertIdx, card);
	}

	public void SelectSection(string section)
	{
		string text = (section ?? "").Trim().ToLowerInvariant();
		if (text == null)
		{
			return;
		}
		switch (text.Length)
		{
		case 7:
			switch (text[2])
			{
			case 'n':
				if (text == "general")
				{
					NavList.SelectedIndex = 0;
				}
				break;
			case 'o':
				if (text == "profile")
				{
					NavList.SelectedIndex = 1;
				}
				break;
			case 'c':
				if (text == "license")
				{
					NavList.SelectedIndex = 2;
				}
				break;
			case 'i':
				if (text == "privacy")
				{
					NavList.SelectedIndex = 5;
				}
				break;
			}
			break;
		case 4:
			if (text == "tray")
			{
				OpenTrayInTools();
			}
			break;
		case 6:
			if (text == "update")
			{
				NavList.SelectedIndex = 3;
			}
			break;
		case 5:
			if (text == "about")
			{
				NavList.SelectedIndex = 4;
			}
			break;
		}
	}

	private void OpenTrayInTools()
	{
		Window owner = Owner ?? Application.Current?.MainWindow;
		Dispatcher dispatcher = Dispatcher;
		if (IsLoaded)
		{
			Close();
		}
		dispatcher.BeginInvoke((Action)(() =>
		{
			try
			{
				ToolsWindow.ShowSingle(owner, "Tray");
			}
			catch (Exception ex)
			{
				Diag.Silent("SettingsWindow.OpenTrayInTools", ex);
			}
		}));
	}

	private static string Tr(string key)
	{
		return LanguageManager.T(key);
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private void BuildInstallSettings()
	{
		StackPanel installSettingsHost = InstallSettingsHost;
		installSettingsHost.Children.Add(new TextBlock
		{
			Text = L("CÀI PHẦN MỀM", "SOFTWARE INSTALL"),
			Style = (Style)FindResource("GroupLabel")
		});
		ComboBox limit = new ComboBox
		{
			Width = 110.0,
			MinHeight = 36.0,
			Margin = new Thickness(16.0, 0.0, 0.0, 0.0),
			VerticalContentAlignment = VerticalAlignment.Center
		};
		int[] array = new int[5] { 2, 5, 10, 20, 50 };
		foreach (int num in array)
		{
			limit.Items.Add(new ComboBoxItem
			{
				Content = $"{num} GB",
				Tag = num
			});
		}
		limit.SelectedItem = limit.Items.Cast<ComboBoxItem>().FirstOrDefault((ComboBoxItem comboBoxItem) => (int)comboBoxItem.Tag == AppSettings.InstallCacheGb) ?? limit.Items[2];
		limit.ToolTip = L("Dung lượng tối đa cho bộ cài đã tải. Vượt trần thì bộ cài dùng lâu nhất bị xoá trước.", "Maximum space for downloaded installers. Over the limit, the least recently used installers are removed first.");
		limit.SelectionChanged += (object _, SelectionChangedEventArgs __) =>
		{
			if (limit.SelectedItem is ComboBoxItem comboBoxItem)
			{
				AppSettings.InstallCacheGb = (int)comboBoxItem.Tag;
				_ = RefreshCacheSize();
			}
		};
		_cacheClean = new Button
		{
			Content = L("Dọn cache", "Clear cache"),
			Padding = new Thickness(14.0, 6.0, 14.0, 6.0),
			Margin = new Thickness(10.0, 0.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		_cacheClean.Click += async (object _, RoutedEventArgs __) =>
		{
			await ClearInstallCache();
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel.Children.Add(limit);
		stackPanel.Children.Add(_cacheClean);
		_cacheDesc = new TextBlock
		{
			Style = (Style)FindResource("RowDesc"),
			Text = L("Đang đọc dung lượng…", "Reading size…")
		};
		installSettingsHost.Children.Add(SetRowOf("folder", L("Bộ nhớ đệm bộ cài", "Installer cache"), _cacheDesc, stackPanel));
		CheckBox par = new CheckBox
		{
			Style = (Style)FindResource("Switch"),
			IsChecked = AppSettings.InstallParallelDownload,
			Margin = new Thickness(16.0, 0.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		par.Click += (object _, RoutedEventArgs __) =>
		{
			AppSettings.InstallParallelDownload = par.IsChecked == true;
		};
		installSettingsHost.Children.Add(SetRowOf("net", L("Tải song song", "Parallel downloads"), new TextBlock
		{
			Style = (Style)FindResource("RowDesc"),
			Text = L("Tải sẵn tối đa 3 bộ cài trong lúc ứng dụng trước đang cài. Tắt nếu mạng yếu.", "Pre-download up to 3 installers while the previous app installs. Turn off on a slow connection.")
		}, par));
		TextBox bw = new TextBox
		{
			Width = 90.0,
			MinHeight = 32.0,
			VerticalContentAlignment = VerticalAlignment.Center,
			Text = ((AppSettings.InstallBandwidthKBps > 0) ? AppSettings.InstallBandwidthKBps.ToString(CultureInfo.InvariantCulture) : "")
		};
		bw.LostKeyboardFocus += (object _, KeyboardFocusChangedEventArgs __) =>
		{
			SaveBw();
		};
		bw.KeyDown += (object _, KeyEventArgs e) =>
		{
			if (e.Key == Key.Return)
			{
				SaveBw();
			}
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(16.0, 0.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel2.Children.Add(bw);
		stackPanel2.Children.Add(new TextBlock
		{
			Text = "KB/s",
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center,
			Style = (Style)FindResource("RowDesc")
		});
		installSettingsHost.Children.Add(SetRowOf("stats", L("Giới hạn băng thông", "Bandwidth limit"), new TextBlock
		{
			Style = (Style)FindResource("RowDesc"),
			Text = L("Để trống = không giới hạn. Áp cho bộ cài tải thẳng từ nhà phát hành; gói qua winget do winget tự tải.", "Leave empty for no limit. Applies to installers downloaded directly from the publisher; winget packages are downloaded by winget itself.")
		}, stackPanel2));
		RefreshCacheSize();
		installSettingsHost.Children.Add(new AutoUpdateSettingsPanel
		{
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		});
		void SaveBw()
		{
			string text = bw.Text.Trim();
			int result;
			if (text.Length == 0)
			{
				AppSettings.InstallBandwidthKBps = 0;
			}
			else if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out result))
			{
				AppSettings.InstallBandwidthKBps = result;
			}
			bw.Text = ((AppSettings.InstallBandwidthKBps > 0) ? AppSettings.InstallBandwidthKBps.ToString(CultureInfo.InvariantCulture) : "");
		}
	}

	private Border SetRowOf(string icon, string title, TextBlock desc, FrameworkElement right)
	{
		DockPanel dockPanel = new DockPanel();
		DockPanel.SetDock(right, Dock.Right);
		dockPanel.Children.Add(right);
		Image image = new Image
		{
			Width = 20.0,
			Height = 20.0
		};
		try
		{
			image.Source = (ImageSource)((IValueConverter)FindResource("Icon")).Convert(icon, typeof(ImageSource), null, CultureInfo.InvariantCulture);
		}
		catch (Exception ex)
		{
			Diag.Silent("SettingsWindow.InstallIcon", ex);
		}
		dockPanel.Children.Add(new Border
		{
			Style = (Style)FindResource("RowIcon"),
			Child = image
		});
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = title,
			Style = (Style)FindResource("RowTitle")
		});
		desc.TextWrapping = TextWrapping.Wrap;
		stackPanel.Children.Add(desc);
		dockPanel.Children.Add(stackPanel);
		return new Border
		{
			Style = (Style)FindResource("SetRow"),
			Child = dockPanel
		};
	}

	private static long DirSize(string dir)
	{
		try
		{
			return Directory.Exists(dir) ? new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum((FileInfo f) => f.Length) : 0;
		}
		catch (Exception ex)
		{
			Diag.Silent("SettingsWindow.CacheSize", ex);
			return 0L;
		}
	}

	private static string Gb(long b)
	{
		if (b >= 1073741824)
		{
			return $"{(double)b / 1073741824.0:0.0} GB";
		}
		return $"{(double)b / 1048576.0:0.#} MB";
	}

	private async Task RefreshCacheSize()
	{
		long num = await Task.Run(() => DirSize(SoftwareInstallService.CacheRoot));
		int installCacheGb = AppSettings.InstallCacheGb;
		_cacheDesc.Text = L($"Đang dùng {Gb(num)} / tối đa {installCacheGb} GB. Bộ cài đã kiểm mã băm + chữ ký được giữ lại để cài lại không phải tải lại.", $"Using {Gb(num)} of {installCacheGb} GB. Hash- and signature-checked installers are kept so reinstalls don't download again.");
		_cacheClean.IsEnabled = num > 0;
	}

	private async Task ClearInstallCache()
	{
		_cacheClean.IsEnabled = false;
		string root = SoftwareInstallService.CacheRoot;
		long before = await Task.Run(() => DirSize(root));
		await Task.Run(() =>
		{
			if (!Directory.Exists(root))
			{
				return;
			}
			foreach (FileInfo item in new DirectoryInfo(root).EnumerateFiles("*", SearchOption.AllDirectories))
			{
				try
				{
					item.Delete();
				}
				catch (Exception ex)
				{
					Diag.Silent("SettingsWindow.CacheClean", ex);
				}
			}
		});
		long after = await Task.Run(() => DirSize(root));
		await RefreshCacheSize();
		if (after > 0)
		{
			_cacheDesc.Text += L(" Còn " + Gb(after) + " đang được dùng nên chưa xoá được.", " " + Gb(after) + " is in use and was not removed.");
		}
		else if (before > 0)
		{
			_cacheDesc.Text = L($"Đã dọn {Gb(before)}. Đang dùng 0 MB / tối đa {AppSettings.InstallCacheGb} GB.", $"Cleared {Gb(before)}. Using 0 MB of {AppSettings.InstallCacheGb} GB.");
		}
	}

	private void ApplyTexts()
	{
		Title = Tr("set.title");
		TxtNavTitle.Text = L("Cài đặt", "Settings");
		TxtNavVersion.Text = AppTelemetryService.DefaultAppName + " " + AppTelemetryService.AppVersion();
		NavGeneral.Text = Tr("set.tab.general");
		NavUpdate.Text = Tr("set.tab.update");
		NavAbout.Text = Tr("set.tab.about");
		NavPrivacy.Text = Tr("set.tab.privacy");
		TabGeneral.Header = Tr("set.tab.general");
		NavProfile.Text = L("Hồ sơ cài đặt", "Settings Profile");
		TabProfile.Header = NavProfile.Text;
		TabUpdate.Header = Tr("set.tab.update");
		TabAbout.Header = Tr("set.tab.about");
		TabPrivacy.Header = Tr("set.tab.privacy");
		BtnClose.Content = Tr("set.close");
		RefreshFeedbackButton();
		TxtGenTitle.Text = Tr("set.tab.general");
		TxtGenSub.Text = L("Khởi động, giao diện và ngôn ngữ của CA05.", "Startup, appearance and language of CA05.");
		TxtGrpStartup.Text = L("KHỞI ĐỘNG & NGÔN NGỮ", "STARTUP & LANGUAGE");
		SyncElevationRow();
		TxtStartupTitle.Text = Tr("set.startup");
		TxtStartupDesc.Text = Tr("set.startup.desc");
		TxtGrpLook.Text = L("GIAO DIỆN & CHỦ ĐỀ MÀU", "APPEARANCE & THEME");
		TxtThemeTitle.Text = Tr("set.theme");
		TxtThemeDesc.Text = L("Nền sáng hoặc nền tối cho toàn bộ phần mềm.", "Light or dark background for the whole app.");
		RbLight.Content = L("Sáng", "Light");
		RbDark.Content = L("Tối", "Dark");
		TxtPaletteTitle.Text = Tr("set.palette");
		TxtPaletteDesc.Text = Tr("set.palette.desc");
		ChkMica.Content = (Win11Chrome.MicaSupported ? L("Nền Mica trong suốt nhẹ của Windows 11 (cửa sổ chính)", "Windows 11 Mica backdrop (main window)") : L("Nền Mica (cần Windows 11 22H2 trở lên)", "Mica backdrop (needs Windows 11 22H2 or later)"));
		ChkMica.IsEnabled = Win11Chrome.MicaSupported;
		ChkMica.IsChecked = AppSettings.UseMica && Win11Chrome.MicaSupported;
		BuildThemeCards();
		TxtScaleTitle.Text = L("Cỡ giao diện", "Interface size");
		TxtScaleDesc.Text = L("100% / 110% / 125%, có hiệu lực ngay. Giữ Ctrl và dùng + / - / 0 tại cửa sổ chính để thay đổi nhanh.", "100% / 110% / 125%, applies instantly. You can also use Ctrl and + / - / 0 in the main window.");
		TxtLangTitle.Text = Tr("set.language");
		TxtLangDesc.Text = L("Đổi xong CA05 sẽ tự mở lại bằng ngôn ngữ mới.", "CA05 restarts in the new language after you switch.");
		RbVi.Content = Tr("set.lang.vi");
		RbEn.Content = Tr("set.lang.en");
		TxtGrpTrayShortcut.Text = L("KHAY HỆ THỐNG (SYSTEM TRAY)", "SYSTEM TRAY");
		TxtTrayShortcutTitle.Text = L("Khay hệ thống đã chuyển vào Công cụ (Tools)", "System tray settings moved to Tools");
		TxtTrayShortcutDesc.Text = L("Mở Tools › Khay hệ thống: icon khay, nhiệt độ CPU, pin + %, tốc độ mạng trên thanh tác vụ, mẫu nhanh, ảnh riêng...", "Open Tools › System tray: tray icons, CPU temperature, battery + %, network speed on the taskbar, presets, your own images...");
		TxtUpdTitle.Text = Tr("set.tab.update");
		TxtUpdSub.Text = L("Phiên bản, nhật ký thay đổi và cập nhật tự động.", "Version, changelog and automatic updates.");
		TxtCurLabel.Text = Tr("set.update.cur");
		TxtLatestLabel.Text = Tr("set.update.latest");
		TxtChangelogTitle.Text = Tr("set.update.changelog");
		TxtAutoUpdateTitle.Text = Tr("set.autoupdate");
		TxtAutoUpdateDesc.Text = Tr("set.autoupdate.desc");
		RefreshUpdateUi();
		TxtAboutPageTitle.Text = Tr("set.tab.about");
		TxtAboutVersion.Text = Tr("set.about.version") + ": " + AppTelemetryService.AppVersion();
		TxtAboutAuthor.Text = Tr("set.about.author") + ": Nguyễn Chí Công   ·   " + BuildAuthorContact();
		ApplyLegal();
		TxtPrivacyPageTitle.Text = Tr("set.tab.privacy");
		TxtInstallIdLabel.Text = Tr("set.privacy.id");
		TxtInstallIdHint.Text = Tr("set.privacy.idhint");
		BtnCopyId.Content = Tr("set.privacy.copy");
	}

	private void Post(Action a)
	{
		try
		{
			Dispatcher.BeginInvoke(a);
		}
		catch (Exception ex)
		{
			Diag.Silent("SettingsWindow.Catch", ex);
		}
	}

	private void TrayShortcut_Click(object sender, MouseButtonEventArgs e)
	{
		OpenTrayInTools();
	}

	private void OnAppSettingsChanged()
	{
		Post(SyncScale);
	}

	private void OnLegalChanged()
	{
		Post(ApplyLegal);
	}

	private void ApplyLegal()
	{
		try
		{
			LegalBundle legal = AppTelemetryService.GetLegal();
			string text = Tr("set.legal.loading");
			TxtLicenseTitle.Text = "✔ " + ((legal != null && !string.IsNullOrWhiteSpace(legal.License.DisplayTitle)) ? legal.License.DisplayTitle : Tr("set.license.title"));
			TxtLicenseBody.Text = ((legal != null) ? legal.License.DisplayContent : text);
			TxtDisclaimerTitle.Text = "⚠ " + ((legal != null && !string.IsNullOrWhiteSpace(legal.Disclaimer.DisplayTitle)) ? legal.Disclaimer.DisplayTitle : Tr("set.disclaimer.title"));
			TxtDisclaimerBody.Text = ((legal != null) ? legal.Disclaimer.DisplayContent : text);
			TxtPrivacyTitle.Text = "\ud83d\udd12 " + ((legal != null && !string.IsNullOrWhiteSpace(legal.Privacy.DisplayTitle)) ? legal.Privacy.DisplayTitle : Tr("set.privacy.title"));
			TxtPrivacyBody.Text = ((legal != null) ? legal.Privacy.DisplayContent : text);
		}
		catch (Exception ex)
		{
			Diag.Silent("SettingsWindow.ApplyLegal", ex);
		}
	}














	private void OnConfigReceived(RemoteConfig cfg)
	{
		Post(() =>
		{
			if (_checking)
			{
				_checking = false;
				_checkTimer.Stop();
				ref string notice = ref _notice;
				string text = (LanguageManager.IsEnglish ? "✓ Checked at " : "✓ Đã kiểm tra lúc ");
				string text2 = DateTime.Now.ToString("HH:mm:ss");
				string text3 = ((UpdateService.PendingUpdate != null) ? "" : (LanguageManager.IsEnglish ? " — you have the latest version." : " — đang dùng bản mới nhất."));
				notice = text + text2 + text3;
			}
			RefreshUpdateUi();
		});
	}

	private void OnUpdateAvailable(RemoteUpdateInfo u)
	{
		Post(RefreshUpdateUi);
	}

	private void OnUpdateWithdrawn()
	{
		Post(RefreshUpdateUi);
	}

	private void CheckTimer_Tick(object sender, EventArgs e)
	{
		_checkTimer.Stop();
		if (_checking)
		{
			_checking = false;
			_notice = Tr("set.update.offline");
			RefreshUpdateUi();
		}
	}

	private void RefreshUpdateUi()
	{
		try
		{
			string text = AppTelemetryService.AppVersion();
			RemoteConfig current = AppTelemetryService.Current;
			RemoteUpdateInfo remoteUpdateInfo = current?.Update;
			RemoteUpdateInfo pendingUpdate = UpdateService.PendingUpdate;
			TxtCurVersion.Text = text;
			bool flag = remoteUpdateInfo != null && !string.IsNullOrWhiteSpace(remoteUpdateInfo.LatestVersion);
			TextBlock txtLatestVersion = TxtLatestVersion;
			string text2;
			if (flag)
			{
				text2 = remoteUpdateInfo.LatestVersion.Trim().TrimStart(new char[2] { 'v', 'V' });
			}
			else
			{
				text2 = ((current == null) ? "—" : text);
			}
			txtLatestVersion.Text = text2;
			string text3;
			string name;
			string name2;
			if (_checking)
			{
				text3 = Tr("set.update.checking");
				name = "AccentSoftBrush";
				name2 = "AccentDarkBrush";
			}
			else if (current == null)
			{
				text3 = Tr("set.update.st.none");
				name = "WarnBgBrush";
				name2 = "WarnBrush";
			}
			else if (pendingUpdate != null && (pendingUpdate.Mandatory || BelowMinRequired(pendingUpdate)))
			{
				text3 = Tr("set.update.st.must");
				name = "ErrBgBrush";
				name2 = "ErrBrush";
			}
			else if (pendingUpdate != null)
			{
				text3 = Tr("set.update.st.new");
				name = "AccentSoftBrush";
				name2 = "AccentDarkBrush";
			}
			else
			{
				text3 = Tr("set.update.st.latest");
				name = "OkBgBrush";
				name2 = "OkBrush";
			}
			TxtStatus.Text = text3;
			BadgeStatus.SetResourceReference(Border.BackgroundProperty, name);
			TxtStatus.SetResourceReference(TextBlock.ForegroundProperty, name2);
			string text4 = remoteUpdateInfo?.Changelog;
			TxtChangelog.Text = (string.IsNullOrWhiteSpace(text4) ? Tr((current == null) ? "set.update.nolog.offline" : "set.update.nochangelog") : text4.Trim());
			bool flag2 = pendingUpdate != null && string.Equals(pendingUpdate.PackageType, "browser_link", StringComparison.OrdinalIgnoreCase);
			BtnCheckUpdate.Content = Tr(_checking ? "set.update.checking" : "set.update.check");
			BtnCheckUpdate.IsEnabled = !_checking && !_busy;
			BtnApplyUpdate.Content = Tr(flag2 ? "set.update.open" : "set.update.apply");
			BtnApplyUpdate.IsEnabled = pendingUpdate != null && !_busy && !_checking;
			if (!_busy)
			{
				if (string.IsNullOrEmpty(_notice))
				{
					PanelProgress.Visibility = Visibility.Collapsed;
					return;
				}
				PanelProgress.Visibility = Visibility.Visible;
				BarDownload.Visibility = Visibility.Collapsed;
				TxtProgressPct.Text = "";
				TxtProgressMsg.Text = _notice;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("SettingsWindow.RefreshUpdateUi", ex);
		}
	}

	private static bool BelowMinRequired(RemoteUpdateInfo u)
	{
		if (u == null || string.IsNullOrWhiteSpace(u.MinRequiredVersion))
		{
			return false;
		}
		if (Version.TryParse(u.MinRequiredVersion.Trim().TrimStart(new char[2] { 'v', 'V' }), out Version result) && Version.TryParse(AppTelemetryService.AppVersion(), out Version result2))
		{
			return result2 < result;
		}
		return false;
	}

	private void BtnCheckUpdate_Click(object sender, RoutedEventArgs e)
	{
		if (!_checking && !_busy)
		{
			_ = CheckGitHubFromSettingsAsync(manual: true);
		}
	}

	private async Task CheckGitHubFromSettingsAsync(bool manual)
	{
		if (_checking || _busy)
		{
			return;
		}
		_checking = true;
		_notice = null;
		RefreshUpdateUi();
		_checkTimer.Stop();
		_checkTimer.Start();
		try
		{
			var (ok, _, err) = await UpdateService.CheckGitHubAsync(force: manual, ct: _cts.Token);
			if (!ok && IsLoaded)
			{
				_checking = false;
				_checkTimer.Stop();
				_notice = string.IsNullOrWhiteSpace(err) ? Tr("set.update.offline") : (Tr("set.update.offline") + " (" + err + ")");
				RefreshUpdateUi();
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("SettingsWindow.CheckGitHub", ex);
		}
	}

	private void SetProgress(int pct)
	{
		pct = Math.Max(0, Math.Min(100, pct));
		PanelProgress.Visibility = Visibility.Visible;
		BarDownload.Visibility = Visibility.Visible;
		BarDownload.Value = pct;
		TxtProgressPct.Text = pct + "%";
		TxtProgressMsg.Text = _stepMsg ?? Tr("set.update.downloading");
	}

	private async void BtnApplyUpdate_Click(object sender, RoutedEventArgs e)
	{
		RemoteUpdateInfo u = UpdateService.PendingUpdate;
		if (u == null || _busy)
		{
			return;
		}
		if (string.Equals(u.PackageType, "browser_link", StringComparison.OrdinalIgnoreCase))
		{
			AppTelemetryService.OpenUrl(u.DownloadUrl);
			return;
		}
		_busy = true;
		_notice = null;
		bool exiting = false;
		try
		{
			BtnApplyUpdate.IsEnabled = false;
			BtnCheckUpdate.IsEnabled = false;
			_stepMsg = null;
			SetProgress(0);
			Progress<int> progress = new Progress<int>(SetProgress);
			Progress<string> status = new Progress<string>((string s) =>
			{
				_stepMsg = s;
				TxtProgressMsg.Text = s;
			});
			UpdateService svc = new UpdateService
			{
				Status = status
			};
			bool ok = true;
			if (InstallHubWindow.AppWorkBusy)
			{
				ok = await Task.Run(() => svc.EnsurePackageAsync(u, progress, _cts.Token)) != null;
				if (ok)
				{
					_stepMsg = L("Đã tải xong. CA05 sẽ cập nhật ngay khi các việc đang chạy (cài / gỡ phần mềm) xong.", "Downloaded. CA05 will update as soon as the running work (app installs / uninstalls) finishes.");
					TxtProgressMsg.Text = _stepMsg;
					await InstallHubWindow.WaitWorkDoneAsync(_cts.Token);
				}
			}
			bool flag = ok;
			if (flag)
			{
				flag = await svc.ApplyAsync(u, progress, _cts.Token);
			}
			if (flag)
			{
				exiting = true;
				_launched = true;
				SetProgress(100);
				TxtProgressMsg.Text = Tr("set.update.restarting");
				Application.Current.Shutdown();
				DispatcherTimer dispatcherTimer = new DispatcherTimer();
				dispatcherTimer.Interval = TimeSpan.FromSeconds(8L);
				dispatcherTimer.Tick += (object? s, EventArgs ev) =>
				{
					Environment.Exit(0);
				};
				dispatcherTimer.Start();
			}
			else if (!_cts.IsCancellationRequested)
			{
				_notice = Tr("set.update.fail");
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("SettingsWindow.Apply", ex);
			_notice = Tr("set.update.fail");
		}
		finally
		{
			if (!exiting)
			{
				_busy = false;
				if (IsLoaded)
				{
					RefreshUpdateUi();
				}
			}
		}
	}

	private void ChkAutoUpdate_Click(object sender, RoutedEventArgs e)
	{
		if (!_init)
		{
			AppSettings.AutoCheckUpdates = ChkAutoUpdate.IsChecked == true;
		}
	}

	private void ChkMica_Click(object sender, RoutedEventArgs e)
	{
		AppSettings.UseMica = ChkMica.IsChecked == true;
		Win11Chrome.ApplyAll();
	}

	private async Task RefreshStartupAsync()
	{
		try
		{
			bool value = await AppSettings.QueryStartWithWindowsAsync();
			_init = true;
			try
			{
				ChkStartup.IsChecked = value;
			}
			finally
			{
				_init = false;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Settings.Startup", ex);
		}
		finally
		{
			ChkStartup.IsEnabled = true;
		}
	}

	private void SyncElevationRow()
	{
		try
		{
			bool isElevated = ElevationService.IsElevated;
			if (TxtElevationTitle != null)
			{
				TxtElevationTitle.Text = Tr("elev.rowtitle");
			}
			if (TxtElevationDesc != null)
			{
				TxtElevationDesc.Text = (isElevated ? Tr("elev.rowdesc.admin") : Tr("elev.rowdesc.standard"));
			}
			if (BtnRestartElevated != null)
			{
				BtnRestartElevated.Content = Tr("elev.restart");
				BtnRestartElevated.Visibility = (isElevated ? Visibility.Collapsed : Visibility.Visible);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Settings.ElevationRow", ex);
		}
	}

	private void BtnRestartElevated_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			if (ElevationService.RestartElevated())
			{
				try
				{
					Application.Current.Shutdown();
					return;
				}
				catch (Exception)
				{
					return;
				}
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("Settings.ElevationRestart", ex2);
		}
	}

	private async void ChkStartup_Click(object sender, RoutedEventArgs e)
	{
		if (_init)
		{
			return;
		}
		bool want = ChkStartup.IsChecked == true;
		if (!ElevationService.RequireAdmin())
		{
			_init = true;
			try
			{
				ChkStartup.IsChecked = !want;
			}
			finally
			{
				_init = false;
			}
			AppDialog.Show(this, Tr("elev.needadmin"), AppTelemetryService.DefaultAppName, MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		ChkStartup.IsEnabled = false;
		bool ok = false;
		try
		{
			ok = await Task.Run(() => AppSettings.SetStartWithWindows(want));
		}
		catch (Exception ex)
		{
			Diag.Silent("Settings.SetStartup", ex);
		}
		finally
		{
			ChkStartup.IsEnabled = true;
		}
		if (!ok)
		{
			_init = true;
			try
			{
				ChkStartup.IsChecked = AppSettings.StartWithWindowsCached ?? (!want);
			}
			finally
			{
				_init = false;
			}
			AppDialog.Show(this, string.IsNullOrEmpty(AppSettings.StartWithWindowsRefusal) ? Tr("set.startup.fail") : AppSettings.StartWithWindowsRefusal, AppTelemetryService.DefaultAppName, MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
	}

	private void SyncScale()
	{
		if (ComboUiScale == null)
		{
			return;
		}
		int num = ((AppSettings.UiScale == 125) ? 2 : ((AppSettings.UiScale == 110) ? 1 : 0));
		if (ComboUiScale.SelectedIndex == num)
		{
			return;
		}
		bool init = _init;
		_init = true;
		try
		{
			ComboUiScale.SelectedIndex = num;
		}
		finally
		{
			_init = init;
		}
	}

	private void ComboUiScale_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (_init || ComboUiScale.SelectedItem == null)
		{
			return;
		}
		int num;
		if (ComboUiScale.SelectedIndex == 2)
		{
			num = 125;
		}
		else
		{
			num = ((ComboUiScale.SelectedIndex == 1) ? 110 : 100);
		}
		if (AppSettings.UiScale != num)
		{
			AppSettings.UiScale = num;
		}
		try
		{
			if (Application.Current?.MainWindow is MainWindow mainWindow)
			{
				mainWindow.ApplyUiScaleFromSettings();
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Settings.UiScale", ex);
		}
	}

	private void RbTheme_Click(object sender, RoutedEventArgs e)
	{
		if (!_init)
		{
			ThemeManager.Apply(RbDark.IsChecked == true);
			SyncThemeButtons();
		}
	}

	private void SyncThemeButtons()
	{
		string currentId = ThemeManager.CurrentId;
		RbLight.IsChecked = currentId == "light";
		RbDark.IsChecked = currentId == "dark";
		foreach (object child in ThemeCards.Children)
		{
			if (child is Border { Tag: string tag } border)
			{
				bool flag = string.Equals(tag, currentId, StringComparison.OrdinalIgnoreCase);
				border.SetResourceReference(Border.BorderBrushProperty, flag ? "AccentBrush" : "LineBrush");
				border.BorderThickness = new Thickness((!flag) ? 1 : 2);
			}
		}
	}

	private void BuildThemeCards()
	{
		ThemeCards.Children.Clear();
		bool isEnglish = LanguageManager.IsEnglish;
		foreach (ThemeManager.ThemeDef theme in ThemeManager.Themes)
		{
			Border card = new Border
			{
				MinWidth = 132.0,
				Margin = new Thickness(0.0, 0.0, 8.0, 8.0),
				Padding = new Thickness(11.0, 7.0, 12.0, 7.0),
				CornerRadius = new CornerRadius(8.0),
				Cursor = Cursors.Hand,
				Tag = theme.Id,
				ToolTip = theme.DescFor(isEnglish),
				Focusable = true
			};
			card.SetResourceReference(Border.BackgroundProperty, "SectionBgBrush");
			string[] swatch = theme.Swatch;
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				VerticalAlignment = VerticalAlignment.Center
			};
			Border border = new Border
			{
				Width = 22.0,
				Height = 16.0,
				CornerRadius = new CornerRadius(4.0),
				Background = Br(swatch[0]),
				BorderBrush = Br(swatch[3]),
				BorderThickness = new Thickness(1.5),
				Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			};
			border.Child = new Ellipse
			{
				Width = 7.0,
				Height = 7.0,
				Fill = Br(swatch[3]),
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			};
			stackPanel.Children.Add(border);
			TextBlock textBlock = new TextBlock
			{
				Text = theme.NameFor(isEnglish),
				FontWeight = FontWeights.SemiBold,
				FontSize = 12.5,
				VerticalAlignment = VerticalAlignment.Center
			};
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
			stackPanel.Children.Add(textBlock);
			card.Child = stackPanel;
			string id = theme.Id;
			card.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
			{
				PickTheme(id);
				e.Handled = true;
			};
			card.KeyDown += (object s, KeyEventArgs e) =>
			{
				if (e.Key == Key.Return || e.Key == Key.Space)
				{
					PickTheme(id);
					e.Handled = true;
				}
			};
			card.MouseEnter += (object s, MouseEventArgs e) =>
			{
				card.SetResourceReference(Border.BackgroundProperty, "HoverBrush");
			};
			card.MouseLeave += (object s, MouseEventArgs e) =>
			{
				card.SetResourceReference(Border.BackgroundProperty, "SectionBgBrush");
			};
			ThemeCards.Children.Add(card);
		}
		if (CustomThemeHost.Content == null)
		{
			CustomThemeHost.Content = ThemeCustomEditor.Build();
			ExpCustomTheme.IsExpanded = ThemeManager.CurrentId == "custom";
			Action onTheme = () =>
			{
				if (ThemeManager.CurrentId == "custom")
				{
					SyncThemeButtons();
				}
			};
			ThemeManager.Changed += onTheme;
			Closed += (object? s, EventArgs e) =>
			{
				ThemeManager.Changed -= onTheme;
			};
		}
		SyncThemeButtons();
	}

	private void PickTheme(string id)
	{
		ThemeManager.ApplyTheme(id);
		SyncThemeButtons();
	}

	private static SolidColorBrush Br(string hex)
	{
		SolidColorBrush solidColorBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
		solidColorBrush.Freeze();
		return solidColorBrush;
	}

	private void RbLang_Click(object sender, RoutedEventArgs e)
	{
		if (!_init && !LanguageSwitch.Request((RbEn.IsChecked == true) ? "en" : "vi"))
		{
			_init = true;
			RbEn.IsChecked = LanguageManager.IsEnglish;
			RbVi.IsChecked = !LanguageManager.IsEnglish;
			_init = false;
		}
	}

	private void BtnCopyId_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			Clipboard.SetText(TxtInstallId.Text ?? "");
			BtnCopyId.Content = Tr("set.privacy.copied");
		}
		catch (Exception ex)
		{
			Diag.Silent("SettingsWindow.Copy", ex);
		}
	}

	private void RefreshFeedbackButton()
	{
		bool feedbackHasUnread = AppTelemetryService.FeedbackHasUnread;
		TxtBtnFeedback.Text = Tr(feedbackHasUnread ? "set.feedback.btn.new" : "set.feedback.btn");
		BtnFeedback.ToolTip = Tr(feedbackHasUnread ? "fb.btn.unread" : "fb.btn.tip");
	}

	private void BtnFeedback_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			FeedbackWindow feedbackWindow = new FeedbackWindow(AppTelemetryService.FeedbackHasUnread);
			feedbackWindow.Owner = this;
			feedbackWindow.ShowDialog();
		}
		catch (Exception ex)
		{
			Diag.Silent("SettingsWindow.Feedback", ex);
		}
		RefreshFeedbackButton();
	}

	private void BtnClose_Click(object sender, RoutedEventArgs e)
	{
		Close();
	}


	private static string BuildAuthorContact()
	{
		return "Zalo/ĐT: 0333532607 - 0814923222  ·  Email: nguyenchicong035@gmail.com  ·  Telegram: t.me/Cong_Profile";
	}

	private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
	{
		AppTelemetryService.OpenUrl(e.Uri.AbsoluteUri);
		e.Handled = true;
	}
}
