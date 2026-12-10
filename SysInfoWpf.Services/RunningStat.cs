namespace SysInfoWpf.Services;

public sealed class RunningStat
{
	private double _sum;

	public int Count { get; private set; }

	public double Min { get; private set; } = double.NaN;

	public double Max { get; private set; } = double.NaN;

	public double Avg
	{
		get
		{
			if (Count <= 0)
			{
				return double.NaN;
			}
			return _sum / (double)Count;
		}
	}

	public bool Has => Count > 0;

	public void Add(double v)
	{
		if (!double.IsNaN(v) && !double.IsInfinity(v))
		{
			Count++;
			_sum += v;
			if (double.IsNaN(Min) || v < Min)
			{
				Min = v;
			}
			if (double.IsNaN(Max) || v > Max)
			{
				Max = v;
			}
		}
	}

	public void Reset()
	{
		Count = 0;
		_sum = 0.0;
		double min = (Max = double.NaN);
		Min = min;
	}
}
