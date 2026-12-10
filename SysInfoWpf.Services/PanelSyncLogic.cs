using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace SysInfoWpf.Services;

public static class PanelSyncLogic
{
	public static readonly int[] RetrySchedule = new int[5] { 30, 60, 120, 300, 600 };

	public const int CheckMax = 20;

	public static TimeSpan RetryDelay(int attempt, int retryAfterSec = 0)
	{
		int num = Math.Max(0, Math.Min(RetrySchedule.Length - 1, attempt));
		int num2 = RetrySchedule[num];
		if (retryAfterSec > num2)
		{
			num2 = Math.Min(3600, retryAfterSec);
		}
		return TimeSpan.FromSeconds(num2);
	}

	public static string HintForConsent(string hint, bool consent)
	{
		if (consent || string.IsNullOrEmpty(hint))
		{
			return hint ?? "";
		}
		string[] array = hint.Split('|');
		if (array.Length <= 3)
		{
			return hint;
		}
		if (array.Length < 5 || array[4].Length <= 0)
		{
			return string.Join("|", array, 0, 3);
		}
		InlineArray5<string> buffer = default;
		buffer[0] = array[0];
		buffer[1] = array[1];
		buffer[2] = array[2];
		buffer[3] = "";
		buffer[4] = array[4];
		return string.Join("|", (ReadOnlySpan<string?>)buffer);
	}

	public static string BuildCheckBody(IEnumerable<PanelCacheEntry> unknown)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		StringBuilder stringBuilder = new StringBuilder("{\"items\":[");
		int num = 0;
		foreach (PanelCacheEntry item in unknown ?? Enumerable.Empty<PanelCacheEntry>())
		{
			if (item != null && !item.Found && !string.IsNullOrWhiteSpace(item.CompositeId) && hashSet.Add(item.CompositeId))
			{
				if (num > 0)
				{
					stringBuilder.Append(',');
				}
				stringBuilder.Append("{\"id\":").Append(JsonSerializer.Serialize(item.CompositeId));
				if (IsJsonObject(item.FieldsJson))
				{
					stringBuilder.Append(",\"f\":").Append(item.FieldsJson);
				}
				stringBuilder.Append('}');
				if (++num >= 20)
				{
					break;
				}
			}
		}
		stringBuilder.Append("]}");
		if (num != 0)
		{
			return stringBuilder.ToString();
		}
		return "";
	}

	public static bool IsJsonObject(string s)
	{
		if (string.IsNullOrWhiteSpace(s) || s.Length > 1500)
		{
			return false;
		}
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(s);
			return jsonDocument.RootElement.ValueKind == JsonValueKind.Object;
		}
		catch (JsonException)
		{
			return false;
		}
	}
}
