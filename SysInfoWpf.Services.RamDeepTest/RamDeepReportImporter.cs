using System;
using System.Collections.Generic;
using System.IO;
using SysInfoWpf.Models.RamDeepTest;

namespace SysInfoWpf.Services.RamDeepTest;

public sealed class RamDeepReportImporter
{
	private readonly RamDeepSessionStore _store;

	public RamDeepReportImporter()
		: this(new RamDeepSessionStore())
	{
	}

	public RamDeepReportImporter(RamDeepSessionStore store)
	{
		_store = store;
	}

	public RamDeepSessionStore.ImportResult ImportFile(string path)
	{
		return _store.ImportReportFile(path);
	}

	public List<string> FindPendingReports(string folder)
	{
		List<string> list = new List<string>();
		try
		{
			if (!Directory.Exists(folder))
			{
				return list;
			}
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (RamDeepRun item in _store.ListRuns())
			{
				if (!string.IsNullOrEmpty(item.ReportPath))
				{
					hashSet.Add(Path.GetFileName(item.ReportPath));
				}
			}
			string[] files = Directory.GetFiles(folder, "*.report.json");
			foreach (string text in files)
			{
				if (!hashSet.Contains(Path.GetFileName(text)))
				{
					list.Add(text);
				}
			}
		}
		catch (Exception)
		{
		}
		return list;
	}
}
