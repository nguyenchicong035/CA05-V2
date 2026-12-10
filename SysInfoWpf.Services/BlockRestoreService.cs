using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;

namespace SysInfoWpf.Services;

public static class BlockRestoreService
{
	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static string BuildSummary(int failedSteps, bool english)
	{
		if (failedSteps > 0)
		{
			if (english)
			{
				return $"{failedSteps} item(s) could not be restored (see the ✗ lines above). Fix them and run again, then restart.";
			}
			return $"Còn {failedSteps} mục chưa khôi phục được (xem các dòng ✗ ở trên). Sửa rồi chạy lại, sau đó khởi động lại máy.";
		}
		if (!english)
		{
			return "Xong. Khởi động lại máy để Windows áp dụng đầy đủ.";
		}
		return "Done. Restart the PC so Windows applies everything.";
	}

	public static async Task<string> RestoreAllAsync(Action<string> progress)
	{
		StringBuilder sb = new StringBuilder();
		int failed = 0;
		await Step(L("Windows Update: tắt Guard giữ khóa", "Windows Update: turn off the lock guard"), () => WindowsUpdateControlService.DisableGuardAsync());
		WuOpenPlanner.BackupState backupState;
		try
		{
			backupState = await Task.Run((Func<WuOpenPlanner.BackupState>)WindowsUpdateControlService.ReadQa98BackupState);
		}
		catch
		{
			backupState = WuOpenPlanner.BackupState.Broken;
		}
		if (backupState == WuOpenPlanner.BackupState.None)
		{
			Line(ok: true, L("Windows Update: CA05 không có thay đổi nào cần hoàn tác", "Windows Update: CA05 has no changes to undo"));
		}
		else
		{
			try
			{
				WindowsUpdateControlService.TakeControlResult takeControlResult = await WindowsUpdateControlService.TakeControlAsync(wantBlock: false, allowStore: true);
				if (takeControlResult.Success && !takeControlResult.Partial)
				{
					Line(ok: true, L("Windows Update: đã hoàn tác phần CA05 đã chặn", "Windows Update: undid what CA05 blocked"));
				}
				else if (takeControlResult.Partial)
				{
					Line(ok: false, L("Windows Update: đã hoàn tác phần CA05, nhưng còn bị phần mềm / chính sách khác chặn (xem trang Windows Update)", "Windows Update: undid CA05's part, but other software / policy still blocks it (see the Windows Update page)"));
				}
				else
				{
					Line(ok: false, L("Windows Update: chưa hoàn tác được, bản sao CA05 vẫn được giữ (xem trang Windows Update)", "Windows Update: could not undo, CA05's backup is kept (see the Windows Update page)"));
				}
			}
			catch (Exception ex)
			{
				Line(ok: false, L("Windows Update: hoàn tác CA05", "Windows Update: undo CA05") + ": " + Diag.Reason(ex));
			}
		}
		if (await Task.Run((Func<bool>)WindowsUpdateControlService.HasQa98FeatureBackup))
		{
			await Step(L("Windows Update: bỏ khóa phiên bản Windows", "Windows Update: unlock the Windows version"), () => Task.Run(() => WindowsUpdateControlService.UnlockFeatureVersion()));
		}
		await Step(L("Driver: bỏ chặn Windows tự cài driver", "Drivers: allow Windows to install drivers again"), () => Task.Run(() =>
		{
			DriverBlockService.SetGlobalDriverBlock(block: false);
		}));
		await Step(L("Driver: bỏ chặn mọi thiết bị đã chặn riêng", "Drivers: unblock every individually blocked device"), () => Task.Run((Action)DriverBlockService.ClearAllBlockedDevices));
		await StepBool(L("Driver: áp dụng lại chính sách (gpupdate)", "Drivers: re-apply policies (gpupdate)"), () => DriverBlockService.RefreshGpUpdateAsync());
		await Step(L("Tường lửa: tắt chế độ danh sách trắng", "Firewall: turn off whitelist mode"), () => Task.Run(() =>
		{
			if (FirewallBlockerService.IsQa98WhitelistMarked())
			{
				FirewallBlockerService.DisableWhitelist();
			}
		}));
		await Step(L("Tường lửa: gỡ mọi luật chặn app do CA05 tạo", "Firewall: remove every app-blocking rule created by CA05"), () => Task.Run(() =>
		{
			List<FirewallBlockerLogic.RuleInfo> list = FirewallBlockerService.ReadOwnRules();
			if (list.Count > 0)
			{
				FirewallBlockerService.RemoveRules(list);
			}
		}));
		sb.Append("\n" + BuildSummary(failed, LanguageManager.IsEnglish));
		return sb.ToString();
		void Line(bool ok, string text)
		{
			if (!ok)
			{
				failed++;
			}
			sb.AppendLine((ok ? "✓ " : "✗ ") + text);
			progress?.Invoke(sb.ToString());
		}
		async Task Step(string name, Func<Task> work)
		{
			try
			{
				await work();
				Line(ok: true, name);
			}
			catch (Exception ex2)
			{
				Line(ok: false, name + ": " + Diag.Reason(ex2));
			}
		}
		async Task StepBool(string name, Func<Task<bool>> work)
		{
			try
			{
				if (await work())
				{
					Line(ok: true, name);
				}
				else
				{
					Line(ok: false, name + L(" (lệnh báo chưa thành công)", " (command reported it did not succeed)"));
				}
			}
			catch (Exception ex2)
			{
				Line(ok: false, name + ": " + Diag.Reason(ex2));
			}
		}
	}
}
