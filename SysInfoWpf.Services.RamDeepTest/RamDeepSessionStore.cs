using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SysInfoWpf.Models.RamDeepTest;

namespace SysInfoWpf.Services.RamDeepTest;

public sealed class RamDeepSessionStore
{
	public enum ImportStatus
	{
		Imported,
		Duplicate,
		InvalidSchema,
		InvalidChecksum,
		InvalidJson
	}

	public sealed class ImportResult
	{
		public ImportStatus Status;

		public string Message = "";

		public RamDeepRun Run;
	}

	private readonly string _root;

	public static string DefaultRoot => Path.Combine(AppPaths.Local, "RamDeepTest");

	public string Root => _root;

	public RamDeepSessionStore()
		: this(DefaultRoot)
	{
	}

	public RamDeepSessionStore(string root)
	{
		_root = root;
	}

	private string RunPath(string sessionUuid)
	{
		return Path.Combine(_root, sessionUuid + ".run.json");
	}

	private string ReportPath(string sessionUuid)
	{
		return Path.Combine(_root, sessionUuid + ".report.json");
	}

	private string ReportHashPath(string sessionUuid)
	{
		return Path.Combine(_root, sessionUuid + ".report.sha256");
	}

	public void SaveRun(RamDeepRun run)
	{
		Directory.CreateDirectory(_root);
		run.UpdatedUtc = DateTime.UtcNow;
		File.WriteAllText(RunPath(run.SessionUuid), JsonSerializer.Serialize(run, new JsonSerializerOptions
		{
			WriteIndented = true
		}), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
	}

	public RamDeepRun LoadRun(string sessionUuid)
	{
		string path = RunPath(sessionUuid);
		if (!File.Exists(path))
		{
			return null;
		}
		return JsonSerializer.Deserialize<RamDeepRun>(File.ReadAllText(path, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)));
	}

	public List<RamDeepRun> ListRuns()
	{
		List<RamDeepRun> list = new List<RamDeepRun>();
		try
		{
			if (!Directory.Exists(_root))
			{
				return list;
			}
			string[] files = Directory.GetFiles(_root, "*.run.json");
			foreach (string path in files)
			{
				try
				{
					RamDeepRun ramDeepRun = JsonSerializer.Deserialize<RamDeepRun>(File.ReadAllText(path, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)));
					if (ramDeepRun != null)
					{
						list.Add(ramDeepRun);
					}
				}
				catch (Exception)
				{
				}
			}
		}
		catch (Exception)
		{
		}
		return list.OrderByDescending((RamDeepRun r) => r.CreatedUtc).ToList();
	}

	public void SaveReport(RamDeepReport report)
	{
		Directory.CreateDirectory(_root);
		string text = JsonSerializer.Serialize(report, new JsonSerializerOptions
		{
			WriteIndented = true
		});
		File.WriteAllText(ReportPath(report.SessionUuid), text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		File.WriteAllText(ReportHashPath(report.SessionUuid), Sha256Hex(text), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
	}

	public static string Sha256Hex(string text)
	{
		using SHA256 sHA = SHA256.Create();
		byte[] array = sHA.ComputeHash(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text));
		StringBuilder stringBuilder = new StringBuilder(array.Length * 2);
		byte[] array2 = array;
		foreach (byte b in array2)
		{
			stringBuilder.Append(b.ToString("x2"));
		}
		return stringBuilder.ToString();
	}

	public ImportResult ImportReportFile(string path)
	{
		if (!File.Exists(path))
		{
			return new ImportResult
			{
				Status = ImportStatus.InvalidJson,
				Message = "Không thấy file: " + path
			};
		}
		string text;
		try
		{
			text = File.ReadAllText(path, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		}
		catch (Exception ex)
		{
			return new ImportResult
			{
				Status = ImportStatus.InvalidJson,
				Message = "Không đọc được file: " + ex.Message
			};
		}
		RamDeepReport ramDeepReport;
		try
		{
			ramDeepReport = JsonSerializer.Deserialize<RamDeepReport>(text);
		}
		catch (Exception ex2)
		{
			return new ImportResult
			{
				Status = ImportStatus.InvalidJson,
				Message = "JSON không hợp lệ: " + ex2.Message
			};
		}
		if (ramDeepReport == null)
		{
			return new ImportResult
			{
				Status = ImportStatus.InvalidJson,
				Message = "JSON rỗng."
			};
		}
		if (ramDeepReport.SchemaVersion != 1)
		{
			return new ImportResult
			{
				Status = ImportStatus.InvalidSchema,
				Message = "schema_version không hỗ trợ: " + ramDeepReport.SchemaVersion
			};
		}
		if (!Guid.TryParse(ramDeepReport.SessionUuid, out var _))
		{
			return new ImportResult
			{
				Status = ImportStatus.InvalidSchema,
				Message = "session_uuid không phải Guid hợp lệ."
			};
		}
		string path2 = path + ".sha256";
		if (File.Exists(path2) && !string.Equals(File.ReadAllText(path2).Trim(), Sha256Hex(text), StringComparison.OrdinalIgnoreCase))
		{
			return new ImportResult
			{
				Status = ImportStatus.InvalidChecksum,
				Message = "Checksum không khớp — file đã hỏng hoặc bị sửa."
			};
		}
		RamDeepRun ramDeepRun = LoadRun(ramDeepReport.SessionUuid);
		if (ramDeepRun != null && File.Exists(ReportPath(ramDeepReport.SessionUuid)))
		{
			return new ImportResult
			{
				Status = ImportStatus.Duplicate,
				Message = "Báo cáo session này đã được nhập trước đó.",
				Run = ramDeepRun
			};
		}
		RamDeepRun ramDeepRun2 = ramDeepRun ?? new RamDeepRun
		{
			SessionUuid = ramDeepReport.SessionUuid,
			CreatedUtc = ramDeepReport.StartedUtc,
			Preset = ramDeepReport.Preset
		};
		ramDeepRun2.State = RamDeepSessionState.Completed;
		ramDeepRun2.Result = ramDeepReport.Result;
		ramDeepRun2.ErrorCount = ((ramDeepReport.Errors != null) ? ramDeepReport.Errors.Count : 0);
		ramDeepRun2.DroppedErrorCount = ramDeepReport.DroppedErrorCount;
		ramDeepRun2.Coverage = ramDeepReport.Coverage ?? new RamDeepCoverage();
		ramDeepRun2.IsTruncated = ramDeepReport.IsTruncated;
		ramDeepRun2.IsPartial = ramDeepReport.IsPartial;
		ramDeepRun2.ReportPath = ReportPath(ramDeepReport.SessionUuid);
		ramDeepRun2.Errors = ramDeepReport.Errors ?? new List<RamDeepErrorRecord>();
		ramDeepRun2.Notes.Add("Imported từ file: " + Path.GetFileName(path) + (File.Exists(path2) ? " (checksum OK)." : " (không có checksum — chỉ tin cậy khi file do chính CA05 xuất)."));
		SaveRun(ramDeepRun2);
		SaveReport(ramDeepReport);
		return new ImportResult
		{
			Status = ImportStatus.Imported,
			Message = "Đã nhập báo cáo session " + ramDeepReport.SessionUuid + ".",
			Run = ramDeepRun2
		};
	}
}
