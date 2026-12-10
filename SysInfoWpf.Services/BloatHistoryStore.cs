using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace SysInfoWpf.Services;

public static class BloatHistoryStore
{
	private static readonly JsonSerializerOptions WriteOpts = new JsonSerializerOptions
	{
		WriteIndented = true
	};

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static HistoryReadState Read<T>(string path, out List<T> list, out string error)
	{
		bool corrupt;
		return Read(path, out list, out error, out corrupt);
	}

	private static HistoryReadState Read<T>(string path, out List<T> list, out string error, out bool corrupt)
	{
		list = new List<T>();
		error = null;
		corrupt = false;
		string json;
		try
		{
			if (!File.Exists(path))
			{
				return HistoryReadState.Missing;
			}
			json = File.ReadAllText(path, Encoding.UTF8);
		}
		catch (Exception ex)
		{
			error = L("Không đọc được tệp lịch sử gỡ (" + ex.Message + ").", "Could not read the uninstall history file (" + ex.Message + ").");
			return HistoryReadState.Error;
		}
		try
		{
			List<T> list2 = JsonSerializer.Deserialize<List<T>>(json);
			if (list2 == null)
			{
				throw new JsonException("null");
			}
			list = list2;
			return HistoryReadState.Ok;
		}
		catch (Exception ex2) when (ex2 is JsonException || ex2 is NotSupportedException)
		{
			corrupt = true;
			error = L("Tệp lịch sử gỡ bị hỏng (JSON không hợp lệ).", "The uninstall history file is corrupted (invalid JSON).");
			return HistoryReadState.Error;
		}
	}

	public static bool Update<T>(string path, Func<List<T>, bool> change, out string error, Func<DateTime> now = null)
	{
		if (Read(path, out List<T> list, out error, out bool corrupt) == HistoryReadState.Error)
		{
			if (corrupt)
			{
				string text = path + ".bad-" + (now ?? ((Func<DateTime>)(() => DateTime.Now)))().ToString("yyyyMMdd-HHmmss");
				try
				{
					File.Move(path, text, overwrite: false);
					error = error + " " + L("Đã cất tệp cũ sang \"" + Path.GetFileName(text) + "\". Hãy thử lại thao tác.", "The old file was moved to \"" + Path.GetFileName(text) + "\". Please try again.");
				}
				catch (Exception ex)
				{
					error = error + " " + L("Không cất được tệp cũ (" + ex.Message + "); tệp được giữ nguyên.", "Could not move the old file aside (" + ex.Message + "); it was left unchanged.");
				}
			}
			else
			{
				error = error + " " + L("Tệp cũ được giữ nguyên, không ghi đè.", "The old file was left unchanged and not overwritten.");
			}
			return false;
		}
		if (!change(list))
		{
			return true;
		}
		string text2 = path + ".tmp";
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
			File.WriteAllText(text2, JsonSerializer.Serialize(list, WriteOpts), Encoding.UTF8);
			File.Move(text2, path, overwrite: true);
			return true;
		}
		catch (Exception ex2)
		{
			try
			{
				if (File.Exists(text2))
				{
					File.Delete(text2);
				}
			}
			catch
			{
			}
			error = L("Không ghi được tệp lịch sử gỡ (" + ex2.Message + ").", "Could not write the uninstall history file (" + ex2.Message + ").");
			return false;
		}
	}

	public static string IdentityKey(bool isAppx, string familyName, string fullName, string name, string publisher, string scope, string sid)
	{
		string text2;
		if (isAppx)
		{
			string text = familyName;
			if (string.IsNullOrWhiteSpace(text) && !string.IsNullOrWhiteSpace(fullName))
			{
				string[] array = fullName.Split('_');
				text = ((array.Length >= 5) ? (array[0] + "_" + array[^1]) : fullName);
			}
			text2 = "appx:" + (string.IsNullOrWhiteSpace(text) ? ("?name:" + name) : text);
		}
		else
		{
			text2 = "w32:" + name + "|" + publisher;
		}
		return (text2 + "|" + scope + "|" + sid).ToLowerInvariant();
	}
}
