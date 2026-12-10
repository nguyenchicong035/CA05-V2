using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SysInfoWpf.Services.Profiles;

namespace SysInfoWpf.Services.Prefs;

public static class ProfileSync
{
	public enum Status
	{
		Local,
		Synced,
		Pending
	}

	public const string Family = "profiles.";

	public const int MaxProfiles = 20;

	private const int MaxSlug = 55;

	private static readonly Regex Reserved = new Regex("^(con|prn|aux|nul|com[0-9]|lpt[0-9])$", RegexOptions.CultureInvariant);

	public const string StateKey = "newpc.profile_sync_state";

	public static string KeyFor(string name)
	{
		return "profiles." + Slug(name, forceHash: false);
	}

	private static string Slug(string name, bool forceHash)
	{
		string text = (name ?? "").Normalize(NormalizationForm.FormC).Trim().ToLowerInvariant();
		StringBuilder stringBuilder = new StringBuilder();
		string text2 = text.Normalize(NormalizationForm.FormD);
		bool flag;
		foreach (char c in text2)
		{
			if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
			{
				continue;
			}
			char c2 = ((c == 'đ') ? 'd' : c);
			switch (c2)
			{
			case '0':
			case '1':
			case '2':
			case '3':
			case '4':
			case '5':
			case '6':
			case '7':
			case '8':
			case '9':
			case 'a':
			case 'b':
			case 'c':
			case 'd':
			case 'e':
			case 'f':
			case 'g':
			case 'h':
			case 'i':
			case 'j':
			case 'k':
			case 'l':
			case 'm':
			case 'n':
			case 'o':
			case 'p':
			case 'q':
			case 'r':
			case 's':
			case 't':
			case 'u':
			case 'v':
			case 'w':
			case 'x':
			case 'y':
			case 'z':
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				stringBuilder.Append(c2);
			}
			else if (stringBuilder.Length > 0)
			{
				if (stringBuilder[stringBuilder.Length - 1] != '_')
				{
					stringBuilder.Append('_');
				}
			}
		}
		string text3 = stringBuilder.ToString().Trim('_');
		flag = text3.Length == 0;
		if (!flag)
		{
			char c3 = text3[0];
			bool flag2 = ((c3 < 'a' || c3 > 'z') ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			text3 = ((text3.Length == 0) ? "p" : ("p_" + text3));
		}
		if (!forceHash && text3 == text && text3.Length <= 55)
		{
			return text3;
		}
		string text4 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).Substring(0, 10).ToLowerInvariant();
		if (text3.Length > 44)
		{
			text3 = text3.Substring(0, 44).TrimEnd('_');
		}
		return text3 + "_" + text4;
	}

	public static string FileNameFor(string name)
	{
		string text = Slug(name, forceHash: false);
		return (Reserved.IsMatch(text) ? Slug(name, forceHash: true) : text) + ".json";
	}

	public static int MigrateFileNames(string dir)
	{
		int num = 0;
		if (!Directory.Exists(dir))
		{
			return 0;
		}
		string[] files = Directory.GetFiles(dir, "*.json");
		foreach (string text in files)
		{
			try
			{
				if (new FileInfo(text).Length > 2097152)
				{
					continue;
				}
				Profile profile = ProfileFormat.Parse(File.ReadAllText(text)).Profile;
				if (profile != null)
				{
					string fileName = Path.GetFileName(text);
					string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(FileNameFor(profile.Name));
					if (!fileName.StartsWith(fileNameWithoutExtension, StringComparison.OrdinalIgnoreCase) || !fileName.All((char c) => c < '\u0080'))
					{
						File.Move(text, FreePath(dir, profile.Name));
						num++;
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("ProfileSync.migrate", ex);
			}
		}
		return num;
	}

	public static Status StatusOf(UserPrefs prefs, string name)
	{
		string key = KeyFor(name);
		PrefsDoc prefsDoc = prefs.Snapshot();
		if (prefsDoc.Account.Length == 0 || !prefs.Get("sync.enabled", fallback: true) || Str(LoadState(prefs), key, "local") != null)
		{
			return Status.Local;
		}
		if (!prefsDoc.Items.TryGetValue(key, out var value) || value.V == null || value.Blocked)
		{
			return Status.Local;
		}
		if (!value.Dirty && value.Rev != 0L)
		{
			return Status.Synced;
		}
		return Status.Pending;
	}

	private static JsonObject Node(Profile p)
	{
		JsonObject jsonObject = JsonNode.Parse(ProfileFormat.Serialize(p)).AsObject();
		jsonObject.Remove("creator");
		return jsonObject;
	}

	private static string Hash(Profile p)
	{
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Node(p).ToJsonString()))).Substring(0, 16);
	}

	private static Profile Normalized(Profile p)
	{
		return ProfileFormat.Parse(ProfileFormat.Serialize(p)).Profile ?? p;
	}

	private static JsonObject LoadState(UserPrefs prefs)
	{
		return prefs.Get<JsonObject>("newpc.profile_sync_state") ?? new JsonObject();
	}

	private static void SaveState(UserPrefs prefs, JsonObject st)
	{
		if (!prefs.Set("newpc.profile_sync_state", (st.Count == 0) ? null : st))
		{
			Diag.Silent("ProfileSync.state");
		}
	}

	private static string Str(JsonObject st, string key, string field)
	{
		if (!(st[key] is JsonObject jsonObject) || !(jsonObject[field] is JsonValue jsonValue) || !jsonValue.TryGetValue<string>(out string value))
		{
			return null;
		}
		return value;
	}

	public static (string Vi, string En)? LocalOnly(UserPrefs prefs, string name)
	{
		return Str(LoadState(prefs), KeyFor(name), "local") switch
		{
			null => ((string Vi, string En)?)null, 
			"cap" => ($"tài khoản đã đủ {20} hồ sơ", $"the account already has {20} profiles"), 
			"size" => ($"vượt trần {32} KB", $"over the {32} KB limit"), 
			_ => ("có đường dẫn hoặc dữ liệu không hợp lệ", "contains a path or invalid data"), 
		};
	}

	public static (string Vi, string En)? Publish(UserPrefs prefs, Profile p)
	{
		JsonObject st = LoadState(prefs);
		(string Vi, string En)? result = Publish(prefs, p, st);
		SaveState(prefs, st);
		return result;
	}

	private static (string Vi, string En)? Publish(UserPrefs prefs, Profile p, JsonObject st)
	{
		p = Normalized(p);
		string key = KeyFor(p.Name);
		string name = p.Name;
		JsonObject jsonObject = Node(p);
		int num = Enumerable.Count(prefs.Snapshot().Items, (KeyValuePair<string, PrefItem> kv) => kv.Key.StartsWith("profiles.", StringComparison.Ordinal) && kv.Key != key && kv.Value.V != null);
		int byteCount = Encoding.UTF8.GetByteCount(jsonObject.ToJsonString());
		string text;
		if (num >= 20)
		{
			text = "cap";
		}
		else if (byteCount > 32768)
		{
			text = "size";
		}
		else
		{
			text = ((!prefs.Set(key, jsonObject)) ? "path" : null);
		}
		if (text == null)
		{
			st[key] = new JsonObject { ["h"] = Hash(p) };
			return null;
		}
		st[key] = new JsonObject { ["local"] = text };
		(string, string) value;
		if (text == "cap")
		{
			value = ($"Hồ sơ \"{name}\" chỉ lưu trên máy này: tài khoản đã có đủ {20} hồ sơ. Xoá bớt hồ sơ cũ rồi lưu lại.", $"Profile \"{name}\" is saved on this PC only: the account already has {20} profiles. Delete an old profile, then save again.");
		}
		else
		{
			value = ((!(text == "size")) ? ("Hồ sơ \"" + name + "\" chỉ lưu trên máy này: có đường dẫn hoặc dữ liệu không hợp lệ.", "Profile \"" + name + "\" is saved on this PC only: it contains a path or invalid data.") : ($"Hồ sơ \"{name}\" chỉ lưu trên máy này: nặng {(byteCount + 1023) / 1024} KB, vượt trần {32} KB.", $"Profile \"{name}\" is saved on this PC only: it is {(byteCount + 1023) / 1024} KB, over the {32} KB limit."));
		}
		return value;
	}

	public static void Unpublish(UserPrefs prefs, string name)
	{
		string text = KeyFor(name);
		prefs.Reset(text);
		JsonObject jsonObject = LoadState(prefs);
		if (jsonObject.Remove(text))
		{
			SaveState(prefs, jsonObject);
		}
	}

	public static List<(string Vi, string En)> Reconcile(UserPrefs prefs, string dir, Action<string> delete)
	{
		List<(string, string)> list = new List<(string, string)>();
		JsonObject jsonObject = LoadState(prefs);
		Dictionary<string, (string, Profile)> dictionary = new Dictionary<string, (string, Profile)>(StringComparer.Ordinal);
		if (Directory.Exists(dir))
		{
			foreach (string item in Directory.GetFiles(dir, "*.json").OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase))
			{
				try
				{
					if (new FileInfo(item).Length <= 2097152)
					{
						Profile profile = ProfileFormat.Parse(File.ReadAllText(item)).Profile;
						if (profile != null)
						{
							dictionary.TryAdd(KeyFor(profile.Name), (item, profile));
						}
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("ProfileSync.read", ex);
				}
			}
		}
		Dictionary<string, Profile> dictionary2 = dictionary.ToDictionary((KeyValuePair<string, (string Path, Profile P)> kv) => kv.Key, (KeyValuePair<string, (string Path, Profile P)> kv) => kv.Value.P, StringComparer.Ordinal);
		HashSet<string> present = new HashSet<string>(dictionary.Keys, StringComparer.Ordinal);
		foreach (KeyValuePair<string, PrefItem> item2 in prefs.Snapshot().Items.Where((KeyValuePair<string, PrefItem> kv) => kv.Key.StartsWith("profiles.", StringComparison.Ordinal)))
		{
			bool flag = dictionary.TryGetValue(item2.Key, out var value);
			if (flag && Str(jsonObject, item2.Key, "local") != null)
			{
				continue;
			}
			try
			{
				if (item2.Value.V == null)
				{
					if (flag && Str(jsonObject, item2.Key, "h") == Hash(value.Item2))
					{
						delete(value.Item1);
						dictionary2.Remove(item2.Key);
						present.Remove(item2.Key);
					}
					continue;
				}
				dictionary2.Remove(item2.Key);
				Profile profile2 = ProfileFormat.Parse(item2.Value.V.ToJsonString()).Profile;
				if (profile2 == null)
				{
					continue;
				}
				string text = Hash(profile2);
				if (!flag || Hash(value.Item2) != text)
				{
					string path;
					if (flag)
					{
						(path, _) = value;
					}
					else
					{
						path = FreePath(dir, profile2.Name);
					}
					Write(profile2, path);
				}
				jsonObject[item2.Key] = new JsonObject { ["h"] = text };
				present.Add(item2.Key);
			}
			catch (Exception ex2)
			{
				Diag.Silent("ProfileSync.apply " + item2.Key, ex2);
			}
		}
		foreach (Profile value2 in dictionary2.Values)
		{
			try
			{
				(string, string)? tuple2 = Publish(prefs, value2, jsonObject);
				if (tuple2.HasValue)
				{
					(string, string) valueOrDefault = tuple2.GetValueOrDefault();
					list.Add(valueOrDefault);
				}
			}
			catch (Exception ex3)
			{
				Diag.Silent("ProfileSync.publish", ex3);
			}
		}
		foreach (string item3 in (from x in jsonObject
			select x.Key into k
			where !present.Contains(k)
			select k).ToList())
		{
			jsonObject.Remove(item3);
		}
		SaveState(prefs, jsonObject);
		return list;
	}

	private static string FreePath(string dir, string name)
	{
		string text = FileNameFor(name);
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(text);
		string text2 = Path.Combine(dir, text);
		int num = 2;
		while (File.Exists(text2))
		{
			text2 = Path.Combine(dir, $"{fileNameWithoutExtension} ({num}).json");
			num++;
		}
		return text2;
	}

	private static void Write(Profile p, string path)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		string text = path + ".tmp";
		File.WriteAllText(text, ProfileFormat.Serialize(p));
		File.Move(text, path, overwrite: true);
	}
}
