using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Prefs;
using SysInfoWpf.Services.Profiles;

namespace SysInfoWpf.Views;

internal sealed class ProfileLibraryWindow : Window
{
	private readonly StackPanel _list = new StackPanel();

	private readonly TextBlock _status = ProfileUi.Text("", 12.5, bold: false, muted: true);

	private readonly TextBlock _cacheDir = ProfileUi.Text("", 12.5);

	private readonly CheckBox _cacheWrite = new CheckBox
	{
		Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
	};

	private readonly TechnicianSettings _tech = TechnicianSettings.Load();

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static void Show(Window owner)
	{
		ProfileLibraryWindow profileLibraryWindow = new ProfileLibraryWindow();
		if (owner != null && owner.IsVisible)
		{
			profileLibraryWindow.Owner = owner;
			profileLibraryWindow.WindowStartupLocation = WindowStartupLocation.CenterOwner;
		}
		profileLibraryWindow.ShowDialog();
	}

	private ProfileLibraryWindow()
	{
		Title = L("Thư viện hồ sơ", "Profile library");
		Width = 680.0;
		Height = 620.0;
		MinWidth = 480.0;
		MinHeight = 380.0;
		WindowStartupLocation = WindowStartupLocation.CenterScreen;
		ShowInTaskbar = false;
		ProfileUi.Style(this);
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(20.0, 16.0, 20.0, 8.0)
		};
		stackPanel.Children.Add(ProfileUi.Text(L("Thư viện hồ sơ", "Profile library"), 20.0, bold: true));
		stackPanel.Children.Add(ProfileUi.Text(L("Hồ sơ là tệp .json chỉ chứa danh sách gói trong danh mục đã ký và các mục thiết lập. Muốn chia sẻ, gửi chính tệp đó.", "A profile is a .json file that only lists packages from the signed catalog and setup items. To share one, send the file itself."), 12.5, bold: false, muted: true));
		StackPanel stackPanel2 = new StackPanel
		{
			Children = { (UIElement)ProfileUi.Text(L("Cách lưu", "How saving works"), 13.0, bold: true) }
		};
		(string, string) tuple = NewPcSetupPanel.SaveExplain(null);
		stackPanel2.Children.Add(ProfileUi.Text(L(tuple.Item1, tuple.Item2), 12.5));
		stackPanel.Children.Add(ProfileUi.Box(stackPanel2));
		stackPanel.Children.Add(_list);
		StackPanel stackPanel3 = new StackPanel
		{
			Children = 
			{
				(UIElement)ProfileUi.Text(L("Thư mục cache dùng chung (USB / mạng nội bộ)", "Shared cache folder (USB / local network)"), 13.0, bold: true),
				(UIElement)ProfileUi.Text(L("CA05 tìm bộ cài theo mã băm ở đây trước khi tải mạng và vẫn kiểm mã băm + chữ ký số như thường; tệp sai bị bỏ qua.", "CA05 looks here for installers by hash before downloading, and still checks the hash and digital signature as usual; bad files are ignored."), 12.0, bold: false, muted: true),
				(UIElement)_cacheDir
			}
		};
		StackPanel stackPanel4 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(-8.0, 4.0, 0.0, 0.0)
		};
		stackPanel4.Children.Add(ProfileUi.Btn(L("Chọn thư mục…", "Choose folder…"), main: false, PickCacheDir));
		stackPanel4.Children.Add(ProfileUi.Btn(L("Bỏ chọn", "Clear"), main: false, () =>
		{
			_tech.SharedCacheDir = "";
			_tech.SharedCacheWrite = false;
			SaveTech();
		}));
		stackPanel3.Children.Add(stackPanel4);
		_cacheWrite.Content = L("Cho phép ghi bộ cài đã kiểm vào thư mục này (mặc định chỉ đọc)", "Allow writing verified installers to this folder (read-only by default)");
		_cacheWrite.Click += (object _, RoutedEventArgs __) =>
		{
			_tech.SharedCacheWrite = _cacheWrite.IsChecked == true;
			SaveTech();
		};
		stackPanel3.Children.Add(_cacheWrite);
		stackPanel.Children.Add(ProfileUi.Box(stackPanel3));
		DockPanel dockPanel = new DockPanel
		{
			LastChildFill = true,
			Margin = new Thickness(20.0, 8.0, 20.0, 14.0)
		};
		StackPanel stackPanel5 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel5.Children.Add(ProfileUi.Btn(L("Mở hồ sơ…", "Open profile…"), main: false, OpenFile));
		stackPanel5.Children.Add(ProfileUi.Btn(L("Đóng", "Close"), main: true, Close));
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
		Reload();
		PaintTech();
	}

	private void Reload()
	{
		_list.Children.Clear();
		_list.Children.Add(ProfileUi.Text(L("Hồ sơ đã lưu trên máy", "Profiles saved on this PC"), 14.0, bold: true));
		List<string> list = ProfileService.LibraryFiles();
		if (list.Count == 0)
		{
			_list.Children.Add(ProfileUi.Text(L("Chưa có hồ sơ nào. Tạo hồ sơ trong Thiết lập máy mới (nút Bộ thiết lập đã lưu).", "No profiles yet. Create one in New PC Setup (Saved setups button)."), 12.5, bold: false, muted: true));
		}
		using (List<string>.Enumerator enumerator = list.GetEnumerator())
		{
			string path;
			string current;
			string name;
			string text;
			for (; enumerator.MoveNext(); path = current, _list.Children.Add(Row(name, text, ProfileUi.Btn(L("Chạy", "Run"), main: true, () =>
			{
				Run(path);
			}), ProfileUi.Btn(L("Đổi tên", "Rename"), main: false, () =>
			{
				Rename(path, name);
			}), ProfileUi.Btn(L("Xoá", "Delete"), main: false, () =>
			{
				Delete(path, name);
			}))))
			{
				current = enumerator.Current;
				ProfileOpenResult profileOpenResult = ProfileService.Open(current);
				name = profileOpenResult.Profile?.Name ?? Path.GetFileNameWithoutExtension(current);
				text = ((profileOpenResult.Profile != null) ? ProfileUi.Counts(profileOpenResult.Profile) : L(profileOpenResult.ReasonVi, profileOpenResult.ReasonEn));
				if (profileOpenResult.Status == ProfileOpenStatus.Modified)
				{
					text += L(" · đã bị thay đổi sau khi tạo", " · changed after it was created");
				}
				if (profileOpenResult.Profile != null)
				{
					(string, string)? tuple = ProfileService.LocalOnlyReason(name);
					if (tuple.HasValue)
					{
						(string, string) valueOrDefault = tuple.GetValueOrDefault();
						text += L(" · Chỉ lưu trên máy này (" + valueOrDefault.Item1 + ")", " · Saved on this PC only (" + valueOrDefault.Item2 + ")");
						continue;
					}
				}
				if (profileOpenResult.Profile != null)
				{
					string text2 = text;
					text = text2 + ProfileService.SyncStatus(name) switch
					{
						ProfileSync.Status.Synced => L(" · Đã đồng bộ", " · Synced"), 
						ProfileSync.Status.Pending => L(" · Chờ đồng bộ", " · Waiting to sync"), 
						_ => L(" · Trên máy", " · On this PC"), 
					};
				}
			}
		}
		(string, string)? lastSyncWarning = ProfileService.LastSyncWarning;
		_status.Text = ((!lastSyncWarning.HasValue) ? "" : L(lastSyncWarning.Value.Item1, lastSyncWarning.Value.Item2));
	}

	private static FrameworkElement Row(string name, string info, params Button[] buttons)
	{
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 4.0, 0.0, 4.0)
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		foreach (Button button in buttons)
		{
			button.MinWidth = 70.0;
			stackPanel.Children.Add(button);
		}
		DockPanel.SetDock(stackPanel, Dock.Right);
		dockPanel.Children.Add(stackPanel);
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(ProfileUi.Text(name, 13.5, bold: true));
		stackPanel2.Children.Add(ProfileUi.Text(info, 12.0, bold: false, muted: true));
		dockPanel.Children.Add(stackPanel2);
		return ProfileUi.Box(dockPanel);
	}

	private void Run(string path)
	{
		Window owner = Owner;
		Close();
		ProfileRunWindow.Show(owner, path, unattended: false);
	}

	private void OpenFile()
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Title = L("Mở hồ sơ CA05", "Open CA05 profile"),
			Filter = L("Hồ sơ CA05 (*.json)|*.json", "CA05 profile (*.json)|*.json"),
			InitialDirectory = (Directory.Exists(ProfileService.LibraryDir) ? ProfileService.LibraryDir : "")
		};
		if (openFileDialog.ShowDialog(this) == true)
		{
			Run(openFileDialog.FileName);
		}
	}

	private void Rename(string path, string name)
	{
		string text = AskName(this, L("Đổi tên hồ sơ", "Rename profile"), name);
		if (string.IsNullOrWhiteSpace(text) || text == name)
		{
			return;
		}
		try
		{
			ProfileService.Rename(path, text);
			Reload();
		}
		catch (IOException ex) when (ex.Message == "profile-name-exists")
		{
			_status.Text = L("Đã có hồ sơ trùng tên.", "A profile with that name already exists.");
		}
		catch (Exception ex2)
		{
			_status.Text = L("Không đổi tên được: " + Diag.UserReason(ex2), "Could not rename: " + Diag.UserReason(ex2));
		}
	}

	private void Delete(string path, string name)
	{
		if (AppDialog.Show(this, L("Xoá hồ sơ \"" + name + "\"? Tệp được chuyển vào Thùng rác.", "Delete profile \"" + name + "\"? The file is moved to the Recycle Bin."), Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
		{
			return;
		}
		try
		{
			ProfileService.Delete(path);
			Reload();
		}
		catch (Exception ex)
		{
			_status.Text = L("Không xoá được: " + Diag.UserReason(ex), "Could not delete: " + Diag.UserReason(ex));
		}
	}

	private void PickCacheDir()
	{
		OpenFolderDialog openFolderDialog = new OpenFolderDialog
		{
			Title = L("Chọn thư mục cache dùng chung", "Choose the shared cache folder")
		};
		if (openFolderDialog.ShowDialog(this) == true)
		{
			_tech.SharedCacheDir = openFolderDialog.FolderName;
			SaveTech();
		}
	}

	private void SaveTech()
	{
		_tech.Save();
		PaintTech();
	}

	private void PaintTech()
	{
		bool flag = _tech.SharedCacheDir.Length > 0;
		_cacheDir.Text = (flag ? (_tech.SharedCacheDir + ((_tech.SharedRootOrNull() == null) ? L(" (không truy cập được)", " (not accessible)") : "")) : L("Chưa chọn thư mục.", "No folder selected."));
		_cacheWrite.IsChecked = _tech.SharedCacheWrite;
		_cacheWrite.IsEnabled = flag;
	}

	internal static string AskName(Window owner, string title, string initial)
	{
		Window w = new Window
		{
			Title = title,
			Width = 420.0,
			SizeToContent = SizeToContent.Height,
			ResizeMode = ResizeMode.NoResize,
			ShowInTaskbar = false,
			WindowStartupLocation = ((owner == null) ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner)
		};
		if (owner != null && owner.IsVisible)
		{
			w.Owner = owner;
		}
		ProfileUi.Style(w);
		TextBox box = new TextBox
		{
			Text = (initial ?? ""),
			Padding = new Thickness(6.0, 4.0, 6.0, 4.0),
			MaxLength = 80
		};
		AutomationProperties.SetName(box, L("Tên hồ sơ", "Profile name"));
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(16.0)
		};
		stackPanel.Children.Add(ProfileUi.Text(L("Tên hồ sơ", "Profile name"), 13.0, bold: true));
		stackPanel.Children.Add(box);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		};
		Button button = ProfileUi.Btn(L("Hủy", "Cancel"), main: false, null);
		button.IsCancel = true;
		Button button2 = ProfileUi.Btn(L("Đồng ý", "OK"), main: true, () =>
		{
			w.DialogResult = true;
		});
		button2.IsDefault = true;
		stackPanel2.Children.Add(button);
		stackPanel2.Children.Add(button2);
		stackPanel.Children.Add(stackPanel2);
		w.Content = stackPanel;
		w.Loaded += (object _, RoutedEventArgs __) =>
		{
			box.Focus();
			box.SelectAll();
		};
		if (w.ShowDialog() != true)
		{
			return null;
		}
		return box.Text.Trim();
	}
}
