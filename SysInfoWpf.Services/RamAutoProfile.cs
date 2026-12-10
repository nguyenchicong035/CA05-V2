using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services;

public static class RamAutoProfile
{
	public sealed class Result
	{
		public string LevelId = "standard";

		public string LevelName = "Chuẩn";

		public long ChunkSizeBytes = 268435456L;

		public int ThreadCount = 1;

		public long HeadroomMinBytes = 2147483648L;

		public double HeadroomFraction = 0.15;

		public string Reason = "";

		public List<string> Notes = new List<string>();
	}

	public const long GiB = 1073741824L;

	public const long MiB = 1048576L;

	public static string LevelNameOf(string levelId)
	{
		return levelId switch
		{
			"quick" => "Nhanh", 
			"deep" => "Sâu", 
			"extreme" => "Cực sâu", 
			_ => "Chuẩn", 
		};
	}

	public static Result Select(RamSmBios.RamSystemInfo info, int processorCount)
	{
		Result result = new Result();
		long num = info?.TotalBytes ?? 0;
		bool flag = info?.EccPresent ?? false;
		bool flag2 = info?.IsDdr5Family() ?? false;
		string text = ((info != null) ? info.MainType() : "");
		string text2 = ((info != null) ? info.ChannelText() : "không xác định");
		if (num >= 137438953472L)
		{
			result.LevelId = "deep";
		}
		else if (flag)
		{
			result.LevelId = ((num >= 34359738368L) ? "extreme" : "deep");
		}
		else if (flag2)
		{
			result.LevelId = ((num >= 34359738368L) ? "deep" : "standard");
		}
		else
		{
			result.LevelId = "standard";
		}
		result.LevelName = LevelNameOf(result.LevelId);
		if (num > 0 && num <= 17179869184L)
		{
			result.HeadroomMinBytes = 1073741824L;
			result.HeadroomFraction = 0.1;
		}
		else if (num > 68719476736L)
		{
			result.HeadroomMinBytes = 4294967296L;
			result.HeadroomFraction = 0.05;
		}
		else
		{
			result.HeadroomMinBytes = 2147483648L;
			result.HeadroomFraction = 0.15;
		}
		result.ChunkSizeBytes = ((num >= 137438953472L) ? 1073741824 : 268435456);
		result.ThreadCount = Math.Max(1, Math.Min((processorCount <= 0) ? 1 : processorCount, 8));
		if (flag)
		{
			result.Notes.Add("RAM có ECC — ECC sửa lỗi 1 bit; test tập trung lỗi đa bit/mẫu lớn (block-move, address-line, random).");
		}
		if (flag2)
		{
			result.Notes.Add("DDR5 có ECC trên chip (on-die ECC) — một số lỗi bit có thể bị che, test này vẫn phát hiện lỗi lớn hơn.");
		}
		if (num >= 137438953472L)
		{
			result.Notes.Add("RAM ≥ 128GB — cấp phát theo khối 1 GiB, tiến độ + ước tính thời gian cho RAM lớn.");
		}
		if (num > 0 && num <= 17179869184L)
		{
			result.Notes.Add("RAM nhỏ — profile tiết kiệm headroom (giữ lại max(1 GiB, 10%)).");
		}
		if (num <= 0)
		{
			result.Reason = "Đã tự chọn bài test " + result.LevelName + " (không đọc được dung lượng RAM — dùng mặc định an toàn).";
		}
		else
		{
			string text3 = ((double)num / 1073741824.0).ToString("0.#") + "GB";
			string text4 = ((text.Length > 0) ? (text + " ") : "");
			string text5 = ((info != null && info.ChannelCount.HasValue) ? (" " + text2) : "");
			result.Reason = "Đã tự chọn bài test " + result.LevelName + " vì RAM " + text4 + text3 + text5 + ".";
		}
		return result;
	}

	public static double SweepFactor(string algorithmId)
	{
		switch (algorithmId ?? "")
		{
		case "address-derived":
			return 2.0;
		case "walking":
			return 256.0;
		case "walking-sampled":
			return 256.0;
		case "solid":
		case "checkerboard":
			return 8.0;
		case "moving-inversions":
		case "moving-inversions-random":
			return 4.0;
		case "march-c":
			return 10.0;
		case "march-b":
			return 17.0;
		case "address-line":
			return 1.0;
		case "random":
			return 2.0;
		case "block-move":
			return 4.0;
		case "stride":
			return 10.0;
		case "narrow":
			return 0.0;
		case "dwell":
			return 2.0;
		case "mixed":
			return 2.0;
		case "handoff":
			return 2.0;
		case "confirm":
			return 1.0;
		default:
			return 2.0;
		}
	}
}
