using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.Partition;

public sealed class DiskFingerprint
{
	public sealed class MatchResult
	{
		public bool Ok;

		public bool Strong;

		public string Why = "";

		public static MatchResult Yes(bool strong, string how)
		{
			return new MatchResult
			{
				Ok = true,
				Strong = strong,
				Why = how
			};
		}

		public static MatchResult No(string why)
		{
			return new MatchResult
			{
				Ok = false,
				Why = why
			};
		}
	}

	public const string Prefix = "CA05:v2|";

	public const long SizeTolerance = 1048576L;

	public string Serial = "";

	public string Page83 = "";

	public string Model = "";

	public string Bus = "";

	public string LayoutId = "";

	public string DevicePath = "";

	public int SectorSize;

	public long Sectors;

	public string Raw;

	private long _legacyBytes;

	private static readonly Regex NvmeSuffix = new Regex("_[0-9A-F]{8}$", RegexOptions.Compiled);

	public long SizeBytes
	{
		get
		{
			if (Sectors <= 0 || SectorSize <= 0)
			{
				return _legacyBytes;
			}
			return Sectors * SectorSize;
		}
	}

	public bool IsEmpty
	{
		get
		{
			if (Raw != null)
			{
				return Raw.Trim().Length == 0;
			}
			if (Serial.Length == 0 && Page83.Length == 0 && LayoutId.Length == 0 && Model.Length == 0)
			{
				return SizeBytes <= 0;
			}
			return false;
		}
	}

	public bool HasHardwareId
	{
		get
		{
			if (!ValidSerial(NormSerial(Serial)))
			{
				return Page83.Length > 0;
			}
			return true;
		}
	}

	private static string Clean(string s)
	{
		return (s ?? "").Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ')
			.Trim();
	}

	public override string ToString()
	{
		if (Raw != null)
		{
			return Raw;
		}
		StringBuilder stringBuilder = new StringBuilder("CA05:v2|");
		stringBuilder.Append("sn=").Append(Clean(Serial)).Append("|p83=")
			.Append(Clean(Page83))
			.Append("|model=")
			.Append(Clean(Model))
			.Append("|bus=")
			.Append(Clean(Bus))
			.Append("|bps=")
			.Append(SectorSize.ToString(CultureInfo.InvariantCulture))
			.Append("|sec=")
			.Append(Sectors.ToString(CultureInfo.InvariantCulture))
			.Append("|lay=")
			.Append(Clean(LayoutId))
			.Append("|path=")
			.Append(Clean(DevicePath));
		return stringBuilder.ToString();
	}

	public static DiskFingerprint Parse(string id)
	{
		DiskFingerprint diskFingerprint = new DiskFingerprint();
		id = id ?? "";
		if (id.StartsWith("CA05:v2|", StringComparison.Ordinal))
		{
			string[] array = id.Substring("CA05:v2|".Length).Split('|');
			foreach (string text in array)
			{
				int num = text.IndexOf('=');
				if (num > 0)
				{
					string text2 = text.Substring(0, num);
					string text3 = text.Substring(num + 1).Trim();
					switch (text2)
					{
					case "sn":
						diskFingerprint.Serial = text3;
						break;
					case "p83":
						diskFingerprint.Page83 = text3;
						break;
					case "model":
						diskFingerprint.Model = text3;
						break;
					case "bus":
						diskFingerprint.Bus = text3;
						break;
					case "lay":
						diskFingerprint.LayoutId = text3;
						break;
					case "path":
						diskFingerprint.DevicePath = text3;
						break;
					case "bps":
						int.TryParse(text3, NumberStyles.Integer, CultureInfo.InvariantCulture, out diskFingerprint.SectorSize);
						break;
					case "sec":
						long.TryParse(text3, NumberStyles.Integer, CultureInfo.InvariantCulture, out diskFingerprint.Sectors);
						break;
					}
				}
			}
			return diskFingerprint;
		}
		if (id.StartsWith("CA05:", StringComparison.Ordinal))
		{
			string[] array2 = id.Substring(5).Split('|');
			diskFingerprint.Page83 = ((array2.Length != 0) ? array2[0].Trim() : "");
			diskFingerprint.Serial = ((array2.Length > 1) ? array2[1].Trim() : "");
			diskFingerprint.Model = ((array2.Length > 2) ? array2[2].Trim() : "");
			if (array2.Length > 3)
			{
				long.TryParse(array2[3].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out diskFingerprint._legacyBytes);
			}
			return diskFingerprint;
		}
		diskFingerprint.Raw = id;
		return diskFingerprint;
	}

	public string Describe()
	{
		if (Raw != null)
		{
			return Raw.Trim();
		}
		List<string> list = new List<string>();
		list.Add(ValidSerial(NormSerial(Serial)) ? ("Sê-ri " + NormSerial(Serial)) : "không có sê-ri");
		if (LayoutId.Length > 0)
		{
			list.Add(LayoutId);
		}
		if (Sectors > 0 && SectorSize > 0)
		{
			list.Add(Sectors.ToString("N0", CultureInfo.InvariantCulture) + " sector × " + SectorSize + " B");
		}
		else if (SizeBytes > 0)
		{
			list.Add(PartFmt.Size(SizeBytes));
		}
		return string.Join(" · ", list);
	}

	public static string NormSerial(string s)
	{
		string input = new string((s ?? "").Where((char c) => !char.IsWhiteSpace(c) && c != '\0').ToArray()).ToUpperInvariant().TrimEnd('.');
		return NvmeSuffix.Replace(input, "");
	}

	public static bool ValidSerial(string norm)
	{
		if (norm.Length >= 4)
		{
			return norm.Distinct().Count() > 1;
		}
		return false;
	}

	private static string NormText(string s)
	{
		return new string((s ?? "").Where((char c) => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
	}

	public static MatchResult Match(DiskFingerprint expected, DiskFingerprint actual)
	{
		if (expected == null || actual == null || expected.IsEmpty)
		{
			return MatchResult.No("không có nhận dạng ổ lúc lập kế hoạch");
		}
		if (actual.IsEmpty)
		{
			return MatchResult.No("không đọc được nhận dạng ổ lúc này");
		}
		if (expected.Raw != null || actual.Raw != null)
		{
			if (expected.Raw != null && actual.Raw != null)
			{
				if (!string.Equals(NormText(expected.Raw), NormText(actual.Raw), StringComparison.Ordinal))
				{
					return MatchResult.No("nhận dạng Windows khác");
				}
				return MatchResult.Yes(strong: true, "nhận dạng Windows khớp");
			}
			string text = NormText(expected.Raw ?? actual.Raw);
			DiskFingerprint diskFingerprint = ((expected.Raw != null) ? actual : expected);
			string text2 = NormSerial(diskFingerprint.Serial);
			if (ValidSerial(text2) && text2.Length >= 6 && text.Contains(text2, StringComparison.Ordinal))
			{
				return MatchResult.Yes(strong: true, "sê-ri " + text2 + " có trong nhận dạng Windows");
			}
			if (diskFingerprint.Page83.Length >= 8 && text.Contains(diskFingerprint.Page83.ToUpperInvariant().Replace(".", ""), StringComparison.Ordinal))
			{
				return MatchResult.Yes(strong: true, "định danh trang 83 có trong nhận dạng Windows");
			}
			return MatchResult.No("nhận dạng Windows không chứa sê-ri của ổ (" + ((text2.Length > 0) ? text2 : "ổ không có sê-ri") + ")");
		}
		long sizeBytes = expected.SizeBytes;
		long sizeBytes2 = actual.SizeBytes;
		if (sizeBytes > 0 && sizeBytes2 > 0 && Math.Abs(sizeBytes - sizeBytes2) > 1048576)
		{
			return MatchResult.No("dung lượng khác (" + PartFmt.Size(sizeBytes) + " → " + PartFmt.Size(sizeBytes2) + ")");
		}
		string text3 = NormSerial(expected.Serial);
		string text4 = NormSerial(actual.Serial);
		bool flag = false;
		if (ValidSerial(text3) && ValidSerial(text4))
		{
			if (text3 != text4)
			{
				return MatchResult.No("số sê-ri khác (" + text3 + " → " + text4 + ")");
			}
			flag = true;
		}
		if (expected.Page83.Length > 0 && actual.Page83.Length > 0)
		{
			if (!string.Equals(expected.Page83, actual.Page83, StringComparison.OrdinalIgnoreCase))
			{
				return MatchResult.No("định danh trang 83 khác");
			}
			flag = true;
		}
		if (flag)
		{
			return MatchResult.Yes(strong: true, "khớp số sê-ri / định danh phần cứng");
		}
		if (expected.LayoutId.Length == 0 || actual.LayoutId.Length == 0)
		{
			return MatchResult.No("ổ không có số sê-ri và không đọc được chữ ký bảng phân vùng - không đủ thông tin để khẳng định đúng ổ");
		}
		if (!string.Equals(expected.LayoutId, actual.LayoutId, StringComparison.OrdinalIgnoreCase))
		{
			return MatchResult.No("chữ ký bảng phân vùng khác (" + expected.LayoutId + " → " + actual.LayoutId + ")");
		}
		if (sizeBytes <= 0 || sizeBytes2 <= 0)
		{
			return MatchResult.No("không đọc được dung lượng ổ");
		}
		if (expected.Model.Length > 0 && actual.Model.Length > 0 && NormText(expected.Model) != NormText(actual.Model))
		{
			return MatchResult.No("model ổ khác");
		}
		if (expected.DevicePath.Length > 0 && actual.DevicePath.Length > 0 && !string.Equals(expected.DevicePath, actual.DevicePath, StringComparison.OrdinalIgnoreCase))
		{
			return MatchResult.No("đường dẫn thiết bị khác");
		}
		return MatchResult.Yes(strong: false, "khớp chữ ký bảng phân vùng + dung lượng (ổ không có sê-ri)");
	}

	public static MatchResult Match(string expected, string actual)
	{
		return Match(Parse(expected), Parse(actual));
	}

	public static int FindDisk(string expected, IEnumerable<(int Number, string Id)> current)
	{
		DiskFingerprint exp = Parse(expected);
		List<int> list = (from c in current.Where(((int Number, string Id) c) =>
			{
				MatchResult matchResult = Match(exp, Parse(c.Id));
				return matchResult.Ok && matchResult.Strong;
			})
			select c.Number).Distinct().ToList();
		if (list.Count != 1)
		{
			return -1;
		}
		return list[0];
	}
}
