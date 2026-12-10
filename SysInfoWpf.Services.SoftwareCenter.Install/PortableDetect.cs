using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.SoftwareCenter.Install;

public static class PortableDetect
{
	private static readonly Regex SetupName = new Regex("(^|[^a-z])(setup|install(er)?|instal|inst|redist|bootstrapper)([^a-z]|$)|vc_?redist|_setup|setup_|-setup|setup-", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex HelperName = new Regex("unins|uninst|uninstall|update|updater|upgrade|crash|report|helper|elevat|service|setup|install|register|regsvr|vcredist|dxsetup|7z\\.exe$|7za|launcher_helper", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly string[] DocExt = new string[19]
	{
		".txt", ".md", ".pdf", ".url", ".nfo", ".htm", ".html", ".rtf", ".ico", ".png",
		".jpg", ".jpeg", ".gif", ".lnk", ".chm", ".sig", ".asc", ".sha256", ".md5"
	};

	private static readonly byte[][] OtherInstallerMarks = new byte[14][]
	{
		Encoding.ASCII.GetBytes(";!@Install@!UTF-8!"),
		Encoding.ASCII.GetBytes("7zS.sfx"),
		Encoding.ASCII.GetBytes("7-Zip SFX"),
		Encoding.ASCII.GetBytes("WinRAR SFX"),
		Encoding.ASCII.GetBytes("RarSFX"),
		Encoding.ASCII.GetBytes("WiseMain"),
		Encoding.ASCII.GetBytes("InstallAware"),
		Encoding.ASCII.GetBytes("Setup Factory"),
		Encoding.ASCII.GetBytes("Smart Install Maker"),
		Encoding.ASCII.GetBytes("Ghost Installer"),
		Encoding.ASCII.GetBytes("CreateInstall"),
		Encoding.ASCII.GetBytes("Install4j"),
		Encoding.ASCII.GetBytes("msiexec"),
		Encoding.Unicode.GetBytes("msiexec")
	};

	public static bool CatalogSaysInstaller(SoftwareVersion v)
	{
		if (v != null)
		{
			if (v.Kind != InstallerKind.Dup && v.Detect.DisplayName.Length <= 0 && v.Detect.MsiProductCode.Length <= 0)
			{
				return v.Detection.Any((DetectionSignal d) =>
				{
					DetectionType type = d.Type;
					return ((uint)type <= 1u || (uint)(type - 3) <= 2u) ? true : false;
				});
			}
			return true;
		}
		return false;
	}

	public static bool LooksLikeSetupName(string text)
	{
		if (!string.IsNullOrWhiteSpace(text))
		{
			return SetupName.IsMatch(text);
		}
		return false;
	}

	public static bool IsPortableExe(string file, string catalogFileName = "")
	{
		try
		{
			if (!file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
			if (SoftwareInstallEngine.DetectExeKind(file) != SoftwareInstallEngine.ExeKind.Unknown)
			{
				return false;
			}
			if (LooksLikeSetupName(Path.GetFileNameWithoutExtension(file)) || LooksLikeSetupName(Path.GetFileNameWithoutExtension(catalogFileName ?? "")))
			{
				return false;
			}
			FileVersionInfo versionInfo = FileVersionInfo.GetVersionInfo(file);
			string[] array = new string[4] { versionInfo.FileDescription, versionInfo.InternalName, versionInfo.OriginalFilename, versionInfo.Comments };
			for (int i = 0; i < array.Length; i++)
			{
				if (LooksLikeSetupName(array[i]))
				{
					return false;
				}
			}
			if (HasMark(file, OtherInstallerMarks))
			{
				return false;
			}
			long num = OverlayBytes(file);
			return num >= 0 && num < 262144;
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
		{
			return false;
		}
	}

	public static string SetupInside(string dir)
	{
		List<string> list = Meaningful(dir);
		if (list.Count == 0 || list.Count > 6)
		{
			return null;
		}
		if (list.Any((string f) => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
		{
			return null;
		}
		List<string> list2 = list.Where((string f) => f.EndsWith(".msi", StringComparison.OrdinalIgnoreCase)).ToList();
		List<string> list3 = list.Where((string f) => f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)).ToList();
		if (list2.Count == 1 && list3.Count <= 1)
		{
			return list2[0];
		}
		int count = list3.Count;
		if ((count > 2 || count == 0) ? true : false)
		{
			return null;
		}
		string setup = list3.FirstOrDefault((string e) => SoftwareInstallEngine.DetectExeKind(e) != SoftwareInstallEngine.ExeKind.Unknown) ?? list3.FirstOrDefault((string e) => LooksLikeSetupName(Path.GetFileNameWithoutExtension(e)));
		if (setup == null)
		{
			return null;
		}
		if (list3.Count != 1 && !list3.Where((string e) => e != setup).All((string e) => HelperName.IsMatch(Path.GetFileName(e))))
		{
			return null;
		}
		return setup;
	}

	public static string MainExe(string dir, string appName, string slug, CpuArch arch)
	{
		List<string> list = (from e in Directory.GetFiles(dir, "*.exe", SearchOption.AllDirectories)
			where Path.GetRelativePath(dir, e).Count((char c) => c == '\\' || c == '/') <= 2
			select e).ToList();
		if (list.Count == 0)
		{
			return null;
		}
		List<string> source = Tokens(appName).Concat(Tokens(slug)).Distinct().ToList();
		string result = null;
		long num = long.MinValue;
		foreach (string item in list)
		{
			string name = Path.GetFileNameWithoutExtension(item).ToLowerInvariant();
			string text = Path.GetRelativePath(dir, item).ToLowerInvariant();
			long num2 = 0L;
			if (HelperName.IsMatch(name))
			{
				num2 -= 100;
			}
			if (source.Any((string t) => name.Contains(t)))
			{
				num2 += 40;
			}
			if (source.Any((string t) => name == t))
			{
				num2 += 20;
			}
			int num3 = text.Count((char c) => c == '\\' || c == '/');
			num2 -= num3 * 5;
			num2 += ArchScore(text, arch);
			num2 += Math.Min(20L, new FileInfo(item).Length / 524288);
			if (num2 > num)
			{
				num = num2;
				result = item;
			}
		}
		if (num > -50)
		{
			return result;
		}
		return null;
	}

	public static string FolderName(string nameEn, string nameVi, string slug)
	{
		string[] array = new string[2] { nameEn, nameVi };
		foreach (string text in array)
		{
			if (string.IsNullOrWhiteSpace(text))
			{
				continue;
			}
			string text2 = new string(text.Where((char c) =>
			{
				bool flag = char.IsLetterOrDigit(c);
				if (!flag)
				{
					bool flag2;
					switch (c)
					{
					case ' ':
					case '(':
					case ')':
					case '+':
					case '-':
					case '.':
					case '_':
						flag2 = true;
						break;
					default:
						flag2 = false;
						break;
					}
					flag = flag2;
				}
				return flag;
			}).ToArray()).Trim(new char[2] { ' ', '.' });
			int length = text2.Length;
			if (length > 0 && length <= 64 && text2.Trim('.').Length > 0)
			{
				return text2;
			}
		}
		return slug;
	}

	private static int ArchScore(string rel, CpuArch arch)
	{
		bool flag = Regex.IsMatch(rel, "arm64|aarch64");
		bool flag2 = !flag && Regex.IsMatch(rel, "x64|amd64|win64|64bit|64-bit|(^|[^a-z0-9])64([^0-9]|$)");
		bool flag3 = !flag && !flag2 && Regex.IsMatch(rel, "x86|win32|32bit|32-bit|(^|[^a-z0-9])32([^0-9]|$)");
		if (!flag && !flag2 && !flag3)
		{
			return 0;
		}
		return arch switch
		{
			CpuArch.Arm64 => flag ? 15 : (flag2 ? 5 : 0), 
			CpuArch.X64 => flag2 ? 15 : ((!flag3) ? (-60) : 0), 
			CpuArch.X86 => flag3 ? 15 : (-60), 
			_ => 0, 
		};
	}

	private static IEnumerable<string> Tokens(string s)
	{
		return from t in Regex.Split((s ?? "").ToLowerInvariant(), "[^a-z0-9]+")
			where t.Length >= 3 && t != "the" && t != "app"
			select t;
	}

	private static List<string> Meaningful(string dir)
	{
		return (from f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
			where !DocExt.Contains(Path.GetExtension(f).ToLowerInvariant())
			select f).ToList();
	}

	public static long OverlayBytes(string file)
	{
		using FileStream fileStream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		using BinaryReader binaryReader = new BinaryReader(fileStream);
		if (fileStream.Length < 64 || binaryReader.ReadUInt16() != 23117)
		{
			return -1L;
		}
		fileStream.Position = 60L;
		long num = binaryReader.ReadUInt32();
		if (num <= 0 || num > fileStream.Length - 24)
		{
			return -1L;
		}
		fileStream.Position = num;
		if (binaryReader.ReadUInt32() != 17744)
		{
			return -1L;
		}
		fileStream.Position = num + 6;
		int num2 = binaryReader.ReadUInt16();
		fileStream.Position = num + 20;
		int num3 = binaryReader.ReadUInt16();
		long num4 = num + 24;
		bool flag = ((num2 <= 0 || num2 > 96) ? true : false);
		if (flag || num3 < 96 || num4 + num3 > fileStream.Length)
		{
			return -1L;
		}
		fileStream.Position = num4;
		long num5 = binaryReader.ReadUInt16() switch
		{
			267 => num4 + 128, 
			523 => num4 + 144, 
			_ => -1L, 
		};
		if (num5 < 0 || num5 + 8 > num4 + num3)
		{
			return -1L;
		}
		fileStream.Position = num5;
		long num6 = binaryReader.ReadUInt32();
		long num7 = binaryReader.ReadUInt32();
		long num8 = 0L;
		long num9 = num4 + num3;
		if (num9 + (long)num2 * 40L > fileStream.Length)
		{
			return -1L;
		}
		for (int i = 0; i < num2; i++)
		{
			fileStream.Position = num9 + (long)i * 40L + 16;
			long num10 = binaryReader.ReadUInt32();
			long num11 = binaryReader.ReadUInt32();
			if (num10 > 0)
			{
				num8 = Math.Max(num8, num11 + num10);
			}
		}
		if (num8 <= 0 || num8 > fileStream.Length)
		{
			return -1L;
		}
		long num12 = fileStream.Length - num8;
		if (num7 > 0 && num6 >= num8 && num6 + num7 <= fileStream.Length)
		{
			num12 -= num7;
		}
		return Math.Max(0L, num12);
	}

	private static bool HasMark(string file, byte[][] marks)
	{
		using FileStream fileStream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		byte[] array = new byte[(int)Math.Min(fileStream.Length, 16777216L)];
		int i;
		int num;
		for (i = 0; i < array.Length; i += num)
		{
			if ((num = fileStream.Read(array, i, array.Length - i)) <= 0)
			{
				break;
			}
		}
		Span<byte> span = array.AsSpan(0, i);
		foreach (byte[] array2 in marks)
		{
			if (((ReadOnlySpan<byte>)span).IndexOf((ReadOnlySpan<byte>)array2) >= 0)
			{
				return true;
			}
		}
		return false;
	}
}
