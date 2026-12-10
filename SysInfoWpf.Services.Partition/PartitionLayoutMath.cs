using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.Partition;

public static class PartitionLayoutMath
{
	public static readonly double[] ColumnMin = new double[7] { 118.0, 80.0, 76.0, 80.0, 86.0, 118.0, 108.0 };

	public static readonly int[] HideOrder = new int[4] { 6, 5, 3, 2 };

	public const double StackBelow = 700.0;

	public static bool[] VisibleColumns(double width, IReadOnlyList<double> minWidths = null, IReadOnlyList<int> hideOrder = null)
	{
		IReadOnlyList<double> mins = minWidths ?? ColumnMin;
		IReadOnlyList<int> readOnlyList = hideOrder ?? HideOrder;
		bool[] shown = new bool[mins.Count];
		for (int i = 0; i < shown.Length; i++)
		{
			shown[i] = true;
		}
		if (double.IsNaN(width) || double.IsInfinity(width))
		{
			return shown;
		}
		foreach (int item in readOnlyList)
		{
			if (Need() <= width)
			{
				break;
			}
			if (item >= 0 && item < shown.Length)
			{
				shown[item] = false;
			}
		}
		return shown;
		double Need()
		{
			double num = 0.0;
			for (int j = 0; j < shown.Length; j++)
			{
				if (shown[j])
				{
					num += mins[j];
				}
			}
			return num;
		}
	}

	public static double[] Split(double total, IReadOnlyList<double> weights, double minItem)
	{
		int num = weights?.Count ?? 0;
		double[] array = new double[num];
		if (num == 0 || double.IsNaN(total) || total <= 0.0)
		{
			return array;
		}
		double num2 = Math.Max(0.0, Math.Min(minItem, total / (double)num));
		double[] array2 = new double[num];
		for (int i = 0; i < num; i++)
		{
			array2[i] = ((double.IsNaN(weights[i]) || weights[i] <= 0.0) ? 1E-09 : weights[i]);
		}
		bool[] array3 = new bool[num];
		double num3 = total;
		double num4 = 0.0;
		bool flag = true;
		while (flag)
		{
			flag = false;
			int num5 = 0;
			num4 = 0.0;
			for (int j = 0; j < num; j++)
			{
				if (array3[j])
				{
					num5++;
				}
				else
				{
					num4 += array2[j];
				}
			}
			num3 = total - (double)num5 * num2;
			if (num4 <= 0.0)
			{
				break;
			}
			for (int k = 0; k < num; k++)
			{
				if (!array3[k] && num3 * array2[k] / num4 < num2)
				{
					array3[k] = true;
					flag = true;
				}
			}
		}
		double[] array4 = new double[num];
		for (int l = 0; l < num; l++)
		{
			array4[l] = ((array3[l] || num4 <= 0.0) ? num2 : (num3 * array2[l] / num4));
		}
		double num6 = 0.0;
		double num7 = 0.0;
		for (int m = 0; m < num; m++)
		{
			num6 += array4[m];
			double num8 = ((m == num - 1) ? Math.Round(total) : Math.Round(num6));
			array[m] = Math.Max(0.0, num8 - num7);
			num7 = num8;
		}
		return array;
	}

	public static double LeadWidth(double rowWidth)
	{
		return (rowWidth < 420.0) ? 64 : ((rowWidth < 620.0) ? 84 : 116);
	}

	public static bool IsStacked(double pageWidth)
	{
		if (pageWidth > 0.0)
		{
			return pageWidth < 700.0;
		}
		return false;
	}

	public static double SideWidth(double pageWidth)
	{
		return (pageWidth < 760.0) ? 172 : ((pageWidth < 980.0) ? 190 : 214);
	}
}
