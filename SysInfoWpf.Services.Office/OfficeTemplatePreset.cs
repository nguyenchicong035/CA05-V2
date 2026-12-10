using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace SysInfoWpf.Services.Office;

public static class OfficeTemplatePreset
{
	public sealed record ExcelReadBack(int PaperSize, string Font, double SizePt, double TopPt, double BottomPt, double LeftPt, double RightPt);

	public sealed record PowerPointReadBack(int SlideSize, string MajorFont, string MinorFont);

	public const string ExcelFileName = "CA05-A4-VN.xltx";

	public const string PowerPointFileName = "CA05-A4-VN.potx";

	public const int XlPaperA4 = 9;

	public const int XlOpenXmlTemplate = 54;

	public const int PpSlideSizeA4Paper = 3;

	public const int PpSaveAsOpenXmlTemplate = 26;

	public const int MsoThemeLatin = 1;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static List<string> ExcelMismatches(WordFormatPreset p, ExcelReadBack r)
	{
		List<string> list = new List<string>();
		if (r == null)
		{
			list.Add(L("không đọc lại được", "could not read back"));
			return list;
		}
		if (r.PaperSize != 9)
		{
			list.Add(L("khổ giấy", "paper size"));
		}
		if (!string.Equals(r.Font, p.Font, StringComparison.OrdinalIgnoreCase))
		{
			list.Add(L("font", "font"));
		}
		if (!near(r.SizePt, p.SizePt, 0.1))
		{
			list.Add(L("cỡ chữ", "font size"));
		}
		if (!near(r.TopPt, WordFormatPreset.CmToPoints(p.TopCm), 0.5) || !near(r.BottomPt, WordFormatPreset.CmToPoints(p.BottomCm), 0.5) || !near(r.LeftPt, WordFormatPreset.CmToPoints(p.LeftCm), 0.5) || !near(r.RightPt, WordFormatPreset.CmToPoints(p.RightCm), 0.5))
		{
			list.Add(L("lề", "margins"));
		}
		return list;
		static bool near(double a, double b, double tol)
		{
			return Math.Abs(a - b) <= tol;
		}
	}

	public static List<string> PowerPointMismatches(WordFormatPreset p, PowerPointReadBack r)
	{
		List<string> list = new List<string>();
		if (r == null)
		{
			list.Add(L("không đọc lại được", "could not read back"));
			return list;
		}
		if (r.SlideSize != 3)
		{
			list.Add(L("khổ trang chiếu", "slide size"));
		}
		if (!string.Equals(r.MajorFont, p.Font, StringComparison.OrdinalIgnoreCase) || !string.Equals(r.MinorFont, p.Font, StringComparison.OrdinalIgnoreCase))
		{
			list.Add(L("font", "font"));
		}
		return list;
	}

	public static string ExcelSummary(WordFormatPreset p)
	{
		return L($"Excel: A4 · {p.Font} {n(p.SizePt)} · lề Trên {n(p.TopCm)} / Dưới {n(p.BottomCm)} / Trái {n(p.LeftCm)} / Phải {n(p.RightCm)} cm", $"Excel: A4 · {p.Font} {n(p.SizePt)} · margins Top {n(p.TopCm)} / Bottom {n(p.BottomCm)} / Left {n(p.LeftCm)} / Right {n(p.RightCm)} cm");
		static string n(double v)
		{
			return v.ToString("0.##", LanguageManager.IsEnglish ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo("vi-VN"));
		}
	}

	public static string TemplateDir(string personalTemplates, string documents)
	{
		if (string.IsNullOrWhiteSpace(personalTemplates))
		{
			return Path.Combine(documents ?? "", "Custom Office Templates");
		}
		return Environment.ExpandEnvironmentVariables(personalTemplates.Trim());
	}

	public static string PowerPointSummary(WordFormatPreset p)
	{
		return L("PowerPoint: trang chiếu A4 · font chủ đề " + p.Font, "PowerPoint: A4 slides · theme font " + p.Font);
	}
}
