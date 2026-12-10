namespace SysInfoWpf.Services;

public sealed class DiskSuiteRow
{
	public string Name = "";

	public double ReadMBps;

	public double WriteMBps;

	public int BlockSize;

	public double ReadIops
	{
		get
		{
			if (BlockSize <= 0)
			{
				return 0.0;
			}
			return ReadMBps * 1000000.0 / (double)BlockSize;
		}
	}

	public double WriteIops
	{
		get
		{
			if (BlockSize <= 0)
			{
				return 0.0;
			}
			return WriteMBps * 1000000.0 / (double)BlockSize;
		}
	}
}
