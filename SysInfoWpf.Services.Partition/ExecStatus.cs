using System;

namespace SysInfoWpf.Services.Partition;

public sealed class ExecStatus
{
	public int Op;

	public int OpCount;

	public int OpsDone;

	public string OpTitle = "";

	public string Phase = "";

	public bool Determinate;

	public double Fraction;

	public long Read;

	public long Written;

	public long Verified;

	public long Total;

	public long Chunks;

	public long ChunkTotal;

	public DateTime OpStart = DateTime.Now;

	public DateTime PhaseStart = DateTime.Now;

	public double Overall
	{
		get
		{
			if (OpCount != 0)
			{
				return Math.Min(1.0, ((double)OpsDone + (Determinate ? Fraction : 0.0)) / (double)OpCount);
			}
			return 0.0;
		}
	}

	public ExecStatus Copy()
	{
		return (ExecStatus)MemberwiseClone();
	}
}
