using System.Collections.Generic;

namespace SysInfoWpf.Services;

public sealed class DriverBlockSnapshot
{
	public bool GlobalExcludeWUDrivers { get; set; }

	public bool MdmExcludeWUDrivers { get; set; }

	public bool PerDeviceRestrictionEnabled { get; set; }

	public int TotalBlockedDevices { get; set; }

	public List<BlockedDriverEntry> BlockedHardwareIds { get; set; } = new List<BlockedDriverEntry>();

	public int? SearchOrderConfig { get; set; }
}
