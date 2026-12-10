using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace SysInfoWpf.Services.Office;

public sealed record WordFormatPreset(string Font, double SizePt, double LineSpacing, double TopCm, double BottomCm, double LeftCm, double RightCm)
{
	public sealed record ReadBack(int PaperSize, string Font, double SizePt, int LineRule, double LineSpacingPt, double TopPt, double BottomPt, double LeftPt, double RightPt);

	public static readonly WordFormatPreset VietnamAdmin = new WordFormatPreset("Times New Roman", 14.0, 1.15, 2.0, 2.0, 3.0, 2.0);

	public const string TemplateFileName = "CA05-A4-VN.dotx";

	public const int WdPaperA4 = 7;

	public const int WdLineSpaceMultiple = 5;

	public const int WdFormatXmlTemplate = 14;

	public const int WdStyleNormal = -1;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static double CmToPoints(double cm)
	{
		return cm * 72.0 / 2.54;
	}

	public static double PointsToCm(double pt)
	{
		return pt * 2.54 / 72.0;
	}

	public static double LineSpacingPoints(double lines)
	{
		return lines * 12.0;
	}

	public static bool TryNumber(string s, out double v)
	{
		return double.TryParse((s ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v);
	}

	public List<string> Validate()
	{
		List<string> list = new List<string>();
		if (string.IsNullOrWhiteSpace(Font) || Font.Length > 31)
		{
			list.Add(L("Tên font không hợp lệ", "Invalid font name"));
		}
		if (!(SizePt >= 1.0) || !(SizePt <= 1638.0))
		{
			list.Add(L("Cỡ chữ phải từ 1 đến 1638", "Font size must be 1 to 1638"));
		}
		if (!(LineSpacing >= 0.06) || !(LineSpacing <= 132.0))
		{
			list.Add(L("Giãn dòng phải từ 0,06 đến 132", "Line spacing must be 0.06 to 132"));
		}
		(string, double)[] array = new (string, double)[4]
		{
			(L("Trên", "Top"), TopCm),
			(L("Dưới", "Bottom"), BottomCm),
			(L("Trái", "Left"), LeftCm),
			(L("Phải", "Right"), RightCm)
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (text, num) = array[i];
			if (!(num >= 0.0) || !(num <= 20.0))
			{
				list.Add(L("Lề " + text + " phải từ 0 đến 20 cm", text + " margin must be 0 to 20 cm"));
			}
		}
		if (LeftCm + RightCm >= 20.0 || TopCm + BottomCm >= 28.7)
		{
			list.Add(L("Lề quá lớn so với khổ A4 (21 × 29,7 cm)", "Margins are too large for A4 (21 × 29.7 cm)"));
		}
		return list;
	}

	public string Summary()
	{
		return L($"A4 · {Font} {n(SizePt)} · giãn dòng {n(LineSpacing)} · lề Trên {n(TopCm)} / Dưới {n(BottomCm)} / Trái {n(LeftCm)} / Phải {n(RightCm)} cm", $"A4 · {Font} {n(SizePt)} · line spacing {n(LineSpacing)} · margins Top {n(TopCm)} / Bottom {n(BottomCm)} / Left {n(LeftCm)} / Right {n(RightCm)} cm");
		static string n(double v)
		{
			return v.ToString("0.##", LanguageManager.IsEnglish ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo("vi-VN"));
		}
	}

	public List<string> Mismatches(ReadBack r)
	{
		List<string> list = new List<string>();
		if (r == null)
		{
			list.Add(L("không đọc lại được", "could not read back"));
			return list;
		}
		if (r.PaperSize != 7)
		{
			list.Add(L("khổ giấy", "paper size"));
		}
		if (!string.Equals(r.Font, Font, StringComparison.OrdinalIgnoreCase))
		{
			list.Add(L("font", "font"));
		}
		if (!near(r.SizePt, SizePt))
		{
			list.Add(L("cỡ chữ", "font size"));
		}
		if (r.LineRule != 5 || !near(r.LineSpacingPt, LineSpacingPoints(LineSpacing)))
		{
			list.Add(L("giãn dòng", "line spacing"));
		}
		if (!near(r.TopPt, CmToPoints(TopCm)) || !near(r.BottomPt, CmToPoints(BottomCm)) || !near(r.LeftPt, CmToPoints(LeftCm)) || !near(r.RightPt, CmToPoints(RightCm)))
		{
			list.Add(L("lề", "margins"));
		}
		return list;
		static bool near(double a, double b)
		{
			return Math.Abs(a - b) <= 0.1;
		}
	}

	public static string BackupName(string normalPath, DateTime now)
	{
		return normalPath + ".qa98-" + now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".bak";
	}

	public static string MoveOldToBackup(string templatePath, DateTime now)
	{
		if (!File.Exists(templatePath))
		{
			return null;
		}
		string text = BackupName(templatePath, now);
		File.Move(templatePath, text, overwrite: false);
		return text;
	}

	public static string WriteError(string reason, string backup)
	{
		if (!string.IsNullOrEmpty(backup))
		{
			return L("Không ghi được mẫu: " + reason + ". Mẫu cũ được giữ tại: " + backup, "Could not write the template: " + reason + ". The old template was kept at: " + backup);
		}
		return L("Không ghi được mẫu: " + reason, "Could not write the template: " + reason);
	}
}
