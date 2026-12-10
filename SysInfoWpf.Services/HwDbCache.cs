using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SysInfoWpf.Services;

public static class HwDbCache
{
	public const long MaxBytes = 8388608L;

	public const long MaxUnpackedBytes = 100663296L;

	private const string ConfidenceFile = "hwdb_confidence.txt";

	private static readonly object ConfLock = new object();

	private static Dictionary<string, string> _conf;

	public const int NegativeTtlDays = 7;

	private const string PanelVerFile = "panel_pv.txt";

	public const int FoundTtlDays = 36500;

	private const string PanelCacheFile = "panel_cache.json";

	private static readonly object PanelLock = new object();

	private static List<PanelCacheEntry> _panel;

	public static IReadOnlyList<string> Dirs => new string[2]
	{
		Path.Combine(AppPaths.Common, "hwdb"),
		Path.Combine(AppPaths.Local, "hwdb")
	};

	public static string OverrideDir { get; set; }

	public static string PanelSeenVersion
	{
		get
		{
			try
			{
				return (ReadState("panel_pv.txt") ?? "").Trim();
			}
			catch (Exception ex)
			{
				Diag.Silent("PanelCache.Pv", ex);
				return "";
			}
		}
		set
		{
			try
			{
				WriteState("panel_pv.txt", value ?? "");
			}
			catch (Exception ex)
			{
				Diag.Silent("PanelCache.PvSave", ex);
			}
		}
	}

	private static IEnumerable<string> SearchDirs()
	{
		if (!string.IsNullOrEmpty(OverrideDir))
		{
			yield return OverrideDir;
			yield break;
		}
		foreach (string dir in Dirs)
		{
			yield return dir;
		}
	}

	public static string Sha256Hex(byte[] data)
	{
		using SHA256 sHA = SHA256.Create();
		byte[] array = sHA.ComputeHash(data);
		StringBuilder stringBuilder = new StringBuilder(64);
		byte[] array2 = array;
		foreach (byte b in array2)
		{
			stringBuilder.Append(b.ToString("x2", CultureInfo.InvariantCulture));
		}
		return stringBuilder.ToString();
	}

	public static bool TryGetMeta(string name, out string sha, out int version, out string dir)
	{
		sha = null;
		version = 0;
		dir = null;
		foreach (string item in SearchDirs())
		{
			try
			{
				string path = Path.Combine(item, name + ".meta");
				if (!File.Exists(path) || !File.Exists(Path.Combine(item, name + ".tsv.gz")))
				{
					continue;
				}
				string[] array = File.ReadAllLines(path, Encoding.UTF8);
				if (array.Length < 1 || array[0].Trim().Length != 64)
				{
					continue;
				}
				sha = array[0].Trim().ToLowerInvariant();
				if (array.Length > 1)
				{
					int.TryParse(array[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out version);
				}
				dir = item;
				return true;
			}
			catch (IOException ex)
			{
				Diag.Silent("HwDbCache.Catch", ex);
			}
			catch (UnauthorizedAccessException ex2)
			{
				Diag.Silent("HwDbCache.Catch", ex2);
			}
		}
		return false;
	}

	public static byte[] TryReadVerified(string name, out int version)
	{
		version = 0;
		if (!TryGetMeta(name, out var sha, out var version2, out var dir))
		{
			return null;
		}
		try
		{
			string text = Path.Combine(dir, name + ".tsv.gz");
			FileInfo fileInfo = new FileInfo(text);
			if (!fileInfo.Exists || fileInfo.Length == 0L || fileInfo.Length > 8388608)
			{
				return null;
			}
			byte[] array = File.ReadAllBytes(text);
			if (!string.Equals(Sha256Hex(array), sha, StringComparison.Ordinal))
			{
				return null;
			}
			version = version2;
			return array;
		}
		catch (IOException)
		{
			return null;
		}
		catch (UnauthorizedAccessException)
		{
			return null;
		}
	}

	public static string ReadState(string file)
	{
		foreach (string item in SearchDirs())
		{
			try
			{
				string path = Path.Combine(item, file);
				if (File.Exists(path))
				{
					return File.ReadAllText(path, Encoding.UTF8);
				}
			}
			catch (IOException ex)
			{
				Diag.Silent("HwDbCache.Catch", ex);
			}
			catch (UnauthorizedAccessException ex2)
			{
				Diag.Silent("HwDbCache.Catch", ex2);
			}
		}
		return null;
	}

	public static bool WriteState(string file, string text)
	{
		foreach (string item in SearchDirs())
		{
			try
			{
				Directory.CreateDirectory(item);
				string text2 = Path.Combine(item, file);
				File.WriteAllText(text2 + ".tmp", text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				File.Move(text2 + ".tmp", text2, overwrite: true);
				return true;
			}
			catch (IOException ex)
			{
				Diag.Silent("HwDbCache.Catch", ex);
			}
			catch (UnauthorizedAccessException ex2)
			{
				Diag.Silent("HwDbCache.Catch", ex2);
			}
		}
		return false;
	}

	public static string DatasetConfidence(string name)
	{
		lock (ConfLock)
		{
			if (_conf == null)
			{
				_conf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				try
				{
					string text = ReadState("hwdb_confidence.txt");
					if (text != null)
					{
						string[] array = text.Split('\n');
						foreach (string text2 in array)
						{
							int num = text2.IndexOf('=');
							if (num > 0)
							{
								_conf[text2.Substring(0, num).Trim()] = NormConfidence(text2.Substring(num + 1));
							}
						}
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("HwDbCache.ConfRead", ex);
				}
			}
			string value;
			return _conf.TryGetValue(name ?? "", out value) ? value : "";
		}
	}

	public static bool IsEstimatedDataset(string name)
	{
		return DatasetConfidence(name) == "estimated";
	}

	public static void SetDatasetConfidence(IEnumerable<KeyValuePair<string, string>> items)
	{
		if (items == null)
		{
			return;
		}
		string text2;
		lock (ConfLock)
		{
			DatasetConfidence("");
			bool flag = false;
			foreach (KeyValuePair<string, string> item in items)
			{
				string text = NormConfidence(item.Value);
				if (!string.IsNullOrEmpty(item.Key) && text.Length != 0 && (!_conf.TryGetValue(item.Key, out var value) || value != text))
				{
					_conf[item.Key] = text;
					flag = true;
				}
			}
			if (!flag)
			{
				return;
			}
			StringBuilder stringBuilder = new StringBuilder();
			foreach (KeyValuePair<string, string> item2 in _conf)
			{
				stringBuilder.Append(item2.Key).Append('=').Append(item2.Value)
					.Append('\n');
			}
			text2 = stringBuilder.ToString();
		}
		WriteState("hwdb_confidence.txt", text2);
	}

	private static string NormConfidence(string c)
	{
		c = (c ?? "").Trim().ToLowerInvariant();
		switch (c)
		{
		default:
			return "";
		case "official":
		case "mixed":
		case "estimated":
			return c;
		}
	}

	public static string Write(string name, byte[] data, string sha, int version)
	{
		foreach (string item in SearchDirs())
		{
			try
			{
				Directory.CreateDirectory(item);
				string text = Path.Combine(item, name + ".tsv.gz");
				string text2 = Path.Combine(item, name + ".meta");
				File.WriteAllBytes(text + ".tmp", data);
				File.WriteAllText(text2 + ".tmp", sha + "\n" + version.ToString(CultureInfo.InvariantCulture) + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				File.Move(text + ".tmp", text, overwrite: true);
				File.Move(text2 + ".tmp", text2, overwrite: true);
				return item;
			}
			catch (IOException ex)
			{
				Diag.Silent("HwDbCache.Catch", ex);
			}
			catch (UnauthorizedAccessException ex2)
			{
				Diag.Silent("HwDbCache.Catch", ex2);
			}
		}
		return null;
	}

	public static (string[] Cols, List<string[]> Rows) ParseTsvGz(byte[] gz)
	{
		if (gz == null || gz.Length < 2 || gz[0] != 31 || gz[1] != 139)
		{
			throw new InvalidDataException("Không phải tệp gzip");
		}
		List<string[]> list = new List<string[]>();
		MemoryStream memoryStream = new MemoryStream();
		using (MemoryStream stream = new MemoryStream(gz))
		{
			using GZipStream gZipStream = new GZipStream(stream, CompressionMode.Decompress);
			byte[] array = new byte[81920];
			int num;
			while ((num = gZipStream.Read(array, 0, array.Length)) > 0)
			{
				if (memoryStream.Length + num > 100663296)
				{
					throw new InvalidDataException("Tệp giải nén quá lớn");
				}
				memoryStream.Write(array, 0, num);
			}
		}
		memoryStream.Position = 0L;
		using StreamReader streamReader = new StreamReader(memoryStream, Encoding.UTF8);
		string? text = streamReader.ReadLine();
		if (string.IsNullOrEmpty(text))
		{
			throw new InvalidDataException("Thiếu dòng tiêu đề");
		}
		string[] item = text.TrimStart('\ufeff').Split('\t');
		string text2;
		while ((text2 = streamReader.ReadLine()) != null)
		{
			if (text2.Length != 0)
			{
				list.Add(text2.Split('\t'));
			}
		}
		return (Cols: item, Rows: list);
	}

	public static string PanelFingerprint(byte[] edid, string compositeId)
	{
		return Sha256Hex((edid != null && edid.Length >= 128) ? edid : Encoding.UTF8.GetBytes("NOEDID|" + compositeId));
	}

	public static PanelCacheEntry PanelGet(string fingerprint, string compositeId, DateTime nowUtc)
	{
		lock (PanelLock)
		{
			PanelCacheEntry panelCacheEntry = PanelAll().FirstOrDefault((PanelCacheEntry x) => Same(x, fingerprint, compositeId));
			if (panelCacheEntry == null || nowUtc >= panelCacheEntry.ExpiresUtc)
			{
				return null;
			}
			return panelCacheEntry;
		}
	}

	public static PanelCacheEntry PanelGetAny(string fingerprint, string compositeId)
	{
		lock (PanelLock)
		{
			return PanelAll().FirstOrDefault((PanelCacheEntry x) => Same(x, fingerprint, compositeId));
		}
	}

	public static bool PanelNeedsFetch(string fingerprint, string compositeId, DateTime nowUtc, bool forceRefresh)
	{
		if (!forceRefresh)
		{
			return PanelGet(fingerprint, compositeId, nowUtc) == null;
		}
		return true;
	}

	public static void PanelPutFound(PanelCacheEntry e, DateTime nowUtc)
	{
		e.Found = true;
		e.FetchedUtc = nowUtc;
		e.ExpiresUtc = nowUtc.AddDays(36500.0);
		PanelPut(e);
	}

	public static List<PanelCacheEntry> PanelFoundEntries()
	{
		lock (PanelLock)
		{
			return (from x in PanelAll()
				where x.Found
				select x.MemberwiseCloneEntry()).ToList();
		}
	}

	public static void PanelPutUnknown(string fingerprint, string compositeId, DateTime nowUtc, int days = 7, string fieldsJson = "", string hint = "")
	{
		PanelPut(new PanelCacheEntry
		{
			Fingerprint = (fingerprint ?? ""),
			CompositeId = (compositeId ?? ""),
			Found = false,
			FetchedUtc = nowUtc,
			ExpiresUtc = nowUtc.AddDays(Math.Max(1, Math.Min(30, days))),
			FieldsJson = (fieldsJson ?? ""),
			Hint = (hint ?? ""),
			CheckedUtc = nowUtc
		});
	}

	public static List<PanelCacheEntry> PanelUnknownEntries()
	{
		lock (PanelLock)
		{
			return (from x in PanelAll()
				where !x.Found
				select x.MemberwiseCloneEntry()).ToList();
		}
	}

	public static void PanelMarkChecked(IEnumerable<string> compositeIds, DateTime nowUtc)
	{
		HashSet<string> hashSet = new HashSet<string>(compositeIds ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
		if (hashSet.Count == 0)
		{
			return;
		}
		lock (PanelLock)
		{
			bool flag = false;
			foreach (PanelCacheEntry item in PanelAll())
			{
				if (!item.Found && hashSet.Contains(item.CompositeId))
				{
					item.CheckedUtc = nowUtc;
					flag = true;
				}
			}
			if (flag)
			{
				SavePanel();
			}
		}
	}

	public static int PanelResolveUnknown(string compositeId, PanelCacheEntry spec, DateTime nowUtc)
	{
		if (spec == null || !spec.Found || string.IsNullOrEmpty(compositeId))
		{
			return 0;
		}
		List<PanelCacheEntry> list;
		lock (PanelLock)
		{
			list = (from x in PanelAll()
				where !x.Found && string.Equals(x.CompositeId, compositeId, StringComparison.Ordinal)
				select x).ToList();
		}
		foreach (PanelCacheEntry item in list)
		{
			PanelCacheEntry panelCacheEntry = spec.MemberwiseCloneEntry();
			panelCacheEntry.Fingerprint = item.Fingerprint;
			panelCacheEntry.CompositeId = item.CompositeId;
			panelCacheEntry.FieldsJson = item.FieldsJson;
			panelCacheEntry.Hint = item.Hint;
			PanelPutFound(panelCacheEntry, nowUtc);
		}
		return list.Count;
	}

	public static void PanelTouch(string fingerprint, string compositeId, DateTime nowUtc)
	{
		lock (PanelLock)
		{
			PanelCacheEntry panelCacheEntry = PanelAll().FirstOrDefault((PanelCacheEntry x) => Same(x, fingerprint, compositeId));
			if (panelCacheEntry != null)
			{
				panelCacheEntry.FetchedUtc = nowUtc;
				panelCacheEntry.ExpiresUtc = nowUtc.AddDays(panelCacheEntry.Found ? 36500 : 7);
				SavePanel();
			}
		}
	}

	public static bool PanelSyncHardware(IEnumerable<string> currentFingerprints)
	{
		HashSet<string> cur = new HashSet<string>((currentFingerprints ?? Enumerable.Empty<string>()).Where((string x) => !string.IsNullOrEmpty(x)), StringComparer.OrdinalIgnoreCase);
		if (cur.Count == 0)
		{
			return false;
		}
		lock (PanelLock)
		{
			List<PanelCacheEntry> all = PanelAll();
			bool result = cur.Any((string fp) => !all.Any((PanelCacheEntry x) => string.Equals(x.Fingerprint, fp, StringComparison.OrdinalIgnoreCase)));
			int count = all.Count;
			all.RemoveAll((PanelCacheEntry x) => !cur.Contains(x.Fingerprint));
			if (all.Count != count)
			{
				SavePanel();
			}
			return result;
		}
	}

	public static void PanelForgetMemory()
	{
		lock (PanelLock)
		{
			_panel = null;
		}
	}

	private static void PanelPut(PanelCacheEntry e)
	{
		lock (PanelLock)
		{
			List<PanelCacheEntry> list = PanelAll();
			list.RemoveAll((PanelCacheEntry x) => Same(x, e.Fingerprint, e.CompositeId));
			list.Add(e);
			if (list.Count > 32)
			{
				list.RemoveRange(0, list.Count - 32);
			}
			SavePanel();
		}
	}

	private static bool Same(PanelCacheEntry x, string fp, string id)
	{
		if (string.Equals(x.Fingerprint, fp ?? "", StringComparison.OrdinalIgnoreCase))
		{
			return string.Equals(x.CompositeId, id ?? "", StringComparison.Ordinal);
		}
		return false;
	}

	private static List<PanelCacheEntry> PanelAll()
	{
		if (_panel != null)
		{
			return _panel;
		}
		List<PanelCacheEntry> list = new List<PanelCacheEntry>();
		try
		{
			string text = ReadState("panel_cache.json");
			if (!string.IsNullOrEmpty(text))
			{
				list = JsonSerializer.Deserialize<List<PanelCacheEntry>>(text) ?? new List<PanelCacheEntry>();
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("PanelCache.Load", ex);
			list = new List<PanelCacheEntry>();
		}
		list.RemoveAll((PanelCacheEntry x) => x == null || string.IsNullOrEmpty(x.Fingerprint) || string.IsNullOrEmpty(x.CompositeId));
		_panel = list;
		return list;
	}

	private static void SavePanel()
	{
		try
		{
			WriteState("panel_cache.json", JsonSerializer.Serialize(_panel ?? new List<PanelCacheEntry>()));
		}
		catch (Exception ex)
		{
			Diag.Silent("PanelCache.Save", ex);
		}
	}

	public static PanelCacheEntry ParsePanelResponse(string json, string fp, string id, string etag, out int retryDays)
	{
		retryDays = 7;
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json ?? "");
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.ValueKind != JsonValueKind.Object || !rootElement.TryGetProperty("ok", out var value) || value.ValueKind != JsonValueKind.True)
			{
				return null;
			}
			bool flag = rootElement.TryGetProperty("found", out var value2) && value2.ValueKind == JsonValueKind.True;
			if (rootElement.TryGetProperty("retry_days", out var value3) && value3.ValueKind == JsonValueKind.Number && value3.TryGetInt32(out var value4))
			{
				retryDays = Math.Max(1, Math.Min(30, value4));
			}
			PanelCacheEntry panelCacheEntry = new PanelCacheEntry
			{
				Fingerprint = (fp ?? ""),
				CompositeId = (id ?? ""),
				Found = flag,
				Etag = (etag ?? "")
			};
			if (!flag)
			{
				return panelCacheEntry;
			}
			if (!rootElement.TryGetProperty("spec", out var value5) || value5.ValueKind != JsonValueKind.Object)
			{
				return null;
			}
			FillSpec(panelCacheEntry, value5);
			if (panelCacheEntry.Etag.Length == 0 && rootElement.TryGetProperty("etag", out var value6) && value6.ValueKind == JsonValueKind.String)
			{
				panelCacheEntry.Etag = value6.GetString() ?? "";
			}
			return panelCacheEntry;
		}
		catch (JsonException)
		{
			return null;
		}
	}

	public static List<KeyValuePair<string, PanelCacheEntry>> ParsePanelCheckResponse(string json, out string panelVersion)
	{
		panelVersion = "";
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json ?? "");
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.ValueKind != JsonValueKind.Object || !rootElement.TryGetProperty("ok", out var value) || value.ValueKind != JsonValueKind.True)
			{
				return null;
			}
			if (rootElement.TryGetProperty("pv", out var value2) && value2.ValueKind == JsonValueKind.String)
			{
				panelVersion = value2.GetString() ?? "";
			}
			List<KeyValuePair<string, PanelCacheEntry>> list = new List<KeyValuePair<string, PanelCacheEntry>>();
			if (!rootElement.TryGetProperty("found", out var value3) || value3.ValueKind != JsonValueKind.Array)
			{
				return list;
			}
			foreach (JsonElement item in value3.EnumerateArray())
			{
				if (item.ValueKind != JsonValueKind.Object)
				{
					continue;
				}
				string text = Str(item, "id", 400);
				if (text.Length != 0 && item.TryGetProperty("spec", out var value4) && value4.ValueKind == JsonValueKind.Object)
				{
					PanelCacheEntry panelCacheEntry = new PanelCacheEntry
					{
						CompositeId = text,
						Found = true
					};
					FillSpec(panelCacheEntry, value4);
					if (panelCacheEntry.Found)
					{
						list.Add(new KeyValuePair<string, PanelCacheEntry>(text, panelCacheEntry));
					}
				}
			}
			return list;
		}
		catch (JsonException)
		{
			return null;
		}
	}

	private static void FillSpec(PanelCacheEntry e, JsonElement s)
	{
		e.Nits = Int(s, "nits", 50, 10000);
		e.RefreshHz = Int(s, "refresh_hz", 24, 1000);
		e.PanelType = Str(s, "panel_type", 50);
		e.Contrast = Str(s, "contrast", 50);
		e.Gamut = Str(s, "gamut", 100);
		e.SourceUrl = Str(s, "source_url", 500);
		e.Note = Str(s, "note", 255);
		e.Verified = IsVerifiedSpec(s);
		if (!e.Nits.HasValue && !e.RefreshHz.HasValue && e.PanelType.Length == 0 && e.Contrast.Length == 0 && e.Gamut.Length == 0)
		{
			e.Found = false;
		}
	}

	public static bool IsVerifiedSpec(JsonElement s)
	{
		if (s.ValueKind != JsonValueKind.Object)
		{
			return false;
		}
		if (!s.TryGetProperty("verified", out var value) || value.ValueKind != JsonValueKind.True)
		{
			return false;
		}
		string text = Str(s, "source", 40).ToLowerInvariant();
		string text2 = Str(s, "confidence", 40).ToLowerInvariant();
		if (text.Length > 0 && text != "datasheet_verified")
		{
			return false;
		}
		if (text2.Length > 0 && text2 != "verified")
		{
			return false;
		}
		return true;
	}

	private static int? Int(JsonElement o, string n, int min, int max)
	{
		if (!o.TryGetProperty(n, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var value2) || value2 < min || value2 > max)
		{
			return null;
		}
		return value2;
	}

	private static string Str(JsonElement o, string n, int max)
	{
		string text = ((o.TryGetProperty(n, out var value) && value.ValueKind == JsonValueKind.String) ? (value.GetString() ?? "").Trim() : "");
		if (text.Length <= max)
		{
			return text;
		}
		return text.Substring(0, max);
	}

	public static string PanelRetryText(PanelCacheEntry e)
	{
		if (e != null)
		{
			return e.ExpiresUtc.ToLocalTime().ToString("dd/MM", CultureInfo.InvariantCulture);
		}
		return "";
	}
}
