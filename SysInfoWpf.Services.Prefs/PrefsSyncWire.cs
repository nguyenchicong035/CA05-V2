using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SysInfoWpf.Services.Prefs;

public static class PrefsSyncWire
{
	public const string Endpoint = "https://hoangngocquanganh.com/qa98/api/v1/prefs.php";

	public const int MaxBodyBytes = 65536;

	public const int MaxPushItems = 100;

	public static readonly string[] Actions = new string[5] { "whoami", "pull", "push", "wipe", "weblogin" };

	public static string UrlFor(string action)
	{
		return "https://hoangngocquanganh.com/qa98/api/v1/prefs.php?action=" + action;
	}

	public static string Sha256Hex(string s)
	{
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s ?? ""))).ToLowerInvariant();
	}

	public static string SigningString(string action, long ts, string nonce, string payload)
	{
		return "CA05PREFS1|" + action + "|" + ts.ToString(CultureInfo.InvariantCulture) + "|" + nonce + "|" + Sha256Hex(payload);
	}

	public static byte[] Challenge(string action, long ts, string nonce, string payload)
	{
		return Encoding.UTF8.GetBytes(SigningString(action, ts, nonce, payload));
	}

	public static string NewNonce()
	{
		return Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
	}

	public static string WhoamiPayload()
	{
		return "{}";
	}

	public static string PullPayload(long since)
	{
		return new JsonObject { ["since"] = since }.ToJsonString();
	}

	public static string WipePayload()
	{
		return new JsonObject { ["confirm"] = "wipe" }.ToJsonString();
	}

	public static string PushPayload(IEnumerable<PushItem> items)
	{
		JsonArray jsonArray = new JsonArray();
		foreach (PushItem item in items)
		{
			jsonArray.Add(new JsonObject
			{
				["k"] = item.K,
				["v"] = item.V?.DeepClone(),
				["t"] = item.T,
				["base"] = item.Base
			});
		}
		return new JsonObject { ["items"] = jsonArray }.ToJsonString();
	}

	public static string Body(string devicePub, long ts, string nonce, string sig, string payload)
	{
		return new JsonObject
		{
			["device_pub"] = devicePub,
			["ts"] = ts,
			["nonce"] = nonce,
			["sig"] = sig,
			["payload"] = payload
		}.ToJsonString();
	}

	private static JsonObject Data(string json)
	{
		JsonObject jsonObject;
		try
		{
			jsonObject = JsonNode.Parse(json) as JsonObject;
		}
		catch (JsonException ex)
		{
			throw new PrefsWireException("bad_json", ex.Message);
		}
		if (jsonObject == null)
		{
			throw new PrefsWireException("bad_json", "root");
		}
		JsonNode? jsonNode = jsonObject["ok"];
		if (jsonNode == null || jsonNode.GetValueKind() != JsonValueKind.True)
		{
			JsonObject o = jsonObject["error"] as JsonObject;
			string text = Str(o, "code");
			throw new PrefsWireException((text != null && text.Length > 0) ? text : "error", Str(o, "message"));
		}
		return (jsonObject["data"] as JsonObject) ?? jsonObject;
	}

	private static string Str(JsonObject o, string k)
	{
		if (!(o?[k] is JsonValue jsonValue) || jsonValue.GetValueKind() != JsonValueKind.String)
		{
			return "";
		}
		return jsonValue.GetValue<string>();
	}

	private static long Num(JsonObject o, string k)
	{
		if (!(o?[k] is JsonValue jsonValue) || jsonValue.GetValueKind() != JsonValueKind.Number || !jsonValue.TryGetValue<long>(out var value))
		{
			return 0L;
		}
		return value;
	}

	private static bool Flag(JsonObject o, string k)
	{
		if (o?[k] is JsonValue jsonValue)
		{
			if (jsonValue.GetValueKind() != JsonValueKind.True)
			{
				if (jsonValue.GetValueKind() == JsonValueKind.Number)
				{
					return Num(o, k) != 0;
				}
				return false;
			}
			return true;
		}
		return false;
	}

	private static ServerItem Item(JsonObject o)
	{
		return new ServerItem
		{
			K = Str(o, "k"),
			V = o["v"]?.DeepClone(),
			T = Num(o, "t"),
			Rev = Num(o, "rev"),
			Del = Flag(o, "del")
		};
	}

	public static WhoamiResult ParseWhoami(string json)
	{
		JsonObject jsonObject = Data(json);
		JsonObject o = jsonObject["limits"] as JsonObject;
		List<string> list = new List<string>();
		if (jsonObject["namespaces"] is JsonArray jsonArray)
		{
			foreach (JsonNode item in jsonArray)
			{
				if (item is JsonValue jsonValue && jsonValue.GetValueKind() == JsonValueKind.String)
				{
					list.Add(jsonValue.GetValue<string>());
				}
			}
		}
		WhoamiResult whoamiResult = new WhoamiResult
		{
			Namespaces = list
		};
		object account;
		if (Str(jsonObject, "account").Length <= 0)
		{
			long num = Num(jsonObject, "account");
			account = ((num > 0) ? num.ToString(CultureInfo.InvariantCulture) : "");
		}
		else
		{
			account = Str(jsonObject, "account");
		}
		whoamiResult.Account = (string)account;
		whoamiResult.EmailMask = Str(jsonObject, "email_mask");
		whoamiResult.Enabled = Flag(jsonObject, "enabled");
		whoamiResult.MaxKeys = (int)Num(o, "max_keys");
		whoamiResult.MaxKeyBytes = (int)Num(o, "max_key_bytes");
		whoamiResult.MaxTotalBytes = (int)Num(o, "max_total_bytes");
		whoamiResult.Rev = Num(jsonObject, "rev");
		return whoamiResult;
	}

	public static PullResult ParsePull(string json)
	{
		JsonObject jsonObject = Data(json);
		PullResult pullResult = new PullResult
		{
			Rev = Num(jsonObject, "rev")
		};
		if (jsonObject["items"] is JsonArray jsonArray)
		{
			foreach (JsonNode item in jsonArray)
			{
				if (item is JsonObject o && Str(o, "k").Length > 0)
				{
					pullResult.Items.Add(Item(o));
				}
			}
		}
		return pullResult;
	}

	public static PushResult ParsePush(string json)
	{
		JsonObject jsonObject = Data(json);
		PushResult pushResult = new PushResult
		{
			Rev = Num(jsonObject, "rev")
		};
		if (jsonObject["accepted"] is JsonArray jsonArray)
		{
			foreach (JsonNode item in jsonArray)
			{
				if (item is JsonObject o && Str(o, "k").Length > 0)
				{
					pushResult.Accepted.Add((Str(o, "k"), Num(o, "rev")));
				}
			}
		}
		if (jsonObject["rejected"] is JsonArray jsonArray2)
		{
			foreach (JsonNode item2 in jsonArray2)
			{
				if (item2 is JsonObject o2 && Str(o2, "k").Length > 0)
				{
					pushResult.Rejected.Add(Item(o2));
				}
			}
		}
		if (jsonObject["errors"] is JsonArray jsonArray3)
		{
			foreach (JsonNode item3 in jsonArray3)
			{
				if (item3 is JsonObject o3 && Str(o3, "k").Length > 0)
				{
					pushResult.Errors.Add((Str(o3, "k"), Str(o3, "code")));
				}
			}
		}
		return pushResult;
	}
}
