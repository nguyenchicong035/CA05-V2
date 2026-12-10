namespace SysInfo.Services;

public sealed class CrashRecoveryPoint
{
	public double ElapsedSec { get; set; }

	public int Percent { get; set; }

	public bool IsWarning { get; set; }
}
