using System;
using System.Diagnostics;

namespace SysInfoWpf.Services;

public sealed class GpuVramLive
{
	public enum Stage
	{
		Starting,
		Allocating,
		Testing,
		Releasing,
		Done
	}

	public const byte CellFree = 0;

	public const byte CellAllocated = 1;

	public const byte CellWriting = 2;

	public const byte CellReading = 3;

	public const byte CellOk = 4;

	public const byte CellBad = 5;

	public volatile Stage Phase;

	public volatile string AdapterName = "";

	public long TotalVramBytes;

	public long BudgetBytes;

	public long FreeBytesAtStart;

	public long AllocatedBytes;

	public volatile int BlockCount;

	public readonly byte[] Cells = new byte[4096];

	public long BytesMoved;

	public double ReadGBs = double.NaN;

	public double WriteGBs = double.NaN;

	public double AvgGBs = double.NaN;

	public volatile int Round;

	public GpuVramAutoMax.PassSpec Pass;

	public long PassesDone;

	public volatile int RoundsDone;

	public long ErrorWords;

	public long BitErrors;

	public volatile string FirstFault = "";

	public volatile bool DeviceLost;

	public volatile string Error = "";

	public readonly Stopwatch Clock = new Stopwatch();

	public TimeSpan Duration = GpuVramAutoMax.DefaultDuration;
}
