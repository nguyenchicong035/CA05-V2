using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SysInfoWpf.Services.Printers;

public static class PrinterInstallerSniff
{
	public enum Family
	{
		Unknown,
		Msi,
		Inno,
		Nsis,
		InstallShield,
		Burn,
		SevenZipSfx,
		ZipSfx,
		CabSfx
	}

	public const int HeadBytes = 16777216;

	public const int TailBytes = 262144;

	public const int ExitCancelled = int.MinValue;

	public const int ExitTimeout = -2147483647;

	private static readonly byte[] Ole = new byte[8] { 208, 207, 17, 224, 161, 177, 26, 225 };

	private static readonly byte[] SevenZ = new byte[6] { 55, 122, 188, 175, 39, 28 };

	private static readonly byte[] Eocd = new byte[4] { 80, 75, 5, 6 };

	private static readonly byte[] Mscf = Encoding.ASCII.GetBytes("MSCF");

	private static readonly byte[][] WextractMarks = Marks("wextract", "WEXTRACT");

	private static readonly byte[] BurnMark = Encoding.ASCII.GetBytes(".wixburn");

	private static readonly byte[][] InnoMarks = Marks("JR.Inno.Setup", "Inno Setup Setup Data");

	private static readonly byte[][] NsisMarks = Marks("Nullsoft.NSIS.exehead", "NullsoftInst");

	private static readonly byte[][] IsMarks = Marks("InstallShield", "ISSetup");

	public static bool IsSfx(Family f)
	{
		if (f != Family.SevenZipSfx && f != Family.ZipSfx)
		{
			return f == Family.CabSfx;
		}
		return true;
	}

	private static byte[][] Marks(params string[] s)
	{
		return s.SelectMany((string x) => new byte[2][]
		{
			Encoding.ASCII.GetBytes(x),
			Encoding.Unicode.GetBytes(x)
		}).ToArray();
	}

	private static bool Has(ReadOnlySpan<byte> b, byte[][] marks)
	{
		foreach (byte[] array in marks)
		{
			if (b.IndexOf(array) >= 0)
			{
				return true;
			}
		}
		return false;
	}

	public static Family Detect(ReadOnlySpan<byte> head, ReadOnlySpan<byte> tail)
	{
		if (head.StartsWith(Ole))
		{
			return Family.Msi;
		}
		if (head.Length < 64 || head[0] != 77 || head[1] != 90)
		{
			return Family.Unknown;
		}
		if (head.Slice(0, Math.Min(head.Length, 4096)).IndexOf(BurnMark) >= 0)
		{
			return Family.Burn;
		}
		if (Has(head, WextractMarks) && head.IndexOf(Mscf) >= 0)
		{
			return Family.CabSfx;
		}
		if (Has(head, InnoMarks))
		{
			return Family.Inno;
		}
		if (Has(head, NsisMarks))
		{
			return Family.Nsis;
		}
		if (Has(head, IsMarks))
		{
			return Family.InstallShield;
		}
		if (head.IndexOf(SevenZ) >= 0)
		{
			return Family.SevenZipSfx;
		}
		if (tail.IndexOf(Eocd) >= 0)
		{
			return Family.ZipSfx;
		}
		return Family.Unknown;
	}

	public static Family Detect(Stream s)
	{
		try
		{
			s.Position = 0L;
			byte[] array = ReadUpTo(s, (int)Math.Min(s.Length, 16777216L));
			s.Position = Math.Max(0L, s.Length - 262144);
			byte[] array2 = ReadUpTo(s, (int)Math.Min(s.Length, 262144L));
			s.Position = 0L;
			return Detect(array, array2);
		}
		catch (Exception ex) when (ex is IOException || ex is NotSupportedException || ex is ObjectDisposedException)
		{
			return Family.Unknown;
		}
	}

	public static Family Detect(string path)
	{
		try
		{
			using FileStream s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
			return Detect(s);
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
		{
			return Family.Unknown;
		}
	}

	private static byte[] ReadUpTo(Stream s, int n)
	{
		byte[] array = new byte[n];
		int i;
		int num;
		for (i = 0; i < n; i += num)
		{
			if ((num = s.Read(array, i, n - i)) <= 0)
			{
				break;
			}
		}
		if (i != n)
		{
			return array.AsSpan(0, i).ToArray();
		}
		return array;
	}

	public static string SilentArgs(Family f)
	{
		return f switch
		{
			Family.Inno => "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-", 
			Family.Nsis => "/S", 
			Family.InstallShield => "/s /v\"/qn\"", 
			Family.Burn => "/quiet /norestart", 
			_ => null, 
		};
	}

	public static (string Exe, string Args)? Silent(Family f, string file, string msiexec)
	{
		if (string.IsNullOrEmpty(file) || file.IndexOf('"') >= 0)
		{
			return null;
		}
		if (f == Family.Msi)
		{
			return (msiexec, "/i \"" + file + "\" /qn /norestart");
		}
		string text = SilentArgs(f);
		if (text != null)
		{
			return (file, text);
		}
		return null;
	}

	public static (string Exe, string Args) Interactive(Family f, string file, string msiexec)
	{
		if (f != Family.Msi)
		{
			return (Exe: file, Args: "");
		}
		return (Exe: msiexec, Args: "/i \"" + file + "\"");
	}

	public static string SfxExtractArgs(Family f, string dir)
	{
		if (string.IsNullOrEmpty(dir) || dir.IndexOf('"') >= 0)
		{
			return null;
		}
		return f switch
		{
			Family.SevenZipSfx => "-y -o\"" + dir + "\"", 
			Family.CabSfx => "/Q /T:\"" + dir + "\" /C", 
			_ => null, 
		};
	}

	public static bool RetryInteractive(int code)
	{
		if (code != 0 && code != 3010 && code != 1641 && code != int.MinValue)
		{
			return code != 1618;
		}
		return false;
	}

	public static bool RebootCode(int code)
	{
		if (code != 3010)
		{
			return code == 1641;
		}
		return true;
	}

	public static string FindInnerInstaller(IEnumerable<string> relPaths)
	{
		List<(string, int, string)> source = (from p in relPaths ?? Enumerable.Empty<string>()
			select (p ?? "").Replace('/', '\\').Trim('\\') into p
			select (P: p, Depth: p.Count((char c) => c == '\\'), Name: Path.GetFileName(p)) into x
			where x.Name.Length > 0 && x.Depth <= 1
			select x).ToList();
		(string, int, string) tuple = source.Where(((string P, int Depth, string Name) x) => x.Name.Equals("setup.exe", StringComparison.OrdinalIgnoreCase) || x.Name.Equals("install.exe", StringComparison.OrdinalIgnoreCase)).OrderBy(((string P, int Depth, string Name) x) => x.Depth).ThenBy(((string P, int Depth, string Name) x) => x.P, StringComparer.OrdinalIgnoreCase)
			.FirstOrDefault();
		if (tuple.Item1 != null)
		{
			return tuple.Item1;
		}
		List<(string, int, string)> list = source.Where(((string P, int Depth, string Name) x) => x.Name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase)).ToList();
		if (list.Count == 0)
		{
			return null;
		}
		int top = list.Min(((string P, int Depth, string Name) x) => x.Depth);
		List<(string, int, string)> list2 = list.Where(((string P, int Depth, string Name) x) => x.Depth == top).ToList();
		if (list2.Count != 1)
		{
			return null;
		}
		return list2[0].Item1;
	}

	public static string Name(Family f)
	{
		return f switch
		{
			Family.Msi => "MSI", 
			Family.Inno => "Inno Setup", 
			Family.Nsis => "NSIS", 
			Family.InstallShield => "InstallShield", 
			Family.Burn => "WiX Burn", 
			Family.SevenZipSfx => "7-Zip SFX", 
			Family.ZipSfx => "Zip SFX", 
			Family.CabSfx => "IExpress SFX", 
			_ => "?", 
		};
	}
}
