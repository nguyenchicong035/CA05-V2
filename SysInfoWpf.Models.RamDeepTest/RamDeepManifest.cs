using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Models.RamDeepTest;

public sealed class RamDeepManifest
{
	public const int CurrentSchemaVersion = 1;

	public const int MaxAlgorithmEntries = 64;

	public const long MaxManifestBytes = 1048576L;

	[JsonPropertyName("schema_version")]
	public int SchemaVersion { get; set; } = 1;

	[JsonPropertyName("session_uuid")]
	public string SessionUuid { get; set; } = "";

	[JsonPropertyName("engine_version")]
	public string EngineVersion { get; set; } = "";

	[JsonPropertyName("preset")]
	public string Preset { get; set; } = "";

	[JsonPropertyName("seed")]
	public ulong Seed { get; set; }

	[JsonPropertyName("algorithms")]
	public List<RamDeepAlgorithmRef> Algorithms { get; set; } = new List<RamDeepAlgorithmRef>();

	[JsonPropertyName("pass_budget")]
	public int PassBudget { get; set; } = 1;

	[JsonPropertyName("time_budget_minutes")]
	public int? TimeBudgetMinutes { get; set; }

	[JsonPropertyName("worker_policy")]
	public string WorkerPolicy { get; set; } = "";

	[JsonPropertyName("cache_policy")]
	public string CachePolicy { get; set; } = "";

	[JsonPropertyName("stop_policy")]
	public string StopPolicy { get; set; } = "";

	[JsonPropertyName("report_location")]
	public string ReportLocation { get; set; } = "";

	[JsonPropertyName("boot_target_identity")]
	public string BootTargetIdentity { get; set; } = "";

	[JsonPropertyName("created_utc")]
	public DateTime CreatedUtc { get; set; }

	[JsonPropertyName("checksum_sha256")]
	public string ChecksumSha256 { get; set; } = "";

	public static JsonSerializerOptions JsonOptions => new JsonSerializerOptions
	{
		WriteIndented = true
	};

	public string ComputeChecksum()
	{
		RamDeepManifest ramDeepManifest = (RamDeepManifest)MemberwiseClone();
		ramDeepManifest.ChecksumSha256 = "";
		string s = JsonSerializer.Serialize(ramDeepManifest, JsonOptions);
		using SHA256 sHA = SHA256.Create();
		byte[] array = sHA.ComputeHash(Encoding.UTF8.GetBytes(s));
		StringBuilder stringBuilder = new StringBuilder(array.Length * 2);
		byte[] array2 = array;
		foreach (byte b in array2)
		{
			stringBuilder.Append(b.ToString("x2"));
		}
		return stringBuilder.ToString();
	}

	public void Seal()
	{
		CreatedUtc = DateTime.UtcNow;
		ChecksumSha256 = ComputeChecksum();
	}

	public (bool Ok, string Error) Validate()
	{
		if (SchemaVersion != 1)
		{
			return (Ok: false, Error: "schema_version không hỗ trợ: " + SchemaVersion);
		}
		if (!Guid.TryParse(SessionUuid, out var _))
		{
			return (Ok: false, Error: "session_uuid không phải Guid hợp lệ.");
		}
		if (string.IsNullOrWhiteSpace(EngineVersion))
		{
			return (Ok: false, Error: "engine_version trống.");
		}
		if (Algorithms == null || Algorithms.Count == 0)
		{
			return (Ok: false, Error: "algorithms trống.");
		}
		if (Algorithms.Count > 64)
		{
			return (Ok: false, Error: "algorithms vượt giới hạn " + 64 + " entry.");
		}
		if (PassBudget < 1 || PassBudget > 100)
		{
			return (Ok: false, Error: "pass_budget ngoài range 1..100.");
		}
		if (TimeBudgetMinutes.HasValue && (TimeBudgetMinutes < 1 || TimeBudgetMinutes > 1440))
		{
			return (Ok: false, Error: "time_budget_minutes ngoài range 1..1440.");
		}
		if (string.IsNullOrWhiteSpace(ReportLocation))
		{
			return (Ok: false, Error: "report_location trống.");
		}
		if (string.IsNullOrWhiteSpace(BootTargetIdentity))
		{
			return (Ok: false, Error: "boot_target_identity trống.");
		}
		if (!string.Equals(ChecksumSha256, ComputeChecksum(), StringComparison.OrdinalIgnoreCase))
		{
			return (Ok: false, Error: "checksum không khớp — manifest đã hỏng hoặc bị sửa.");
		}
		return (Ok: true, Error: "");
	}
}
