using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services;

public static class NpuLatencyStats
{
	public struct Result
	{
		public double Mean;

		public double Median;

		public double P50;

		public double P95;

		public double Min;

		public double Max;

		public int Count;
	}

	public static Result Compute(IList<double> samples)
	{
		Result result = default;
		if (samples == null || samples.Count == 0)
		{
			return result;
		}
		List<double> list = new List<double>(samples);
		list.Sort();
		result.Count = list.Count;
		double num = 0.0;
		foreach (double item in list)
		{
			num += item;
		}
		result.Mean = num / (double)list.Count;
		result.Min = list[0];
		result.Max = list[list.Count - 1];
		int num2 = list.Count / 2;
		result.Median = ((list.Count % 2 == 1) ? list[num2] : ((list[num2 - 1] + list[num2]) / 2.0));
		result.P50 = result.Median;
		int num3 = (int)Math.Ceiling(0.95 * (double)list.Count) - 1;
		if (num3 < 0)
		{
			num3 = 0;
		}
		if (num3 >= list.Count)
		{
			num3 = list.Count - 1;
		}
		result.P95 = list[num3];
		return result;
	}
}
