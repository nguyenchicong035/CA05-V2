using System;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.SoftwareCenter.Install;

public static class StoreInstall
{
	private static readonly Regex ProductIdRe = new Regex("^(?:[0-9A-Z]{12}|XP[0-9A-Z]{12})$", RegexOptions.CultureInvariant);

	public const string TermsUrl = "https://www.microsoft.com/storedocs/terms-of-sale";

	public const string ServicesAgreementUrl = "https://www.microsoft.com/servicesagreement";

	public const string PrivacyUrl = "https://privacy.microsoft.com/privacystatement";

	public const int ErrSourcesInvalid = -1978335221;

	public const int ErrSourceDataMissing = -1978335217;

	public const int ErrSourceNameMissing = -1978335214;

	public const int ErrNoAppFound = -1978335212;

	public const int ErrNoSources = -1978335211;

	public const int ErrStoreBlocked = -1978335205;

	public const int ErrStoreAppBlocked = -1978335204;

	public const int ErrStoreInstallFailed = -1978335202;

	public const int ErrDownload = -1978335224;

	public static bool IsProductId(string id)
	{
		if (id != null)
		{
			return ProductIdRe.IsMatch(id);
		}
		return false;
	}

	public static bool IsLatest(string version)
	{
		return string.Equals(version?.Trim(), "latest", StringComparison.OrdinalIgnoreCase);
	}

	public static string[] Args(bool upgrade, string productId)
	{
		if (!IsProductId(productId))
		{
			throw new ArgumentException("bad store product id", "productId");
		}
		return new string[9]
		{
			upgrade ? "upgrade" : "install",
			"--id",
			productId,
			"--source",
			"msstore",
			"--exact",
			"--accept-package-agreements",
			"--accept-source-agreements",
			"--silent"
		};
	}

	public static string PageUrl(string productId)
	{
		if (!IsProductId(productId))
		{
			return "";
		}
		return "https://apps.microsoft.com/detail/" + productId;
	}

	public static bool Unfixable(int exitCode)
	{
		if (exitCode == -1978335212 || (uint)(exitCode - -1978335205) <= 1u)
		{
			return true;
		}
		return false;
	}

	public static (string Vi, string En)? DescribeExit(int exitCode, string output)
	{
		string text = output ?? "";
		bool flag = text.IndexOf("blocked by policy", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("Group Policy", StringComparison.OrdinalIgnoreCase) >= 0;
		if (exitCode == -1978335205 || (flag && exitCode != -1978335204))
		{
			return ("Microsoft Store bị tắt bằng chính sách trên máy này (Group Policy / quản trị tổ chức). Nhờ quản trị viên bật lại Store, hoặc tải bản cài từ trang hãng.", "Microsoft Store is turned off by policy on this PC (Group Policy / organization admin). Ask your admin to turn the Store back on, or get the installer from the publisher's site.");
		}
		bool flag2;
		switch (exitCode)
		{
		case -1978335204:
			return ("Chính sách trên máy này chặn cài ứng dụng này từ Microsoft Store. Liên hệ quản trị viên.", "Policy on this PC blocks installing this app from Microsoft Store. Contact your admin.");
		case -1978335221:
		case -1978335217:
		case -1978335214:
		case -1978335211:
			flag2 = true;
			break;
		default:
			flag2 = false;
			break;
		}
		if (flag2)
		{
			return ("Máy chưa có nguồn Microsoft Store (msstore) cho winget hoặc nguồn bị hỏng. Mở Terminal (Admin), chạy \"winget source reset --force\" rồi thử lại.", "winget has no working Microsoft Store (msstore) source on this PC. Open Terminal (Admin), run \"winget source reset --force\", then try again.");
		}
		switch (exitCode)
		{
		case -1978335212:
			return ("Không tìm thấy ứng dụng này trên Microsoft Store (có thể chưa phát hành ở khu vực của máy). Mở trang Store của ứng dụng để kiểm tra.", "This app was not found on Microsoft Store (it may not be available in this PC's region). Open the app's Store page to check.");
		default:
			if (!Regex.IsMatch(text, "0x80072(EE7|EFD|EFE|F8F|EE2)", RegexOptions.IgnoreCase))
			{
				if (exitCode == -1978335202)
				{
					return ("Microsoft Store cài ứng dụng không được. Mở ứng dụng Microsoft Store, cập nhật Store (Thư viện > Nhận bản cập nhật) rồi thử lại.", "Microsoft Store could not install the app. Open the Microsoft Store app, update the Store (Library > Get updates), then try again.");
				}
				return null;
			}
			goto case -1978335224;
		case -1978335224:
			return ("Không kết nối được tới Microsoft Store. Kiểm tra mạng (tường lửa / proxy không chặn Store) rồi thử lại.", "Could not reach Microsoft Store. Check the network (firewall / proxy must not block the Store), then try again.");
		}
	}
}
