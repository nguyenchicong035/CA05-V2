using System;

namespace SysInfoWpf.Services;

public sealed class BatterySnapshot
{
	public DateTime TakenUtc;

	public bool HavePowerStatus;

	public int AcLine = 255;

	public byte BatteryFlag = byte.MaxValue;

	public int Percent = -1;

	public int LifeSeconds = -1;

	public bool IoctlOk;

	public int BatteryCount;

	public string DeviceName = "";

	public string Manufacturer = "";

	public string Serial = "";

	public string UniqueId = "";

	public string ChemistryCode = "";

	public string ChemistryText = "";

	public long DesignedMWh;

	public long FullChargedMWh;

	public long CapacityMWh = -1L;

	public long CycleCount;

	public int VoltageMV = -1;

	public long RateMW;

	public bool RateKnown;

	public bool CapacityRelative;

	public uint IoctlPowerState;

	public string PowerPlan = "";

	public bool OnAc;

	public bool Charging;

	public bool Discharging;

	public bool Full;

	public bool HasBattery
	{
		get
		{
			if (BatteryCount <= 0)
			{
				if (HavePowerStatus && BatteryFlag != byte.MaxValue)
				{
					return (BatteryFlag & 0x80) == 0;
				}
				return false;
			}
			return true;
		}
	}

	public string PowerSourceText
	{
		get
		{
			if (OnAc)
			{
				return "Điện lưới   -   Đang cắm sạc";
			}
			if (AcLine == 0 || (AcLine == 255 && IoctlOk))
			{
				return "Pin   -   Đang dùng pin";
			}
			return "Không xác định";
		}
	}

	public string PowerStateText
	{
		get
		{
			if (Charging)
			{
				return "Đang sạc";
			}
			if (Discharging)
			{
				return "Đang xả";
			}
			if (Full)
			{
				return "Đã sạc đầy";
			}
			if (OnAc)
			{
				return "Đang cắm AC - pin không nạp/xả";
			}
			return "Không xác định";
		}
	}

	public string LevelText
	{
		get
		{
			if (Percent < 0)
			{
				return "Không xác định";
			}
			return Percent + " %";
		}
	}

	public string RateText
	{
		get
		{
			if (Charging)
			{
				if (!RateKnown || RateMW <= 0)
				{
					return "Đang nạp (pin/BIOS không báo công suất sạc)";
				}
				return "+" + N1((double)RateMW / 1000.0) + " W (Đang sạc)";
			}
			if (Discharging)
			{
				if (!RateKnown || RateMW <= 0)
				{
					return "Đang xả (pin/BIOS không báo công suất xả)";
				}
				return "-" + N1((double)RateMW / 1000.0) + " W (Đang xả)";
			}
			if (Full)
			{
				return "Không sạc/xả (Pin đầy, đang dùng điện AC)";
			}
			if (OnAc)
			{
				return "Không sạc/xả (đang dùng điện AC)";
			}
			return "Không xác định";
		}
	}

	public string VoltageText
	{
		get
		{
			if (VoltageMV <= 0)
			{
				return "Pin/BIOS không báo điện áp";
			}
			return ((double)VoltageMV / 1000.0).ToString("0.000", LanguageManager.Culture) + " V";
		}
	}

	public string CapacityText
	{
		get
		{
			if (CapacityMWh >= 0 && !CapacityRelative)
			{
				return N0(CapacityMWh) + " mWh" + ((Percent >= 0) ? $" ({Percent} %)" : "");
			}
			if (Percent < 0)
			{
				return "Pin/BIOS không báo dung lượng hiện tại";
			}
			return $"Pin không báo mWh   ({Percent} %)";
		}
	}

	public string FooterStateText
	{
		get
		{
			if (!LanguageManager.IsEnglish)
			{
				if (!Charging)
				{
					if (!Discharging)
					{
						if (!Full)
						{
							if (!OnAc)
							{
								return "?";
							}
							return "cắm AC";
						}
						return "đầy";
					}
					return "đang xả";
				}
				return "đang sạc";
			}
			if (!Charging)
			{
				if (!Discharging)
				{
					if (!Full)
					{
						if (!OnAc)
						{
							return "?";
						}
						return "plugged in";
					}
					return "full";
				}
				return "discharging";
			}
			return "charging";
		}
	}

	public string FooterText
	{
		get
		{
			bool isEnglish = LanguageManager.IsEnglish;
			if (!HasBattery)
			{
				if (!isEnglish)
				{
					return "Pin: không có (máy để bàn)";
				}
				return "Battery: none (desktop)";
			}
			string value = ((Percent >= 0) ? (Percent + " %") : "?");
			if (isEnglish)
			{
				return $"Battery: {value}  ({FooterStateText})";
			}
			return $"Pin: {value}  ({FooterStateText})";
		}
	}

	internal void Finish()
	{
		bool flag = (IoctlPowerState & 1) != 0;
		bool flag2 = (IoctlPowerState & 2) != 0;
		bool flag3 = (IoctlPowerState & 4) != 0;
		bool flag4 = HavePowerStatus && BatteryFlag != byte.MaxValue && (BatteryFlag & 8) != 0;
		OnAc = AcLine == 1 || ((AcLine == 255) & flag);
		if (Percent < 0 && CapacityMWh >= 0 && FullChargedMWh > 0 && !CapacityRelative)
		{
			Percent = (int)Math.Max(0.0, Math.Min(100.0, Math.Round((double)CapacityMWh * 100.0 / (double)FullChargedMWh)));
		}
		Charging = HasBattery && ((IoctlOk && RateKnown) ? flag3 : (AcLine != 0 && (flag3 | flag4)));
		Discharging = HasBattery && !Charging && ((IoctlOk && RateKnown) ? flag2 : ((AcLine == 0 || (AcLine == 255 && !flag)) | flag2));
		Full = HasBattery && OnAc && !Charging && !Discharging && Percent >= 100;
		ChemistryText = BatteryService.ChemistryName(ChemistryCode);
	}

	private static string N0(double x)
	{
		return x.ToString("N0", LanguageManager.Culture);
	}

	private static string N1(double x)
	{
		return x.ToString("N1", LanguageManager.Culture);
	}
}
