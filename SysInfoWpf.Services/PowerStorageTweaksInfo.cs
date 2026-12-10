namespace SysInfoWpf.Services;

public sealed class PowerStorageTweaksInfo
{
	public bool IsHibernateEnabled { get; set; }

	public long HiberfilSizeBytes { get; set; }

	public string HiberfileSizeDisplay
	{
		get
		{
			if (HiberfilSizeBytes <= 0)
			{
				return "0 GB";
			}
			return StorageToolsService.FormatBytes(HiberfilSizeBytes);
		}
	}

	public bool IsFastStartupEnabled { get; set; }

	public bool IsFastStartupEffective { get; set; }

	public RepairParsers.HiberFile HiberFile { get; set; } = RepairParsers.HiberFile.Unknown;

	public bool IsUltimatePerformanceActive { get; set; }

	public bool IsTelemetryDisabled { get; set; }
}
