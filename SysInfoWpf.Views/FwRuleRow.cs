using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public sealed class FwRuleRow : INotifyPropertyChanged
{
	private static readonly System.Windows.Media.Brush GreenBrush = Frozen(16, 185, 129);

	private static readonly System.Windows.Media.Brush RedBrush = Frozen(239, 68, 68);

	private static readonly System.Windows.Media.Brush GrayBrush = Frozen(148, 163, 184);

	private readonly string _appName = "";

	private readonly string _appPath = "";

	private bool _isChecked;

	private static ImageSource _genericIcon;

	private static bool _genericTried;

	private ImageSource _icon;

	private bool _iconTried;

	private static readonly Dictionary<string, ImageSource> IconCache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

	public FirewallBlockerLogic.RuleInfo Info { get; }

	public bool HasRule => Info != null;

	public bool IsChecked
	{
		get
		{
			return _isChecked;
		}
		set
		{
			if (_isChecked != value)
			{
				_isChecked = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("IsChecked"));
			}
		}
	}

	public bool ExtBlocked { get; set; }

	public string Name
	{
		get
		{
			if (Info == null)
			{
				return _appName;
			}
			return Info.Name;
		}
	}

	public string Location
	{
		get
		{
			if (Info == null)
			{
				return _appPath;
			}
			return Info.ApplicationName;
		}
	}

	public string EnabledText
	{
		get
		{
			if (Info == null)
			{
				return "—";
			}
			return FirewallBlockerLogic.EnabledLabel(Info.Enabled);
		}
	}

	public string EnabledTip
	{
		get
		{
			if (Info == null)
			{
				if (!ExtBlocked)
				{
					if (!LanguageManager.IsEnglish)
					{
						return "App này chưa có quy tắc CA05 nên chưa có trạng thái bật / tắt";
					}
					return "No CA05 rule for this app yet, so there is no on/off state";
				}
				if (!LanguageManager.IsEnglish)
				{
					return "Không có quy tắc CA05 — app đang bị chặn bởi quy tắc ngoài CA05 (Windows / phần mềm khác)";
				}
				return "No CA05 rule — this app is blocked by a rule outside CA05 (Windows / other software)";
			}
			if (!Info.Enabled)
			{
				if (!LanguageManager.IsEnglish)
				{
					return "Quy tắc đang tắt (tạm ngưng, không có hiệu lực)";
				}
				return "Rule is disabled (paused, not in effect)";
			}
			if (!LanguageManager.IsEnglish)
			{
				return "Quy tắc đang bật (có hiệu lực)";
			}
			return "Rule is enabled (in effect)";
		}
	}

	public string ActionText
	{
		get
		{
			if (Info != null)
			{
				return ((Info.Action == 1) ? "✓ " : "\ud83d\udd12 ") + FirewallBlockerLogic.ActionLabel(Info.Action);
			}
			if (!ExtBlocked)
			{
				return "Chưa chặn";
			}
			return "⚠ Bị chặn (ngoài CA05)";
		}
	}

	public System.Windows.Media.Brush ActionBrush
	{
		get
		{
			if (Info != null)
			{
				if (Info.Action != 1)
				{
					return RedBrush;
				}
				return GreenBrush;
			}
			if (!ExtBlocked)
			{
				return GrayBrush;
			}
			return RedBrush;
		}
	}

	public System.Windows.Media.Brush StateBrush
	{
		get
		{
			if (Info != null)
			{
				if (Info.Enabled)
				{
					return ActionBrush;
				}
				return GrayBrush;
			}
			if (!ExtBlocked)
			{
				return GrayBrush;
			}
			return RedBrush;
		}
	}

	public string StateTip
	{
		get
		{
			if (Info != null)
			{
				if (Info.Enabled)
				{
					if (Info.Action != 1)
					{
						return "Đang chặn";
					}
					return "Đang cho phép";
				}
				return "Quy tắc đang tắt";
			}
			if (!ExtBlocked)
			{
				return "Chưa có quy tắc — tích chọn rồi bấm “Chặn” để chặn mạng";
			}
			return "Đang bị CHẶN bởi quy tắc ngoài CA05 (Windows / phần mềm khác)";
		}
	}

	public int FilterKind
	{
		get
		{
			if ((Info == null || !Info.Enabled || Info.Action != 0) && !ExtBlocked)
			{
				if (Info == null || Info.Action != 1)
				{
					return 0;
				}
				return 2;
			}
			return 1;
		}
	}

	public ImageSource Icon
	{
		get
		{
			if (_iconTried)
			{
				return _icon;
			}
			_iconTried = true;
			string location = Location;
			if (!string.IsNullOrWhiteSpace(location) && IconCache.TryGetValue(location, out var value))
			{
				return _icon = value;
			}
			try
			{
				if (!string.IsNullOrWhiteSpace(location) && location.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(location))
				{
					using Icon icon = System.Drawing.Icon.ExtractAssociatedIcon(location);
					if (icon != null)
					{
						_icon = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
						_icon.Freeze();
					}
				}
			}
			catch
			{
			}
			if (_icon == null)
			{
				_icon = GenericIcon();
			}
			if (!string.IsNullOrWhiteSpace(location))
			{
				IconCache[location] = _icon;
			}
			return _icon;
		}
	}

	public event PropertyChangedEventHandler PropertyChanged;

	public override string ToString()
	{
		return Name ?? "";
	}

	private static System.Windows.Media.Brush Frozen(byte r, byte g, byte b)
	{
		SolidColorBrush solidColorBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b));
		solidColorBrush.Freeze();
		return solidColorBrush;
	}

	public FwRuleRow(FirewallBlockerLogic.RuleInfo info)
	{
		Info = info;
	}

	public FwRuleRow(string appName, string exePath)
	{
		_appName = appName ?? "";
		_appPath = exePath ?? "";
	}

	private static ImageSource GenericIcon()
	{
		if (_genericTried)
		{
			return _genericIcon;
		}
		_genericTried = true;
		try
		{
			_genericIcon = Imaging.CreateBitmapSourceFromHIcon(SystemIcons.Application.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
			_genericIcon.Freeze();
		}
		catch
		{
		}
		return _genericIcon;
	}
}
