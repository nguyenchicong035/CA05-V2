using System;

namespace SysInfoWpf.Services.Uninstall;

internal static class DefenderLogic
{
	public static DefenderState Evaluate(string amRunningMode, bool? realTime)
	{
		if (amRunningMode == null && !realTime.HasValue)
		{
			return DefenderState.Unknown;
		}
		if (!string.Equals((amRunningMode ?? "").Trim(), "Normal", StringComparison.OrdinalIgnoreCase) || realTime != true)
		{
			return DefenderState.Off;
		}
		return DefenderState.On;
	}
}
