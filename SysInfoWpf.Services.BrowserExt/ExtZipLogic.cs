using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.BrowserExt;

public static class ExtZipLogic
{
	public const string Manifest = "manifest.json";

	public const int MaxEntries = 5000;

	public const long MaxUnpackedBytes = 314572800L;

	public static string DefaultRoot()
	{
		string pathRoot = Path.GetPathRoot(Environment.SystemDirectory);
		return Path.Combine((pathRoot != null && pathRoot.Length > 0) ? pathRoot : "C:\\", "CA05", "Extensions");
	}

	public static DirectorySecurity ExtensionsSecurity()
	{
		DirectorySecurity directorySecurity = SecureDirs.AdminOnlySecurity();
		using WindowsIdentity windowsIdentity = WindowsIdentity.GetCurrent();
		directorySecurity.AddAccessRule(new FileSystemAccessRule(windowsIdentity.User, FileSystemRights.ReadAndExecute, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
		return directorySecurity;
	}

	public static string FolderFor(string root, BrowserExtension e)
	{
		string text = e?.Id ?? "";
		if (text.Length == 0 || text.Contains("..") || text.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || string.IsNullOrEmpty(root))
		{
			return "";
		}
		return Path.Combine(root, text);
	}

	public static string InstalledVersion(string folder)
	{
		try
		{
			string text = Path.Combine(folder ?? "", "manifest.json");
			if (string.IsNullOrEmpty(folder) || !File.Exists(text) || new FileInfo(text).Length > 1048576)
			{
				return null;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(text), new JsonDocumentOptions
			{
				AllowTrailingCommas = true,
				CommentHandling = JsonCommentHandling.Skip
			});
			JsonElement value;
			return (jsonDocument.RootElement.ValueKind == JsonValueKind.Object && jsonDocument.RootElement.TryGetProperty("version", out value) && value.ValueKind == JsonValueKind.String) ? (value.GetString() ?? "").Trim() : "";
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException || ex is JsonException) ? true : false)
		{
			return null;
		}
	}

	public static bool NewerAvailable(string installed, string zipVersion)
	{
		if (installed != null && !string.IsNullOrEmpty(zipVersion))
		{
			return BrowserProfileScan.CompareVersion(zipVersion, (installed.Length > 0) ? installed : "0") > 0;
		}
		return false;
	}

	public static ExtZipState StateOf(string folder, string zipVersion)
	{
		string text = InstalledVersion(folder);
		if (text != null)
		{
			if (!NewerAvailable(text, zipVersion))
			{
				return ExtZipState.Installed;
			}
			return ExtZipState.UpdateAvailable;
		}
		return ExtZipState.NotInstalled;
	}

	public static bool VerifyFile(string path, long size, string sha256)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(path);
			if (!fileInfo.Exists || fileInfo.Length != size)
			{
				return false;
			}
			using FileStream source = File.OpenRead(path);
			return Convert.ToHexString(SHA256.HashData(source)).Equals(sha256 ?? "", StringComparison.OrdinalIgnoreCase);
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
			return false;
		}
	}

	public static string SafeEntryPath(string fullName)
	{
		string text = (fullName ?? "").Replace('/', '\\');
		if (text.Length == 0 || text.Length > 400 || text[0] == '\\' || text.Contains(':') || text.IndexOf('\0') >= 0 || Path.IsPathRooted(text))
		{
			return null;
		}
		string[] array = text.TrimEnd('\\').Split('\\');
		if (array.Any((string p) => p.Length == 0 || p == "." || p == ".." || p.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || (p.EndsWith(".", StringComparison.Ordinal) && p.Trim('.').Length == 0)))
		{
			return null;
		}
		return string.Join("\\", array);
	}

	public static string FindManifestRoot(string dir)
	{
		if (File.Exists(Path.Combine(dir, "manifest.json")))
		{
			return dir;
		}
		List<string> list = (from d in Directory.EnumerateDirectories(dir)
			where File.Exists(Path.Combine(d, "manifest.json"))
			select d).ToList();
		if (list.Count != 1)
		{
			return null;
		}
		return list[0];
	}

	public static ExtZipResult Extract(string zipPath, string dest)
	{
		if (string.IsNullOrEmpty(dest))
		{
			return ExtZipResult.Fail("Tên tiện ích không hợp lệ.", "Invalid extension name.");
		}
		string directoryName = Path.GetDirectoryName(Path.GetFullPath(dest));
		string text = Path.Combine(directoryName, "." + Path.GetFileName(dest) + ".tmp-" + Guid.NewGuid().ToString("N").Substring(0, 8));
		try
		{
			Directory.CreateDirectory(directoryName);
			using (ZipArchive zipArchive = ZipFile.OpenRead(zipPath))
			{
				if (zipArchive.Entries.Count == 0 || zipArchive.Entries.Count > 5000)
				{
					return ExtZipResult.Fail("Tệp ZIP rỗng hoặc quá nhiều tệp.", "The ZIP is empty or has too many files.");
				}
				long num = 0L;
				foreach (ZipArchiveEntry entry in zipArchive.Entries)
				{
					if (SafeEntryPath(entry.FullName) == null)
					{
						return ExtZipResult.Fail("Tệp ZIP có đường dẫn không an toàn — đã dừng.", "The ZIP contains an unsafe path — stopped.");
					}
					num += entry.Length;
					if (num > 314572800)
					{
						return ExtZipResult.Fail("Tệp ZIP giải nén ra quá lớn — đã dừng.", "The ZIP unpacks too large — stopped.");
					}
				}
				string value = Path.GetFullPath(text) + Path.DirectorySeparatorChar;
				Directory.CreateDirectory(text);
				foreach (ZipArchiveEntry entry2 in zipArchive.Entries)
				{
					string path = SafeEntryPath(entry2.FullName);
					string fullPath = Path.GetFullPath(Path.Combine(text, path));
					if (!fullPath.StartsWith(value, StringComparison.OrdinalIgnoreCase))
					{
						return ExtZipResult.Fail("Tệp ZIP có đường dẫn không an toàn — đã dừng.", "The ZIP contains an unsafe path — stopped.");
					}
					if (entry2.FullName.EndsWith("/", StringComparison.Ordinal) || entry2.FullName.EndsWith("\\", StringComparison.Ordinal))
					{
						Directory.CreateDirectory(fullPath);
						continue;
					}
					Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
					entry2.ExtractToFile(fullPath, overwrite: true);
				}
			}
			string text2 = FindManifestRoot(text);
			if (text2 == null)
			{
				return ExtZipResult.Fail("Tệp ZIP không có manifest.json của tiện ích.", "The ZIP has no extension manifest.json.");
			}
			if (Directory.Exists(dest))
			{
				Directory.Delete(dest, recursive: true);
			}
			Directory.Move(text2, dest);
			return new ExtZipResult(Ok: true, dest, "", "");
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException || ex is NotSupportedException) ? true : false)
		{
			return ExtZipResult.Fail("Không giải nén được tiện ích (thư mục đang bị khoá hoặc ZIP hỏng).", "Could not unpack the extension (folder locked or ZIP damaged).");
		}
		finally
		{
			try
			{
				if (Directory.Exists(text))
				{
					Directory.Delete(text, recursive: true);
				}
			}
			catch (Exception ex2) when ((ex2 is IOException || ex2 is UnauthorizedAccessException) ? true : false)
			{
			}
		}
	}

	public static bool Remove(string folder)
	{
		try
		{
			if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
			{
				Directory.Delete(folder, recursive: true);
			}
			return !Directory.Exists(folder ?? "");
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
			return false;
		}
	}

	public static async Task DownloadAsync(HttpClient http, string url, string path, long maxBytes, CancellationToken ct)
	{
		using HttpResponseMessage resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(continueOnCapturedContext: false);
		resp.EnsureSuccessStatusCode();
		long? contentLength = resp.Content.Headers.ContentLength;
		if (contentLength.HasValue)
		{
			long valueOrDefault = contentLength.GetValueOrDefault();
			if (valueOrDefault > maxBytes)
			{
				throw new InvalidDataException("too large");
			}
		}
		await using Stream src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		await using FileStream dst = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
		byte[] buf = new byte[81920];
		long total = 0L;
		int num;
		while ((num = await src.ReadAsync(buf, ct).ConfigureAwait(continueOnCapturedContext: false)) > 0)
		{
			total += num;
			if (total > maxBytes)
			{
				throw new InvalidDataException("too large");
			}
			await dst.WriteAsync(buf.AsMemory(0, num), ct).ConfigureAwait(continueOnCapturedContext: false);
		}
	}

	public static async Task<ExtZipResult> InstallAsync(BrowserExtension e, string root, string tempDir, Func<string, string, long, CancellationToken, Task> download, CancellationToken ct)
	{
		if (e == null || !e.HasZip)
		{
			return ExtZipResult.Fail("Tiện ích không có bản ZIP.", "The extension has no ZIP package.");
		}
		string dest = FolderFor(root, e);
		if (dest.Length == 0)
		{
			return ExtZipResult.Fail("Tên tiện ích không hợp lệ.", "Invalid extension name.");
		}
		if (string.Equals(Path.GetFullPath(root), Path.GetFullPath(DefaultRoot()), StringComparison.OrdinalIgnoreCase) && SecureDirs.EnsureDir(root, ExtensionsSecurity()) == null)
		{
			return ExtZipResult.Fail("Không khoá được quyền thư mục tiện ích (cần quyền Administrator) — đã dừng.", "Could not lock the extensions folder permissions (Administrator required) — stopped.");
		}
		Directory.CreateDirectory(tempDir);
		string zip = Path.Combine(tempDir, "ext-" + e.Id + "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".zip");
		try
		{
			try
			{
				await download(e.ZipUrl, zip, e.ZipSize, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception ex) when ((ex is HttpRequestException || ex is IOException || ex is InvalidDataException || ex is TaskCanceledException || ex is UnauthorizedAccessException) ? true : false)
			{
				return ExtZipResult.Fail("Không tải được tệp ZIP của tiện ích (kiểm tra mạng).", "Could not download the extension ZIP (check the connection).");
			}
			FileStream fileStream = null;
			try
			{
				fileStream = new FileStream(zip, FileMode.Open, FileAccess.Read, FileShare.Read);
			}
			catch (Exception ex2) when ((ex2 is IOException || ex2 is UnauthorizedAccessException) ? true : false)
			{
			}
			using (fileStream)
			{
				if (fileStream == null || !VerifyFile(zip, e.ZipSize, e.ZipSha256))
				{
					return ExtZipResult.Fail("Tệp ZIP tải về sai mã kiểm tra (sha256) hoặc sai dung lượng — đã dừng, không giải nén.", "The downloaded ZIP has the wrong checksum (sha256) or size — stopped, nothing unpacked.");
				}
				return Extract(zip, dest);
			}
		}
		finally
		{
			try
			{
				if (File.Exists(zip))
				{
					File.Delete(zip);
				}
			}
			catch (Exception ex3) when ((ex3 is IOException || ex3 is UnauthorizedAccessException) ? true : false)
			{
			}
		}
	}
}
