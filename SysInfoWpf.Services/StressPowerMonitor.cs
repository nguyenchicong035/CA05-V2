using System;
using System.Globalization;

namespace SysInfoWpf.Services;

public sealed class StressPowerMonitor
{
	private double _lastT = double.NaN;

	public bool Running { get; private set; }

	public bool Known { get; private set; }

	public bool HasBattery { get; private set; }

	public bool OnAc { get; private set; }

	public int Percent { get; private set; } = -1;

	public bool StartOnAc { get; private set; }

	public int StartPercent { get; private set; } = -1;

	public int Unplugs { get; private set; }

	public int Replugs { get; private set; }

	public double BatterySeconds { get; private set; }

	public int? Drain
	{
		get
		{
			if (StartPercent < 0 || Percent < 0)
			{
				return null;
			}
			return StartPercent - Percent;
		}
	}

	public bool WeakCharger
	{
		get
		{
			if (StartOnAc && Unplugs == 0 && HasBattery && Drain.HasValue)
			{
				return Drain.Value >= 2;
			}
			return false;
		}
	}

	public bool PowerLimited
	{
		get
		{
			if (Unplugs <= 0 && !WeakCharger)
			{
				if (Known && HasBattery)
				{
					return !OnAc;
				}
				return false;
			}
			return true;
		}
	}

	public void Start()
	{
		Running = true;
		Unplugs = 0;
		Replugs = 0;
		BatterySeconds = 0.0;
		_lastT = double.NaN;
		StartOnAc = OnAc;
		StartPercent = Percent;
	}

	public void Stop()
	{
		Running = false;
	}

	public string Sample(int acLine, int percent, bool hasBattery, double tSec)
	{
		if (acLine != 0 && acLine != 1)
		{
			return "";
		}
		bool flag = acLine == 1;
		string result = "";
		if (!Known)
		{
			Known = true;
			OnAc = flag;
			Percent = percent;
			HasBattery = hasBattery;
			if (Running)
			{
				StartOnAc = flag;
				StartPercent = percent;
			}
			_lastT = tSec;
			return "";
		}
		if (Running && !double.IsNaN(_lastT) && tSec > _lastT && !OnAc)
		{
			BatterySeconds += tSec - _lastT;
		}
		if (Running && OnAc && !flag)
		{
			Unplugs++;
			result = "NGUỒN: MẤT SẠC lúc " + Fmt(tSec) + " (lần " + Unplugs + ") - laptop sẽ tự hạ xung khi mất sạc.";
		}
		if ((Running && !OnAc) & flag)
		{
			Replugs++;
			result = "NGUỒN: có lại sạc lúc " + Fmt(tSec) + ".";
		}
		OnAc = flag;
		HasBattery = hasBattery;
		if (percent >= 0)
		{
			Percent = percent;
		}
		_lastT = tSec;
		return result;
	}

	public (string State, string Detail) Status()
	{
		if (!Known)
		{
			return (State: "Info", Detail: "Đang đọc trạng thái sạc...");
		}
		if (!HasBattery && OnAc)
		{
			return (State: "Ok", Detail: "Nguồn điện lưới (máy không có pin)");
		}
		string text = ((Percent >= 0) ? (" · pin " + Percent + " %") : "");
		if (Unplugs + Replugs >= 2)
		{
			return (State: "Error", Detail: "Sạc chập chờn: mất / có lại " + (Unplugs + Replugs) + " lần - jack hoặc dây sạc lỏng, adapter chập chờn" + text);
		}
		if (Unplugs > 0)
		{
			return (State: "Error", Detail: "Mất sạc " + Unplugs + " lần trong lúc chạy - kiểm tra jack / dây sạc" + text);
		}
		if (WeakCharger)
		{
			return (State: "Warn", Detail: "Đang cắm sạc nhưng pin vẫn tụt " + Drain.Value + " % - sạc công suất thấp / không đúng loại" + text);
		}
		if (!OnAc)
		{
			return (State: "Warn", Detail: "Đang chạy PIN - laptop thường tự giảm công suất CPU/GPU khi không cắm sạc" + text);
		}
		return (State: "Ok", Detail: "Đang cắm sạc" + text);
	}

	public string ThrottleCause()
	{
		if (!Known)
		{
			return "";
		}
		if (Unplugs > 0)
		{
			return "có thể do MẤT SẠC trong lúc chạy (jack / dây sạc lỏng)";
		}
		if (WeakCharger)
		{
			return "có thể do SẠC YẾU (cắm sạc mà pin vẫn tụt)";
		}
		if (HasBattery && !OnAc)
		{
			return "có thể do đang CHẠY PIN";
		}
		return "nguồn sạc ổn định -> thường do QUÁ NHIỆT (keo tản nhiệt khô, quạt bẩn / yếu)";
	}

	public string Summary()
	{
		if (!Known)
		{
			return "NGUỒN: không đọc được trạng thái sạc.";
		}
		(string, string) tuple = Status();
		string text = ((BatterySeconds >= 1.0) ? (" | chạy pin " + Fmt(BatterySeconds)) : "");
		string text2 = (Drain.HasValue ? (" | pin " + StartPercent + " % -> " + Percent + " %") : "");
		return "NGUỒN: " + tuple.Item2 + text + text2;
	}

	private static string Fmt(double sec)
	{
		TimeSpan timeSpan = TimeSpan.FromSeconds(Math.Max(0.0, sec));
		return timeSpan.ToString((timeSpan.TotalHours >= 1.0) ? "h\\:mm\\:ss" : "mm\\:ss", CultureInfo.InvariantCulture);
	}
}
