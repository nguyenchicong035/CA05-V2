using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace SysInfoWpf.Services.SoftwareCenter.Health;

public static class LinkProbeLogic
{
	public const int SniffBytes = 64;

	public const long SizeSlack = 65536L;

	public const long DefaultMaxBytes = 2147483648L;

	public const int MaxRedirects = 5;

	public const int MaxManifestBytes = 1048576;

	private static readonly string[] HtmlStarts = new string[7] { "<!doctype", "<html", "<head", "<body", "<script", "<?xml", "<!--" };

	public const double WideOutageFraction = 0.3;

	private static bool Approved(PackageAction a)
	{
		if ((uint)(a - 3) <= 2u)
		{
			return true;
		}
		return false;
	}

	public static List<ProbeTarget> Targets(SoftwareCatalog c)
	{
		List<ProbeTarget> list = new List<ProbeTarget>();
		foreach (SoftwarePackage item in c?.Packages ?? new List<SoftwarePackage>())
		{
			if (!Approved(item.Action) || item.Module.Length > 0)
			{
				continue;
			}
			foreach (SoftwareVersion version in item.Versions)
			{
				if (version.Invalid.Length > 0 || version.Type == InstallerType.MsStore)
				{
					continue;
				}
				ProbeTarget probeTarget = new ProbeTarget
				{
					WingetId = item.WingetId,
					Slug = item.Slug,
					Version = version.Version,
					Type = version.Type,
					Url = version.Url,
					Sha256 = version.Sha256,
					SizeBytes = version.Size,
					Arch = version.Arch,
					ManifestId = ((version.WingetId.Length > 0) ? version.WingetId : item.WingetId),
					Featured = item.Featured,
					Key = LinkHealthLogic.KeyOf(item.WingetId, item.Slug, version.Version)
				};
				if (probeTarget.IsWinget)
				{
					if (probeTarget.Version.Length == 0 || !SoftwareCatalogParser.IsSafeWingetId(probeTarget.ManifestId))
					{
						continue;
					}
				}
				else
				{
					probeTarget.Fallbacks = (from f in version.Fallbacks
						where f.Status != SourceStatus.Broken
						select f.Url).ToList();
				}
				list.Add(probeTarget);
			}
		}
		return list;
	}

	private static string Seg(string s)
	{
		return Uri.EscapeDataString(s).Replace("%2B", "+");
	}

	public static Dictionary<string, VariantState> KeepInCatalog(IEnumerable<VariantState> states, ICollection<string> catalogKeys)
	{
		Dictionary<string, VariantState> dictionary = new Dictionary<string, VariantState>(StringComparer.Ordinal);
		foreach (VariantState item in states ?? Enumerable.Empty<VariantState>())
		{
			if (item != null && catalogKeys.Contains(item.Key))
			{
				dictionary[item.Key] = item;
			}
		}
		return dictionary;
	}

	public static string WingetManifestUrl(string id, string version)
	{
		string text = string.Join("/", id.Split('.').Select(Seg));
		return "https://raw.githubusercontent.com/microsoft/winget-pkgs/master/manifests/" + char.ToLowerInvariant(id[0]) + "/" + text + "/" + Seg(version) + "/" + Seg(id) + ".installer.yaml";
	}

	public static List<WingetInstaller> ParseInstallerYaml(string yaml)
	{
		List<WingetInstaller> list = new List<WingetInstaller>();
		bool flag = false;
		int num = -1;
		WingetInstaller wingetInstaller = null;
		string[] array = (yaml ?? "").Replace("\r", "").Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text = array[i].TrimEnd();
			string text2 = text.TrimStart();
			if (text2.Length == 0 || text2[0] == '#')
			{
				continue;
			}
			int num2 = text.Length - text2.Length;
			if (!flag)
			{
				if (num2 == 0 && text2.StartsWith("Installers:", StringComparison.Ordinal))
				{
					flag = true;
				}
				continue;
			}
			if (num2 == 0 && !text2.StartsWith("- ", StringComparison.Ordinal))
			{
				break;
			}
			if (text2.StartsWith("- ", StringComparison.Ordinal) && (num < 0 || num2 == num))
			{
				num = num2;
				wingetInstaller = new WingetInstaller();
				list.Add(wingetInstaller);
				text2 = text2.Substring(2).TrimStart();
				num2 = num + 2;
			}
			if (wingetInstaller == null || num2 != num + 2)
			{
				continue;
			}
			int num3 = text2.IndexOf(':');
			if (num3 > 0)
			{
				string text3 = text2.Substring(0, num3);
				string text4 = YamlScalar(text2.Substring(num3 + 1));
				switch (text3)
				{
				case "Architecture":
					wingetInstaller.Arch = text4;
					break;
				case "InstallerUrl":
					wingetInstaller.Url = text4;
					break;
				case "InstallerSha256":
					wingetInstaller.Sha256 = text4.ToLowerInvariant();
					break;
				}
			}
		}
		return list.Where((WingetInstaller wingetInstaller2) => wingetInstaller2.Url.Length > 0).ToList();
	}

	private static string YamlScalar(string s)
	{
		s = s.Trim();
		if (s.Length >= 2 && (s[0] == '"' || s[0] == '\'') && s[s.Length - 1] == s[0])
		{
			return s.Substring(1, s.Length - 2);
		}
		int num = s.IndexOf(" #", StringComparison.Ordinal);
		return ((num >= 0) ? s.Substring(0, num) : s).Trim();
	}

	public static List<WingetInstaller> PickInstallers(List<WingetInstaller> all, CpuArch arch)
	{
		string want = arch switch
		{
			CpuArch.X64 => "x64", 
			CpuArch.X86 => "x86", 
			CpuArch.Arm64 => "arm64", 
			_ => "", 
		};
		if (want.Length == 0)
		{
			return all;
		}
		List<WingetInstaller> list = all.Where((WingetInstaller i) => i.Arch.Equals(want, StringComparison.OrdinalIgnoreCase) || i.Arch.Equals("neutral", StringComparison.OrdinalIgnoreCase)).ToList();
		if (list.Count <= 0)
		{
			return all;
		}
		return list;
	}

	public static string Fingerprint(string etag, string lastModified, long? length)
	{
		if (etag == null)
		{
			etag = "";
		}
		if (lastModified == null)
		{
			lastModified = "";
		}
		if (etag.Length == 0 && lastModified.Length == 0 && !length.HasValue)
		{
			return "";
		}
		return etag + "|" + lastModified + "|" + length?.ToString(CultureInfo.InvariantCulture);
	}

	public static ProbeOutcome? ClassifyStatus(int code)
	{
		if (code < 500)
		{
			switch (code)
			{
			case 200:
			case 206:
				return null;
			case 408:
			case 429:
				return ProbeOutcome.Transient;
			default:
				return ProbeOutcome.Broken;
			}
		}
		return ProbeOutcome.Transient;
	}

	public static bool LooksLikeHtml(byte[] head, int count)
	{
		int count2 = Math.Min(count, Math.Min(head?.Length ?? 0, 64));
		string s = Encoding.ASCII.GetString(head ?? Array.Empty<byte>(), 0, count2).TrimStart(new char[5] { '?', ' ', '\t', '\r', '\n' });
		return HtmlStarts.Any((string h) => s.StartsWith(h, StringComparison.OrdinalIgnoreCase));
	}

	public static bool IsHtmlContentType(string mediaType)
	{
		if (!string.Equals(mediaType, "text/html", StringComparison.OrdinalIgnoreCase))
		{
			return string.Equals(mediaType, "application/xhtml+xml", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static bool SizeMismatch(long approved, long? actual)
	{
		if (approved > 0 && actual.HasValue)
		{
			return actual.Value != approved;
		}
		return false;
	}

	public static long ByteLimit(long approved)
	{
		if (approved <= 0)
		{
			return 2147483648L;
		}
		return approved + 65536;
	}

	public static bool IsBlockedAddress(IPAddress ip)
	{
		if (ip == null)
		{
			return true;
		}
		if (ip.IsIPv4MappedToIPv6)
		{
			ip = ip.MapToIPv4();
		}
		if (IPAddress.IsLoopback(ip))
		{
			return true;
		}
		if (ip.AddressFamily == AddressFamily.InterNetwork)
		{
			byte[] addressBytes = ip.GetAddressBytes();
			if (addressBytes[0] != 0 && addressBytes[0] != 10 && addressBytes[0] != 127 && addressBytes[0] < 224 && (addressBytes[0] != 169 || addressBytes[1] != 254) && (addressBytes[0] != 172 || addressBytes[1] < 16 || addressBytes[1] > 31) && (addressBytes[0] != 192 || addressBytes[1] != 168) && (addressBytes[0] != 100 || addressBytes[1] < 64 || addressBytes[1] > 127))
			{
				if (addressBytes[0] == 192 && addressBytes[1] == 0)
				{
					return addressBytes[2] == 0;
				}
				return false;
			}
			return true;
		}
		if (ip.AddressFamily == AddressFamily.InterNetworkV6)
		{
			byte[] addressBytes2 = ip.GetAddressBytes();
			if (!ip.Equals(IPAddress.IPv6Any) && !ip.IsIPv6LinkLocal && !ip.IsIPv6SiteLocal && !ip.IsIPv6Multicast)
			{
				return (addressBytes2[0] & 0xFE) == 252;
			}
			return true;
		}
		return true;
	}

	public static string PublicUrl(string url)
	{
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri result))
		{
			return "";
		}
		return result.GetLeftPart(UriPartial.Path);
	}

	public static int CompareVersions(string a, string b)
	{
		string[] array = (a ?? "").Split('.', '-', '+');
		string[] array2 = (b ?? "").Split('.', '-', '+');
		for (int i = 0; i < Math.Max(array.Length, array2.Length); i++)
		{
			string text = ((i < array.Length) ? array[i] : "0");
			string text2 = ((i < array2.Length) ? array2[i] : "0");
			int num = ((long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var result) && long.TryParse(text2, NumberStyles.None, CultureInfo.InvariantCulture, out var result2)) ? result.CompareTo(result2) : string.CompareOrdinal(text, text2));
			if (num != 0)
			{
				return Math.Sign(num);
			}
		}
		return 0;
	}

	public static string WingetDirApiUrl(string id)
	{
		return "https://api.github.com/repos/microsoft/winget-pkgs/contents/manifests/" + char.ToLowerInvariant(id[0]) + "/" + string.Join("/", id.Split('.').Select(Seg));
	}

	public static List<(string Name, string Path, string Sha)> ParseGithubDirListing(string json)
	{
		List<(string, string, string)> list = new List<(string, string, string)>();
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json ?? "");
			if (jsonDocument.RootElement.ValueKind != JsonValueKind.Array)
			{
				return list;
			}
			foreach (JsonElement item in jsonDocument.RootElement.EnumerateArray())
			{
				JsonElement e = item;
				if (e.ValueKind == JsonValueKind.Object)
				{
					string text = S("name");
					if (S("type") == "dir" && text.Length > 0 && char.IsDigit(text[0]))
					{
						list.Add((text, S("path"), S("sha")));
					}
				}
				string S(string k)
				{
					if (!e.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.String)
					{
						return "";
					}
					return value.GetString();
				}
			}
		}
		catch (JsonException)
		{
		}
		return list;
	}

	public static string Classify(ProbeOutcome o, bool hidden, Discovery d)
	{
		switch (o)
		{
		case ProbeOutcome.Ok:
			return "healthy";
		case ProbeOutcome.Transient:
			return "transient";
		default:
		{
			string text = d?.Kind ?? "";
			switch (text)
			{
			case "same_artifact":
			case "new_artifact":
			case "needs_review":
				return text;
			case "retire_candidate":
				if (!hidden)
				{
					return "suspect";
				}
				return text;
			default:
				if (!hidden)
				{
					return "suspect";
				}
				return "needs_review";
			}
		}
		}
	}

	public static bool IsWideOutage(int probed, int transient)
	{
		if (probed > 0)
		{
			return (double)transient > (double)probed * 0.3;
		}
		return false;
	}

	public static ProbeOutcome Worst(IEnumerable<ProbeOutcome> all)
	{
		List<ProbeOutcome> list = all.ToList();
		if (list.Contains(ProbeOutcome.Broken))
		{
			return ProbeOutcome.Broken;
		}
		if (list.Contains(ProbeOutcome.HashMismatch))
		{
			return ProbeOutcome.HashMismatch;
		}
		if (list.Contains(ProbeOutcome.Transient))
		{
			return ProbeOutcome.Transient;
		}
		return ProbeOutcome.Ok;
	}
}
