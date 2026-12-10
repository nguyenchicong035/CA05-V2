using SysInfoWpf.Models;

namespace SysInfoWpf.Services;

public sealed class DiskBenchResult
{
	public double ReadMBps;

	public double WriteMBps;

	public bool ReadMeasured;

	public bool WriteMeasured;

	public DiskBenchMode Mode;

	public long FileSizeBytes;

	public int BlockSize;

	public int QueueDepth;

	public string Volume;
}
