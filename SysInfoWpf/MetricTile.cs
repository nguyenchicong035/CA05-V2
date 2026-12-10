using System.ComponentModel;
using SysInfoWpf.Services;

namespace SysInfoWpf;

public sealed class MetricTile : INotifyPropertyChanged
{
	private string _value = "N/A";

	private string _sub = "";

	private string _state = "NA";

	private string _tip;

	private string _level = "";

	public string Title { get; }

	public string Tip
	{
		get
		{
			return _tip;
		}
		private set
		{
			if (_tip != value)
			{
				_tip = value;
				Raise("Tip");
			}
		}
	}

	public string IconKey { get; }

	public string Value
	{
		get
		{
			return _value;
		}
		private set
		{
			if (_value != value)
			{
				_value = value;
				Raise("Value");
			}
		}
	}

	public string Sub
	{
		get
		{
			return _sub;
		}
		private set
		{
			if (_sub != value)
			{
				_sub = value;
				Raise("Sub");
			}
		}
	}

	public string State
	{
		get
		{
			return _state;
		}
		private set
		{
			if (_state != value)
			{
				_state = value;
				Raise("State");
			}
		}
	}

	public string Level
	{
		get
		{
			return _level;
		}
		set
		{
			if (_level != (value ?? ""))
			{
				_level = value ?? "";
				Raise("Level");
			}
		}
	}

	public string HelpKey { get; }

	public bool HasHelp => HelpKey != null;

	public event PropertyChangedEventHandler PropertyChanged;

	public MetricTile(string title, string iconKey, string helpKey = null)
	{
		Title = title;
		IconKey = iconKey;
		HelpKey = helpKey;
	}

	public override string ToString()
	{
		return LanguageManager.Translate(Title) + ": " + LanguageManager.Translate(Value) + (string.IsNullOrEmpty(Sub) ? "" : (" (" + LanguageManager.Translate(Sub) + ")"));
	}

	public static string LevelOf(double c)
	{
		if (!double.IsNaN(c))
		{
			if (!(c >= 95.0))
			{
				if (!(c >= 85.0))
				{
					return "";
				}
				return "Warm";
			}
			return "Hot";
		}
		return "";
	}

	public void Set(string value, string sub, bool available)
	{
		Value = value;
		Sub = sub ?? "";
		State = (available ? "" : "NA");
		Tip = null;
	}

	public void SetAuto(string value, string sub, string tip)
	{
		Value = value;
		Sub = sub ?? "";
		State = "Auto";
		Tip = tip;
	}

	private void Raise(string n)
	{
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
	}
}
