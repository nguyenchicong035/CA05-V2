using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SysInfoWpf.Services.Office;

public static class OfficeShortcutLogic
{
	public static readonly IReadOnlyList<(string Name, string Exe)> Apps = new (string, string)[7]
	{
		("Word", "WINWORD.EXE"),
		("Excel", "EXCEL.EXE"),
		("PowerPoint", "POWERPNT.EXE"),
		("Outlook", "OUTLOOK.EXE"),
		("OneNote", "ONENOTE.EXE"),
		("Access", "MSACCESS.EXE"),
		("Publisher", "MSPUB.EXE")
	};

	public static IEnumerable<string> CandidateDirs(IEnumerable<string> programFilesRoots)
	{
		foreach (string pf in programFilesRoots.Where((string x) => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase))
		{
			string[] array = new string[2] { "Office16", "Office15" };
			foreach (string ver in array)
			{
				yield return Path.Combine(pf, "Microsoft Office", "root", ver);
				yield return Path.Combine(pf, "Microsoft Office", ver);
			}
		}
	}

	public static List<OfficeShortcut> Pick(IEnumerable<string> candidateDirs, Func<string, bool> fileExists, Func<string, string> appPath = null)
	{
		List<string> source = candidateDirs.ToList();
		List<OfficeShortcut> list = new List<OfficeShortcut>();
		foreach (var app in Apps)
		{
			string item = app.Name;
			string exe = app.Exe;
			string text = source.Select((string d) => Path.Combine(d, exe)).FirstOrDefault(fileExists);
			if (text == null && appPath != null)
			{
				string text2 = appPath(exe);
				if (!string.IsNullOrWhiteSpace(text2))
				{
					text2 = text2.Trim().Trim('"');
					if (text2.IndexOf("\\Microsoft Office\\", StringComparison.OrdinalIgnoreCase) >= 0 && fileExists(text2))
					{
						text = text2;
					}
				}
			}
			if (text != null)
			{
				list.Add(new OfficeShortcut
				{
					Name = item,
					ExePath = text
				});
			}
		}
		return list;
	}

	public static List<OfficeShortcut> Missing(IEnumerable<OfficeShortcut> wanted, string desktopDir, Func<string, bool> fileExists)
	{
		return wanted.Where((OfficeShortcut s) => !fileExists(Path.Combine(desktopDir, s.LinkFileName))).ToList();
	}
}
