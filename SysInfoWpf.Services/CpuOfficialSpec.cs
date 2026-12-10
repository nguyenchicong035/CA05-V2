using System;
using System.Collections.Generic;
using System.Globalization;

namespace SysInfoWpf.Services;

public sealed class CpuOfficialSpec
{
	private readonly Dictionary<string, string> _f;

	public string this[string column]
	{
		get
		{
			if (!_f.TryGetValue(column, out var value))
			{
				return "";
			}
			return value ?? "";
		}
	}

	public string Vendor => this["Vendor"];

	public string Name => this["Name"];

	public string Key => this["Key"];

	public string Family => this["Family"];

	public string Codename => this["Codename"];

	public string Segment => this["Segment"];

	public string Launch => this["Launch"];

	public string Status => this["Status"];

	public string Litho => this["Litho"];

	public string Url => this["Url"];

	public string Src => this["Src"];

	public string SrcCode
	{
		get
		{
			string src = Src;
			int num = src.IndexOf('+');
			if (num >= 0)
			{
				return src.Substring(0, num);
			}
			return src;
		}
	}

	public HashSet<string> AiFields
	{
		get
		{
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			string src = Src;
			int num = src.IndexOf("+AI:", StringComparison.Ordinal);
			if (num >= 0)
			{
				string[] array = src.Substring(num + 4).Split(',');
				foreach (string text in array)
				{
					if (text.Length > 0)
					{
						hashSet.Add(text.Trim());
					}
				}
			}
			return hashSet;
		}
	}

	public bool IsIntel => Vendor.Equals("Intel", StringComparison.OrdinalIgnoreCase);

	public bool IsAmd => Vendor.Equals("AMD", StringComparison.OrdinalIgnoreCase);

	public string DirectUrl
	{
		get
		{
			string url = Url;
			if (string.IsNullOrEmpty(url) || !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
			{
				return null;
			}
			if (url.IndexOf("/specifications/processors.html", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return null;
			}
			return url;
		}
	}

	public string SourceLabel
	{
		get
		{
			switch (SrcCode)
			{
			case "ARK":
				return "Intel ARK (ark.intel.com)";
			case "ARKW":
				return "Intel ARK (intel.com - trang thông số sản phẩm)";
			case "ARKA":
				return "Intel ARK (bản lưu trữ - sản phẩm đã ngừng)";
			case "AMD":
				return "AMD Product Specifications (amd.com)";
			case "AMDW":
				return "AMD Product Specifications (amd.com - trang sản phẩm)";
			default:
				if (!IsAmd)
				{
					return "Intel ARK";
				}
				return "AMD Product Specifications";
			}
		}
	}

	internal CpuOfficialSpec(Dictionary<string, string> fields)
	{
		_f = fields;
	}

	public bool IsAi(params string[] cols)
	{
		if (cols != null && cols.Length != 0 && HwDbCache.IsEstimatedDataset("cpu"))
		{
			return true;
		}
		HashSet<string> aiFields = AiFields;
		if (aiFields.Count == 0)
		{
			return false;
		}
		foreach (string item in cols)
		{
			if (aiFields.Contains(item))
			{
				return true;
			}
		}
		return false;
	}

	public bool PreferMeasured(string measured, string column)
	{
		if (!string.IsNullOrWhiteSpace(measured))
		{
			if (this[column].Length != 0)
			{
				return IsAi(column);
			}
			return true;
		}
		return false;
	}

	public int? Int(string column)
	{
		if (!int.TryParse(this[column], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
		{
			return null;
		}
		return result;
	}

	public double? Dbl(string column)
	{
		if (!double.TryParse(this[column], NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return null;
		}
		return result;
	}
}
