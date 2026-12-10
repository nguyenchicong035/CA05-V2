using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class CpuOfficialDb
{
	public const string ResourceName = "SysInfoWpf.Data.CpuSpecs.tsv.gz";

	private static readonly object Gate = new object();

	private static volatile Dictionary<string, List<CpuOfficialSpec>> _index;

	private static List<CpuOfficialSpec> _all;

	private static string _loadError;

	private static string _dataSource;

	private static readonly HashSet<string> FamilyWords = new HashSet<string>(StringComparer.Ordinal)
	{
		"XEON", "CELERON", "PENTIUM", "ATOM", "ULTRA", "ITANIUM", "QUARK", "RYZEN", "ATHLON", "EPYC",
		"THREADRIPPER", "PHENOM", "SEMPRON", "TURION", "OPTERON", "AI"
	};

	private static readonly Regex RxTok = new Regex("[A-Za-z0-9]+", RegexOptions.Compiled);

	public static int Count
	{
		get
		{
			EnsureLoaded();
			return _all?.Count ?? 0;
		}
	}

	public static string LoadError
	{
		get
		{
			EnsureLoaded();
			return _loadError;
		}
	}

	public static IReadOnlyList<CpuOfficialSpec> All
	{
		get
		{
			EnsureLoaded();
			IReadOnlyList<CpuOfficialSpec> all = _all;
			return all ?? Array.Empty<CpuOfficialSpec>();
		}
	}

	public static string DataSource
	{
		get
		{
			EnsureLoaded();
			return _dataSource ?? "";
		}
	}

	private static void EnsureLoaded()
	{
		if (_index != null)
		{
			return;
		}
		lock (Gate)
		{
			if (_index != null)
			{
				return;
			}
			try
			{
				byte[] array = HwDbCache.TryReadVerified("cpu", out var version);
				if (array != null)
				{
					List<CpuOfficialSpec> list = Parse(new MemoryStream(array));
					if (list.Count >= 1000)
					{
						_dataSource = "Máy chủ CA05 (bộ CPU v" + version.ToString(CultureInfo.InvariantCulture) + ")";
						SetData(list);
						return;
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("CpuOfficialDb.Catch", ex);
			}
			try
			{
				using Stream stream = typeof(CpuOfficialDb).Assembly.GetManifestResourceStream("SysInfoWpf.Data.CpuSpecs.tsv.gz");
				if (stream == null)
				{
					_loadError = "Không tìm thấy tài nguyên SysInfoWpf.Data.CpuSpecs.tsv.gz";
					SetData(new List<CpuOfficialSpec>());
				}
				else
				{
					_dataSource = "Nhúng trong app";
					SetData(Parse(stream));
				}
			}
			catch (Exception ex2)
			{
				_loadError = ex2.GetType().Name + ": " + ex2.Message;
				SetData(new List<CpuOfficialSpec>());
			}
		}
	}

	public static void Reload()
	{
		lock (Gate)
		{
			_index = null;
			_all = null;
			_loadError = null;
			_dataSource = null;
		}
	}

	public static int Validate(byte[] gz)
	{
		try
		{
			var (array, list) = HwDbCache.ParseTsvGz(gz);
			if (Array.IndexOf(array, "Key") < 0 || Array.IndexOf(array, "Name") < 0 || Array.IndexOf(array, "Vendor") < 0)
			{
				return 0;
			}
			return (list.Count >= 1000) ? list.Count : 0;
		}
		catch (Exception)
		{
			return 0;
		}
	}

	private static void SetData(List<CpuOfficialSpec> rows)
	{
		Dictionary<string, List<CpuOfficialSpec>> idx = new Dictionary<string, List<CpuOfficialSpec>>(StringComparer.Ordinal);
		foreach (CpuOfficialSpec row in rows)
		{
			add(row.Key, row);
			add(row["Aliases"], row);
		}
		_all = rows;
		_index = idx;
		void add(string k, CpuOfficialSpec r)
		{
			if (!string.IsNullOrEmpty(k))
			{
				if (!idx.TryGetValue(k, out var value))
				{
					value = (idx[k] = new List<CpuOfficialSpec>());
				}
				if (!value.Contains(r))
				{
					value.Add(r);
				}
			}
		}
	}

	private static List<CpuOfficialSpec> Parse(Stream gzipTsv)
	{
		List<CpuOfficialSpec> list = new List<CpuOfficialSpec>(4200);
		using GZipStream stream = new GZipStream(gzipTsv, CompressionMode.Decompress, leaveOpen: true);
		using StreamReader streamReader = new StreamReader(stream, Encoding.UTF8);
		string text = streamReader.ReadLine();
		if (text == null)
		{
			return list;
		}
		string[] array = text.Split('\t');
		string text2;
		while ((text2 = streamReader.ReadLine()) != null)
		{
			if (text2.Length == 0)
			{
				continue;
			}
			string[] array2 = text2.Split('\t');
			Dictionary<string, string> dictionary = new Dictionary<string, string>(array.Length, StringComparer.Ordinal);
			for (int i = 0; i < array.Length && i < array2.Length; i++)
			{
				if (array2[i].Length > 0)
				{
					dictionary[array[i]] = array2[i];
				}
			}
			list.Add(new CpuOfficialSpec(dictionary));
		}
		return list;
	}

	public static string CleanBrand(string brand)
	{
		return Regex.Replace(Regex.Replace(Regex.Replace(Regex.Replace(Regex.Replace(Regex.Replace(Regex.Replace(Regex.Replace(brand ?? "", "\\((?:R|TM|C)\\)|®|™", " ", RegexOptions.IgnoreCase), "@.*$", " "), "\\b\\d+(?:st|nd|rd|th)\\s+Gen(?:eration)?\\b", " ", RegexOptions.IgnoreCase), "\\s+(?:with|w/)\\s+(?:AMD\\s+)?Radeon.*$", " ", RegexOptions.IgnoreCase), "\\b(?:\\d+|Dual|Quad|Six|Eight|Twelve|Sixteen)-Core\\s+Processor\\b", " ", RegexOptions.IgnoreCase), "\\b(?:CPU|Processor|APU|Mobile\\s+Processor)\\b", " ", RegexOptions.IgnoreCase), "\\b\\d+(?:\\.\\d+)?\\s*[GM]Hz\\b", " ", RegexOptions.IgnoreCase), "\\s+", " ").Trim();
	}

	public static CpuOfficialSpec Find(string brand)
	{
		if (string.IsNullOrWhiteSpace(brand))
		{
			return null;
		}
		EnsureLoaded();
		Dictionary<string, List<CpuOfficialSpec>> index = _index;
		if (index == null || index.Count == 0)
		{
			return null;
		}
		string text = CleanBrand(brand);
		List<string> list = (from Match m in RxTok.Matches(text.ToUpperInvariant())
			select m.Value).ToList();
		if (list.Count == 0)
		{
			return null;
		}
		HashSet<string> tokSet = new HashSet<string>(list, StringComparer.Ordinal);
		bool intel = Regex.IsMatch(brand, "(?i)\\bintel\\b|GenuineIntel|\\bCore\\b|\\bXeon\\b|\\bCeleron\\b|\\bPentium\\b|\\bAtom\\b");
		bool amd = Regex.IsMatch(brand, "(?i)\\bAMD\\b|AuthenticAMD|\\bRyzen\\b|\\bAthlon\\b|\\bEPYC\\b|\\bPhenom\\b|\\bSempron\\b|\\bTurion\\b|\\bOpteron\\b");
		CpuOfficialSpec cpuOfficialSpec = null;
		int num = 0;
		bool flag = false;
		for (int num2 = 0; num2 < list.Count; num2++)
		{
			StringBuilder stringBuilder = new StringBuilder();
			for (int num3 = 0; num3 < 6 && num2 + num3 < list.Count; num3++)
			{
				stringBuilder.Append(list[num2 + num3]);
				string text2 = stringBuilder.ToString();
				if (text2.Length < 3 || !text2.Any(char.IsDigit) || !index.TryGetValue(text2, out var value))
				{
					continue;
				}
				List<CpuOfficialSpec> list2 = value.Where((CpuOfficialSpec c) => VendorOk(c, intel, amd) && FamilyOk(c, tokSet)).ToList();
				if (list2.Count != 0)
				{
					if (text2.Length > num)
					{
						num = text2.Length;
						cpuOfficialSpec = ((list2.Count == 1) ? list2[0] : null);
						flag = list2.Count > 1;
					}
					else if (text2.Length == num && (list2.Count > 1 || list2[0] != cpuOfficialSpec))
					{
						flag = true;
					}
				}
			}
		}
		if (!flag)
		{
			return cpuOfficialSpec;
		}
		return null;
	}

	private static bool VendorOk(CpuOfficialSpec c, bool intel, bool amd)
	{
		if (intel && !amd)
		{
			return c.IsIntel;
		}
		if (amd && !intel)
		{
			return c.IsAmd;
		}
		return true;
	}

	private static bool FamilyOk(CpuOfficialSpec c, HashSet<string> brandTokens)
	{
		foreach (Match item in RxTok.Matches(c.Name.ToUpperInvariant()))
		{
			string value = item.Value;
			if (FamilyWords.Contains(value) && !brandTokens.Contains(value))
			{
				return false;
			}
		}
		return true;
	}
}
