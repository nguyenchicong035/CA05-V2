using System;
using System.IO;

namespace SysInfoWpf.Services.Office;

public static class OfficeConvertLogic
{
	public const int WdDocx = 16;

	public const int WdDocm = 13;

	public const int WdPdf = 17;

	public const int XlXlsx = 51;

	public const int XlXlsm = 52;

	public const int PpPptx = 24;

	public const int PpPptm = 25;

	public const int PpPdf = 32;

	public const int MsoAutomationSecurityForceDisable = 3;

	public const string ErrAppOpen = "app-open";

	public const string ErrMacroPolicy = "macro-policy";

	public static readonly string[] InputExts = new string[10] { ".doc", ".docx", ".docm", ".rtf", ".xls", ".xlsx", ".xlsm", ".ppt", ".pptx", ".pptm" };

	public static OfficeConvApp AppFor(string path)
	{
		string text = (Path.GetExtension(path ?? "") ?? "").ToLowerInvariant();
		if (text != null)
		{
			int length = text.Length;
			if (length != 4)
			{
				if (length == 5)
				{
					char c = text[1];
					if (c != 'd')
					{
						if (c != 'p')
						{
							if (c == 'x' && (text == ".xlsx" || text == ".xlsm"))
							{
								goto IL_011c;
							}
						}
						else if (text == ".pptx" || text == ".pptm")
						{
							goto IL_0120;
						}
					}
					else if (text == ".docx" || text == ".docm")
					{
						goto IL_0118;
					}
				}
			}
			else
			{
				char c = text[1];
				if ((uint)c <= 112u)
				{
					if (c != 'd')
					{
						if (c == 'p' && text == ".ppt")
						{
							goto IL_0120;
						}
					}
					else if (text == ".doc")
					{
						goto IL_0118;
					}
				}
				else if (c != 'r')
				{
					if (c == 'x' && text == ".xls")
					{
						goto IL_011c;
					}
				}
				else if (text == ".rtf")
				{
					goto IL_0118;
				}
			}
		}
		return OfficeConvApp.None;
		IL_0120:
		return OfficeConvApp.PowerPoint;
		IL_011c:
		return OfficeConvApp.Excel;
		IL_0118:
		return OfficeConvApp.Word;
	}

	public static OfficeConvPlan Plan(string path, bool toPdf, bool hasMacros = false)
	{
		string text = (Path.GetExtension(path ?? "") ?? "").ToLowerInvariant();
		OfficeConvApp officeConvApp = AppFor(path);
		if (officeConvApp == OfficeConvApp.None)
		{
			return null;
		}
		if (toPdf)
		{
			return officeConvApp switch
			{
				OfficeConvApp.Word => new OfficeConvPlan(officeConvApp, 17, ".pdf", Pdf: true), 
				OfficeConvApp.Excel => new OfficeConvPlan(officeConvApp, 0, ".pdf", Pdf: true), 
				_ => new OfficeConvPlan(officeConvApp, 32, ".pdf", Pdf: true), 
			};
		}
		bool flag;
		switch (text)
		{
		case ".doc":
		case ".rtf":
		case ".xls":
		case ".ppt":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag)
		{
			return null;
		}
		return officeConvApp switch
		{
			OfficeConvApp.Word => hasMacros ? new OfficeConvPlan(officeConvApp, 13, ".docm", Pdf: false) : new OfficeConvPlan(officeConvApp, 16, ".docx", Pdf: false), 
			OfficeConvApp.Excel => hasMacros ? new OfficeConvPlan(officeConvApp, 52, ".xlsm", Pdf: false) : new OfficeConvPlan(officeConvApp, 51, ".xlsx", Pdf: false), 
			_ => hasMacros ? new OfficeConvPlan(officeConvApp, 25, ".pptm", Pdf: false) : new OfficeConvPlan(officeConvApp, 24, ".pptx", Pdf: false), 
		};
	}

	public static string OutputPath(string input, string outExt, Func<string, bool> exists)
	{
		string path = Path.GetDirectoryName(input) ?? "";
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(input);
		string text = Path.Combine(path, fileNameWithoutExtension + outExt);
		int num = 1;
		while (exists(text) && num < 1000)
		{
			text = Path.Combine(path, $"{fileNameWithoutExtension} ({num}){outExt}");
			num++;
		}
		return text;
	}
}
