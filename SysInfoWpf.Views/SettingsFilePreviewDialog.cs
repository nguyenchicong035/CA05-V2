using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Prefs;
using SysInfoWpf.Services.SettingsFile;

namespace SysInfoWpf.Views;

internal sealed class SettingsFilePreviewDialog : Window
{
	private readonly SettingsPreview _pv;

	private readonly Dictionary<string, CheckBox> _checks = new Dictionary<string, CheckBox>(StringComparer.Ordinal);

	private readonly List<(PreviewItem Item, FrameworkElement Row)> _rows = new List<(PreviewItem, FrameworkElement)>();

	private readonly Button _apply;

	private bool _showAll;

	public HashSet<string> SelectedGroups => new HashSet<string>(from c in _checks
		where c.Value.IsChecked == true
		select c.Key, StringComparer.Ordinal);

	public FirstLoginChoice Choice { get; private set; } = FirstLoginChoice.Later;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	internal SettingsFilePreviewDialog(SettingsPreview pv, bool syncOn, string titleVi = null, string titleEn = null)
	{
		_pv = pv;
		bool flag = pv.Source == SettingsSource.Account;
		Title = (flag ? L("Cài đặt từ tài khoản", "Settings From Account") : ((titleVi != null) ? L(titleVi, titleEn) : L("Mở hồ sơ cài đặt", "Open Settings Profile")));
		Width = 720.0;
		Height = 640.0;
		MinWidth = 520.0;
		MinHeight = 400.0;
		WindowStartupLocation = WindowStartupLocation.CenterScreen;
		ShowInTaskbar = false;
		ProfileUi.Style(this);
		DialogSizing.ClampMaxSize(this);
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(20.0, 16.0, 20.0, 8.0)
		};
		stackPanel.Children.Add(ProfileUi.Text(Title, 20.0, bold: true));
		stackPanel.Children.Add(ProfileUi.Text(Header(pv), 12.5, bold: false, muted: true));
		if (flag)
		{
			stackPanel.Children.Add(ProfileUi.Text(L("Máy này đã có cài đặt riêng khác bản trên tài khoản. Chọn nhóm muốn lấy từ tài khoản; nhóm không tích giữ bản máy này và được lưu lên tài khoản. Bản hiện tại được sao lưu, Hoàn tác ở trang Hồ sơ cài đặt.", "This PC already has its own settings that differ from your account. Choose the groups to take from the account; unticked groups keep this PC's settings and are saved to the account. The current settings are backed up and can be undone on the Settings Profile page."), 12.5));
		}
		else if (syncOn && pv.Source == SettingsSource.File)
		{
			stackPanel.Children.Add(ProfileUi.Text(L("Các thay đổi này cũng được lưu vào tài khoản và áp cho máy khác của bạn.", "These changes are also saved to your account and applied to your other PCs."), 12.5));
		}
		CheckBox showAll = new CheckBox
		{
			Content = L("Hiện tất cả mục", "Show all items"),
			Margin = new Thickness(0.0, 6.0, 0.0, 2.0)
		};
		showAll.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		showAll.Click += (object _, RoutedEventArgs __) =>
		{
			_showAll = showAll.IsChecked == true;
			PaintRows();
		};
		stackPanel.Children.Add(showAll);
		foreach (PreviewGroup group in pv.Groups)
		{
			stackPanel.Children.Add(GroupBox(group, pv.SameMachine));
		}
		List<string> list = new List<string>();
		if (pv.Unsupported > 0)
		{
			list.Add(L($"{pv.Unsupported} mục bản này chưa hỗ trợ", $"{pv.Unsupported} items not supported by this version"));
		}
		if (pv.Invalid > 0)
		{
			list.Add(L($"{pv.Invalid} mục giá trị không hợp lệ", $"{pv.Invalid} items with invalid values"));
		}
		if (list.Count > 0)
		{
			stackPanel.Children.Add(ProfileUi.Text(L("Bỏ qua: ", "Skipped: ") + string.Join(" · ", list), 12.0, bold: false, muted: true));
		}
		DockPanel dockPanel = new DockPanel
		{
			LastChildFill = true,
			Margin = new Thickness(20.0, 8.0, 20.0, 14.0)
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		if (flag)
		{
			_apply = ProfileUi.Btn(L("Dùng cài đặt từ tài khoản", "Use Account Settings"), main: true, () =>
			{
				Done(FirstLoginChoice.UseAccount);
			});
			_apply.IsDefault = true;
			stackPanel2.Children.Add(_apply);
			stackPanel2.Children.Add(ProfileUi.Btn(L("Giữ cài đặt máy này", "Keep This PC's Settings"), main: false, () =>
			{
				Done(FirstLoginChoice.KeepLocal);
			}));
			Button button = ProfileUi.Btn(L("Để sau", "Later"), main: false, () =>
			{
				Done(FirstLoginChoice.Later);
			});
			button.IsCancel = true;
			stackPanel2.Children.Add(button);
		}
		else
		{
			_apply = ProfileUi.Btn("", main: true, () =>
			{
				Done(FirstLoginChoice.UseAccount);
			});
			_apply.IsDefault = true;
			stackPanel2.Children.Add(_apply);
			Button button2 = ProfileUi.Btn(L("Huỷ", "Cancel"), main: false, () =>
			{
				DialogResult = false;
			});
			button2.IsCancel = true;
			stackPanel2.Children.Add(button2);
		}
		DockPanel.SetDock(stackPanel2, Dock.Right);
		dockPanel.Children.Add(stackPanel2);
		DockPanel dockPanel2 = new DockPanel();
		DockPanel.SetDock(dockPanel, Dock.Bottom);
		dockPanel2.Children.Add(dockPanel);
		dockPanel2.Children.Add(new ScrollViewer
		{
			Content = stackPanel,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto
		});
		Content = dockPanel2;
		PaintRows();
		PaintApply();
	}

	private static string Header(SettingsPreview pv)
	{
		SettingsFileModel model = pv.Model;
		if (pv.Source == SettingsSource.Account)
		{
			return L("Nguồn: tài khoản của bạn.", "Source: your account.");
		}
		if (pv.Source == SettingsSource.Defaults)
		{
			return L("Đưa các nhóm đã chọn về mặc định của CA05.", "Return the selected groups to CA05 defaults.");
		}
		List<string> list = new List<string>();
		if (model.Label.Length > 0)
		{
			list.Add(model.Label);
		}
		if (model.SavedUtc > DateTime.MinValue)
		{
			list.Add(L("Lưu lúc " + model.SavedUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture), "Saved " + model.SavedUtc.ToLocalTime().ToString("MMM d, yyyy h:mm tt", CultureInfo.InvariantCulture)));
		}
		if (model.AppVersion.Length > 0)
		{
			list.Add("CA05 " + model.AppVersion);
		}
		list.Add(pv.SameMachine ? L("Lưu từ máy này", "Saved on this PC") : L("Lưu từ máy khác", "Saved on another PC"));
		return string.Join(" · ", list);
	}

	private FrameworkElement GroupBox(PreviewGroup g, bool same)
	{
		StackPanel stackPanel = new StackPanel();
		CheckBox checkBox = new CheckBox
		{
			IsChecked = g.DefaultChecked,
			IsEnabled = (!g.Damaged && g.Changes > 0),
			FontWeight = FontWeights.SemiBold
		};
		checkBox.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		int count = g.Items.Count;
		string text = L($"{g.Group.Label}: {count} mục, {g.Changes} mục khác hiện tại", $"{g.Group.Label}: {count} items, {g.Changes} differ from current");
		checkBox.Content = new TextBlock
		{
			Text = text,
			TextWrapping = TextWrapping.Wrap
		};
		checkBox.Click += (object _, RoutedEventArgs __) =>
		{
			PaintApply();
		};
		_checks[g.Group.Id] = checkBox;
		stackPanel.Children.Add(checkBox);
		if (g.Damaged)
		{
			stackPanel.Children.Add(ProfileUi.Text(L("Nhóm này bị hỏng (mã kiểm không khớp), không áp được.", "This group is damaged (checksum mismatch) and cannot be applied."), 12.0, bold: false, muted: true));
		}
		else if (g.Group.Id == "machine" && !same)
		{
			stackPanel.Children.Add(ProfileUi.Text(L("Các mục này thuộc máy đã lưu tệp; chỉ tích khi bạn chắc máy này giống máy đó.", "These items belong to the PC that saved the file; tick only if this PC is set up the same way."), 12.0, bold: false, muted: true));
		}
		if (g.Images > 0)
		{
			stackPanel.Children.Add(ProfileUi.Text(L($"Kèm {g.Images} ảnh riêng cho icon khay.", $"Includes {g.Images} custom tray icon images."), 12.0, bold: false, muted: true));
		}
		if (g.Library > 0)
		{
			stackPanel.Children.Add(ProfileUi.Text(L($"Kèm {g.Library} hồ sơ bộ app chỉ có trên máy đã lưu.", $"Includes {g.Library} app set profiles stored only on the saving PC."), 12.0, bold: false, muted: true));
		}
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(26.0, 2.0, 0.0, 0.0)
		};
		foreach (PreviewItem item in g.Items)
		{
			TextBlock textBlock = ProfileUi.Text(ItemText(item), 12.0, bold: false, item.State != PreviewItemState.Change);
			stackPanel2.Children.Add(textBlock);
			_rows.Add((item, textBlock));
		}
		stackPanel.Children.Add(new Expander
		{
			Header = L("Chi tiết", "Details"),
			Content = stackPanel2,
			IsExpanded = (g.DefaultChecked && g.Changes <= 6),
			Margin = new Thickness(18.0, 2.0, 0.0, 0.0)
		});
		return ProfileUi.Box(stackPanel);
	}

	private static string ItemText(PreviewItem it)
	{
		string text = $"{it.Label}: {Value(it.Current)} → {Value(it.New)}";
		if (it.State == PreviewItemState.Blocked)
		{
			text = text + " · " + it.BlockReason;
		}
		return text;
	}

	internal static string Value(JsonNode v)
	{
		if (v != null)
		{
			if (!(v is JsonArray jsonArray))
			{
				if (!(v is JsonObject jsonObject))
				{
					if (v is JsonValue jsonValue)
					{
						if (jsonValue.GetValueKind() == JsonValueKind.True)
						{
							return L("Bật", "On");
						}
						if (jsonValue.GetValueKind() == JsonValueKind.False)
						{
							return L("Tắt", "Off");
						}
						if (jsonValue.TryGetValue<string>(out string value))
						{
							if (value.Length != 0)
							{
								if (value.Length <= 60)
								{
									return value;
								}
								return value.Substring(0, 60) + "…";
							}
							return L("(trống)", "(empty)");
						}
					}
					return v.ToJsonString();
				}
				JsonObject jsonObject2 = jsonObject;
				return L($"{jsonObject2.Count} mục", $"{jsonObject2.Count} items");
			}
			JsonArray jsonArray2 = jsonArray;
			return L($"{jsonArray2.Count} mục", $"{jsonArray2.Count} items");
		}
		return L("Mặc định", "Default");
	}

	private void PaintRows()
	{
		foreach (var row in _rows)
		{
			var (previewItem, _) = row;
			row.Row.Visibility = ((!_showAll && previewItem.State == PreviewItemState.Same) ? Visibility.Collapsed : Visibility.Visible);
		}
	}

	private void PaintApply()
	{
		if (_pv.Source != SettingsSource.Account)
		{
			int num = _pv.ChangesIn(SelectedGroups);
			bool flag = _pv.Groups.All((PreviewGroup g) => g.Changes == 0);
			_apply.Content = (flag ? L("Cài đặt hiện tại đã giống tệp", "Current settings already match the file") : L($"Áp dụng ({num} mục)", $"Apply ({num} items)"));
			_apply.IsEnabled = num > 0;
		}
	}

	private void Done(FirstLoginChoice c)
	{
		Choice = c;
		DialogResult = true;
	}

	private static Window OwnerOf(Window fallback)
	{
		Application current = Application.Current;
		return ((current != null) ? current.Windows.OfType<Window>().FirstOrDefault((Window w) => w.IsActive && w.IsVisible) : null) ?? fallback;
	}

	internal static FirstLoginDecision ChooseFirstLogin(Window owner, FirstLoginOffer offer)
	{
		SettingsFileService service = SettingsFileApp.Service;
		SettingsFileModel m = SettingsFileFormat.Build(offer.Account, service.Machine, service.AppVersion, "", DateTime.UtcNow);
		SettingsPreview settingsPreview = service.Preview(m, SettingsSource.Account, KeyOk);
		SettingsFilePreviewDialog settingsFilePreviewDialog = new SettingsFilePreviewDialog(settingsPreview, syncOn: true);
		Window window = OwnerOf(owner);
		if (window != null && window.IsVisible)
		{
			settingsFilePreviewDialog.Owner = window;
			settingsFilePreviewDialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
		}
		if (settingsFilePreviewDialog.ShowDialog() != true)
		{
			return new FirstLoginDecision
			{
				Choice = FirstLoginChoice.Later
			};
		}
		HashSet<string> chosen = settingsFilePreviewDialog.SelectedGroups;
		HashSet<string> keepLocalKeys = new HashSet<string>(from i in settingsPreview.Groups.Where((PreviewGroup g) => !chosen.Contains(g.Group.Id)).SelectMany((PreviewGroup g) => g.Items)
			select i.Key, StringComparer.Ordinal);
		return new FirstLoginDecision
		{
			Choice = settingsFilePreviewDialog.Choice,
			KeepLocalKeys = keepLocalKeys
		};
		static bool KeyOk(string k)
		{
			PrefDef prefDef = PrefCatalog.Find(k);
			if (prefDef == null || prefDef.Scope != PrefScope.Sync)
			{
				return RoamDefaults.IsRoamed(k);
			}
			return true;
		}
	}

	internal static void WireApp(Window main, Action<string> status)
	{
		try
		{
			SettingsFileService svc = SettingsFileApp.Service;
			svc.StartAutoSave();
			PrefsSyncService current = PrefsSyncService.Current;
			if (current != null)
			{
				current.ChooseFirstLogin = (FirstLoginOffer offer) => main.Dispatcher.InvokeAsync(() => ChooseFirstLogin(main, offer)).Task;
				current.BeforeAccountApply = () =>
				{
					svc.Backup();
				};
				current.AccountApplied += () =>
				{
					main.Dispatcher.BeginInvoke((Action)(() =>
					{
						status(L("Đã nạp cài đặt từ tài khoản. Hoàn tác ở Cài đặt › Hồ sơ cài đặt.", "Settings loaded from your account. Undo in Settings › Settings Profile."));
					}));
				};
			}
			if (svc.LastSeed != SeedOutcome.Applied)
			{
				return;
			}
			Task.Delay(6000).ContinueWith((Task _) => main.Dispatcher.BeginInvoke((Action)(() =>
			{
				status(L("Đã nạp hồ sơ cài đặt cạnh phần mềm. Hoàn tác ở Cài đặt › Hồ sơ cài đặt.", "Loaded the settings profile next to the app. Undo in Settings › Settings Profile."));
			})), TaskScheduler.Default);
		}
		catch (Exception ex)
		{
			Diag.Silent("SettingsFile.wire", ex);
		}
	}
}
