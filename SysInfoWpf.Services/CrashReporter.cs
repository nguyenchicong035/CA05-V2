using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class CrashReporter
{
	private const int MaxPending = 30;

	private const int MaxStackChars = 12000;

	private static readonly ConcurrentDictionary<string, byte> Seen = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);

	[ThreadStatic]
	private static bool _inCapture;

	public static IReadOnlyList<string> Dirs => new string[2]
	{
		Path.Combine(AppPaths.Common, "crash"),
		Path.Combine(AppPaths.Local, "crash")
	};

	public static string OverrideDir { get; set; }

	private static IEnumerable<string> SearchDirs()
	{
		if (!string.IsNullOrEmpty(OverrideDir))
		{
			yield return OverrideDir;
			yield break;
		}
		foreach (string dir in Dirs)
		{
			yield return dir;
		}
	}

	public static string Sanitize(string s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return s ?? "";
		}
		string text = SecretRedactor.Scrub(s);
		try
		{
			string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
			if (!string.IsNullOrEmpty(folderPath) && folderPath.Length > 3)
			{
				text = text.Replace(folderPath, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
			}
			text = Regex.Replace(text, "(?i)([A-Z]:\\\\Users\\\\)[^\\\\\"'\\s]+", "$1%USER%");
			text = Regex.Replace(text, "(?i)(/home/|/Users/)[^/\"'\\s]+", "$1%USER%");
			string userName = Environment.UserName;
			if (!string.IsNullOrEmpty(userName) && userName.Length >= 3)
			{
				text = Regex.Replace(text, "(?i)\\b" + Regex.Escape(userName) + "\\b", "%USER%");
			}
			string machineName = Environment.MachineName;
			if (!string.IsNullOrEmpty(machineName) && machineName.Length >= 3)
			{
				text = Regex.Replace(text, "(?i)\\b" + Regex.Escape(machineName) + "\\b", "%MACHINE%");
			}
		}
		catch (Exception)
		{
		}
		return text;
	}

	private static string LocalKey(Exception ex)
	{
		IEnumerable<string> values = (from l in (ex.StackTrace ?? "").Split('\n')
			select Regex.Replace(l.Trim(), "\\s+in\\s+.*$", "") into l
			where l.Length > 0
			select l).Take(3);
		return ex.GetType().FullName + "|" + string.Join("|", values);
	}

	private static string AppVersion()
	{
		try
		{
			Assembly assembly = Assembly.GetEntryAssembly() ?? typeof(CrashReporter).Assembly;
			string text = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
			if (!string.IsNullOrEmpty(text))
			{
				int num = text.IndexOf('+');
				return (num > 0) ? text.Substring(0, num) : text;
			}
			return assembly.GetName().Version?.ToString(3) ?? "";
		}
		catch (Exception)
		{
			return "";
		}
	}

	public static void Capture(Exception ex, string source, bool fatal)
	{
		if (ex == null || _inCapture)
		{
			return;
		}
		_inCapture = true;
		try
		{
			Exception ex2 = ((ex is AggregateException ex3 && ex3.InnerExceptions.Count == 1) ? ex3.InnerExceptions[0] : ex);
			if (!Seen.TryAdd(LocalKey(ex2), 0) && !fatal)
			{
				return;
			}
			string text = ex2.ToString();
			if (text.Length > 12000)
			{
				text = text.Substring(0, 12000) + "\n...(cắt bớt)";
			}
			string contents = JsonSerializer.Serialize(new Dictionary<string, object>
			{
				["type"] = ex2.GetType().FullName ?? ex2.GetType().Name,
				["message"] = Sanitize(ex2.Message ?? ""),
				["stack"] = Sanitize(text),
				["source"] = source ?? "",
				["fatal"] = fatal,
				["time"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
				["app_version"] = AppVersion()
			});
			foreach (string item in SearchDirs())
			{
				try
				{
					Directory.CreateDirectory(item);
					if (Directory.GetFiles(item, "*.json").Length < 30)
					{
						string text2 = Path.Combine(item, DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture) + "_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json");
						File.WriteAllText(text2 + ".tmp", contents, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
						File.Move(text2 + ".tmp", text2, overwrite: true);
					}
					break;
				}
				catch (IOException)
				{
				}
				catch (UnauthorizedAccessException)
				{
				}
			}
		}
		catch (Exception)
		{
		}
		finally
		{
			_inCapture = false;
		}
	}

	public static List<string> Pending(int n)
	{
		List<string> list = new List<string>();
		foreach (string item in SearchDirs())
		{
			try
			{
				if (Directory.Exists(item))
				{
					list.AddRange(Directory.GetFiles(item, "*.json").OrderBy((string f) => f, StringComparer.Ordinal));
				}
			}
			catch (IOException)
			{
			}
			catch (UnauthorizedAccessException)
			{
			}
		}
		return list.Take(n).ToList();
	}

	public static Dictionary<string, object> Read(string path)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(path);
			if (!fileInfo.Exists || fileInfo.Length == 0L || fileInfo.Length > 65536)
			{
				TryDelete(path);
				return null;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
			JsonElement r = jsonDocument.RootElement;
			if (r.ValueKind != JsonValueKind.Object)
			{
				TryDelete(path);
				return null;
			}
			bool flag = r.TryGetProperty("fatal", out var value) && value.ValueKind == JsonValueKind.True;
			return new Dictionary<string, object>
			{
				["type"] = s("type"),
				["message"] = s("message"),
				["stack"] = s("stack"),
				["source"] = s("source"),
				["fatal"] = flag,
				["time"] = s("time"),
				["app_version"] = s("app_version")
			};
			string s(string k)
			{
				if (!r.TryGetProperty(k, out var value2) || value2.ValueKind != JsonValueKind.String)
				{
					return "";
				}
				return value2.GetString();
			}
		}
		catch (JsonException)
		{
			TryDelete(path);
			return null;
		}
		catch (IOException)
		{
			return null;
		}
		catch (UnauthorizedAccessException)
		{
			return null;
		}
	}

	public static void TryDelete(string path)
	{
		try
		{
			File.Delete(path);
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
	}
}
