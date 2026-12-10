using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace SysInfoWpf.Services;

public sealed class AppRestoreEntry : INotifyPropertyChanged
{
	private ImageSource _icon;

	private bool _installed;

	private bool _busy;

	private bool _checked;

	private string _msg;

	public string Name { get; set; }

	public string PackageName { get; set; }

	public string StoreId { get; set; }

	public string DefaultIconKey => "g:E719:#0078D4";

	public ImageSource AppIcon
	{
		get
		{
			return _icon;
		}
		set
		{
			_icon = value;
			On("AppIcon");
			On("HasAppIcon");
		}
	}

	public bool HasAppIcon => _icon != null;

	public bool Installed
	{
		get
		{
			return _installed;
		}
		set
		{
			_installed = value;
			OnState();
		}
	}

	public bool Busy
	{
		get
		{
			return _busy;
		}
		set
		{
			_busy = value;
			OnState();
		}
	}

	public bool Checked
	{
		get
		{
			return _checked;
		}
		set
		{
			_checked = value;
			OnState();
		}
	}

	public string Message
	{
		get
		{
			return _msg;
		}
		set
		{
			_msg = value;
			OnState();
		}
	}

	public string StatusText
	{
		get
		{
			string text;
			if (!Busy)
			{
				if (Checked)
				{
					if (Installed)
					{
						return "✓ Đang có trên máy";
					}
					text = Message;
					if (text == null)
					{
						return "✕ Đã bị gỡ — có thể cài lại";
					}
				}
				else
				{
					text = Message;
					if (text == null)
					{
						return "Đang kiểm tra…";
					}
				}
			}
			else
			{
				text = Message ?? "Đang cài lại…";
			}
			return text;
		}
	}

	public string StatusColor
	{
		get
		{
			if (!Busy)
			{
				if (Checked)
				{
					if (!Installed)
					{
						return "#F59E0B";
					}
					return "#22C55E";
				}
				return "#94A3B8";
			}
			return "#0EA5E9";
		}
	}

	public string ActionText
	{
		get
		{
			if (!Busy)
			{
				if (!Installed)
				{
					return "Cài lại";
				}
				return "Đã có";
			}
			return "Đang cài…";
		}
	}

	public bool CanAct
	{
		get
		{
			if (Checked && !Installed)
			{
				return !Busy;
			}
			return false;
		}
	}

	public event PropertyChangedEventHandler PropertyChanged;

	private void OnState()
	{
		On("StatusText");
		On("StatusColor");
		On("ActionText");
		On("CanAct");
	}

	private void On([CallerMemberName] string n = null)
	{
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
	}
}
