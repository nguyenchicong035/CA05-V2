using System;

namespace SysInfoWpf.Services;

public sealed class StressOptions
{
	public int Threads = Environment.ProcessorCount;

	public bool Cpu = true;

	public bool Fpu = true;

	public bool Cache;

	public bool Mem;

	public bool Disk;

	public bool Gpu;

	public int MemMB = 512;

	public int MemTargetPercent = 85;

	public int MemThreads;

	public string DiskPath;

	public bool LowPriority = true;
}
