using System.ComponentModel;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public sealed class SensorRowVm : INotifyPropertyChanged
{
	private string _cur = "";

	private string _min = "";

	private string _max = "";

	private string _avg = "";

	private bool _needsAdmin;

	public string Key { get; set; } = "";

	public string Group { get; set; } = "";

	public int Order { get; set; }

	public string Name { get; set; } = "";

	public SensorKind Kind { get; set; }

	public string KindText { get; set; } = "";

	public string Cur
	{
		get
		{
			return _cur;
		}
		set
		{
			if (_cur != value)
			{
				_cur = value;
				Raise("Cur");
			}
		}
	}

	public string Min
	{
		get
		{
			return _min;
		}
		set
		{
			if (_min != value)
			{
				_min = value;
				Raise("Min");
			}
		}
	}

	public string Max
	{
		get
		{
			return _max;
		}
		set
		{
			if (_max != value)
			{
				_max = value;
				Raise("Max");
			}
		}
	}

	public string Avg
	{
		get
		{
			return _avg;
		}
		set
		{
			if (_avg != value)
			{
				_avg = value;
				Raise("Avg");
			}
		}
	}

	public bool NeedsAdmin
	{
		get
		{
			return _needsAdmin;
		}
		set
		{
			if (_needsAdmin != value)
			{
				_needsAdmin = value;
				Raise("NeedsAdmin");
				Raise("AdminTip");
			}
		}
	}

	public string AdminTip
	{
		get
		{
			if (!_needsAdmin)
			{
				return null;
			}
			return SensorsView.NeedsAdminTip;
		}
	}

	public event PropertyChangedEventHandler PropertyChanged;

	public override string ToString()
	{
		return (LanguageManager.IsEnglish ? LanguageManager.Translate(Name ?? "", toEnglish: true) : (Name ?? "")) + ": " + Cur;
	}

	private void Raise(string n)
	{
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
	}
}
