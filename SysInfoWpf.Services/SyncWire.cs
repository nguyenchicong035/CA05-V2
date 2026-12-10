using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class SyncWire
{
	public const int MaxEventsPerPost = 20;

	public static readonly HashSet<string> AllowedEvents = new HashSet<string>(StringComparer.Ordinal) { "app_open", "battery_test", "stress_test", "disk_test", "ad_view", "ad_click", "webtest_click", "house_click" };

	public const string FeaturePrefix = "feat:";

	public const int FeatureKeyMax = 40;

	private static readonly Regex FeatureRx = new Regex("^feat:[a-z0-9_.-]{1,40}$");

	private static readonly Regex DriverRx = new Regex("^(drvdl:[0-9a-f]{12}:(ok:(vendor|mirror)|fail)|drvinst:[0-9a-f]{12}:(ok|fail))$");

	public const int InstallSlugMax = 60;

	private static readonly Regex InstallRx = new Regex("^inst:[a-z0-9_.-]{1,60}:(ok|fail)$");

	public const int DownloadSlugMax = 38;

	private static readonly Regex DownloadRx = new Regex("^dl:[a-z0-9_.-]{1,38}:(r2|b2|t3|vendor)$");

	public static bool IsFeatureEvent(string name)
	{
		if (name != null)
		{
			return FeatureRx.IsMatch(name);
		}
		return false;
	}

	public static bool IsAllowedEvent(string name)
	{
		if (name != null)
		{
			if (!AllowedEvents.Contains(name) && !IsFeatureEvent(name) && !InstallRx.IsMatch(name) && !DriverRx.IsMatch(name))
			{
				return DownloadRx.IsMatch(name);
			}
			return true;
		}
		return false;
	}

	public static string DriverHash(string drvId)
	{
		if (!string.IsNullOrEmpty(drvId))
		{
			return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(drvId))).Substring(0, 12).ToLowerInvariant();
		}
		return null;
	}

	public static string DriverDownloadEvent(string drvId, bool ok, bool mirror)
	{
		string text = DriverHash(drvId);
		if (text != null)
		{
			string text2 = text;
			string text3 = ((!ok) ? ":fail" : (mirror ? ":ok:mirror" : ":ok:vendor"));
			return "drvdl:" + text2 + text3;
		}
		return null;
	}

	public static string DriverInstallEvent(string drvId, bool ok)
	{
		string text = DriverHash(drvId);
		if (text != null)
		{
			return "drvinst:" + text + (ok ? ":ok" : ":fail");
		}
		return null;
	}

	public static string InstallEvent(string slug, bool ok)
	{
		string text = Key(slug, 60);
		if (text != null)
		{
			return "inst:" + text + (ok ? ":ok" : ":fail");
		}
		return null;
	}

	public static string DownloadEvent(string slug, string host)
	{
		string text = Key(slug, 38);
		host = (host ?? "").Trim().ToLowerInvariant();
		if (text == null || host.Length == 0)
		{
			return null;
		}
		return "dl:" + text + ":" + host switch
		{
			"dl3.hoangngocquanganh.com" => "t3", 
			"dl2.hoangngocquanganh.com" => "b2", 
			"dl.hoangngocquanganh.com" => "r2", 
			_ => "vendor", 
		};
	}

	public static string FeatureEvent(string key)
	{
		string text = Key(key, 40);
		if (text != null)
		{
			return "feat:" + text;
		}
		return null;
	}

	private static string Key(string key, int max)
	{
		if (string.IsNullOrEmpty(key))
		{
			return null;
		}
		StringBuilder stringBuilder = new StringBuilder(max);
		for (int i = 0; i < key.Length; i++)
		{
			char c = char.ToLowerInvariant(key[i]);
			if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '.' || c == '-')
			{
				stringBuilder.Append(c);
			}
			if (stringBuilder.Length == max)
			{
				break;
			}
		}
		if (stringBuilder.Length != 0)
		{
			return stringBuilder.ToString();
		}
		return null;
	}

	public static string ChannelFor(string informationalVersion, bool debugBuild = false)
	{
		string text = (informationalVersion ?? "").Trim().ToLowerInvariant();
		int num = text.IndexOf('+');
		if (num >= 0)
		{
			text = text.Substring(0, num);
		}
		int num2 = text.IndexOf('-');
		string text2 = ((num2 >= 0) ? text.Substring(num2 + 1) : "");
		if (text2.StartsWith("dev", StringComparison.Ordinal) || text2.StartsWith("alpha", StringComparison.Ordinal) || text2.StartsWith("nightly", StringComparison.Ordinal))
		{
			return "dev";
		}
		if (text2.StartsWith("beta", StringComparison.Ordinal) || text2.StartsWith("rc", StringComparison.Ordinal) || text2.StartsWith("preview", StringComparison.Ordinal))
		{
			return "beta";
		}
		if (!debugBuild)
		{
			return "stable";
		}
		return "dev";
	}

	public static void WriteEvents(Utf8JsonWriter w, IReadOnlyList<KeyValuePair<string, int>> events, bool batch)
	{
		if (w == null || events == null || events.Count == 0)
		{
			return;
		}
		w.WriteString("event", events[0].Key);
		if (events[0].Value > 0)
		{
			w.WriteNumber("campaign_id", events[0].Value);
		}
		if (!batch || events.Count < 2)
		{
			return;
		}
		w.WriteStartArray("events");
		for (int i = 1; i < events.Count; i++)
		{
			if (events[i].Value > 0)
			{
				w.WriteStartObject();
				w.WriteString("name", events[i].Key);
				w.WriteNumber("campaign_id", events[i].Value);
				w.WriteEndObject();
			}
			else
			{
				w.WriteStringValue(events[i].Key);
			}
		}
		w.WriteEndArray();
	}

	public static bool TryReadBatchAck(string json, out int accepted, out int maxPerPost)
	{
		accepted = 0;
		maxPerPost = 20;
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json ?? "");
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.ValueKind != JsonValueKind.Object)
			{
				return false;
			}
			if (rootElement.TryGetProperty("max_events_per_post", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var value2) && value2 > 0)
			{
				maxPerPost = Math.Min(20, value2);
			}
			if (!rootElement.TryGetProperty("events_accepted", out var value3) || value3.ValueKind != JsonValueKind.Number || !value3.TryGetInt32(out accepted))
			{
				return false;
			}
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static int ReadPollAfterSec(string json)
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json ?? "");
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.ValueKind == JsonValueKind.Object && rootElement.TryGetProperty("poll_after_sec", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var value2) && value2 > 0)
			{
				return Math.Max(10, Math.Min(3600, value2));
			}
		}
		catch (Exception)
		{
		}
		return 0;
	}

	public static int RetryAfterSec(TimeSpan? delta, DateTimeOffset? date, DateTimeOffset now, int fallbackSec = 300)
	{
		double val;
		if (delta.HasValue)
		{
			val = delta.Value.TotalSeconds;
		}
		else
		{
			val = (date.HasValue ? (date.Value - now).TotalSeconds : ((double)fallbackSec));
		}
		return (int)Math.Max(5.0, Math.Min(3600.0, val));
	}
}
