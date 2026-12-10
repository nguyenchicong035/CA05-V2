using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.SoftwareCenter;

public sealed class PostInstallSpec
{
	public string Exe = "";

	public string ExeX86 = "";

	public List<KeyValuePair<string, byte[]>> Files = new List<KeyValuePair<string, byte[]>>();

	public bool Overwrite;

	public bool Launch;

	public const int MaxFiles = 8;

	public const int MaxFileBytes = 262144;

	private static readonly Regex ExeRe = new Regex("^[A-Za-z0-9][A-Za-z0-9 ._()-]{0,62}\\.exe$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex NameRe = new Regex("^[A-Za-z0-9][A-Za-z0-9 ._()-]{0,63}$", RegexOptions.CultureInvariant);

	private static readonly string[] RunnableExt = new string[21]
	{
		".exe", ".dll", ".com", ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe", ".js",
		".jse", ".wsf", ".wsh", ".msi", ".msp", ".lnk", ".scr", ".cpl", ".hta", ".reg",
		".sys"
	};

	public static PostInstallSpec Parse(JsonElement e)
	{
		if (e.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		PostInstallSpec postInstallSpec = new PostInstallSpec
		{
			Exe = ((e.TryGetProperty("exe", out var value) && value.ValueKind == JsonValueKind.String) ? (value.GetString() ?? "") : ""),
			ExeX86 = ((e.TryGetProperty("exe_x86", out var value2) && value2.ValueKind == JsonValueKind.String) ? (value2.GetString() ?? "") : ""),
			Overwrite = (e.TryGetProperty("overwrite", out var value3) && value3.ValueKind == JsonValueKind.True),
			Launch = (e.TryGetProperty("launch", out var value4) && value4.ValueKind == JsonValueKind.True)
		};
		if (!ExeRe.IsMatch(postInstallSpec.Exe) || (postInstallSpec.ExeX86.Length > 0 && !ExeRe.IsMatch(postInstallSpec.ExeX86)))
		{
			return null;
		}
		if (e.TryGetProperty("files", out var value5))
		{
			if (value5.ValueKind != JsonValueKind.Array || value5.GetArrayLength() > 8)
			{
				return null;
			}
			foreach (JsonElement item in value5.EnumerateArray())
			{
				string name = ((item.ValueKind == JsonValueKind.Object && item.TryGetProperty("name", out var value6) && value6.ValueKind == JsonValueKind.String) ? (value6.GetString() ?? "") : "");
				string text = ((item.ValueKind == JsonValueKind.Object && item.TryGetProperty("b64", out var value7) && value7.ValueKind == JsonValueKind.String) ? (value7.GetString() ?? "") : "");
				if (!SafeFileName(name) || text.Length == 0 || text.Length > 349528)
				{
					return null;
				}
				byte[] array;
				try
				{
					array = Convert.FromBase64String(text);
				}
				catch (FormatException)
				{
					return null;
				}
				if (array.Length == 0 || array.Length > 262144 || postInstallSpec.Files.Any((KeyValuePair<string, byte[]> k) => string.Equals(k.Key, name, StringComparison.OrdinalIgnoreCase)))
				{
					return null;
				}
				postInstallSpec.Files.Add(new KeyValuePair<string, byte[]>(name, array));
			}
		}
		if (postInstallSpec.Files.Count <= 0 && !postInstallSpec.Launch)
		{
			return null;
		}
		return postInstallSpec;
	}

	public static bool SafeFileName(string name)
	{
		if (NameRe.IsMatch(name ?? "") && !name.EndsWith(".", StringComparison.Ordinal))
		{
			return !RunnableExt.Any((string x) => name.EndsWith(x, StringComparison.OrdinalIgnoreCase));
		}
		return false;
	}
}
