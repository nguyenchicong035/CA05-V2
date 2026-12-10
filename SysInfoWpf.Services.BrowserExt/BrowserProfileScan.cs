using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Text.Json;

namespace SysInfoWpf.Services.BrowserExt;

public static class BrowserProfileScan
{
	private const long MaxJsonBytes = 1048576L;

	private const string MessagesFile = "messages.json";

	private static readonly JsonDocumentOptions JsonOpt = new JsonDocumentOptions
	{
		AllowTrailingCommas = true,
		CommentHandling = JsonCommentHandling.Skip,
		MaxDepth = 32
	};

	public static string UserDataDir(BrowserKind b, string localAppData)
	{
		if (!string.IsNullOrEmpty(localAppData))
		{
			if (b != BrowserKind.Chrome)
			{
				return Path.Combine(localAppData, "Microsoft", "Edge", "User Data");
			}
			return Path.Combine(localAppData, "Google", "Chrome", "User Data");
		}
		return "";
	}

	public static List<string> Profiles(string userDataDir)
	{
		List<string> list = new List<string>();
		try
		{
			if (string.IsNullOrEmpty(userDataDir) || !Directory.Exists(userDataDir))
			{
				return list;
			}
			foreach (string item in Directory.EnumerateDirectories(userDataDir))
			{
				string fileName = Path.GetFileName(item);
				if (!fileName.Equals("System Profile", StringComparison.OrdinalIgnoreCase) && !fileName.Equals("Guest Profile", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(item, "Preferences")))
				{
					list.Add(fileName);
				}
			}
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
		}
		return list.OrderBy((string p) => (!(p == "Default")) ? 1 : 0).ThenBy((string p) => p, StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static List<InstalledBrowserExtension> Scan(BrowserKind b, string userDataDir)
	{
		Dictionary<string, InstalledBrowserExtension> dictionary = new Dictionary<string, InstalledBrowserExtension>(StringComparer.Ordinal);
		foreach (string item in Profiles(userDataDir))
		{
			string path = Path.Combine(userDataDir, item, "Extensions");
			IEnumerable<string> enumerable;
			try
			{
				enumerable = (Directory.Exists(path) ? Directory.EnumerateDirectories(path).ToList() : new List<string>());
			}
			catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
			{
				continue;
			}
			foreach (string item2 in enumerable)
			{
				string fileName = Path.GetFileName(item2);
				if (!BrowserExtensionParser.IsExtensionId(fileName))
				{
					continue;
				}
				var (text, text2, text3) = ReadLatest(item2);
				if (text == null)
				{
					continue;
				}
				if (!dictionary.TryGetValue(fileName, out var value))
				{
					InstalledBrowserExtension installedBrowserExtension = new InstalledBrowserExtension
					{
						Browser = b,
						Id = fileName
					};
					value = installedBrowserExtension;
					dictionary[fileName] = installedBrowserExtension;
				}
				if (value.Name.Length == 0 && text2.Length > 0)
				{
					value.Name = text2;
				}
				if (CompareVersion(text, value.Version) > 0)
				{
					value.Version = text;
					if (text3.Length > 0)
					{
						value.IconPath = text3;
					}
				}
				if (value.IconPath.Length == 0)
				{
					value.IconPath = text3;
				}
				value.Profiles.Add(item);
			}
		}
		foreach (InstalledBrowserExtension value2 in dictionary.Values)
		{
			if (value2.Name.Length == 0)
			{
				value2.Name = value2.Id;
			}
		}
		return dictionary.Values.OrderBy((InstalledBrowserExtension x) => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
	}

	private static (string Ver, string Name, string Icon) ReadLatest(string idDir)
	{
		List<string> source;
		try
		{
			source = (from v in Directory.EnumerateDirectories(idDir).Select(Path.GetFileName)
				where v != "Temp"
				select v).ToList();
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
			return (Ver: null, Name: "", Icon: "");
		}
		foreach (string item in source.OrderByDescending((string v) => v, Comparer<string>.Create(CompareVersion)))
		{
			string text = Path.Combine(idDir, item);
			using JsonDocument jsonDocument = ReadJson(Path.Combine(text, "manifest.json"));
			if (jsonDocument == null || jsonDocument.RootElement.ValueKind != JsonValueKind.Object)
			{
				continue;
			}
			JsonElement rootElement = jsonDocument.RootElement;
			string text2 = Str(rootElement, "name");
			string text3 = Str(rootElement, "version");
			if (text2.StartsWith("__MSG_", StringComparison.Ordinal) && text2.EndsWith("__", StringComparison.Ordinal) && text2.Length > 8)
			{
				text2 = LocalizedMessage(text, Str(rootElement, "default_locale"), text2.Substring(6, text2.Length - 8));
			}
			return (Ver: (text3.Length > 0) ? text3 : VersionFromFolder(item), Name: text2, Icon: ManifestIcon(rootElement, text));
		}
		return (Ver: null, Name: "", Icon: "");
	}

	public static string ManifestIcon(JsonElement r, string dir)
	{
		List<string> cands = new List<string>();
		if (r.ValueKind != JsonValueKind.Object)
		{
			return "";
		}
		if (r.TryGetProperty("icons", out var value) && value.ValueKind == JsonValueKind.Object)
		{
			FromSizes(value);
		}
		string[] array = new string[3] { "action", "browser_action", "page_action" };
		foreach (string propertyName in array)
		{
			if (r.TryGetProperty(propertyName, out var value2) && value2.ValueKind == JsonValueKind.Object && value2.TryGetProperty("default_icon", out var value3))
			{
				if (value3.ValueKind == JsonValueKind.String)
				{
					cands.Add(value3.GetString() ?? "");
				}
				else if (value3.ValueKind == JsonValueKind.Object)
				{
					FromSizes(value3);
				}
			}
		}
		string text;
		try
		{
			text = Path.GetFullPath(dir).TrimEnd(new char[2] { '\\', '/' }) + Path.DirectorySeparatorChar;
		}
		catch (Exception)
		{
			return "";
		}
		foreach (string item in cands)
		{
			string text2 = (item ?? "").Trim().TrimStart(new char[2] { '/', '\\' });
			if (text2.Length == 0 || text2.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
			{
				continue;
			}
			try
			{
				string fullPath = Path.GetFullPath(Path.Combine(text, text2.Replace('/', Path.DirectorySeparatorChar)));
				if (fullPath.StartsWith(text, StringComparison.OrdinalIgnoreCase) && File.Exists(fullPath))
				{
					return fullPath;
				}
			}
			catch (Exception ex2) when ((ex2 is ArgumentException || ex2 is NotSupportedException || ex2 is IOException || ex2 is SecurityException) ? true : false)
			{
			}
		}
		return "";
		void FromSizes(JsonElement o)
		{
			List<(int, string)> list = new List<(int, string)>();
			foreach (JsonProperty item2 in o.EnumerateObject())
			{
				if (item2.Value.ValueKind == JsonValueKind.String && int.TryParse(item2.Name, out var result))
				{
					list.Add((result, item2.Value.GetString() ?? ""));
				}
			}
			cands.AddRange(list.Where(((int Size, string Path) s) => s.Size >= 48).OrderBy(((int Size, string Path) s) => s.Size).Concat(list.Where(((int Size, string Path) s) => s.Size < 48).OrderByDescending(((int Size, string Path) s) => s.Size))
				.Select(((int Size, string Path) s) => s.Path));
		}
	}

	private static string LocalizedMessage(string dir, string defLocale, string key)
	{
		foreach (string item in new string[3] { defLocale, "en", "en_US" }.Where((string l) => !string.IsNullOrEmpty(l) && l.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !l.Contains("..")).Distinct())
		{
			using JsonDocument jsonDocument = ReadJson(Path.Combine(dir, "_locales", item, "messages.json"));
			if (jsonDocument == null || jsonDocument.RootElement.ValueKind != JsonValueKind.Object)
			{
				continue;
			}
			foreach (JsonProperty item2 in jsonDocument.RootElement.EnumerateObject())
			{
				if (string.Equals(item2.Name, key, StringComparison.OrdinalIgnoreCase) && item2.Value.ValueKind == JsonValueKind.Object)
				{
					string text = Str(item2.Value, "message");
					if (text.Length > 0)
					{
						return text;
					}
				}
			}
		}
		return "";
	}

	private static string VersionFromFolder(string v)
	{
		int num = v.LastIndexOf('_');
		if (num <= 0)
		{
			return v;
		}
		return v.Substring(0, num);
	}

	public static int CompareVersion(string a, string b)
	{
		long[] array = Parse(a);
		long[] array2 = Parse(b);
		for (int i = 0; i < Math.Max(array.Length, array2.Length); i++)
		{
			long num = ((i < array.Length) ? array[i] : 0);
			long num2 = ((i < array2.Length) ? array2[i] : 0);
			if (num != num2)
			{
				return num.CompareTo(num2);
			}
		}
		return string.Compare(a ?? "", b ?? "", StringComparison.Ordinal);
		static long[] Parse(string s)
		{
			return (from p in VersionFromFolder(s ?? "").Split('.')
				select (!long.TryParse(p, out var result)) ? (-1) : result).ToArray();
		}
	}

	private static JsonDocument ReadJson(string path)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(path);
			if (!fileInfo.Exists || fileInfo.Length > 1048576)
			{
				return null;
			}
			using FileStream utf8Json = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			return JsonDocument.Parse(utf8Json, JsonOpt);
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException || ex is JsonException) ? true : false)
		{
			return null;
		}
	}

	private static string Str(JsonElement e, string name)
	{
		if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return "";
		}
		return (value.GetString() ?? "").Trim();
	}
}
