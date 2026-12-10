using System;
using System.Collections.Generic;
using System.Globalization;

namespace SysInfoWpf.Services;

public static class BatterySensorRows
{
	public readonly struct Row(string key, SensorKind kind, string name, double value)
	{
		public readonly string Key = key;

		public readonly string Name = name;

		public readonly SensorKind Kind = kind;

		public readonly double Value = value;

		public override string ToString()
		{
			return Name + ": " + Value.ToString(CultureInfo.InvariantCulture);
		}
	}

	public static List<Row> Build(BatterySnapshot s)
	{
		List<Row> list = new List<Row>();
		if (s == null || !s.HasBattery || !s.IoctlOk)
		{
			return list;
		}
		double num = ((s.VoltageMV > 0) ? ((double)s.VoltageMV / 1000.0) : double.NaN);
		if (!double.IsNaN(num))
		{
			list.Add(new Row("Voltage|battery", SensorKind.Voltage, "Voltage", num));
		}
		if (!s.RateKnown)
		{
			return list;
		}
		double num2 = (double)Math.Abs(s.RateMW) / 1000.0;
		string text;
		if (s.Charging)
		{
			text = "charge";
		}
		else
		{
			text = (s.Discharging ? "discharge" : "idle");
		}
		string text2;
		if (s.Charging)
		{
			text2 = "Charge";
		}
		else
		{
			text2 = (s.Discharging ? "Discharge" : "Charge/Discharge");
		}
		list.Add(new Row("Power|battery|" + text, SensorKind.Power, text2 + " Rate", num2));
		if (!double.IsNaN(num) && num > 0.0)
		{
			list.Add(new Row("Current|battery|" + text, SensorKind.Current, text2 + " Current", num2 / num));
		}
		return list;
	}
}
