using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualBasic.FileIO;
using SysInfoWpf.Services.Prefs;
using SysInfoWpf.Services.Profiles;
using SysInfoWpf.Services.SoftwareCenter.Install;

namespace SysInfoWpf.Services;

internal static class ProfileService
{
	internal sealed record PendingRun(Profile Profile, string Path, bool Unattended);

	private static PendingRun _pending;

	internal const string NameExists = "profile-name-exists";

	public static string LibraryDir
	{
		get
		{
			string portableData = AppPaths.PortableData;
			if (portableData == null)
			{
				return Path.Combine(AppPaths.Local, "profiles");
			}
			return Path.Combine(portableData, "profiles");
		}
	}

	public static string ActiveJobSource { get; set; }

	public static Func<string, Task<(bool Ok, string Vi, string En)>> CreateRestorePoint { get; set; }

	public static Func<string, string> DirectSha256 { get; set; } = (string _) => "";

	public static (string Vi, string En)? LastSyncWarning { get; private set; }

	public static void SetPending(PendingRun r)
	{
		_pending = r;
	}

	public static PendingRun TakePending()
	{
		PendingRun pending = _pending;
		_pending = null;
		return pending;
	}

	public static bool DirectCached(string id)
	{
		string text = "";
		try
		{
			text = DirectSha256?.Invoke(id) ?? "";
		}
		catch (Exception ex)
		{
			Diag.Silent("Profile.sha", ex);
		}
		if (text.Length == 0)
		{
			return false;
		}
		if (!InstallerCache.Contains(SoftwareInstallService.CacheRoot, text))
		{
			return InstallerCache.Contains(TechnicianSettings.Load().SharedRootOrNull(), text);
		}
		return true;
	}

	public static ProfileOpenResult Open(string path)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(path);
			if (!fileInfo.Exists)
			{
				return new ProfileOpenResult
				{
					Status = ProfileOpenStatus.Rejected,
					ReasonVi = "Không tìm thấy tệp hồ sơ.",
					ReasonEn = "The profile file was not found."
				};
			}
			if (fileInfo.Length > 2097152)
			{
				return new ProfileOpenResult
				{
					Status = ProfileOpenStatus.Rejected,
					ReasonVi = "Tệp quá lớn để là hồ sơ CA05.",
					ReasonEn = "The file is too large to be a CA05 profile."
				};
			}
			return ProfileFormat.Parse(File.ReadAllText(path));
		}
		catch (Exception ex)
		{
			Diag.Silent("Profile.open", ex);
			return new ProfileOpenResult
			{
				Status = ProfileOpenStatus.Rejected,
				ReasonVi = "Không đọc được tệp: " + ex.Message,
				ReasonEn = "Could not read the file: " + ex.Message
			};
		}
	}

	public static void Save(Profile p, string path)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		string text = path + ".tmp";
		File.WriteAllText(text, ProfileFormat.Serialize(p));
		File.Move(text, path, overwrite: true);
		if (InLibrary(path))
		{
			Sync((UserPrefs prefs) =>
			{
				SetWarning(ProfileSync.Publish(prefs, p));
			});
		}
	}

	public static (string Vi, string En)? LocalOnlyReason(string name)
	{
		try
		{
			return ProfileSync.LocalOnly(UserPrefs.Current, name);
		}
		catch (Exception ex)
		{
			Diag.Silent("Profile.localonly", ex);
			return null;
		}
	}

	private static void SetWarning((string Vi, string En)? w)
	{
		LastSyncWarning = w;
	}

	private static bool InLibrary(string path)
	{
		try
		{
			return string.Equals(Path.GetFullPath(Path.GetDirectoryName(path)), Path.GetFullPath(LibraryDir), StringComparison.OrdinalIgnoreCase);
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static void Sync(Action<UserPrefs> act)
	{
		try
		{
			act(UserPrefs.Current);
		}
		catch (Exception ex)
		{
			Diag.Silent("Profile.sync", ex);
		}
	}

	public static string FileNameFor(string name)
	{
		return ProfileSync.FileNameFor(name);
	}

	public static string LibraryPath(string name)
	{
		return Path.Combine(LibraryDir, FileNameFor(name));
	}

	public static ProfileSync.Status SyncStatus(string name)
	{
		try
		{
			SyncState? syncState = PrefsSyncService.Current?.State;
			bool flag;
			if (syncState.HasValue)
			{
				SyncState valueOrDefault = syncState.GetValueOrDefault();
				if ((uint)(valueOrDefault - 3) <= 3u)
				{
					flag = true;
					goto IL_003c;
				}
			}
			flag = false;
			goto IL_003c;
			IL_003c:
			if (flag)
			{
				return ProfileSync.Status.Local;
			}
			return ProfileSync.StatusOf(UserPrefs.Current, name);
		}
		catch (Exception ex)
		{
			Diag.Silent("Profile.status", ex);
			return ProfileSync.Status.Local;
		}
	}

	public static List<string> LibraryFiles()
	{
		try
		{
			ProfileSync.MigrateFileNames(LibraryDir);
		}
		catch (Exception ex)
		{
			Diag.Silent("Profile.migrate", ex);
		}
		Sync((UserPrefs prefs) =>
		{
			List<(string, string)> list = ProfileSync.Reconcile(prefs, LibraryDir, RecycleFile);
			SetWarning((list.Count > 0) ? new (string, string)?(list[0]) : (((string, string)?)null));
		});
		try
		{
			return Directory.Exists(LibraryDir) ? Directory.GetFiles(LibraryDir, "*.json").OrderBy((string f) => f, StringComparer.CurrentCultureIgnoreCase).ToList() : new List<string>();
		}
		catch (Exception ex2)
		{
			Diag.Silent("Profile.library", ex2);
			return new List<string>();
		}
	}

	public static string Rename(string path, string newName)
	{
		ProfileOpenResult profileOpenResult = Open(path);
		if (profileOpenResult.Profile == null)
		{
			throw new InvalidDataException(LanguageManager.IsEnglish ? profileOpenResult.ReasonEn : profileOpenResult.ReasonVi);
		}
		string oldName = profileOpenResult.Profile.Name;
		profileOpenResult.Profile.Name = newName.Trim();
		string text = Path.Combine(Path.GetDirectoryName(path), FileNameFor(newName));
		if (!string.Equals(text, path, StringComparison.OrdinalIgnoreCase) && File.Exists(text))
		{
			throw new IOException("profile-name-exists");
		}
		if (InLibrary(path) && ProfileSync.KeyFor(oldName) != ProfileSync.KeyFor(profileOpenResult.Profile.Name))
		{
			Sync((UserPrefs prefs) =>
			{
				ProfileSync.Unpublish(prefs, oldName);
			});
		}
		Save(profileOpenResult.Profile, path);
		if (!string.Equals(text, path, StringComparison.OrdinalIgnoreCase))
		{
			File.Move(path, text);
		}
		return text;
	}

	public static void Delete(string path)
	{
		string name = ((!InLibrary(path)) ? null : Open(path).Profile?.Name);
		RecycleFile(path);
		if (name != null)
		{
			Sync((UserPrefs prefs) =>
			{
				ProfileSync.Unpublish(prefs, name);
			});
		}
	}

	private static void RecycleFile(string path)
	{
		FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
	}
}
