using System.ComponentModel;

namespace SysInfoWpf;

public sealed class CoreTempItem : INotifyPropertyChanged
{
	private string _value = "";

	private string _tip = "";

	private string _sub = "";

	public string Key { get; }

	public string Name { get; }

	public int Order { get; }

	public string Value
	{
		get
		{
			return _value;
		}
		set
		{
			if (_value != value)
			{
				_value = value;
				Raise("Value");
			}
		}
	}

	public string Tip
	{
		get
		{
			return _tip;
		}
		set
		{
			if (_tip != value)
			{
				_tip = value;
				Raise("Tip");
			}
		}
	}

	public string Sub
	{
		get
		{
			return _sub;
		}
		set
		{
			if (_sub != value)
			{
				_sub = value;
				Raise("Sub");
			}
		}
	}

	public event PropertyChangedEventHandler PropertyChanged;

	public CoreTempItem(string key, string name, int order)
	{
		Key = key;
		Name = name;
		Order = order;
	}

	public override string ToString()
	{
		return Name + (string.IsNullOrEmpty(Value) ? "" : (": " + Value));
	}

	private void Raise(string n)
	{
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
	}
}
