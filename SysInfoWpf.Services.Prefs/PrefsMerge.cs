using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace SysInfoWpf.Services.Prefs;

public static class PrefsMerge
{
	private static bool SameValue(JsonNode a, JsonNode b)
	{
		return JsonNode.DeepEquals(a, b);
	}

	private static PrefItem Tombstone(PrefItem it)
	{
		return new PrefItem
		{
			V = null,
			T = it.T
		};
	}

	private static bool TakeServer(PrefsDoc doc, ServerItem s)
	{
		JsonNode jsonNode = (s.Del ? null : s.V?.DeepClone());
		doc.Items.TryGetValue(s.K, out var value);
		bool result = ((value == null) ? (jsonNode != null) : (!SameValue(value.V, jsonNode)));
		doc.Items[s.K] = new PrefItem
		{
			V = jsonNode,
			T = s.T,
			Rev = s.Rev
		};
		return result;
	}

	private static bool Admissible(ServerItem s, out bool unknown)
	{
		unknown = false;
		if (!PrefCatalog.IsValidKey(s.K) || s.Rev <= 0)
		{
			return false;
		}
		PrefDef prefDef = PrefCatalog.Find(s.K);
		if (prefDef == null)
		{
			unknown = true;
			return true;
		}
		if (prefDef.Scope != PrefScope.Sync)
		{
			return false;
		}
		if (!s.Del)
		{
			return prefDef.Accepts(s.V);
		}
		return true;
	}

	public static List<string> ApplyPull(PrefsDoc doc, PullResult pull)
	{
		List<string> list = new List<string>();
		foreach (ServerItem item in pull.Items)
		{
			if (Admissible(item, out var unknown) && (!doc.Items.TryGetValue(item.K, out var value) || value.Rev < item.Rev || item.Rev <= 0))
			{
				if (!unknown && value != null && value.Dirty && value.T > item.T)
				{
					value.Rev = item.Rev;
				}
				else if (TakeServer(doc, item) && !unknown)
				{
					list.Add(item.K);
				}
			}
		}
		doc.ServerRev = Math.Max(doc.ServerRev, pull.Rev);
		return list;
	}

	public static List<PushItem> BuildPush(PrefsDoc doc, int max = 100, Func<string, PrefItem, bool> skip = null)
	{
		return (from kv in (from kv in doc.Items.Where((KeyValuePair<string, PrefItem> kv) =>
				{
					if (kv.Value.Dirty && !kv.Value.Blocked)
					{
						Func<string, PrefItem, bool> func = skip;
						if (func == null)
						{
							return true;
						}
						return !func(kv.Key, kv.Value);
					}
					return false;
				}).Where((KeyValuePair<string, PrefItem> kv) =>
				{
					PrefDef prefDef = PrefCatalog.Find(kv.Key);
					return prefDef != null && prefDef.Scope == PrefScope.Sync && prefDef.Accepts(kv.Value.V);
				})
				orderby kv.Value.T
				select kv).ThenBy((KeyValuePair<string, PrefItem> kv) => kv.Key, StringComparer.Ordinal).Take(max)
			select new PushItem
			{
				K = kv.Key,
				V = kv.Value.V?.DeepClone(),
				T = kv.Value.T,
				Base = kv.Value.Rev
			}).ToList();
	}

	public static List<string> ApplyPushResult(PrefsDoc doc, IReadOnlyList<PushItem> sent, PushResult res)
	{
		List<string> list = new List<string>();
		Dictionary<string, long> dictionary = sent.ToDictionary((PushItem i) => i.K, (PushItem i) => i.T, StringComparer.Ordinal);
		foreach (var (key, val) in res.Accepted)
		{
			if (doc.Items.TryGetValue(key, out var value))
			{
				value.Rev = Math.Max(value.Rev, val);
				if (dictionary.TryGetValue(key, out var value2) && value.T == value2)
				{
					value.Dirty = false;
				}
			}
		}
		foreach (ServerItem item in res.Rejected)
		{
			if (!(!Admissible(item, out var unknown) | unknown))
			{
				if (doc.Items.TryGetValue(item.K, out var value3) && dictionary.TryGetValue(item.K, out var value4) && value3.T != value4 && value3.T > item.T)
				{
					value3.Rev = item.Rev;
				}
				else if (TakeServer(doc, item))
				{
					list.Add(item.K);
				}
			}
		}
		foreach (var (key2, text) in res.Errors)
		{
			if (doc.Items.TryGetValue(key2, out var value5) && (!dictionary.TryGetValue(key2, out var value6) || value5.T == value6))
			{
				value5.Dirty = false;
				switch (text)
				{
				case "too_large":
				case "too_many":
				case "bad_key":
				case "bad_value":
					value5.Blocked = true;
					break;
				}
			}
		}
		return list;
	}

	public static FirstLoginResult FirstLogin(PrefsDoc doc, string account, PullResult pull)
	{
		FirstLoginResult firstLoginResult = new FirstLoginResult();
		if (pull.Items.Any((ServerItem s) => !s.Del))
		{
			firstLoginResult.ServerWon = true;
			firstLoginResult.Backup = doc.Clone();
			HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
			foreach (ServerItem item in pull.Items)
			{
				if (Admissible(item, out var unknown))
				{
					hashSet.Add(item.K);
					if (TakeServer(doc, item) && !unknown)
					{
						firstLoginResult.Changed.Add(item.K);
					}
				}
			}
			foreach (string item2 in doc.Items.Keys.ToList())
			{
				if (hashSet.Contains(item2))
				{
					continue;
				}
				PrefDef prefDef = PrefCatalog.Find(item2);
				if (prefDef != null && prefDef.Scope == PrefScope.Sync)
				{
					PrefItem prefItem = doc.Items[item2];
					if (prefItem.V != null)
					{
						firstLoginResult.Changed.Add(item2);
					}
					doc.Items[item2] = Tombstone(prefItem);
				}
			}
		}
		else
		{
			foreach (KeyValuePair<string, PrefItem> item3 in doc.Items)
			{
				item3.Value.Rev = 0L;
				PrefItem value = item3.Value;
				PrefDef prefDef = PrefCatalog.Find(item3.Key);
				value.Dirty = prefDef != null && prefDef.Scope == PrefScope.Sync && item3.Value.V != null;
			}
		}
		doc.Account = account ?? "";
		doc.ServerRev = pull.Rev;
		return firstLoginResult;
	}

	public static FirstLoginResult SwitchAccount(PrefsDoc doc, string account, PullResult pull)
	{
		List<string> list = new List<string>();
		foreach (string item in doc.Items.Keys.ToList())
		{
			PrefItem prefItem = doc.Items[item];
			if (prefItem.Dirty)
			{
				PrefDef prefDef = PrefCatalog.Find(item);
				if (prefDef != null && prefDef.Scope == PrefScope.Sync)
				{
					if (prefItem.V != null)
					{
						list.Add(item);
					}
					doc.Items[item] = Tombstone(prefItem);
					continue;
				}
			}
			prefItem.Rev = 0L;
			prefItem.Dirty = false;
			prefItem.Blocked = false;
		}
		doc.Account = "";
		doc.ServerRev = 0L;
		FirstLoginResult firstLoginResult = FirstLogin(doc, account, pull);
		foreach (string item2 in list)
		{
			if (!firstLoginResult.Changed.Contains(item2))
			{
				firstLoginResult.Changed.Add(item2);
			}
		}
		return firstLoginResult;
	}

	public static void Unlink(PrefsDoc doc)
	{
		doc.Account = "";
		doc.ServerRev = 0L;
		foreach (PrefItem value in doc.Items.Values)
		{
			value.Rev = 0L;
			value.Dirty = false;
			value.Blocked = false;
		}
	}

	public static void Rehome(PrefsDoc doc)
	{
		foreach (string item in doc.Items.Keys.ToList())
		{
			if (PrefCatalog.Find(item) != null && !PrefCatalog.IsPortable(item))
			{
				doc.Items.Remove(item);
			}
		}
		Unlink(doc);
	}

	public static List<string> MergeDisk(PrefsDoc mem, PrefsDoc disk, bool takeHeader = true)
	{
		List<string> list = new List<string>();
		bool flag = (mem.Account ?? "") != (disk.Account ?? "");
		foreach (KeyValuePair<string, PrefItem> item in disk.Items)
		{
			PrefItem value = item.Value;
			if (mem.Items.TryGetValue(item.Key, out var value2))
			{
				bool flag2;
				if (flag)
				{
					flag2 = takeHeader;
				}
				else if (value2.T != value.T)
				{
					flag2 = ((value2.Dirty || value.Dirty || value2.Rev == value.Rev) ? (value.T > value2.T) : (value.Rev > value2.Rev));
				}
				else
				{
					flag2 = value2.Dirty && !value.Dirty && !SameValue(value2.V, value.V);
					if (!flag2)
					{
						value2.Rev = Math.Max(value2.Rev, value.Rev);
						value2.Dirty &= value.Dirty;
					}
				}
				if (!flag2)
				{
					continue;
				}
			}
			bool flag3 = ((value2 == null) ? (item.Value.V != null) : (!SameValue(value2.V, item.Value.V)));
			mem.Items[item.Key] = item.Value.Clone();
			if (flag3)
			{
				list.Add(item.Key);
			}
		}
		mem.Schema = Math.Max(mem.Schema, disk.Schema);
		if (takeHeader)
		{
			mem.Account = disk.Account ?? "";
			mem.ServerRev = disk.ServerRev;
		}
		return list;
	}
}
