using System;

namespace SysInfoWpf.Services.Phien5;

internal static class HubStartLogic
{
	public static int ScanThreads(int processorCount)
	{
		return Math.Clamp(processorCount / 2, 2, 6);
	}
}
