namespace SysInfoWpf.Services;

public sealed class GpuTileResult
{
	public bool Available;

	public bool Asleep;

	public bool HasLastKnown;

	public double Celsius;

	public bool Discrete;

	public string Text = "Đang dò...";

	public string Detail = "";

	public string Name = "";
}
