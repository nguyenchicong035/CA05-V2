using System;
using System.Globalization;
using System.Text.Json;

namespace SysInfoWpf.Services.SoftwareCenter.Health;

public sealed class BotConfig
{
	public bool Enabled = true;

	public int MaxPerRun = 100;

	public int IntervalHours = 6;

	public DateTime? RunNowAfterUtc;

	public bool FeaturedFirst = true;

	public int ConcurrencyPerHost = 2;

	public bool FromServer;

	public const int MaxBytes = 65536;

	public static readonly TimeSpan DueSlack = TimeSpan.FromMinutes(15L);

	public static BotConfig Parse(string json)
	{
		BotConfig botConfig = new BotConfig();
		if (string.IsNullOrWhiteSpace(json) || json.Length > 65536)
		{
			return botConfig;
		}
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			JsonElement r = jsonDocument.RootElement;
			if (r.ValueKind != JsonValueKind.Object)
			{
				return botConfig;
			}
			botConfig.Enabled = B("enabled") ?? botConfig.Enabled;
			botConfig.FeaturedFirst = B("featured_first") ?? botConfig.FeaturedFirst;
			botConfig.MaxPerRun = I("max_per_run", 1, 1000) ?? botConfig.MaxPerRun;
			botConfig.IntervalHours = I("interval_hours", 1, 168) ?? botConfig.IntervalHours;
			botConfig.ConcurrencyPerHost = I("concurrency_per_host", 1, 8) ?? botConfig.ConcurrencyPerHost;
			if (r.TryGetProperty("run_now_after", out var value) && value.ValueKind == JsonValueKind.String && DateTime.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var result))
			{
				botConfig.RunNowAfterUtc = DateTime.SpecifyKind(result, DateTimeKind.Utc);
			}
			botConfig.FromServer = true;
			return botConfig;
			bool? B(string k)
			{
				if (!r.TryGetProperty(k, out var value2) || (value2.ValueKind != JsonValueKind.True && value2.ValueKind != JsonValueKind.False))
				{
					return null;
				}
				return value2.GetBoolean();
			}
			int? I(string k, int min, int max)
			{
				if (!r.TryGetProperty(k, out var value2) || value2.ValueKind != JsonValueKind.Number || !value2.TryGetInt32(out var value3) || value3 < min || value3 > max)
				{
					return null;
				}
				return value3;
			}
		}
		catch (JsonException)
		{
			return new BotConfig();
		}
	}

	public bool IsDue(DateTime? lastProbeUtc, DateTime nowUtc, bool force = false)
	{
		if (!Enabled)
		{
			return false;
		}
		if (force || !lastProbeUtc.HasValue)
		{
			return true;
		}
		if (nowUtc - lastProbeUtc.Value >= TimeSpan.FromHours(IntervalHours) - DueSlack)
		{
			return true;
		}
		DateTime? runNowAfterUtc = RunNowAfterUtc;
		if (runNowAfterUtc.HasValue)
		{
			DateTime valueOrDefault = runNowAfterUtc.GetValueOrDefault();
			if (valueOrDefault > lastProbeUtc.Value)
			{
				return valueOrDefault <= nowUtc;
			}
		}
		return false;
	}
}
