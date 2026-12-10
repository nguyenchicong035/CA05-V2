using System;
using System.Text.RegularExpressions;
using SysInfoWpf.Services.SoftwareCenter.Trust;

namespace SysInfoWpf.Services.SoftwareCenter;

public static class SoftwareCenterText
{
	public const string SourceUnavailableVi = "Nguồn tải chính thức tạm không khả dụng";

	private static readonly Regex ElevationOutput = new Regex("exit code:?\\s*(1603|1625|740)\\b|requires? elevation|elevation (is )?required|administrator privileges (are )?required|requires? administrator|run as administrator|0x800702E4", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public const string NsisLogMark = "installer-family=nsis";

	public static (string Vi, string En) NeedsAdminText => (Vi: "Cần quyền quản trị: mở CA05 bằng quyền quản trị rồi thử lại.", En: "Administrator rights needed: open CA05 as administrator, then try again.");

	public static string NeedsAdmin => L(NeedsAdminText.Vi, NeedsAdminText.En);

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static bool IsElevationFailure(bool elevated, int? exitCode, string output = null)
	{
		if (elevated)
		{
			return false;
		}
		bool flag;
		switch (exitCode)
		{
		case -2147024156:
		case -1978335226:
		case -1978334968:
		case 740:
		case 1603:
		case 1625:
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			return true;
		}
		if (exitCode == 1 && IsNullsoft(output))
		{
			return true;
		}
		if (!string.IsNullOrEmpty(output))
		{
			return ElevationOutput.IsMatch(output);
		}
		return false;
	}

	private static bool IsNullsoft(string output)
	{
		if (!string.IsNullOrEmpty(output))
		{
			return output.IndexOf("installer-family=nsis", StringComparison.OrdinalIgnoreCase) >= 0;
		}
		return false;
	}

	public static string License(LicenseLabel l)
	{
		return l switch
		{
			LicenseLabel.Free => L("Miễn phí", "Free"), 
			LicenseLabel.OpenSource => L("Mã nguồn mở", "Open Source"), 
			LicenseLabel.Trial => L("Dùng thử", "Trial"), 
			LicenseLabel.Paid => L("Trả phí", "Paid"), 
			_ => L("Chưa rõ giấy phép", "License unknown"), 
		};
	}

	public static string LicenseNotice(LicenseLabel l)
	{
		return l switch
		{
			LicenseLabel.Trial => L("Bản dùng thử: hết hạn dùng thử phải mua giấy phép của nhà phát hành.", "Trial: once the trial ends you must buy a license from the publisher."), 
			LicenseLabel.Paid => L("Có thể cần mua giấy phép. CA05 không cung cấp và không nhận key / mật khẩu.", "A license may be required. CA05 does not provide or collect keys / passwords."), 
			LicenseLabel.Unknown => L("Chưa rõ loại giấy phép: hãy đọc điều khoản trên trang chính thức.", "License type unknown: read the terms on the official page."), 
			_ => "", 
		};
	}

	public static string Status(PackageView v)
	{
		if (v.Availability == Availability.Module)
		{
			return L("Mô-đun riêng", "Separate module");
		}
		string text = v.Detect.InstalledVersion ?? "";
		if (v.IsInstalled)
		{
			if (text.Length <= 0)
			{
				return L("Đã cài", "Installed");
			}
			return L("Đã cài (" + text + ")", "Installed (" + text + ")");
		}
		if (v.Detect.State == SoftwareInstallState.UpdateAvailable && v.Availability == Availability.Installable)
		{
			if (text.Length <= 0)
			{
				return L("Cần nâng cấp", "Update available");
			}
			return L($"Cần nâng cấp ({text} → {v.Chosen.Version})", $"Update available ({text} → {v.Chosen.Version})");
		}
		string text2;
		if (v.Detect.State != SoftwareInstallState.UpdateAvailable)
		{
			text2 = "";
		}
		else
		{
			text2 = ((text.Length > 0) ? L("Đã cài (" + text + ") · ", "Installed (" + text + ") · ") : L("Đã cài · ", "Installed · "));
		}
		return text2 + v.Availability switch
		{
			Availability.Installable => L("Có thể cài", "Available"), 
			Availability.OfficialPageOnly => L("Chỉ trang chính thức", "Official page only"), 
			Availability.SourceUnavailable => L("Nguồn tải chính thức tạm không khả dụng", "Official download source temporarily unavailable"), 
			Availability.NeedsClientUpdate => L("Cần cập nhật CA05 để cài gói này", "Update CA05 to install this package"), 
			Availability.WrongArch => L("Không có bản cho kiến trúc máy này", "No build for this PC's architecture"), 
			_ => L("Không có phiên bản hợp lệ", "No valid version"), 
		};
	}

	public static string Queue(SoftwareQueueItem it)
	{
		if (it.State == QueueState.Running)
		{
			return Stage(it.Stage);
		}
		return it.State switch
		{
			QueueState.Pending => L("Đang chờ", "Waiting"), 
			QueueState.Done => L("Xong", "Done"), 
			QueueState.Warning => L("Cần kiểm tra", "Check needed"), 
			QueueState.Cancelled => L("Đã hủy", "Cancelled"), 
			_ => L("Lỗi", "Failed"), 
		};
	}

	public static string Stage(SoftwareInstallStage s)
	{
		return s switch
		{
			SoftwareInstallStage.Queued => L("Đang chờ", "Waiting"), 
			SoftwareInstallStage.Resolving => L("Đang chọn nguồn tải", "Choosing download source"), 
			SoftwareInstallStage.Downloading => L("Đang tải", "Downloading"), 
			SoftwareInstallStage.Verifying => L("Đang kiểm tra tệp", "Verifying file"), 
			SoftwareInstallStage.WaitingForUser => L("Chờ bạn thao tác trong trình cài", "Waiting for you in the installer"), 
			SoftwareInstallStage.Installing => L("Đang cài (xem cửa sổ trình cài)", "Installing (see installer window)"), 
			SoftwareInstallStage.VerifyingInstall => L("Đang xác minh sau khi cài", "Verifying after install"), 
			SoftwareInstallStage.Done => L("Xong", "Done"), 
			SoftwareInstallStage.Cancelled => L("Đã hủy", "Cancelled"), 
			_ => L("Lỗi", "Failed"), 
		};
	}

	public static string Result(SoftwareQueueItem it)
	{
		if (it.State == QueueState.Pending)
		{
			return "";
		}
		if (it.State == QueueState.Running)
		{
			return L(it.DetailVi, (it.DetailEn.Length > 0) ? it.DetailEn : it.DetailVi);
		}
		SoftwareInstallResult result = it.Result;
		SoftwareInstallError error = it.Error;
		if (!string.IsNullOrEmpty(result?.MessageVi))
		{
			return L(result.MessageVi, result.MessageEn);
		}
		switch (error)
		{
		case SoftwareInstallError.None:
		{
			if (!string.IsNullOrEmpty(result?.InstalledPath))
			{
				return L("Đã giải nén vào " + result.InstalledPath, "Extracted to " + result.InstalledPath);
			}
			string text = ((result != null && result.RebootRequired) ? L("Đã cài; cần khởi động lại Windows để hoàn tất.", "Installed; restart Windows to finish.") : L("Đã cài và xác minh lại.", "Installed and re-verified."));
			if (result == null || !result.UsedFallback)
			{
				return text;
			}
			return text + L(" Đã dùng nguồn dự phòng đã duyệt.", " Used an approved fallback source.");
		}
		case SoftwareInstallError.InstallerFailed:
			if (result != null && result.ExitCode.HasValue)
			{
				return L($"Trình cài báo lỗi, mã thoát {result.ExitCode}.", $"The installer failed with exit code {result.ExitCode}.");
			}
			break;
		}
		if (error == SoftwareInstallError.Unknown && it.DetailVi.Length > 0)
		{
			return L("Lỗi không xác định: " + it.DetailVi, "Unexpected error: " + ((it.DetailEn.Length > 0) ? it.DetailEn : it.DetailVi));
		}
		return Error(error);
	}

	public static string Error(SoftwareInstallError e)
	{
		return e switch
		{
			SoftwareInstallError.None => "", 
			SoftwareInstallError.NotAllowedByAction => L("Gói này không được phép tải/cài tự động; chỉ mở trang chính thức.", "This package may not be downloaded/installed automatically; open the official page."), 
			SoftwareInstallError.NeedsClientUpdate => L("Bản CA05 này chưa hỗ trợ kiểu cài của gói (NEEDS_CLIENT_UPDATE).", "This CA05 build does not support this package's installer type (NEEDS_CLIENT_UPDATE)."), 
			SoftwareInstallError.WrongArchitecture => L("Không có bản cho kiến trúc máy này.", "No build for this PC's architecture."), 
			SoftwareInstallError.NoInternet => L("Không có kết nối mạng.", "No internet connection."), 
			SoftwareInstallError.SourceUnavailable => L("Nguồn tải chính thức tạm không khả dụng. Hãy mở trang chủ của nhà phát hành.", "Official download source temporarily unavailable. Open the publisher's home page."), 
			SoftwareInstallError.HostNotAllowed => L("Liên kết tải dẫn tới địa chỉ không được duyệt hoặc không phải HTTPS; không chạy.", "The download led to an unapproved or non-HTTPS address; not run."), 
			SoftwareInstallError.NotAnInstaller => L("Tệp tải về là trang web, không phải trình cài; không chạy.", "The download is a web page, not an installer; not run."), 
			SoftwareInstallError.SizeMismatch => L("Dung lượng tệp không khớp danh mục; không chạy.", "File size does not match the catalog; not run."), 
			SoftwareInstallError.HashMismatch => L("Mã băm SHA-256 của tệp không khớp danh mục; không chạy.", "The file's SHA-256 hash does not match the catalog; not run."), 
			SoftwareInstallError.BadSignature => L("Tệp không có chữ ký số hợp lệ; không chạy.", "The file has no valid digital signature; not run."), 
			SoftwareInstallError.SignerMismatch => L("Tệp được ký bởi nhà phát hành khác với danh mục; không chạy.", "The file is signed by a different publisher than the catalog; not run."), 
			SoftwareInstallError.UnsafeArchive => L("Tệp ZIP chứa đường dẫn không an toàn; không giải nén.", "The ZIP contains unsafe paths; not extracted."), 
			SoftwareInstallError.LowDiskSpace => L("Ổ đĩa không đủ dung lượng trống.", "Not enough free disk space."), 
			SoftwareInstallError.UacDeclined => L("Bạn đã từ chối quyền quản trị (UAC); chưa cài gì.", "Administrator permission (UAC) was declined; nothing installed."), 
			SoftwareInstallError.UserCancelled => L("Đã hủy.", "Cancelled."), 
			SoftwareInstallError.DownloadTimedOut => L("Tải quá lâu (mạng quá chậm) nên đã dừng. Bấm Thử lại để tải tiếp phần còn lại.", "The download took too long (network too slow) and was stopped. Press Retry to continue the download."), 
			SoftwareInstallError.InstallerTimedOut => L("Trình cài chạy quá lâu nên đã bị dừng. Khởi động lại máy rồi thử lại.", "The installer ran too long and was stopped. Restart the PC and try again."), 
			SoftwareInstallError.InstallerFailed => L("Trình cài báo lỗi.", "The installer failed."), 
			SoftwareInstallError.RebootRequired => L("Đã cài; cần khởi động lại Windows để hoàn tất.", "Installed; restart Windows to finish."), 
			SoftwareInstallError.NotDetectedAfterInstall => L("Trình cài đã đóng nhưng chưa thấy phần mềm trên máy (có thể trình cài bị đóng giữa chừng, bị từ chối quyền quản trị, hoặc cần mở CA05 bằng quyền quản trị). Bấm \"Thử kiểm tra lại\" hoặc thử cài lại.", "The installer closed, but the app was not found on this PC (the installer may have been closed early, administrator rights were refused, or CA05 needs to run as administrator). Press \"Check again\" or try reinstalling."), 
			SoftwareInstallError.WingetMissing => L("Máy chưa có winget (App Installer).", "winget (App Installer) is not on this PC."), 
			SoftwareInstallError.Unsigned => L("Tệp tải về không có chữ ký số của nhà phát hành; không chạy.", "The downloaded file has no publisher digital signature; not run."), 
			SoftwareInstallError.CertRevoked => L("CẢNH BÁO: chứng chỉ ký của tệp đã bị THU HỒI (có thể bị lợi dụng để ký mã độc); không chạy. Đừng tự tải và mở tệp này.", "WARNING: the file's signing certificate has been REVOKED (it may have been abused to sign malware); not run. Do not download and open this file yourself."), 
			SoftwareInstallError.KillSwitchBlocked => L("Phiên bản này đang bị CA05 tạm chặn khẩn cấp (sự cố từ nhà phát hành); không cài.", "This version is temporarily blocked by CA05 (publisher incident); not installed."), 
			SoftwareInstallError.CatalogNotFresh => L("Danh mục phần mềm đã quá hạn xác nhận độ mới; tạm dừng cài mới cho tới khi tải được danh mục mới.", "The software catalog's freshness check has expired; new installs are paused until a newer catalog is downloaded."), 
			_ => L("Lỗi không xác định.", "Unexpected error."), 
		};
	}

	public static string Freshness(FreshnessState s)
	{
		return s switch
		{
			FreshnessState.Expired => L("Danh mục phần mềm đã quá hạn xác nhận độ mới: đã DỪNG cài mới. Bạn vẫn xem được danh sách và phần mềm đã cài; kết nối mạng để tải danh mục mới.", "The software catalog's freshness has expired: new installs are STOPPED. You can still browse the list and installed apps; connect to the internet to get a newer catalog."), 
			FreshnessState.Missing => L("Chưa tải được tệp xác nhận độ mới của danh mục: tạm dừng cài mới, vẫn xem được.", "Could not download the catalog freshness file: new installs are paused; browsing still works."), 
			FreshnessState.Invalid => L("Tệp xác nhận độ mới của danh mục không hợp lệ hoặc không khớp danh mục: tạm dừng cài mới, vẫn xem được.", "The catalog freshness file is invalid or does not match the catalog: new installs are paused; browsing still works."), 
			_ => "", 
		};
	}

	public static string Blocked(FreshnessBlock b, string appName, string installedVersion)
	{
		string text = L(b.ReasonVi, (b.ReasonEn.Length > 0) ? b.ReasonEn : b.ReasonVi);
		string text2 = L(appName + " " + installedVersion + " đang bị chặn khẩn cấp", appName + " " + installedVersion + " is under an emergency block");
		if (text.Length <= 0)
		{
			return text2;
		}
		return text2 + ": " + text;
	}

	public static string NeedsUserClick()
	{
		return L("Gói này cần bạn bấm 1 lần trong lúc cài.", "This package needs one click from you during setup.");
	}

	public static string Lifecycle(PackageLifecycle l)
	{
		return l switch
		{
			PackageLifecycle.Deprecated => L("Gói đã ngừng khuyến nghị: vẫn cài tay được, không nằm trong bộ cài tự động.", "Package deprecated: can still be installed manually, not part of automatic bundles."), 
			PackageLifecycle.VendorChanged => L("Nhà phát hành của gói đã thay đổi.", "This package's publisher has changed."), 
			PackageLifecycle.SignerChanged => L("Chữ ký số của gói đã đổi sang nhà ký mới (CA05 đã duyệt lại).", "The package's code signer has changed (re-approved by CA05)."), 
			_ => "", 
		};
	}

	public static string Trust(CatalogTrustError e)
	{
		return e switch
		{
			CatalogTrustError.None => "", 
			CatalogTrustError.NoKey => L("Bản CA05 này chưa có khóa xác minh danh mục phần mềm.", "This CA05 build has no software catalog verification key."), 
			CatalogTrustError.BadSignature => L("Chữ ký danh mục không hợp lệ (danh mục có thể bị sửa).", "Invalid catalog signature (the catalog may have been altered)."), 
			CatalogTrustError.CryptoFailed => L("Không kiểm tra được chữ ký danh mục (lỗi bộ mã hóa Windows).", "Could not check the catalog signature (Windows crypto error)."), 
			CatalogTrustError.Expired => L("Danh mục đã hết hạn; cần kết nối mạng để tải bản mới.", "The catalog has expired; connect to the internet to get a new one."), 
			CatalogTrustError.NotYetValid => L("Danh mục có thời điểm phát hành ở tương lai: kiểm tra đồng hồ máy.", "The catalog is dated in the future: check the PC clock."), 
			CatalogTrustError.Rollback => L("Máy chủ trả danh mục cũ hơn bản đã có; đã từ chối.", "The server returned an older catalog than the one on file; rejected."), 
			CatalogTrustError.UnsupportedSchema => L("Danh mục dùng định dạng mới hơn; cần cập nhật CA05.", "The catalog uses a newer format; update CA05."), 
			CatalogTrustError.ValidityTooLong => L("Danh mục ghi thời hạn dài bất thường; đã từ chối.", "The catalog claims an unusually long validity; rejected."), 
			_ => L("Không có danh mục phần mềm hợp lệ.", "No valid software catalog."), 
		};
	}
}
