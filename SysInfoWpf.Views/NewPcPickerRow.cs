using System;
using System.ComponentModel;
using System.Windows.Media;

namespace SysInfoWpf.Views;

public sealed class NewPcPickerRow : INotifyPropertyChanged
{
	internal Action<NewPcPickerRow> Changed;

	private bool _checked;

	private ImageSource _icon;

	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	public string Sub { get; set; } = "";

	public string Letter { get; set; } = "?";

	public bool CanTick { get; set; }

	internal string Hay { get; set; } = "";

	internal int Cat { get; set; }

	public bool Checked
	{
		get
		{
			return _checked;
		}
		set
		{
			if (_checked != value)
			{
				_checked = value;
				Raise("Checked");
				Changed?.Invoke(this);
			}
		}
	}

	public ImageSource Icon
	{
		get
		{
			return _icon;
		}
		set
		{
			_icon = value;
			Raise("Icon");
			Raise("HasIcon");
		}
	}

	public bool HasIcon => _icon != null;

	public event PropertyChangedEventHandler PropertyChanged;

	private void Raise(string n)
	{
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
	}
}
