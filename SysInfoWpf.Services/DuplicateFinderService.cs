using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualBasic.FileIO;

namespace SysInfoWpf.Services;

public static class DuplicateFinderService
{
	private sealed class FileEntry
	{
		public string Path;

		public long Size;

		public DateTime LastWrite;
	}

	public sealed class RecycleResult
	{
		public int Deleted { get; set; }

		public int Skipped { get; set; }

		public List<string> Warnings { get; } = new List<string>();

		public List<string> DeletedPaths { get; } = new List<string>();
	}

	private const FileAttributes CloudOnlyAttributes = (FileAttributes)4460544;

	private static readonly string[] ExcludedFolderNames = new string[12]
	{
		"$recycle.bin", "system volume information", "windows", "program files", "program files (x86)", "programdata", "appdata", "node_modules", ".git", ".vs",
		"recovery", "perflogs"
	};

	private static readonly ConcurrentDictionary<string, (long Size, DateTime LastWrite)> ScanStamps = new ConcurrentDictionary<string, (long, DateTime)>(StringComparer.OrdinalIgnoreCase);

	public static async Task<List<DuplicateFileGroup>> ScanDuplicatesAsync(string rootPath, long minBytes, CancellationToken ct, IProgress<DuplicateScanProgress> progress)
	{
		return await Task.Run(() =>
		{
			List<FileEntry> list = new List<FileEntry>();
			long scanned = 0L;
			CollectFiles(rootPath, minBytes, ct, list, () =>
			{
				scanned++;
				if (scanned % 200 == 0L)
				{
					progress?.Report(new DuplicateScanProgress
					{
						CurrentStatus = $"Đang thu thập danh sách tệp... ({scanned:N0} tệp)",
						FilesScanned = scanned,
						GroupsFound = 0,
						PotentialWasteBytes = 0L
					});
				}
			});
			List<DuplicateFileGroup> list2 = new List<DuplicateFileGroup>();
			List<IGrouping<long, FileEntry>> list3 = (from x in list
				group x by x.Size into g
				where g.Count() > 1
				select g).ToList();
			int num = 0;
			foreach (IGrouping<long, FileEntry> item2 in list3)
			{
				ct.ThrowIfCancellationRequested();
				num++;
				IEnumerable<IEnumerable<FileEntry>> enumerable;
				if (item2.Key > 65536)
				{
					List<(string, FileEntry)> list4 = new List<(string, FileEntry)>();
					foreach (FileEntry item3 in item2)
					{
						ct.ThrowIfCancellationRequested();
						string item;
						try
						{
							item = ComputeQuickEdgeHash(item3.Path, item2.Key);
						}
						catch
						{
							continue;
						}
						list4.Add((item, item3));
					}
					enumerable = (from g in list4.GroupBy(((string QuickKey, FileEntry Entry) x) => x.QuickKey, ((string QuickKey, FileEntry Entry) x) => x.Entry, StringComparer.OrdinalIgnoreCase)
						where g.Count() > 1
						select g).Select((Func<IGrouping<string, FileEntry>, IEnumerable<FileEntry>>)((IGrouping<string, FileEntry> g) => g));
				}
				else
				{
					enumerable = new IEnumerable<FileEntry>[1] { item2 };
				}
				foreach (IEnumerable<FileEntry> item4 in enumerable)
				{
					Dictionary<string, List<FileEntry>> dictionary = new Dictionary<string, List<FileEntry>>(StringComparer.OrdinalIgnoreCase);
					foreach (FileEntry item5 in item4)
					{
						ct.ThrowIfCancellationRequested();
						string key;
						try
						{
							key = ComputeFileHash(item5.Path);
						}
						catch
						{
							continue;
						}
						if (!dictionary.TryGetValue(key, out var value))
						{
							value = (dictionary[key] = new List<FileEntry>());
						}
						value.Add(item5);
					}
					foreach (KeyValuePair<string, List<FileEntry>> item6 in dictionary)
					{
						if (item6.Value.Count >= 2)
						{
							foreach (FileEntry item7 in item6.Value)
							{
								RememberStamp(item7);
							}
							List<DuplicateFileItem> files = item6.Value.OrderByDescending((FileEntry x) => x.LastWrite).Select((FileEntry x, int idx) => new DuplicateFileItem
							{
								FullPath = x.Path,
								LastModified = x.LastWrite,
								IsOriginal = (idx == 0),
								IsMarkedForDeletion = (idx > 0)
							}).ToList();
							list2.Add(new DuplicateFileGroup
							{
								Hash = item6.Key,
								FileSize = item2.Key,
								Files = files
							});
						}
					}
				}
				if (num % 10 == 0)
				{
					progress?.Report(new DuplicateScanProgress
					{
						CurrentStatus = $"Đang đối chiếu SHA-256 ({num}/{list3.Count} cụm kích thước)...",
						FilesScanned = scanned,
						GroupsFound = list2.Count,
						PotentialWasteBytes = list2.Sum((DuplicateFileGroup g) => g.WastedBytes)
					});
				}
			}
			list2 = list2.OrderByDescending((DuplicateFileGroup g) => g.WastedBytes).ToList();
			for (int num2 = 0; num2 < list2.Count; num2++)
			{
				list2[num2].GroupId = num2 + 1;
			}
			progress?.Report(new DuplicateScanProgress
			{
				CurrentStatus = ((list2.Count == 0) ? $"Quét xong {scanned:N0} tệp: không phát hiện tệp trùng lặp nào." : $"Quét xong: phát hiện {list2.Count} nhóm trùng lặp (đã tự động đánh dấu giữ lại 1 bản mới nhất mỗi nhóm), có thể giải phóng {StorageToolsService.FormatBytes(list2.Sum((DuplicateFileGroup g) => g.WastedBytes))}."),
				FilesScanned = scanned,
				GroupsFound = list2.Count,
				PotentialWasteBytes = list2.Sum((DuplicateFileGroup g) => g.WastedBytes)
			});
			return list2;
		}, ct);
	}

	public static async Task<List<StaleLargeFileItem>> ScanStaleLargeFilesAsync(string rootPath, long minBytes, int minDays, CancellationToken ct, IProgress<string> progress)
	{
		return await Task.Run(() =>
		{
			List<FileEntry> list = new List<FileEntry>();
			long scanned = 0L;
			CollectFiles(rootPath, minBytes, ct, list, () =>
			{
				scanned++;
				if (scanned % 400 == 0L)
				{
					progress?.Report($"Đang quét... ({scanned:N0} tệp đã kiểm tra)");
				}
			});
			DateTime cutoff = DateTime.Now.AddDays(-minDays);
			DateTime now = DateTime.Now;
			foreach (FileEntry item in list)
			{
				if (item.LastWrite <= cutoff)
				{
					RememberStamp(item);
				}
			}
			List<StaleLargeFileItem> list2 = (from x in list
				where x.LastWrite <= cutoff
				orderby x.Size descending
				select new StaleLargeFileItem
				{
					FullPath = x.Path,
					FileName = Path.GetFileName(x.Path),
					DirectoryPath = Path.GetDirectoryName(x.Path),
					SizeBytes = x.Size,
					LastModified = x.LastWrite,
					DaysInactive = Math.Max(0, (int)(now - x.LastWrite).TotalDays),
					IsSelected = false
				}).ToList();
			progress?.Report((list2.Count == 0) ? $"Quét xong {scanned:N0} tệp: không có tệp lớn lâu không dùng nào." : $"Quét xong: tìm thấy {list2.Count} tệp lớn bỏ quên, tổng dung lượng {StorageToolsService.FormatBytes(list2.Sum((StaleLargeFileItem x) => x.SizeBytes))}.");
			return list2;
		}, ct);
	}

	private static void RememberStamp(FileEntry e)
	{
		ScanStamps[e.Path] = (e.Size, e.LastWrite);
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static int DeleteFilesToRecycleBin(IEnumerable<string> paths)
	{
		return DeleteFilesToRecycleBinEx(paths).Deleted;
	}

	public static RecycleResult DeleteFilesToRecycleBinEx(IEnumerable<string> paths, bool allowPermanentDelete = false)
	{
		RecycleResult recycleResult = new RecycleResult();
		if (paths == null)
		{
			return recycleResult;
		}
		foreach (string path in paths)
		{
			try
			{
				if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
				{
					FileInfo fileInfo = new FileInfo(path);
					if (ScanStamps.TryGetValue(path, out (long, DateTime) value) && (fileInfo.Length != value.Item1 || fileInfo.LastWriteTime != value.Item2))
					{
						recycleResult.Skipped++;
						recycleResult.Warnings.Add(L("Bỏ qua (tệp đã thay đổi sau khi quét): " + path, "Skipped (file changed since the scan): " + path));
						continue;
					}
					if (!HasRecycleBin(path) && !allowPermanentDelete)
					{
						recycleResult.Skipped++;
						recycleResult.Warnings.Add(L("Bỏ qua (ổ không có Thùng rác — sẽ bị xóa vĩnh viễn): " + path, "Skipped (drive has no Recycle Bin — would be deleted permanently): " + path));
						continue;
					}
					FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
					ScanStamps.TryRemove(path, out (long, DateTime) _);
					recycleResult.Deleted++;
					recycleResult.DeletedPaths.Add(path);
				}
			}
			catch (Exception ex)
			{
				recycleResult.Warnings.Add(L("Không xóa được " + path + ": " + ex.Message, "Could not delete " + path + ": " + ex.Message));
			}
		}
		return recycleResult;
	}

	internal static bool HasRecycleBin(string path)
	{
		try
		{
			if (path.StartsWith("\\\\", StringComparison.Ordinal))
			{
				return false;
			}
			string pathRoot = Path.GetPathRoot(Path.GetFullPath(path));
			if (string.IsNullOrEmpty(pathRoot))
			{
				return false;
			}
			return new DriveInfo(pathRoot).DriveType == DriveType.Fixed;
		}
		catch
		{
			return false;
		}
	}

	private static bool ShouldSkipDirectory(string dirPath, string rootPath)
	{
		if (string.Equals(dirPath, rootPath, StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		string fileName = Path.GetFileName(dirPath.TrimEnd(new char[2]
		{
			Path.DirectorySeparatorChar,
			Path.AltDirectorySeparatorChar
		}));
		if (string.IsNullOrEmpty(fileName))
		{
			return false;
		}
		string[] excludedFolderNames = ExcludedFolderNames;
		foreach (string b in excludedFolderNames)
		{
			if (string.Equals(fileName, b, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		return false;
	}

	private static void CollectFiles(string root, long minBytes, CancellationToken ct, List<FileEntry> output, Action onFile)
	{
		if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
		{
			return;
		}
		Stack<string> stack = new Stack<string>();
		stack.Push(root);
		while (stack.Count > 0)
		{
			ct.ThrowIfCancellationRequested();
			string text = stack.Pop();
			if (ShouldSkipDirectory(text, root))
			{
				continue;
			}
			IEnumerable<string> enumerable = null;
			IEnumerable<string> enumerable2 = null;
			try
			{
				enumerable = Directory.EnumerateFiles(text);
			}
			catch
			{
				continue;
			}
			try
			{
				enumerable2 = Directory.EnumerateDirectories(text);
			}
			catch
			{
			}
			if (enumerable != null)
			{
				foreach (string item in enumerable)
				{
					try
					{
						FileInfo fileInfo = new FileInfo(item);
						if ((fileInfo.Attributes & (FileAttributes.System | FileAttributes.ReparsePoint)) != 0 || (fileInfo.Attributes & (FileAttributes)0x441000) != 0)
						{
							continue;
						}
						if (fileInfo.Length >= minBytes)
						{
							output.Add(new FileEntry
							{
								Path = item,
								Size = fileInfo.Length,
								LastWrite = fileInfo.LastWriteTime
							});
						}
						goto IL_00dd;
					}
					catch
					{
						goto IL_00dd;
					}
					IL_00dd:
					onFile?.Invoke();
				}
			}
			if (enumerable2 == null)
			{
				continue;
			}
			foreach (string item2 in enumerable2)
			{
				try
				{
					if (!ShouldSkipDirectory(item2, root) && (new DirectoryInfo(item2).Attributes & (FileAttributes.System | FileAttributes.ReparsePoint)) == 0)
					{
						stack.Push(item2);
					}
				}
				catch
				{
				}
			}
		}
	}

	private static string ComputeQuickEdgeHash(string path, long length)
	{
		byte[] buffer = new byte[32768];
		using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 16384);
		fileStream.ReadExactly(buffer, 0, 16384);
		int num = 16384;
		if (length > 32768)
		{
			fileStream.Seek(length - 16384, SeekOrigin.Begin);
			fileStream.ReadExactly(buffer, 16384, 16384);
		}
		using SHA256 sHA = SHA256.Create();
		return BitConverter.ToString(sHA.ComputeHash(buffer, 0, num + 16384)).Replace("-", "");
	}

	private static string ComputeFileHash(string path)
	{
		using SHA256 sHA = SHA256.Create();
		using FileStream inputStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 131072, FileOptions.SequentialScan);
		return BitConverter.ToString(sHA.ComputeHash(inputStream)).Replace("-", "");
	}
}
