using System.ComponentModel;
using System.Globalization;
using SysInfoWpf.Services;
using SysInfoWpf.Views;

namespace SysInfoWpf;

public sealed class SensorRow : INotifyPropertyChanged
{
	private string _value;

	private string _min;

	private string _max;

	private string _avg;

	public string Key { get; }

	public string Name { get; }

	public string Hardware { get; }

	public SensorKind Kind { get; }

	public string KindText { get; }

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

	public string Min
	{
		get
		{
			return _min;
		}
		private set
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
		private set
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
		private set
		{
			if (_avg != value)
			{
				_avg = value;
				Raise("Avg");
			}
		}
	}

	public event PropertyChangedEventHandler PropertyChanged;

	public SensorRow(SensorReading r)
	{
		Key = r.Key;
		Name = r.Name;
		Hardware = r.Hardware;
		Kind = r.Kind;
		KindText = ((r.Kind == SensorKind.Temperature) ? "Nhiệt độ" : ((r.Kind == SensorKind.Fan) ? "Quạt" : ((r.Kind == SensorKind.Voltage) ? "Điện áp" : ((r.Kind == SensorKind.Power) ? "Công suất" : ((r.Kind == SensorKind.Clock) ? "Xung nhịp" : ((r.Kind == SensorKind.Current) ? "Dòng điện" : ((r.Kind == SensorKind.Throughput) ? "Thông lượng" : ((r.Kind == SensorKind.Data || r.Kind == SensorKind.SmallData) ? "Dữ liệu" : ((r.Kind == SensorKind.Energy) ? "Năng lượng" : ((r.Kind == SensorKind.Frequency) ? "Tần số" : "Tải"))))))))));
	}

	public static string Fmt(SensorKind k, double v)
	{
		CultureInfo invariantCulture = CultureInfo.InvariantCulture;
		return k switch
		{
			SensorKind.Temperature => v.ToString("F1", invariantCulture) + " °C", 
			SensorKind.Fan => v.ToString("F0", invariantCulture) + " RPM", 
			SensorKind.Voltage => v.ToString("F3", invariantCulture) + " V", 
			SensorKind.Power => v.ToString("F1", invariantCulture) + " W", 
			SensorKind.Clock => v.ToString("F0", invariantCulture) + " MHz", 
			_ => SensorsView.Fmt(k, v), 
		};
	}

	public void Update(SensorReading r)
	{
		if (r.NeedsAdmin)
		{
			string text = (Avg = SensorsView.NeedsAdminText);
			string text2 = (Max = text);
			string value = (Min = text2);
			Value = value;
		}
		else
		{
			Value = Fmt(r.Kind, r.Value);
			Min = Fmt(r.Kind, r.Min);
			Max = Fmt(r.Kind, r.Max);
			Avg = Fmt(r.Kind, r.Avg);
		}
	}

	private void Raise(string n)
	{
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
	}
}
