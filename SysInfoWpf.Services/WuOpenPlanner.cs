using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SysInfoWpf.Services;

internal static class WuOpenPlanner
{
	public enum Intent
	{
		UndoQa98,
		RepairWindowsUpdate
	}

	public enum BackupState
	{
		None,
		Present,
		Broken
	}

	public enum Management
	{
		NotManaged,
		Managed,
		Unknown
	}

	public enum Action
	{
		Undo,
		Repair,
		StopNoBackup,
		StopBackupBroken,
		StopBackupPresent,
		StopNotConfirmed,
		StopManaged,
		StopManagementUnknown
	}

	private static readonly HashSet<string> BuiltInEnrollmentProviders = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Local Authority", "Deploy Authority", "Cloud Authority" };

	public static bool IsStop(Action a)
	{
		if (a != Action.Undo)
		{
			return a != Action.Repair;
		}
		return false;
	}

	public static BackupState Combine(BackupState hard, BackupState soft)
	{
		if (hard == BackupState.Broken || soft == BackupState.Broken)
		{
			return BackupState.Broken;
		}
		if (hard == BackupState.Present || soft == BackupState.Present)
		{
			return BackupState.Present;
		}
		return BackupState.None;
	}

	public static BackupState ClassifyBackup(bool keyExists, bool captured, bool readError)
	{
		if (readError)
		{
			return BackupState.Broken;
		}
		if (!keyExists)
		{
			return BackupState.None;
		}
		if (!captured)
		{
			return BackupState.Broken;
		}
		return BackupState.Present;
	}

	public static Management ClassifyManagement(bool? domainJoined, bool? mdmEnrolled, bool? realWsus)
	{
		if (domainJoined == true || mdmEnrolled == true || realWsus == true)
		{
			return Management.Managed;
		}
		if (!domainJoined.HasValue || !mdmEnrolled.HasValue || !realWsus.HasValue)
		{
			return Management.Unknown;
		}
		return Management.NotManaged;
	}

	public static bool IsActiveMdmEnrollment(object enrollmentState, object providerId)
	{
		int num2;
		if (enrollmentState is int num)
		{
			num2 = num;
		}
		else
		{
			num2 = (int)((enrollmentState is long num3) ? num3 : (-1));
		}
		string text = (providerId as string)?.Trim() ?? "";
		if (num2 == 1 && text.Length > 0)
		{
			return !BuiltInEnrollmentProviders.Contains(text);
		}
		return false;
	}

	public static Action Plan(Intent intent, BackupState backup, bool confirmed, Management management)
	{
		if (backup == BackupState.Broken)
		{
			return Action.StopBackupBroken;
		}
		if (intent == Intent.UndoQa98)
		{
			if (backup != BackupState.Present)
			{
				return Action.StopNoBackup;
			}
			return Action.Undo;
		}
		if (backup == BackupState.Present)
		{
			return Action.StopBackupPresent;
		}
		if (!confirmed)
		{
			return Action.StopNotConfirmed;
		}
		return management switch
		{
			Management.Managed => Action.StopManaged, 
			Management.Unknown => Action.StopManagementUnknown, 
			_ => Action.Repair, 
		};
	}

	public static Intent IntentFor(BackupState backup)
	{
		if (backup != BackupState.None)
		{
			return Intent.UndoQa98;
		}
		return Intent.RepairWindowsUpdate;
	}

	public static async Task<Action> RunAsync(Action decision, Func<Task> undo, Func<Task> repair)
	{
		switch (decision)
		{
		case Action.Undo:
			await undo().ConfigureAwait(continueOnCapturedContext: false);
			break;
		case Action.Repair:
			await repair().ConfigureAwait(continueOnCapturedContext: false);
			break;
		}
		return decision;
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static string StopMessage(Action a)
	{
		return a switch
		{
			Action.StopNoBackup => L("Không có bản sao của CA05 nên không có gì để hoàn tác. Chưa ghi thay đổi nào.", "There is no CA05 backup, so there is nothing to undo. Nothing was changed."), 
			Action.StopBackupBroken => L("Bản sao của CA05 bị hỏng hoặc chụp dở. Đã giữ nguyên bản sao và dừng, chưa ghi thay đổi nào.", "CA05's backup is damaged or incomplete. The backup was kept and CA05 stopped without changing anything."), 
			Action.StopBackupPresent => L("Còn bản sao của CA05. Hãy hoàn tác phần CA05 trước, rồi mới sửa Windows Update. Chưa ghi thay đổi nào.", "A CA05 backup still exists. Undo CA05's changes first, then repair Windows Update. Nothing was changed."), 
			Action.StopNotConfirmed => L("Bạn chưa đồng ý sửa Windows Update. Chưa ghi thay đổi nào.", "You did not agree to repair Windows Update. Nothing was changed."), 
			Action.StopManaged => L("Máy đang do tổ chức quản lý (domain, MDM hoặc máy chủ WSUS). CA05 không ghi đè chính sách của tổ chức. Chưa ghi thay đổi nào.", "This PC is managed by an organization (domain, MDM or a WSUS server). CA05 does not override organization policies. Nothing was changed."), 
			Action.StopManagementUnknown => L("Chưa xác minh được máy có do tổ chức quản lý hay không (GPO/MDM). CA05 không ghi khi chưa xác minh. Chưa ghi thay đổi nào.", "Could not verify whether this PC is managed by an organization (GPO/MDM). CA05 does not write without verifying. Nothing was changed."), 
			_ => "", 
		};
	}
}
