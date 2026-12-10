using System.Collections.Generic;

namespace SysInfo.Services;

internal sealed class BatteryHistoryFile
{
	public int Version { get; set; } = 1;

	public List<BatterySession> Sessions { get; set; } = new List<BatterySession>();
}
