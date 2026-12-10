namespace SysInfoWpf.Services;

public enum ProcessorBoostMode : uint
{
	Disabled,
	Enabled,
	Aggressive,
	EfficientEnabled,
	EfficientAggressive,
	AggressiveAtGuaranteed,
	EfficientAggressiveAtGuaranteed
}
