using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.Office;

public sealed class OfficeUninstallRunner
{
	private readonly IOfficeInventoryReader _inventory;

	private readonly IOdtProvider _odt;

	private readonly IOfficeUninstallHost _host;

	private readonly IReadOnlyList<string> _allowedRoots;

	private readonly string _system32;

	private readonly string _powershell;

	public OfficeUninstallRunner(IOfficeInventoryReader inventory, IOdtProvider odt, IOfficeUninstallHost host, IReadOnlyList<string> allowedRoots, string system32)
	{
		_inventory = inventory;
		_odt = odt;
		_host = host;
		_allowedRoots = allowedRoots;
		_system32 = system32;
		_powershell = Path.Combine(system32, "WindowsPowerShell", "v1.0", "powershell.exe");
	}

	public async Task<OfficeUninstallResult> RunAsync(OfficeUninstallRequest request, IProgress<OfficeUninstallProgress> progress, CancellationToken ct)
	{
		StringBuilder log = new StringBuilder();
		OfficeUninstallResult result = new OfficeUninstallResult();
		if (request == null || !request.UserConfirmed)
		{
			return Finish(OfficeErrorCode.Cancelled, OfficeUninstallStage.Cancelled, "Chưa xác nhận gỡ. Không thay đổi gì.", "Removal not confirmed. Nothing was changed.");
		}
		if (request.Mode == OfficeUninstallMode.DeepOfficial && !request.DeepConfirmed)
		{
			return Finish(OfficeErrorCode.Cancelled, OfficeUninstallStage.Cancelled, "Gỡ sạch cần xác nhận riêng (đã sao lưu dữ liệu). Không thay đổi gì.", "Deep removal needs a separate confirmation (data backed up). Nothing was changed.");
		}
		List<OfficeInstalledProduct> list = request.Products.Where((OfficeInstalledProduct p) => p != null).ToList();
		if (list.Count == 0)
		{
			return Finish(OfficeErrorCode.InvalidConfig, OfficeUninstallStage.Failed, "Chưa chọn sản phẩm Office nào để gỡ.", "No Office product selected for removal.");
		}
		Report(OfficeUninstallStage.CheckOffice, "Đang đọc Office trên máy", "Reading Office on this PC");
		OfficeInventory officeInventory = _inventory.ReadInventory();
		Report(OfficeUninstallStage.CheckRunningApps, "Đang kiểm tra ứng dụng Office đang mở", "Checking for open Office apps");
		if (officeInventory != null && officeInventory.RunningApps.Count > 0)
		{
			return Finish(OfficeErrorCode.OfficeAppsRunning, OfficeUninstallStage.Failed, "Đang mở: " + string.Join(", ", officeInventory.RunningApps) + ". Hãy lưu bài và tự đóng các ứng dụng này rồi thử lại.", "Still open: " + string.Join(", ", officeInventory.RunningApps) + ". Save your work, close these apps, then try again.");
		}
		IReadOnlyList<OfficeUninstallPlanItem> plan = OfficeUninstallLogic.Plan(request.Mode, list);
		List<OfficeInstalledProduct> attempted = new List<OfficeInstalledProduct>();
		try
		{
			foreach (OfficeUninstallPlanItem item in plan.Where((OfficeUninstallPlanItem i) => i.Method == OfficeUninstallMethod.NotSupported))
			{
				StringBuilder stringBuilder = log;
				StringBuilder stringBuilder2 = stringBuilder;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(22, 2, stringBuilder);
				handler.AppendLiteral("skip (NotSupported): ");
				handler.AppendFormatted(item.Product.Source);
				handler.AppendLiteral(" ");
				handler.AppendFormatted(item.Product.Id);
				stringBuilder2.AppendLine(ref handler);
			}
			List<OfficeInstalledProduct> odtItems = (from i in plan
				where i.Method == OfficeUninstallMethod.OdtRemove
				select i.Product).ToList();
			if (odtItems.Count > 0)
			{
				ct.ThrowIfCancellationRequested();
				Report(OfficeUninstallStage.PrepareTool, "Đang chuẩn bị công cụ gỡ của Microsoft", "Preparing Microsoft's removal tool");
				string workDir = (string.IsNullOrWhiteSpace(request.WorkDir) ? Path.Combine(Path.GetTempPath(), "CA05", "OfficeUninstall") : request.WorkDir);
				Directory.CreateDirectory(workDir);
				Progress<OfficeProgress> progress2 = new Progress<OfficeProgress>((OfficeProgress p) =>
				{
					Report(OfficeUninstallStage.PrepareTool, "Đang tải và kiểm tra công cụ gỡ của Microsoft", "Downloading and checking Microsoft's removal tool", p.TechLine ?? "");
				});
				string text = await _odt.EnsureOdtAsync(workDir, progress2, ct).ConfigureAwait(continueOnCapturedContext: false);
				if (string.IsNullOrWhiteSpace(text) || !File.Exists(text))
				{
					return Finish(OfficeErrorCode.BadFile, OfficeUninstallStage.Failed, "Không tải được công cụ gỡ của Microsoft.", "Could not download Microsoft's removal tool.");
				}
				string text2 = Path.Combine(workDir, "qa98-remove.xml");
				File.WriteAllText(text2, OfficeUninstallLogic.BuildRemoveXml(odtItems, request.Mode == OfficeUninstallMode.DeepOfficial), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				ct.ThrowIfCancellationRequested();
				Report(OfficeUninstallStage.Uninstalling, "Đang gỡ Office", "Removing Office", "ODT /configure remove: " + string.Join(",", odtItems.Select((OfficeInstalledProduct p) => p.Id)));
				attempted.AddRange(odtItems);
				await RunStep(text, new string[2] { "/configure", text2 }, OfficeErrorCode.OdtFailed, result, log).ConfigureAwait(continueOnCapturedContext: false);
			}
			foreach (OfficeUninstallPlanItem item2 in plan.Where((OfficeUninstallPlanItem i) => i.Method == OfficeUninstallMethod.RegisteredUninstaller))
			{
				ct.ThrowIfCancellationRequested();
				OfficeUninstallCommand officeUninstallCommand = OfficeUninstallLogic.ParseUninstallString(item2.Product.UninstallString, _allowedRoots, _system32);
				if (officeUninstallCommand == null)
				{
					StringBuilder stringBuilder = log;
					StringBuilder stringBuilder3 = stringBuilder;
					StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(32, 1, stringBuilder);
					handler.AppendLiteral("skip (unsafe uninstall string): ");
					handler.AppendFormatted(item2.Product.Id);
					stringBuilder3.AppendLine(ref handler);
				}
				else if (officeUninstallCommand.NeedsMicrosoftSignature && !_host.IsMicrosoftSigned(officeUninstallCommand.FileName))
				{
					StringBuilder stringBuilder = log;
					StringBuilder stringBuilder4 = stringBuilder;
					StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(29, 1, stringBuilder);
					handler.AppendLiteral("skip (not Microsoft-signed): ");
					handler.AppendFormatted(officeUninstallCommand.FileName);
					stringBuilder4.AppendLine(ref handler);
					if (result.Error == OfficeErrorCode.None)
					{
						result.Error = OfficeErrorCode.BadSignature;
					}
				}
				else
				{
					Report(OfficeUninstallStage.Uninstalling, "Đang gỡ " + item2.Product.DisplayName, "Removing " + item2.Product.DisplayName, officeUninstallCommand.FileName + " " + string.Join(" ", officeUninstallCommand.Args));
					attempted.Add(item2.Product);
					await RunStep(officeUninstallCommand.FileName, officeUninstallCommand.Args, OfficeErrorCode.Unknown, result, log).ConfigureAwait(continueOnCapturedContext: false);
				}
			}
			foreach (OfficeUninstallPlanItem item3 in plan.Where((OfficeUninstallPlanItem i) => i.Method == OfficeUninstallMethod.StoreUninstall))
			{
				ct.ThrowIfCancellationRequested();
				Report(OfficeUninstallStage.Uninstalling, "Đang gỡ " + item3.Product.DisplayName + " (Microsoft Store)", "Removing " + item3.Product.DisplayName + " (Microsoft Store)", "Remove-AppxPackage " + OfficeUninstallLogic.StorePackageName(item3.Product.Id));
				attempted.Add(item3.Product);
				await RunStep(_powershell, OfficeUninstallLogic.StoreRemoveArgs(item3.Product.Id), OfficeErrorCode.Unknown, result, log).ConfigureAwait(continueOnCapturedContext: false);
			}
		}
		catch (OperationCanceledException)
		{
			result.Error = OfficeErrorCode.Cancelled;
			Report(OfficeUninstallStage.Cancelled, "Đã huỷ. Các bước đã chạy xong vẫn giữ nguyên kết quả.", "Cancelled. Steps that already finished keep their result.");
		}
		catch (OfficeException ex2)
		{
			StringBuilder stringBuilder = log;
			StringBuilder stringBuilder5 = stringBuilder;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(7, 2, stringBuilder);
			handler.AppendLiteral("odt: ");
			handler.AppendFormatted(ex2.Code);
			handler.AppendLiteral(": ");
			handler.AppendFormatted(ex2.Tech ?? ex2.MessageEn);
			stringBuilder5.AppendLine(ref handler);
			if (result.Error == OfficeErrorCode.None)
			{
				result.Error = ex2.Code;
			}
			Report((ex2.Code == OfficeErrorCode.Cancelled) ? OfficeUninstallStage.Cancelled : OfficeUninstallStage.Failed, ex2.MessageVi, ex2.MessageEn);
		}
		catch (ArgumentException ex3)
		{
			log.AppendLine("config: " + ex3.Message);
			if (result.Error == OfficeErrorCode.None)
			{
				result.Error = OfficeErrorCode.InvalidConfig;
			}
		}
		if (attempted.Count > 0)
		{
			Report(OfficeUninstallStage.CheckLeftovers, "Đang đọc lại máy để tìm phần còn sót", "Re-reading the PC for leftovers");
			OfficeInventory officeInventory2;
			try
			{
				officeInventory2 = _inventory.ReadInventory();
			}
			catch (Exception ex4)
			{
				officeInventory2 = new OfficeInventory
				{
					Error = ex4.Message
				};
			}
			if (officeInventory2 == null || !string.IsNullOrEmpty(officeInventory2.Error))
			{
				log.AppendLine("leftover check failed: " + officeInventory2?.Error);
			}
			result.Remaining = OfficeUninstallLogic.Remaining(attempted, officeInventory2);
			if (request.Mode == OfficeUninstallMode.DeepOfficial && result.Error == OfficeErrorCode.None && officeInventory2 != null && string.IsNullOrEmpty(officeInventory2.Error) && officeInventory2.Products.Count == 0 && _host is IOfficeLeftoverCleaner officeLeftoverCleaner)
			{
				Report(OfficeUninstallStage.CheckLeftovers, "Đang dọn phần còn sót của Office và shortcut", "Cleaning Office leftovers and shortcuts");
				try
				{
					var (num, readOnlyList) = officeLeftoverCleaner.CleanOfficeLeftovers();
					result.LeftoversRemoved = num;
					result.LeftoversFailed = readOnlyList ?? Array.Empty<string>();
					StringBuilder stringBuilder = log;
					StringBuilder stringBuilder6 = stringBuilder;
					StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(26, 2, stringBuilder);
					handler.AppendLiteral("leftovers cleaned=");
					handler.AppendFormatted(num);
					handler.AppendLiteral(" failed=");
					handler.AppendFormatted(result.LeftoversFailed.Count);
					stringBuilder6.AppendLine(ref handler);
					foreach (string item4 in result.LeftoversFailed)
					{
						log.AppendLine("  clean failed: " + item4);
					}
				}
				catch (Exception ex5)
				{
					log.AppendLine("leftover clean error: " + ex5.Message);
				}
			}
		}
		if (result.RebootRequired)
		{
			Report(OfficeUninstallStage.RebootRequired, "Cần khởi động lại máy để hoàn tất gỡ.", "Restart the PC to finish removal.");
		}
		result.TechLog = log.ToString();
		if (result.Error == OfficeErrorCode.Cancelled)
		{
			return result;
		}
		if (attempted.Count == 0 && result.Error == OfficeErrorCode.None)
		{
			result.Error = OfficeErrorCode.InvalidConfig;
			Report(OfficeUninstallStage.Failed, "Không gỡ tự động được mục nào. Hãy tự gỡ trong Cài đặt > Ứng dụng > Ứng dụng đã cài.", "Nothing could be removed automatically. Remove it yourself in Settings > Apps > Installed apps.");
		}
		else if (result.Error != OfficeErrorCode.None)
		{
			Report(OfficeUninstallStage.Failed, "Gỡ chưa thành công hết. Xem danh sách còn sót.", "Removal did not fully succeed. See what is left.");
		}
		else if (result.Remaining.Count > 0)
		{
			Report(OfficeUninstallStage.Done, "Bộ gỡ đã chạy xong nhưng vẫn còn sản phẩm trên máy.", "The uninstaller finished but some products are still on this PC.");
		}
		else
		{
			Report(OfficeUninstallStage.Done, "Đã gỡ xong.", "Removal finished.");
		}
		return result;
		OfficeUninstallResult Finish(OfficeErrorCode err, OfficeUninstallStage st, string vi, string en)
		{
			if (result.Error == OfficeErrorCode.None)
			{
				result.Error = err;
			}
			Report(st, vi, en);
			result.TechLog = log.ToString();
			return result;
		}
		void Report(OfficeUninstallStage st, string vi, string en, string tech = "")
		{
			if (tech.Length > 0)
			{
				log.AppendLine(tech);
			}
			progress?.Report(new OfficeUninstallProgress
			{
				Stage = st,
				DetailVi = vi,
				DetailEn = en,
				TechLine = tech
			});
		}
	}

	private async Task RunStep(string file, IReadOnlyList<string> args, OfficeErrorCode onFail, OfficeUninstallResult result, StringBuilder log)
	{
		int num = await _host.RunHiddenAsync(file, args).ConfigureAwait(continueOnCapturedContext: false);
		result.ToolFinished = true;
		result.ExitCode = num;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(7, 2, log);
		handler.AppendLiteral("exit ");
		handler.AppendFormatted(num);
		handler.AppendLiteral(": ");
		handler.AppendFormatted(Path.GetFileName(file));
		log.AppendLine(ref handler);
		(bool Ok, bool Reboot) tuple = OfficeUninstallLogic.ExitMeaning(num);
		var (flag, _) = tuple;
		if (tuple.Reboot)
		{
			result.RebootRequired = true;
		}
		if (!flag && result.Error == OfficeErrorCode.None)
		{
			result.Error = onFail;
		}
	}
}
