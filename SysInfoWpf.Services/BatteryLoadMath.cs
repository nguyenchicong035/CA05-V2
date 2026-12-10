namespace SysInfoWpf.Services;

public static class BatteryLoadMath
{
	public static double CyclePos(double nowMs, int slot, int n, int cyc)
	{
		return ((nowMs - (double)slot * (double)cyc / (double)n) % (double)cyc + (double)cyc) % (double)cyc;
	}
}
