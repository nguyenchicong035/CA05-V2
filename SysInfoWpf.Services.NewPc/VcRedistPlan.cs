using System;
using System.Collections.Generic;
using System.Linq;
using SysInfoWpf.Services.SoftwareCenter;

namespace SysInfoWpf.Services.NewPc;

public static class VcRedistPlan
{
	private static readonly (string Line, int Year, string Vi, string En, string IdPart)[] Lines = new (string, int, string, string, string)[6]
	{
		Def("v14", 2015, "v14 mới nhất (2015–2026)", "Latest v14 (2015–2026)", "2015+"),
		Def("2005", 2005, "2005 SP1", "2005 SP1", "2005"),
		Def("2008", 2008, "2008 SP1", "2008 SP1", "2008"),
		Def("2010", 2010, "2010 SP1", "2010 SP1", "2010"),
		Def("2012", 2012, "2012 Update 4", "2012 Update 4", "2012"),
		Def("2013", 2013, "2013", "2013", "2013")
	};

	private static readonly Comparer<string> VersionOrder = Comparer<string>.Create((string a, string b) => SoftwareDetectLogic.CompareVersions(a, b).GetValueOrDefault());

	private static (string, int, string, string, string) Def(string line, int year, string vi, string en, string idPart)
	{
		return (line, year, vi, en, idPart);
	}

	public static string WingetId(string idPart, CpuArch arch)
	{
		return "Microsoft.VCRedist." + idPart + "." + arch switch
		{
			CpuArch.X64 => "x64", 
			CpuArch.Arm64 => "arm64", 
			_ => "x86", 
		};
	}

	public static IReadOnlyList<VcChild> ChildrenFor(CpuArch os, Func<string, bool> inCatalog)
	{
		if (inCatalog == null)
		{
			inCatalog = (string _) => false;
		}
		List<VcChild> list = new List<VcChild>();
		int num = 0;
		(string, int, string, string, string)[] lines = Lines;
		for (int num2 = 0; num2 < lines.Length; num2++)
		{
			(string Line, int Year, string Vi, string En, string IdPart) l = lines[num2];
			foreach (CpuArch item in os switch
			{
				CpuArch.X86 => new CpuArch[1] { CpuArch.X86 }, 
				CpuArch.X64 => new CpuArch[2]
				{
					CpuArch.X86,
					CpuArch.X64
				}, 
				CpuArch.Arm64 => (l.Year < 2015) ? new CpuArch[2]
				{
					CpuArch.X86,
					CpuArch.X64
				} : new CpuArch[3]
				{
					CpuArch.Arm64,
					CpuArch.X64,
					CpuArch.X86
				}.Where((CpuArch a) => a == CpuArch.Arm64 || inCatalog(WingetId(l.IdPart, a))), 
				_ => Array.Empty<CpuArch>(), 
			})
			{
				list.Add(new VcChild(l.Line, l.Year, l.Vi, l.En, item, WingetId(l.IdPart, item), num++));
			}
		}
		return list;
	}

	public static string InstalledVersion(VcChild c, SoftwareInventory inv)
	{
		if (c == null || inv == null)
		{
			return null;
		}
		if (!c.Legacy)
		{
			string text = (from x in inv.VcRuntimes
				where x != null && x.Installed && x.Arch == c.Arch && x.Version.Length > 0
				select x.Version.TrimStart(new char[2] { 'v', 'V' })).OrderByDescending((string v) => v, VersionOrder).FirstOrDefault();
			if (text != null)
			{
				return text;
			}
		}
		return (from e in inv.Uninstall.Where((SysInfoWpf.Services.SoftwareCenter.UninstallEntry e) =>
			{
				if (e != null && !e.SystemComponent && SoftwareDetectLogic.TryParseVcName(e.DisplayName, out var year, out var v14Family, out var arch) && SoftwareDetectLogic.VcEntryArch(arch) == c.Arch)
				{
					if (!c.Legacy)
					{
						return v14Family;
					}
					if (!v14Family)
					{
						return year == c.Year;
					}
					return false;
				}
				return false;
			})
			select e.DisplayVersion.Trim() into v
			where v.Length > 0
			select v).OrderByDescending((string v) => v, VersionOrder).FirstOrDefault();
	}

	public static NewPcState Classify(string installed, string approved)
	{
		if (string.IsNullOrEmpty(installed))
		{
			return NewPcState.Pending;
		}
		if (string.IsNullOrEmpty(approved))
		{
			return NewPcState.Present;
		}
		int? num = SoftwareDetectLogic.CompareVersions(installed, approved);
		if (!num.HasValue || num.GetValueOrDefault() >= 0)
		{
			return NewPcState.Present;
		}
		return NewPcState.UpdateAvailable;
	}
}
