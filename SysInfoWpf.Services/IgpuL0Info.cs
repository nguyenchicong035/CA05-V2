using System;

namespace SysInfoWpf.Services;

public sealed class IgpuL0Info
{
	public uint DeviceId;

	public int MaxClockMhz;

	public int Eus;

	public int XeCores;

	public string Name = "";

	public static IgpuL0Info From(uint dev, uint clockRaw, uint slices, uint subPerSlice, uint euPerSub, string name)
	{
		double num = LevelZeroLogic.ClockMhz(clockRaw);
		long num2 = (long)slices * (long)subPerSlice;
		long num3 = num2 * euPerSub;
		return new IgpuL0Info
		{
			DeviceId = dev,
			Name = (name ?? ""),
			MaxClockMhz = ((num >= 100.0 && num <= 4000.0) ? ((int)Math.Round(num)) : 0),
			XeCores = (int)((num2 > 0 && num2 <= 256) ? num2 : 0),
			Eus = (int)((num3 > 0 && num3 <= 4096) ? num3 : 0)
		};
	}
}
