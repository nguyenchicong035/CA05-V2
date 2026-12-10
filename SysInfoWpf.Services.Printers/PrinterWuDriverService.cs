using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CSharp.RuntimeBinder;

namespace SysInfoWpf.Services.Printers;

public static class PrinterWuDriverService
{
	public sealed class WuResult
	{
		public bool Ok;

		public bool Found;

		public bool RebootNeeded;

		public string Message = "";
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static bool CanTry(DetectedPrinter p)
	{
		return PrinterDriverAutoPlan.CanTryWu(p);
	}

	public static Task<WuResult> TryInstallAsync(DetectedPrinter p, IProgress<string> progress, CancellationToken ct)
	{
		return Task.Run(() =>
		{
			WuResult wuResult = new WuResult();
			if (!CanTry(p))
			{
				wuResult.Message = L("Máy in này không có mã phần cứng (máy in mạng) — không tìm được trên Windows Update.", "This printer has no hardware ID (network printer) — cannot search Windows Update.");
				return wuResult;
			}
			if (!ElevationService.IsElevated)
			{
				wuResult.Message = L("Cần quyền quản trị để cài driver từ Windows Update.", "Administrator rights are needed to install a driver from Windows Update.");
				return wuResult;
			}
			object obj = null;
			try
			{
				progress?.Report(L("Đang tìm driver trên Windows Update (có thể mất 1–3 phút)…", "Searching Windows Update for a driver (may take 1–3 minutes)…"));
				Type typeFromProgID = Type.GetTypeFromProgID("Microsoft.Update.Session");
				if (typeFromProgID == null)
				{
					wuResult.Message = L("Windows Update không có trên máy này.", "Windows Update is not available on this PC.");
					return wuResult;
				}
				dynamic val = (obj = Activator.CreateInstance(typeFromProgID));
				val.ClientApplicationID = "CA05";
				dynamic val2 = val.CreateUpdateSearcher();
				dynamic val3 = val2.Search("IsInstalled=0 and Type='Driver'");
				ct.ThrowIfCancellationRequested();
				dynamic val4 = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl"));
				string text = "";
				bool flag = false;
				foreach (dynamic item in val3.Updates)
				{
					string wuHwid = "";
					try
					{
						wuHwid = ((string)item.DriverHardwareID) ?? "";
					}
					catch (COMException)
					{
					}
					if (PrinterDriverAutoPlan.WuHwidMatches(p.HardwareIds, wuHwid))
					{
						if ((bool)item.EulaAccepted)
						{
							val4.Add(item);
							if (text.Length == 0)
							{
								text = ((string)item.Title) ?? "";
							}
							break;
						}
						flag = true;
					}
				}
				if ((int)val4.Count == 0)
				{
					ref string message = ref wuResult.Message;
					string text2 = (flag ? L("Windows Update có driver nhưng cần đồng ý điều khoản — mở Cài đặt › Windows Update › Tuỳ chọn nâng cao › Bản cập nhật tuỳ chọn để cài.", "Windows Update has a driver that needs license acceptance — open Settings › Windows Update › Advanced options › Optional updates to install it.") : (p.Scanner ? L("Windows Update không có driver cho máy scan này.", "Windows Update has no driver for this scanner.") : L("Windows Update không có driver cho máy in này.", "Windows Update has no driver for this printer.")));
					message = text2;
					return wuResult;
				}
				wuResult.Found = true;
				progress?.Report(L("Đang tải từ Windows Update: " + text, "Downloading from Windows Update: " + text));
				dynamic val5 = val.CreateUpdateDownloader();
				val5.Updates = val4;
				val5.Download();
				ct.ThrowIfCancellationRequested();
				progress?.Report(L("Đang cài: " + text, "Installing: " + text));
				dynamic val6 = val.CreateUpdateInstaller();
				val6.Updates = val4;
				dynamic val7 = val6.Install();
				int num = (int)val7.ResultCode;
				wuResult.RebootNeeded = (bool)val7.RebootRequired;
				wuResult.Ok = num == 2 || num == 3;
				wuResult.Message = (wuResult.Ok ? L("Đã cài driver từ Windows Update: " + text + ".", "Installed the driver from Windows Update: " + text + ".") : L($"Windows Update cài {text} không thành công (mã kết quả {num}).", $"Windows Update could not install {text} (result code {num})."));
				return wuResult;
			}
			catch (OperationCanceledException)
			{
				wuResult.Message = L("Đã huỷ.", "Cancelled.");
				return wuResult;
			}
			catch (Exception ex3) when (ex3 is COMException || ex3 is InvalidCastException || ex3 is RuntimeBinderException)
			{
				Diag.Log("PrinterDriver", "Warn", "WU driver: " + Diag.Reason(ex3), ex3);
				wuResult.Message = L("Không tìm được trên Windows Update (" + Diag.Reason(ex3) + ").", "Could not search Windows Update (" + Diag.Reason(ex3) + ").");
				return wuResult;
			}
			finally
			{
				if (obj != null && Marshal.IsComObject(obj))
				{
					Marshal.ReleaseComObject(obj);
				}
			}
		});
	}
}
