using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.SoftwareCenter.Trust;

public static class CatalogReview
{
	public sealed class Input
	{
		public string ProposalsJson = "";

		public string AvailabilityJson;

		public string CatalogEnvelope = "";

		public string RemovedPendingJson;

		public long Now;

		public HashSet<string> VerifiedSha256 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		public HashSet<string> Remove = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		public HashSet<string> Restore = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
	}

	public sealed class Output
	{
		public string Error = "";

		public long CatalogRevision;

		public long BaseRevision;

		public Dictionary<string, List<string>> Diff = Groups.ToDictionary((string g) => g, (string _) => new List<string>());

		public List<string> NeedsReprobe = new List<string>();

		public List<string> Warnings = new List<string>();

		public int Transient;

		public int Healthy;

		public string RemovedPendingJson = "";

		public string DraftSourceJson = "";

		public int DraftChanges;
	}

	private sealed class Item
	{
		public string Key = "";

		public string Kind = "";

		public string WingetId = "";

		public string Slug = "";

		public string Version = "";

		public string ShaOld = "";

		public string UrlNew = "";

		public string ShaNew = "";

		public string Note = "";

		public List<string> Evidence = new List<string>();
	}

	public static readonly string GSameFile = L("Đổi URL cùng file", "Same-file URL change");

	public static readonly string GNewArtifact = L("Đổi hash/bản", "Hash / version change");

	public static readonly string GHidden = L("Tạm ẩn chờ duyệt", "Temporarily hidden, pending review");

	public static readonly string GRemove = L("Xóa khỏi catalog", "Remove from catalog");

	public static readonly string GRestore = L("Khôi phục", "Restore");

	public static readonly string[] Groups = new string[5] { GSameFile, GNewArtifact, GHidden, GRemove, GRestore };

	public static readonly string[] Kinds = new string[7] { "same_artifact", "new_artifact", "needs_review", "retire_candidate", "healthy", "transient", "suspect" };

	public const int MaxItems = 20000;

	private static readonly Regex HexRe = new Regex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant);

	private static readonly Regex QueryRe = new Regex("(https?://[^\\s?#]+)[?#]\\S*", RegexOptions.CultureInvariant);

	private static string L(string vi, string en)
	{
		return vi;
	}

	public static string KeyOf(string wingetId, string slug, string version)
	{
		return (((wingetId ?? "").Length > 0) ? ("w:" + wingetId) : ("s:" + slug)).ToLowerInvariant() + "|" + version;
	}

	public static string Clean(string s, int max = 300)
	{
		s = QueryRe.Replace(s ?? "", "$1?[query removed]");
		s = new string(s.Where((char c) => c >= ' ' && c != '\u007f').ToArray()).Trim();
		if (s.Length > max)
		{
			return s.Substring(0, max) + "…";
		}
		return s;
	}

	public static Output Run(Input inp)
	{
		Output output = new Output();
		string now = DateTimeOffset.FromUnixTimeSeconds(Math.Max(0L, inp.Now)).ToString("u", CultureInfo.InvariantCulture);
		long item = CatalogPublishLogic.CatalogIdentity(inp.CatalogEnvelope).Revision;
		JsonObject jsonObject;
		try
		{
			string text = CatalogPublishLogic.UnwrapEnvelope(inp.CatalogEnvelope);
			jsonObject = JsonNode.Parse(Convert.FromBase64String(text.Substring(0, text.LastIndexOf('.')))) as JsonObject;
		}
		catch (Exception ex) when (ex is FormatException || ex is JsonException || ex is ArgumentException)
		{
			jsonObject = null;
		}
		JsonObject jsonObject2 = (jsonObject?["catalog"] as JsonObject) ?? jsonObject;
		if (item <= 0 || !(jsonObject2?["packages"] is JsonArray jsonArray) || !(jsonObject2["categories"] is JsonArray))
		{
			output.Error = "catalog unreadable";
			return output;
		}
		output.CatalogRevision = item;
		List<Item> list = new List<Item>();
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(inp.ProposalsJson ?? "", new JsonDocumentOptions
			{
				MaxDepth = 16
			});
			JsonElement rootElement = jsonDocument.RootElement;
			output.BaseRevision = SignedBlob.Num(rootElement, "baseRevision");
			if (!rootElement.TryGetProperty("items", out var value) || value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > 20000)
			{
				output.Error = "proposals: items[] missing / too many";
				return output;
			}
			foreach (JsonElement item4 in value.EnumerateArray())
			{
				if (item4.ValueKind != JsonValueKind.Object)
				{
					continue;
				}
				Item item2 = new Item
				{
					Key = Clean(SignedBlob.Str(item4, "key"), 200),
					Kind = SignedBlob.Str(item4, "kind"),
					WingetId = Clean(SignedBlob.Str(item4, "winget_id"), 128),
					Slug = Clean(SignedBlob.Str(item4, "slug"), 64),
					Version = Clean(SignedBlob.Str(item4, "version"), 64),
					ShaOld = SignedBlob.Str(item4, "sha256_old").ToLowerInvariant(),
					UrlNew = SignedBlob.Str(item4, "url_new"),
					ShaNew = SignedBlob.Str(item4, "sha256_new").ToLowerInvariant(),
					Note = Clean(SignedBlob.Str(item4, "note"))
				};
				if (item4.TryGetProperty("evidence", out var value2) && value2.ValueKind == JsonValueKind.Array)
				{
					item2.Evidence = (from v in value2.EnumerateArray()
						where v.ValueKind == JsonValueKind.String
						select Clean(v.GetString()) into v
						where v.Length > 0
						select v).Take(20).ToList();
				}
				if (!Kinds.Contains(item2.Kind) || (item2.WingetId.Length == 0 && item2.Slug.Length == 0) || item2.Version.Length == 0)
				{
					output.Warnings.Add(L("bỏ mục đề xuất sai định dạng: " + Clean(item2.Key + " " + item2.Kind, 120), "dropped malformed proposal item: " + Clean(item2.Key + " " + item2.Kind, 120)));
					continue;
				}
				if ((item2.ShaOld.Length > 0 && !HexRe.IsMatch(item2.ShaOld)) || (item2.ShaNew.Length > 0 && !HexRe.IsMatch(item2.ShaNew)))
				{
					output.Warnings.Add(L("bỏ mục sha256 sai định dạng: " + item2.Key, "dropped item with malformed sha256: " + item2.Key));
					continue;
				}
				if (item2.UrlNew.Length > 0 && (!SoftwareCatalogParser.IsHttps(item2.UrlNew) || item2.UrlNew.IndexOfAny(new char[2] { '?', '#' }) >= 0 || item2.UrlNew.Length > 2048))
				{
					output.Warnings.Add(L("bỏ url_new không phải https cố định (có query / fragment): " + item2.Key, "dropped url_new that is not a fixed https URL (query / fragment): " + item2.Key));
					item2.UrlNew = "";
				}
				if (item2.Key.Length == 0)
				{
					item2.Key = KeyOf(item2.WingetId, item2.Slug, item2.Version);
				}
				list.Add(item2);
			}
		}
		catch (JsonException ex2)
		{
			output.Error = "proposals json: " + ex2.Message;
			return output;
		}
		bool flag = output.BaseRevision != item;
		if (flag)
		{
			output.Warnings.Add(L($"proposals dựng trên revision {output.BaseRevision}, catalog hiện tại {item}: so lại từng biến thể theo sha256_old, lệch => cần dò lại", $"proposals built on revision {output.BaseRevision}, current catalog {item}: each variant re-checked by sha256_old, mismatch => re-probe"));
		}
		Dictionary<string, JsonObject> dictionary = LoadRecords(inp.RemovedPendingJson, output.Warnings);
		foreach (Item item5 in list)
		{
			if (item5.Kind == "transient")
			{
				output.Transient++;
				continue;
			}
			var (pkg, jsonObject3) = Find(jsonArray, item5, flag);
			if (jsonObject3 == null && item5.Kind != "healthy")
			{
				output.NeedsReprobe.Add(flag ? L($"{item5.Key} ({item5.Kind}): không khớp biến thể ở revision {item} (sha256_old) — yêu cầu bot dò lại", $"{item5.Key} ({item5.Kind}): no matching variant at revision {item} (sha256_old) — ask the bot to re-probe") : L(item5.Key + " (" + item5.Kind + "): không có biến thể trong catalog — yêu cầu bot dò lại", item5.Key + " (" + item5.Kind + "): variant not in the catalog — ask the bot to re-probe"));
				continue;
			}
			string text2 = ((jsonObject3 != null) ? SignedBlob.Str(ToEl(jsonObject3), "sha256").ToLowerInvariant() : "");
			switch (item5.Kind)
			{
			case "same_artifact":
				if (item5.UrlNew.Length > 0 && item5.ShaNew.Length > 0 && item5.ShaNew == text2)
				{
					bool flag4 = inp.VerifiedSha256.Contains(text2);
					output.Diff[GSameFile].Add($"{item5.Key}  url: {Clean((string?)jsonObject3["url"])} -> {Clean(item5.UrlNew)}  sha256={text2}  {(flag4 ? L("[đã kiểm file cục bộ: khớp sha256]", "[local file checked: sha256 matches]") : L("[CHƯA kiểm file — tải về rồi truyền --file, chưa đưa vào draft]", "[file NOT checked — download it and pass --file; not in the draft]"))}");
					if (flag4)
					{
						SwapUrl(jsonObject3, item5.UrlNew, output);
						output.DraftChanges++;
					}
					break;
				}
				goto case "new_artifact";
			case "new_artifact":
			case "needs_review":
				output.Diff[GNewArtifact].Add($"{item5.Key}  [{item5.Kind}] sha256: {((text2.Length > 0) ? text2 : "(none)")} -> {((item5.ShaNew.Length > 0) ? item5.ShaNew : "(?)")}  url_new: {((item5.UrlNew.Length > 0) ? Clean(item5.UrlNew) : "(none)")}  " + L("— sửa nguồn bằng tay sau khi kiểm file (hash, signer), lệnh sign sẽ hiện diff", "— edit the source by hand after checking the file (hash, signer); sign will show the diff"));
				break;
			case "suspect":
				Upsert(dictionary, item5, pkg, jsonObject3, "suspect", now, item, output);
				output.Diff[GHidden].Add(L(item5.Key + "  [nghi mất nguồn] " + item5.Note, item5.Key + "  [suspected source loss] " + item5.Note));
				break;
			case "retire_candidate":
				Upsert(dictionary, item5, pkg, jsonObject3, "retire_candidate", now, item, output);
				output.Diff[GRemove].Add($"{item5.Key}  {item5.Note}  {(inp.Remove.Contains(item5.Key) ? L("[XÓA trong draft]", "[REMOVED in draft]") : L("[chờ duyệt — truyền --remove " + item5.Key + " để xóa]", "[pending — pass --remove " + item5.Key + " to remove]"))}");
				break;
			case "healthy":
			{
				output.Healthy++;
				bool flag2 = dictionary.TryGetValue(item5.Key, out var value3);
				if (flag2)
				{
					string text3 = Status(value3);
					bool flag3 = ((text3 == "pending" || text3 == "removed") ? true : false);
					flag2 = flag3;
				}
				if (flag2)
				{
					output.Diff[GRestore].Add((Status(value3) == "removed") ? L(item5.Key + "  nguồn đã ký phục vụ lại đúng file — đã xóa khỏi catalog: truyền --restore " + item5.Key, item5.Key + "  signed source serves the right file again — removed from catalog: pass --restore " + item5.Key) : L(item5.Key + "  nguồn đã ký phục vụ lại đúng file", item5.Key + "  signed source serves the right file again"));
					if (Status(value3) == "pending")
					{
						SetStatus(value3, "restored", now, item, L("bot: nguồn đã ký phục vụ lại", "bot: signed source serves again"));
					}
				}
				break;
			}
			}
		}
		foreach (var (item3, text4) in AvailabilityItems(inp.AvailabilityJson, item, output.Warnings))
		{
			var (pkg2, ver) = Find(jsonArray, item3, strictSha: false);
			Upsert(dictionary, item3, pkg2, ver, "availability:" + text4, now, item, output);
			output.Diff[GHidden].Add(L($"{item3.Key}  [đang tạm ẩn trên máy khách] {text4} {item3.Note}", $"{item3.Key}  [hidden on clients now] {text4} {item3.Note}"));
		}
		foreach (string key in inp.Remove.OrderBy((string k) => k, StringComparer.Ordinal))
		{
			if (!dictionary.TryGetValue(key, out var value4))
			{
				output.Warnings.Add(L("--remove " + key + ": không có trong hàng chờ (cần đề xuất retire_candidate / suspect trước)", "--remove " + key + ": not in the queue (needs a retire_candidate / suspect proposal first)"));
				continue;
			}
			Item it = new Item
			{
				Key = key,
				WingetId = Str(value4, "winget_id"),
				Slug = Str(value4, "slug"),
				Version = Str(value4, "version"),
				ShaOld = Str(value4, "sha256")
			};
			var (jsonObject4, jsonObject5) = Find(jsonArray, it, strictSha: false);
			if (jsonObject5 == null)
			{
				output.Warnings.Add(L("--remove " + key + ": biến thể không còn trong catalog hiện tại", "--remove " + key + ": variant no longer in the current catalog"));
				continue;
			}
			((JsonArray)jsonObject4["versions"]).Remove(jsonObject5);
			if (((JsonArray)jsonObject4["versions"]).Count == 0)
			{
				jsonArray.Remove(jsonObject4);
				value4["scope"] = "package";
			}
			SetStatus(value4, "removed", now, item + 1, L("người duyệt: xóa khỏi catalog (hiệu lực khi revision mới được ký + phát hành)", "reviewer: remove from catalog (effective once the new revision is signed and published)"));
			if (!output.Diff[GRemove].Any((string l) => l.StartsWith(key + " ", StringComparison.Ordinal)))
			{
				output.Diff[GRemove].Add(L(key + "  [XÓA trong draft]", key + "  [REMOVED in draft]"));
			}
			output.DraftChanges++;
		}
		foreach (string item6 in inp.Restore.OrderBy((string k) => k, StringComparer.Ordinal))
		{
			if (!dictionary.TryGetValue(item6, out var value5) || !(value5["original"] is JsonObject jsonObject6))
			{
				output.Warnings.Add(L("--restore " + item6 + ": không có bản ghi gốc trong thùng rác", "--restore " + item6 + ": no original record in the trash"));
				continue;
			}
			if (Status(value5) == "removed")
			{
				string slug = Str(value5, "slug");
				JsonObject jsonObject7 = jsonArray.OfType<JsonObject>().FirstOrDefault((JsonObject p) => SignedBlob.Str(ToEl(p), "slug") == slug);
				if (jsonObject7 == null && value5["original_package"] is JsonObject jsonObject8)
				{
					jsonObject7 = (JsonObject)jsonObject8.DeepClone();
					jsonObject7["versions"] = new JsonArray();
					jsonArray.Add(jsonObject7);
				}
				if (jsonObject7 == null)
				{
					output.Warnings.Add(L("--restore " + item6 + ": thiếu gói gốc", "--restore " + item6 + ": original package missing"));
					continue;
				}
				JsonArray jsonArray2 = jsonObject7["versions"] as JsonArray;
				if (jsonArray2 == null)
				{
					jsonArray2 = (JsonArray)(jsonObject7["versions"] = new JsonArray());
				}
				jsonArray2.Add(jsonObject6.DeepClone());
				output.DraftChanges++;
			}
			SetStatus(value5, "restored", now, item + 1, L("người duyệt: khôi phục", "reviewer: restore"));
			output.Diff[GRestore].Add(L(item6 + "  [KHÔI PHỤC trong draft từ bản ghi cũ]", item6 + "  [RESTORED in draft from the old record]"));
		}
		output.RemovedPendingJson = new JsonObject
		{
			["schema"] = 1,
			["items"] = new JsonArray((from k in dictionary.OrderBy((KeyValuePair<string, JsonObject> k) => k.Key, StringComparer.Ordinal)
				select k.Value.DeepClone()).ToArray())
		}.ToJsonString(new JsonSerializerOptions
		{
			WriteIndented = true,
			Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
		});
		JsonObject jsonObject9 = new JsonObject
		{
			["categories"] = jsonObject2["categories"].DeepClone(),
			["packages"] = jsonArray.DeepClone()
		};
		string[] adminFields = CatalogPublishLogic.AdminFields;
		foreach (string propertyName in adminFields)
		{
			if (jsonObject[propertyName] != null)
			{
				jsonObject9[propertyName] = jsonObject[propertyName].DeepClone();
			}
		}
		output.DraftSourceJson = jsonObject9.ToJsonString(new JsonSerializerOptions
		{
			WriteIndented = true,
			Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
		});
		return output;
	}

	private static (JsonObject Pkg, JsonObject Ver) Find(JsonArray packages, Item it, bool strictSha)
	{
		if (strictSha && it.ShaOld.Length == 0)
		{
			return (Pkg: null, Ver: null);
		}
		foreach (JsonObject item in packages.OfType<JsonObject>())
		{
			JsonElement e = ToEl(item);
			if ((it.Slug.Length > 0 && SignedBlob.Str(e, "slug") != it.Slug) || !(item["versions"] is JsonArray source))
			{
				continue;
			}
			foreach (JsonObject item2 in source.OfType<JsonObject>())
			{
				JsonElement e2 = ToEl(item2);
				string text = SignedBlob.Str(e2, "winget_id");
				if (text.Length == 0)
				{
					text = SignedBlob.Str(e, "winget_id");
				}
				if ((it.Slug.Length != 0 || string.Equals(text, it.WingetId, StringComparison.OrdinalIgnoreCase)) && string.Equals(SignedBlob.Str(e2, "version"), it.Version, StringComparison.OrdinalIgnoreCase) && (it.ShaOld.Length <= 0 || !(SignedBlob.Str(e2, "sha256").ToLowerInvariant() != it.ShaOld)))
				{
					return (Pkg: item, Ver: item2);
				}
			}
		}
		return (Pkg: null, Ver: null);
	}

	private static JsonElement ToEl(JsonNode n)
	{
		using JsonDocument jsonDocument = JsonDocument.Parse(n.ToJsonString());
		return jsonDocument.RootElement.Clone();
	}

	private static void SwapUrl(JsonObject ver, string url, Output o)
	{
		ver["url"] = url;
		string host = new Uri(url).Host.ToLowerInvariant();
		if (ver["allowed_hosts"] is JsonArray jsonArray && !jsonArray.Any((JsonNode h) => string.Equals((string?)h, host, StringComparison.OrdinalIgnoreCase)))
		{
			jsonArray.Add(host);
			o.Warnings.Add(L("draft thêm host " + host + " vào allowed_hosts — người duyệt kiểm đây là host chính chủ", "draft adds host " + host + " to allowed_hosts — reviewer must confirm it is the official host"));
		}
	}

	private static IEnumerable<(Item It, string Why)> AvailabilityItems(string text, long rev, List<string> warnings)
	{
		List<(Item, string)> list = new List<(Item, string)>();
		if (string.IsNullOrWhiteSpace(text))
		{
			return list;
		}
		try
		{
			using JsonDocument jsonDocument = CatalogPublishLogic.DecodeUnverified(text) ?? throw new FormatException("availability envelope");
			long num = SignedBlob.Num(jsonDocument.RootElement, "catalog_revision");
			if (num != rev)
			{
				warnings.Add(L($"availability.json cho revision {num}, catalog hiện tại {rev} — máy khách sẽ không áp bản này", $"availability.json is for revision {num}, current catalog {rev} — clients will not apply it"));
			}
			if (jsonDocument.RootElement.TryGetProperty("hidden", out var value) && value.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item2 in value.EnumerateArray().Take(20000))
				{
					Item item = new Item
					{
						WingetId = Clean(SignedBlob.Str(item2, "winget_id"), 128),
						Slug = Clean(SignedBlob.Str(item2, "slug"), 64),
						Version = Clean(SignedBlob.Str(item2, "version"), 64),
						ShaOld = SignedBlob.Str(item2, "sha256").ToLowerInvariant(),
						Note = Clean(SignedBlob.Str(item2, "note"))
					};
					if ((item.WingetId.Length != 0 || item.Slug.Length != 0) && item.Version.Length != 0 && (item.ShaOld.Length <= 0 || HexRe.IsMatch(item.ShaOld)))
					{
						item.Key = KeyOf(item.WingetId, item.Slug, item.Version);
						list.Add((item, Clean(SignedBlob.Str(item2, "reason"), 64)));
					}
				}
			}
		}
		catch (Exception ex) when (ex is JsonException || ex is FormatException)
		{
			warnings.Add(L("availability.json không đọc được — bỏ qua", "availability.json unreadable — skipped"));
		}
		return list;
	}

	private static Dictionary<string, JsonObject> LoadRecords(string json, List<string> warnings)
	{
		Dictionary<string, JsonObject> dictionary = new Dictionary<string, JsonObject>(StringComparer.OrdinalIgnoreCase);
		if (string.IsNullOrWhiteSpace(json))
		{
			return dictionary;
		}
		try
		{
			if (JsonNode.Parse(json)?["items"] is JsonArray source)
			{
				foreach (JsonObject item in source.OfType<JsonObject>())
				{
					string text = Str(item, "key");
					if (text.Length > 0)
					{
						dictionary[text] = (JsonObject)item.DeepClone();
					}
				}
			}
		}
		catch (JsonException)
		{
			throw new InvalidOperationException(L("catalog-removed-pending.json hỏng — không ghi đè (sửa hoặc khôi phục bản sao trước)", "catalog-removed-pending.json is corrupt — not overwriting (fix it or restore a copy first)"));
		}
		return dictionary;
	}

	private static void Upsert(Dictionary<string, JsonObject> records, Item it, JsonObject pkg, JsonObject ver, string reason, string now, long rev, Output o)
	{
		if (!records.TryGetValue(it.Key, out var value))
		{
			JsonElement e = ((pkg != null) ? ToEl(pkg) : default(JsonElement));
			JsonObject jsonObject = pkg?.DeepClone() as JsonObject;
			jsonObject?.Remove("versions");
			value = new JsonObject
			{
				["key"] = it.Key,
				["winget_id"] = it.WingetId,
				["slug"] = ((pkg != null) ? SignedBlob.Str(e, "slug") : it.Slug),
				["name"] = ((pkg != null) ? Clean((SignedBlob.Str(e, "name_en").Length > 0) ? SignedBlob.Str(e, "name_en") : SignedBlob.Str(e, "name_vi"), 120) : ""),
				["scope"] = "variant",
				["version"] = it.Version,
				["arch"] = ((ver != null) ? SignedBlob.Str(ToEl(ver), "arch") : ""),
				["sha256"] = ((ver != null) ? SignedBlob.Str(ToEl(ver), "sha256").ToLowerInvariant() : it.ShaOld),
				["first_seen"] = now,
				["updated_at"] = now,
				["sources_tried"] = new JsonArray(),
				["evidence"] = new JsonArray(),
				["reason"] = reason,
				["note"] = it.Note,
				["status"] = "pending",
				["revision"] = rev,
				["original"] = ver?.DeepClone(),
				["original_package"] = jsonObject,
				["history"] = new JsonArray((JsonNode?)$"{now} pending ({reason}) rev {rev}")
			};
			records[it.Key] = value;
		}
		else if (Status(value) == "restored")
		{
			SetStatus(value, "pending", now, rev, L("bot: mất nguồn lại (" + reason + ")", "bot: source lost again (" + reason + ")"));
		}
		bool flag = false;
		List<string> list = new List<string>();
		if (ver != null)
		{
			list.Add(Clean((string?)ver["url"]));
			if (ver["fallbacks"] is JsonArray source)
			{
				list.AddRange(from f in source.OfType<JsonObject>()
					select Clean((string?)f["url"]));
			}
		}
		if (it.UrlNew.Length > 0)
		{
			list.Add(Clean(it.UrlNew));
		}
		flag |= Union(Arr(value, "sources_tried"), list);
		flag |= Union(Arr(value, "evidence"), it.Evidence);
		if (it.Note.Length > 0 && Str(value, "note") != it.Note)
		{
			value["note"] = it.Note;
			flag = true;
		}
		if (flag)
		{
			value["updated_at"] = now;
		}
	}

	private static bool Union(JsonArray arr, IEnumerable<string> add)
	{
		bool result = false;
		foreach (string s in add.Where((string value) => !string.IsNullOrEmpty(value)))
		{
			if (!arr.Any((JsonNode x) => (string?)x == s))
			{
				arr.Add(s);
				result = true;
			}
		}
		return result;
	}

	private static void SetStatus(JsonObject rec, string status, string now, long rev, string why)
	{
		if (!(Status(rec) == status))
		{
			rec["status"] = status;
			rec["revision"] = rev;
			rec["updated_at"] = now;
			JsonArray jsonArray = rec["history"] as JsonArray;
			if (jsonArray == null)
			{
				jsonArray = (JsonArray)(rec["history"] = new JsonArray());
			}
			jsonArray.Add($"{now} {status} rev {rev}: {why}");
		}
	}

	private static JsonArray Arr(JsonObject r, string k)
	{
		JsonArray jsonArray = r[k] as JsonArray;
		if (jsonArray == null)
		{
			jsonArray = (JsonArray)(r[k] = new JsonArray());
		}
		return jsonArray;
	}

	private static string Status(JsonObject r)
	{
		return Str(r, "status");
	}

	private static string Str(JsonObject r, string k)
	{
		if (!(r[k] is JsonValue jsonValue) || !jsonValue.TryGetValue<string>(out string value))
		{
			return "";
		}
		return value;
	}
}
