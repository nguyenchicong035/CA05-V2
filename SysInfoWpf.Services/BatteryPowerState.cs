namespace SysInfoWpf.Services;

public sealed class BatteryPowerState
{
	public bool BoostSettingUnlocked { get; set; }

	public bool UltimateActive { get; set; }

	public int BoostAttributesRaw { get; set; } = 1;

	public ProcessorBoostMode BoostOnBattery { get; set; } = ProcessorBoostMode.Aggressive;

	public ProcessorBoostMode BoostPluggedIn { get; set; } = ProcessorBoostMode.Aggressive;

	public bool IsTurboDisabledOnBattery => BoostOnBattery == ProcessorBoostMode.Disabled;

	public int EnergySaverThresholdDc { get; set; } = 100;

	public bool AlwaysUseEnergySaver => EnergySaverThresholdDc >= 100;

	public bool LowerBrightnessOnSaver { get; set; } = true;

	public int LowBatteryLevelDc { get; set; } = 10;

	public int ReserveBatteryLevelDc { get; set; } = 7;

	public int CriticalBatteryLevelDc { get; set; } = 5;

	public bool LowBatteryNotificationEnabled { get; set; } = true;

	public int CriticalBatteryActionDc { get; set; } = 2;

	public bool LowBatteryNotificationOptimized { get; set; }

	public bool HasPolicyOverride { get; set; }
}
