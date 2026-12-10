namespace SysInfoWpf.Services;

public sealed class SensorReading
{
	public string Key;

	public SensorKind Kind;

	public string Hardware;

	public string HardwareType;

	public string Name;

	public double Value;

	public double Min;

	public double Max;

	public double Avg;

	public bool NeedsAdmin;
}
