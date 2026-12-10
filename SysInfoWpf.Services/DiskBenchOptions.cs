using SysInfoWpf.Models;

namespace SysInfoWpf.Services;

public sealed class DiskBenchOptions
{
	public const int SectorAlign = 4096;

	public static readonly int[] SupportedFileSizesMiB = new int[4] { 512, 1024, 2048, 4096 };

	public long FileSizeBytes = 1073741824L;

	public DiskBenchMode Mode;

	public int BlockSize = 1048576;

	public int QueueDepth = 8;

	public string FileName = "SysInfo_PeakBench.tmp";

	public long FreeSpaceMargin = 67108864L;

	public bool RandomAccess;

	public double DurationSec = 5.0;

	public int FileSizeMiB
	{
		get
		{
			return (int)(FileSizeBytes >> 20);
		}
		set
		{
			FileSizeBytes = (long)value << 20;
		}
	}
}
