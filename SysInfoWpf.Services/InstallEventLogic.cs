using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class InstallEventLogic
{
	public readonly struct SeedEvent(string kind, string version, string at)
	{
		public string Kind { get; } = kind;

		public string Version { get; } = version;

		public string At { get; } = at;
	}

	public const int MaxEvents = 20;

	private static readonly Regex JunkId = new Regex("^[0F\\-]*$|^(TO BE FILLED|DEFAULT|SYSTEM SERIAL|CHASSIS SERIAL|BASE BOARD SERIAL|NONE|N/A|NOT APPLICABLE|NOT SPECIFIED|O\\.E\\.M|OEM|INVALID|UNKNOWN|SERIAL|123456789|0123456789)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly HashSet<string> JunkUuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "03000200-0400-0500-0006-000700080009", "00020003-0004-0005-0006-000700080009", "12345678-1234-5678-90AB-CDDEEFAABBCC", "4C4C4544-0000-1000-8000-000000000000" };

	private static readonly Regex AtRx = new Regex("^\\d{4}-\\d{2}-\\d{2} \\d{2}:\\d{2}:\\d{2}$", RegexOptions.CultureInvariant);

	public static string ComputeMachineHash(string uuid, string serial, string model = "")
	{
		string text = Norm(uuid);
		string text2 = Norm(serial);
		if (JunkUuids.Contains(text))
		{
			text = "";
		}
		if (text.Length == 0 && text2.Length == 0)
		{
			return "";
		}
		string text3 = Regex.Replace((model ?? "").Trim().ToUpperInvariant(), "\\s+", " ");
		using (SHA256 sHA = SHA256.Create())
		{
			return Convert.ToHexString(sHA.ComputeHash(Encoding.UTF8.GetBytes("CA05-machine|" + text + "|" + text2 + "|" + text3)), 0, 16).ToLowerInvariant();
		}
		static string Norm(string v)
		{
			v = (v ?? "").Trim().ToUpperInvariant();
			if (v.Length >= 4 && !JunkId.IsMatch(v))
			{
				return v;
			}
			return "";
		}
	}

	public static SeedEvent? ParseSeedLine(string line)
	{
		string[] array = (line ?? "").Trim().TrimStart('\ufeff').Split('|');
		if (array[0] != "install" && array[0] != "update" && array[0] != "uninstall")
		{
			return null;
		}
		string text = ((array.Length > 1) ? Regex.Replace(array[1], "[^0-9A-Za-z.\\-]", "") : "");
		string at = ((array.Length > 2 && AtRx.IsMatch(array[2].Trim())) ? array[2].Trim() : "");
		return new SeedEvent(array[0], (text.Length > 32) ? text.Substring(0, 32) : text, at);
	}

	public static List<SeedEvent> ParseSeed(string text)
	{
		List<SeedEvent> list = new List<SeedEvent>();
		string[] array = (text ?? "").Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			SeedEvent? seedEvent = ParseSeedLine(array[i]);
			if (seedEvent.HasValue)
			{
				list.Add(seedEvent.Value);
			}
		}
		if (list.Count <= 20)
		{
			return list;
		}
		return list.GetRange(list.Count - 20, 20);
	}

	public static string FormatSeedLine(string kind, string version, DateTime localTime)
	{
		return kind + "|" + version + "|" + localTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
	}

	public static bool IsInstallEventsAck(string json)
	{
		if (string.IsNullOrWhiteSpace(json))
		{
			return false;
		}
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			JsonElement value;
			int value2;
			return jsonDocument.RootElement.ValueKind == JsonValueKind.Object && jsonDocument.RootElement.TryGetProperty("install_events_ok", out value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out value2) && value2 >= 0;
		}
		catch (JsonException)
		{
			return false;
		}
	}

	public static string RemoveSent(string current, string sent)
	{
		if (current == null)
		{
			current = "";
		}
		if (sent == null)
		{
			sent = "";
		}
		if (!current.StartsWith(sent, StringComparison.Ordinal))
		{
			return null;
		}
		string text = current.Substring(sent.Length);
		if (text.Trim().Length != 0)
		{
			return text.TrimStart(new char[2] { '\r', '\n' });
		}
		return "";
	}

	public static bool ShouldRecordSelfUpdate(string lastRunVersion, string currentVersion, bool installerSeedPresent)
	{
		string text = (lastRunVersion ?? "").Trim();
		string text2 = (currentVersion ?? "").Trim();
		if (!installerSeedPresent && text.Length > 0 && text2.Length > 0)
		{
			return !string.Equals(text, text2, StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}
}
