using System;
using System.Collections.Generic;
using System.Globalization;

namespace SysInfoWpf.Services.Partition;

public static class ApplyEstimate
{
	public sealed class Result
	{
		public long CopyBytes;

		public bool FullCopyAssumed;

		public double MinSeconds;

		public double MaxSeconds;

		public int MetadataOnlySteps;

		public bool UnknownBulk;
	}

	public const double SlowMBps = 150.0;

	public const double FastMBps = 2000.0;

	public static Result Compute(IEnumerable<PartitionOperation> ops)
	{
		Result result = new Result();
		foreach (PartitionOperation op in ops)
		{
			(double, double) tuple;
			switch (op.Kind)
			{
			case OpKind.Move:
			{
				if (op.MetadataOnly)
				{
					result.MetadataOnlySteps++;
					tuple = (0.1, 0.5);
					break;
				}
				long val = ((op.EstimatedCopyBytes >= 0) ? op.EstimatedCopyBytes : op.OldSize);
				if (op.EstimatedCopyBytes < 0)
				{
					result.FullCopyAssumed = true;
				}
				result.CopyBytes += Math.Max(0L, val);
				tuple = (0.3, 1.5);
				break;
			}
			case OpKind.CopyPartition:
				result.CopyBytes += Math.Max(0L, op.OldSize);
				result.FullCopyAssumed = true;
				tuple = (0.5, 3.0);
				break;
			case OpKind.Resize:
			{
				(double, int) tuple2 = ((op.NewSize < op.OldSize) ? (0.5, 3) : (0.1, 1));
				tuple = (tuple2.Item1, tuple2.Item2);
				break;
			}
			case OpKind.Split:
			case OpKind.Create:
			case OpKind.Format:
				tuple = (1.0, 5.0);
				break;
			case OpKind.Merge:
				if (op.EstimatedCopyBytes >= 0)
				{
					result.CopyBytes += op.EstimatedCopyBytes;
				}
				else
				{
					long num = ((op.AuxSize > 0) ? op.AuxSize : op.OldSize);
					if (num > 0)
					{
						result.CopyBytes += num;
					}
					else
					{
						result.UnknownBulk = true;
					}
					result.FullCopyAssumed = true;
				}
				tuple = (5.0, 60.0);
				break;
			case OpKind.WipeDisk:
			case OpKind.WipePartition:
			case OpKind.ChangeClusterKeep:
			case OpKind.NtfsToFat32:
			case OpKind.CopyDisk:
				if (op.OldSize > 0)
				{
					result.CopyBytes += op.OldSize;
				}
				else
				{
					result.UnknownBulk = true;
				}
				tuple = (5.0, 60.0);
				result.FullCopyAssumed = true;
				break;
			default:
				tuple = (0.2, 2.0);
				break;
			}
			result.MinSeconds += tuple.Item1;
			result.MaxSeconds += tuple.Item2;
		}
		double num2 = (double)result.CopyBytes / 1048576.0 * 3.0;
		result.MinSeconds += num2 / 2000.0;
		result.MaxSeconds += num2 / 150.0;
		return result;
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static string Sec(double s)
	{
		if (s < 60.0)
		{
			return Math.Max(1.0, Math.Round(s)).ToString(CultureInfo.InvariantCulture) + " s";
		}
		string text = (s / 60.0).ToString("0.#", CultureInfo.InvariantCulture);
		return L(text + " phút", text + " min");
	}

	public static string Short(IEnumerable<PartitionOperation> ops)
	{
		Result result = Compute(ops);
		string text = Sec(result.MinSeconds);
		string text2 = Sec(result.MaxSeconds);
		string text3 = ((result.CopyBytes > 0) ? PartFmt.Size(result.CopyBytes) : "");
		return L("⏱ Dự kiến ≈ " + text + " – " + text2 + ((text3.Length > 0) ? (" · chép " + text3) : ""), "⏱ Estimated ≈ " + text + " – " + text2 + ((text3.Length > 0) ? (" · copy " + text3) : ""));
	}

	public static string Text(IEnumerable<PartitionOperation> ops)
	{
		Result result = Compute(ops);
		if (result.UnknownBulk)
		{
			return L("⏱ Ước tính: có bước chép / xóa sạch TOÀN BỘ ổ - thời gian tùy dung lượng ổ (ổ lớn có thể mất nhiều giờ). KHÔNG tắt máy trong lúc chạy.", "⏱ Estimate: a step copies / wipes the WHOLE drive - time depends on drive size (large drives can take hours). Do NOT turn off the PC while it runs.");
		}
		string text = PartFmt.Size(result.CopyBytes);
		string text2 = Sec(result.MinSeconds);
		string text3 = Sec(result.MaxSeconds);
		int metadataOnlySteps = result.MetadataOnlySteps;
		string text4 = ((result.CopyBytes == 0L) ? L("không chép dữ liệu" + ((metadataOnlySteps > 0) ? (" (" + metadataOnlySteps + " bước chỉ sửa bảng phân vùng)") : ""), "no data copied" + ((metadataOnlySteps > 0) ? (" (" + metadataOnlySteps + " steps only edit the partition table)") : "")) : L("chép ≈ " + text + (result.FullCopyAssumed ? " (có bước chưa biết dung lượng đang dùng - tính cả phân vùng)" : " dữ liệu đang dùng") + " · đọc + ghi + đọc lại xác minh", "copy ≈ " + text + (result.FullCopyAssumed ? " (used space unknown for a step - whole partition counted)" : " of used data") + " · read + write + read-back verify"));
		return L("⏱ Ước tính: " + text4 + " · thời gian ≈ " + text2 + " – " + text3 + " (tùy tốc độ ổ; không tính thời gian khởi động lại)", "⏱ Estimate: " + text4 + " · time ≈ " + text2 + " – " + text3 + " (depends on drive speed; restart time not included)");
	}
}
