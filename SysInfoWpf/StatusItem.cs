using System.ComponentModel;
using SysInfoWpf.Services;

namespace SysInfoWpf;

public sealed class StatusItem : INotifyPropertyChanged
{
	private string _state = "Info";

	private string _detail = "";

	private string _icon;

	private string _tip;

	public string Name { get; }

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
				Raise("IconKey");
			}
		}
	}

	public string Detail
	{
		get
		{
			return _detail;
		}
		private set
		{
			if (_detail != value)
			{
				_detail = value;
				Raise("Detail");
			}
		}
	}

	public string IconKey
	{
		get
		{
			string text = _icon;
			if (text == null)
			{
				if (!(_state == "Ok"))
				{
					if (!(_state == "Warn"))
					{
						if (!(_state == "Error"))
						{
							if (!(_state == "NA"))
							{
								return "info";
							}
							return "na";
						}
						return "err";
					}
					return "warn";
				}
				text = "ok";
			}
			return text;
		}
	}

	public event PropertyChangedEventHandler PropertyChanged;

	public StatusItem(string name)
	{
		Name = name;
	}

	public override string ToString()
	{
		return LanguageManager.Translate(Name) + (string.IsNullOrEmpty(Detail) ? "" : (": " + LanguageManager.Translate(Detail)));
	}

	public void Set(string state, string detail)
	{
		SetFull(state, detail, null, null);
	}

	public void SetFull(string state, string detail, string icon, string tip)
	{
		if (_icon != icon)
		{
			_icon = icon;
			Raise("IconKey");
		}
		State = state;
		Detail = detail ?? "";
		Tip = tip;
	}

	private void Raise(string n)
	{
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
	}
}
