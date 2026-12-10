using System;
using System.IO;

namespace SysInfoWpf.Services;

public static class StartupRestoreLogic
{
	public enum RestoreDecision
	{
		Absent,
		Same,
		Conflict
	}

	public enum ApprovedDecision
	{
		NotNeeded,
		Write,
		Matches,
		Conflict
	}

	public const string ApprovedRunKey = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\Run";

	public const string ApprovedRun32Key = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\Run32";

	public const string ApprovedFolderKey = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\StartupFolder";

	public static bool IsDisabledData(byte[] d)
	{
		if (d != null && d.Length != 0)
		{
			if (d[0] != 3)
			{
				return d[0] == 1;
			}
			return true;
		}
		return false;
	}

	public static bool IsAllowedApprovedKey(string key)
	{
		if (!string.Equals(key, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\Run", StringComparison.OrdinalIgnoreCase) && !string.Equals(key, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\Run32", StringComparison.OrdinalIgnoreCase))
		{
			return string.Equals(key, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\StartupFolder", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static ApprovedDecision DecideApproved(byte[] backupData, bool wasDisabled, byte[] existing)
	{
		if (backupData == null || backupData.Length == 0)
		{
			return ApprovedDecision.NotNeeded;
		}
		if (existing == null)
		{
			return ApprovedDecision.Write;
		}
		if (IsDisabledData(existing) != wasDisabled)
		{
			return ApprovedDecision.Conflict;
		}
		return ApprovedDecision.Matches;
	}

	public static RestoreDecision DecideRestore(string existing, string backup)
	{
		if (existing == null)
		{
			return RestoreDecision.Absent;
		}
		if (!string.Equals(existing.Trim(), (backup ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
		{
			return RestoreDecision.Conflict;
		}
		return RestoreDecision.Same;
	}

	public static bool IsDirectlyInFolder(string path, string folder)
	{
		if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(folder))
		{
			return false;
		}
		try
		{
			return string.Equals(Path.GetDirectoryName(Path.GetFullPath(path))?.TrimEnd('\\'), Path.GetFullPath(folder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}
}
