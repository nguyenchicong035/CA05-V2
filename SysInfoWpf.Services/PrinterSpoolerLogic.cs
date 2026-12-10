using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SysInfoWpf.Services;

public static class PrinterSpoolerLogic
{
	public enum StepsOutcome
	{
		Success,
		Partial,
		Failed
	}

	public sealed class Crash
	{
		public DateTime When;

		public string Module = "";

		public string ModulePath = "";

		public string ExceptionCode = "";
	}

	public enum PartKind
	{
		Driver,
		PrintProcessor,
		PortMonitor,
		Windows,
		Unknown
	}

	public sealed class Component
	{
		public PartKind Kind;

		public string Name = "";

		public string Dll = "";

		public bool BuiltIn;
	}

	public enum InfSignature
	{
		Valid,
		Unsigned,
		Invalid,
		NoCatalog,
		Unknown
	}

	public static readonly string[] BuiltInProcessors = new string[1] { "winprint" };

	public static readonly string[] BuiltInMonitorDlls = new string[12]
	{
		"localspl.dll", "tcpmon.dll", "usbmon.dll", "wsdmon.dll", "apmon.dll", "appmon.dll", "fxsmon.dll", "pjlmon.dll", "ippmon.dll", "mfpmon.dll",
		"winprint.dll", "inetpp.dll"
	};

	private static readonly string[] WindowsDlls = new string[11]
	{
		"ntdll.dll", "kernelbase.dll", "kernel32.dll", "spoolsv.exe", "msvcrt.dll", "ucrtbase.dll", "localspl.dll", "win32spl.dll", "printisolationproxy.dll", "rpcrt4.dll",
		"combase.dll"
	};

	public static StepsOutcome CombineSteps(IReadOnlyCollection<bool> steps)
	{
		if (steps == null || steps.Count == 0 || steps.All((bool s) => !s))
		{
			return StepsOutcome.Failed;
		}
		if (!steps.All((bool s) => s))
		{
			return StepsOutcome.Partial;
		}
		return StepsOutcome.Success;
	}

	public static Crash ParseAppError(DateTime when, IList<string> data)
	{
		if (data == null || data.Count < 4)
		{
			return null;
		}
		if (!string.Equals((data[0] ?? "").Trim(), "spoolsv.exe", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		Crash crash = new Crash
		{
			When = when,
			Module = (data[3] ?? "").Trim()
		};
		if (data.Count > 6)
		{
			crash.ExceptionCode = (data[6] ?? "").Trim();
		}
		if (data.Count > 11)
		{
			crash.ModulePath = (data[11] ?? "").Trim();
		}
		if (crash.Module.Length == 0 && crash.ModulePath.Length > 0)
		{
			crash.Module = Path.GetFileName(crash.ModulePath);
		}
		return crash;
	}

	public static string TopCulprit(IEnumerable<Crash> crashes)
	{
		List<IGrouping<string, Crash>> source = (from g in crashes.Where((Crash c) => c.Module.Length > 0).GroupBy((Crash c) => c.Module, StringComparer.OrdinalIgnoreCase)
			orderby g.Count() descending, g.Max((Crash x) => x.When) descending
			select g).ToList();
		IGrouping<string, Crash> grouping = source.FirstOrDefault((IGrouping<string, Crash> g) => !IsWindowsDll(g.Key));
		return (grouping ?? source.FirstOrDefault())?.Key ?? "";
	}

	public static bool IsWindowsDll(string dll)
	{
		if (!WindowsDlls.Contains((dll ?? "").Trim(), StringComparer.OrdinalIgnoreCase))
		{
			return BuiltInMonitorDlls.Contains((dll ?? "").Trim(), StringComparer.OrdinalIgnoreCase);
		}
		return true;
	}

	public static bool IsBuiltInProcessor(string name)
	{
		return BuiltInProcessors.Contains((name ?? "").Trim(), StringComparer.OrdinalIgnoreCase);
	}

	public static bool IsBuiltInMonitorDll(string dll)
	{
		return BuiltInMonitorDlls.Contains(Path.GetFileName((dll ?? "").Trim()), StringComparer.OrdinalIgnoreCase);
	}

	public static Component Classify(string dll, IEnumerable<Component> inventory)
	{
		string f = Path.GetFileName((dll ?? "").Trim());
		if (f.Length == 0)
		{
			return new Component
			{
				Kind = PartKind.Unknown
			};
		}
		Component component = inventory.FirstOrDefault((Component c) => string.Equals(c.Dll, f, StringComparison.OrdinalIgnoreCase));
		if (component != null)
		{
			return component;
		}
		if (IsWindowsDll(f))
		{
			return new Component
			{
				Kind = PartKind.Windows,
				Dll = f,
				Name = f,
				BuiltIn = true
			};
		}
		return new Component
		{
			Kind = PartKind.Unknown,
			Dll = f,
			Name = f
		};
	}

	public static string ConnectionToUnc(string keyName)
	{
		string[] array = (keyName ?? "").Split(',');
		if (array.Length < 4 || array[0].Length != 0 || array[1].Length != 0 || array[2].Length == 0)
		{
			return "";
		}
		string text = string.Join(",", array.Skip(3));
		if (text.Length != 0)
		{
			return "\\\\" + array[2] + "\\" + text;
		}
		return "";
	}

	public static List<string> GhostConnections(IEnumerable<string> registryKeys, IEnumerable<string> listedPrinterNames)
	{
		HashSet<string> listed = new HashSet<string>(listedPrinterNames.Select((string n) => (n ?? "").Trim()), StringComparer.OrdinalIgnoreCase);
		return registryKeys.Where((string k) =>
		{
			string text = ConnectionToUnc(k);
			return text.Length > 0 && !listed.Contains(text);
		}).ToList();
	}

	public static bool CanClearSpoolFolder(IEnumerable<string> presentJobKeys, ISet<string> agreedJobKeys)
	{
		if (agreedJobKeys == null)
		{
			return false;
		}
		foreach (string item in presentJobKeys ?? Enumerable.Empty<string>())
		{
			if (!agreedJobKeys.Contains(item))
			{
				return false;
			}
		}
		return true;
	}

	public static bool SpoolDirLooksValid(string dir)
	{
		if (string.IsNullOrWhiteSpace(dir))
		{
			return false;
		}
		string text = dir.Trim();
		if (text.StartsWith("\\\\", StringComparison.Ordinal))
		{
			return false;
		}
		if (text.Length < 4 || text[1] != ':' || (text[2] != '\\' && text[2] != '/'))
		{
			return false;
		}
		return text.TrimEnd(new char[2] { '\\', '/' }).Length > 3;
	}

	public static string CatalogFileFromInf(string infText)
	{
		if (string.IsNullOrEmpty(infText))
		{
			return null;
		}
		bool flag = false;
		string text = null;
		string text2 = null;
		string text3 = null;
		string[] array = infText.Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text4 = array[i].Split(';')[0].Trim();
			if (text4.StartsWith("["))
			{
				flag = text4.Equals("[Version]", StringComparison.OrdinalIgnoreCase);
			}
			else
			{
				if (!flag)
				{
					continue;
				}
				int num = text4.IndexOf('=');
				if (num <= 0)
				{
					continue;
				}
				string text5 = text4.Substring(0, num).Trim();
				string text6 = text4.Substring(num + 1).Trim().Trim('"');
				if (text6.Length != 0 && text6.IndexOfAny(new char[3] { '\\', '/', ':' }) < 0)
				{
					if (text5.Equals("CatalogFile", StringComparison.OrdinalIgnoreCase))
					{
						text = text6;
					}
					else if (text5.Equals("CatalogFile.NT", StringComparison.OrdinalIgnoreCase))
					{
						text2 = text6;
					}
					else if (text5.Equals("CatalogFile.NTamd64", StringComparison.OrdinalIgnoreCase))
					{
						text3 = text6;
					}
				}
			}
		}
		return text3 ?? text2 ?? text;
	}

	public static InfSignature ClassifySignature(string status)
	{
		switch ((status ?? "").Trim())
		{
		case "Valid":
			return InfSignature.Valid;
		case "NotSigned":
			return InfSignature.Unsigned;
		case "HashMismatch":
		case "NotTrusted":
		case "NotSupportedFileFormat":
		case "Incompatible":
			return InfSignature.Invalid;
		default:
			return InfSignature.Unknown;
		}
	}
}
