using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using SysInfoWpf.Services;

namespace SysInfo.Services;

public sealed class BatterySession
{
	public string Id { get; set; } = Guid.NewGuid().ToString("N");

	public string DeviceName { get; set; } = "";

	public DateTime StartTime { get; set; }

	public DateTime? EndTime { get; set; }

	public DateTime LastUpdate { get; set; }

	public BatterySessionStatus Status { get; set; }

	public string StopReason { get; set; }

	public double ElapsedSec { get; set; }

	public int StartPercent { get; set; }

	public int EndPercent { get; set; }

	public int DropPercent { get; set; }

	public int EndVoltageMV { get; set; }

	public bool IsCharging { get; set; }

	public int ChargedPercent { get; set; }

	public bool CpuLoadEnabled { get; set; }

	public int CpuLoadPercent { get; set; }

	public bool KeepAwake { get; set; }

	public BatteryTestProfile? Profile { get; set; }

	public string ProfileDisplayName { get; set; } = "";

	public int TargetPercent { get; set; }

	public long DesignCapacityMWh { get; set; }

	public long FullChargeCapacityMWh { get; set; }

	[JsonIgnore]
	public double? WearPercent
	{
		get
		{
			if (DesignCapacityMWh <= 0 || FullChargeCapacityMWh <= 0)
			{
				return null;
			}
			return Math.Max(0.0, 100.0 - 100.0 * (double)FullChargeCapacityMWh / (double)DesignCapacityMWh);
		}
	}

	[JsonIgnore]
	public long? DropMWh
	{
		get
		{
			if (FullChargeCapacityMWh <= 0)
			{
				return null;
			}
			return (long)Math.Round((double)(DropPercent * FullChargeCapacityMWh) / 100.0);
		}
	}

	[JsonIgnore]
	public long? AvgRateMW
	{
		get
		{
			if (!AvgRateW.HasValue)
			{
				return null;
			}
			return (long)Math.Round(AvgRateW.Value * 1000.0);
		}
	}

	[JsonIgnore]
	public string HealthCode
	{
		get
		{
			if (Status == BatterySessionStatus.Running)
			{
				return "running";
			}
			double? wearPercent = WearPercent;
			if (!wearPercent.HasValue)
			{
				return "na";
			}
			if (!(wearPercent.Value < 20.0))
			{
				if (!(wearPercent.Value < 35.0))
				{
					return "poor";
				}
				return "fair";
			}
			return "good";
		}
	}

	public string ProfileDetails { get; set; } = "";

	private static bool En => LanguageManager.IsEnglish;

	[JsonIgnore]
	public bool HasProfileInfo => !string.IsNullOrWhiteSpace(ProfileDisplayName);

	[JsonIgnore]
	public string ProfileNameText
	{
		get
		{
			if (Profile.HasValue)
			{
				int value = (int)Profile.Value;
				string[] array = new string[5] { "☕", "\ud83d\udcbc", "\ud83c\udfac", "\ud83c\udfa8", "\ud83c\udfae" };
				string text = LanguageManager.Get(BatteryProfiles.Get(Profile.Value).NameKey, LanguageManager.CurrentLanguage);
				return ((value >= 0 && value < array.Length) ? (array[value] + " ") : "") + text;
			}
			if (HasProfileInfo)
			{
				return ProfileDisplayName;
			}
			if (CpuLoadEnabled)
			{
				if (!En)
				{
					return "Tải CPU thủ công " + CpuLoadPercent + "%";
				}
				return "Manual CPU load " + CpuLoadPercent + "%";
			}
			if (En)
			{
				return "☕ Default (Passive Monitor)";
			}
			return "☕ Mặc định (Theo dõi tự nhiên)";
		}
	}

	[JsonIgnore]
	public string TargetText
	{
		get
		{
			if (TargetPercent > 0)
			{
				return TargetPercent + "%";
			}
			if (!En)
			{
				return "0% (Xả kiệt)";
			}
			return "0% (full drain)";
		}
	}

	[JsonIgnore]
	public string LoadText
	{
		get
		{
			if (Profile.HasValue && Profile.Value != BatteryTestProfile.PassiveDefault)
			{
				BatteryProfileInfo batteryProfileInfo = BatteryProfiles.Get(Profile.Value);
				return batteryProfileInfo.MinCpuPercent + "%-" + batteryProfileInfo.MaxCpuPercent + "%" + (batteryProfileInfo.UsesDgpu ? " + dGPU" : "");
			}
			if (CpuLoadEnabled && !Profile.HasValue)
			{
				return CpuLoadPercent + "%";
			}
			if (!En)
			{
				return "0% (không ép tải)";
			}
			return "0% (no forced load)";
		}
	}

	public List<BatterySessionStep> Steps { get; set; } = new List<BatterySessionStep>();

	public List<string> Events { get; set; } = new List<string>();

	public double? AvgRateW
	{
		get
		{
			double num = 0.0;
			double num2 = 0.0;
			foreach (BatterySessionStep step in Steps)
			{
				if (step.RateKnown && !step.IsCharge && step.RateMW > 0 && step.DurationSec > 0.0)
				{
					num += (double)step.RateMW * step.DurationSec;
					num2 += step.DurationSec;
				}
			}
			if (!(num2 > 0.0))
			{
				return null;
			}
			return num / num2 / 1000.0;
		}
	}

	public int AvgRateSamples => Enumerable.Count(Steps, (BatterySessionStep s) => s.RateKnown && !s.IsCharge && s.RateMW > 0);

	public int WarningCount => Enumerable.Count(Steps, (BatterySessionStep s) => s.IsWarning);

	public string HealthStatus
	{
		get
		{
			if (WarningCount <= 0)
			{
				return "Bình thường";
			}
			return "Sụt nhanh";
		}
	}
}
