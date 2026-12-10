using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace SysInfoWpf.Services;

public static class FullCheckStore
{
	private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
	{
		WriteIndented = true,
		PropertyNameCaseInsensitive = true
	};

	public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SysInfo", "CheckHistory");

	public static void Save(FullCheckSession session)
	{
		if (session == null || session.Id == Guid.Empty)
		{
			throw new ArgumentException("Phiên kiểm tra không hợp lệ.");
		}
		if (session.Steps == null || session.Steps.Count > 100 || session.Steps.Any((FullCheckStep step) => step == null || !Enum.IsDefined(typeof(CheckVerdict), step.Verdict)))
		{
			throw new InvalidDataException("Danh sách kiểm tra không hợp lệ.");
		}
		if (IsEmptySession(session))
		{
			return;
		}
		session.DeviceLabel = Trim(session.DeviceLabel, 100);
		session.Technician = Trim(session.Technician, 80);
		foreach (FullCheckStep step in session.Steps)
		{
			step.Notes = Trim(step.Notes, 1500);
		}
		session.UpdatedAt = DateTimeOffset.Now;
		Directory.CreateDirectory(Folder);
		string destFileName = Path.Combine(Folder, session.Id.ToString("N") + ".json");
		string text = Path.Combine(Folder, session.Id.ToString("N") + "." + Guid.NewGuid().ToString("N") + ".tmp");
		try
		{
			File.WriteAllText(text, JsonSerializer.Serialize(session, JsonOptions), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			File.Move(text, destFileName, overwrite: true);
		}
		finally
		{
			if (File.Exists(text))
			{
				File.Delete(text);
			}
		}
	}

	public static List<FullCheckSession> Recent(int count = 25)
	{
		List<FullCheckSession> list = new List<FullCheckSession>();
		if (!Directory.Exists(Folder))
		{
			return list;
		}
		foreach (FileInfo item in (from f in new DirectoryInfo(Folder).EnumerateFiles("*.json")
			orderby f.LastWriteTimeUtc descending
			select f).Take(Math.Clamp(count, 1, 100)))
		{
			try
			{
				if (item.Length <= 200000)
				{
					FullCheckSession fullCheckSession = JsonSerializer.Deserialize<FullCheckSession>(File.ReadAllText(item.FullName, Encoding.UTF8), JsonOptions);
					if (fullCheckSession != null && fullCheckSession.Id.ToString("N") == Path.GetFileNameWithoutExtension(item.Name) && fullCheckSession.Steps != null && fullCheckSession.Steps.Count <= 100 && fullCheckSession.Steps.All((FullCheckStep step) => step != null && Enum.IsDefined(typeof(CheckVerdict), step.Verdict)))
					{
						list.Add(fullCheckSession);
					}
				}
			}
			catch (Exception)
			{
			}
		}
		return list;
	}

	public static void Delete(Guid sessionId)
	{
		if (sessionId == Guid.Empty)
		{
			throw new ArgumentException("ID phiên không hợp lệ.");
		}
		string path = Path.Combine(Folder, sessionId.ToString("N") + ".json");
		if (File.Exists(path))
		{
			File.Delete(path);
		}
	}

	private static bool IsEmptySession(FullCheckSession session)
	{
		if (session.Finished == 0 && session.BatteryHealth == null && string.IsNullOrWhiteSpace(session.Technician) && (string.IsNullOrWhiteSpace(session.DeviceLabel) || session.DeviceLabel.Trim() == "Laptop / PC"))
		{
			return session.Steps.All((FullCheckStep step) => string.IsNullOrWhiteSpace(step.Notes));
		}
		return false;
	}

	private static string Trim(string value, int max)
	{
		return (value ?? "").Trim().Substring(0, Math.Min((value ?? "").Trim().Length, max));
	}
}
