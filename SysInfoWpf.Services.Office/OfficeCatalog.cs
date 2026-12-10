using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.Office;

public static class OfficeCatalog
{
	private static readonly OfficeApp[] HomeApps = new OfficeApp[4]
	{
		OfficeApp.Word,
		OfficeApp.Excel,
		OfficeApp.PowerPoint,
		OfficeApp.OneNote
	};

	private static readonly OfficeApp[] HomeBusinessApps = new OfficeApp[5]
	{
		OfficeApp.Word,
		OfficeApp.Excel,
		OfficeApp.PowerPoint,
		OfficeApp.OneNote,
		OfficeApp.Outlook
	};

	private static readonly OfficeApp[] M365Apps = new OfficeApp[7]
	{
		OfficeApp.Word,
		OfficeApp.Excel,
		OfficeApp.PowerPoint,
		OfficeApp.Outlook,
		OfficeApp.OneNote,
		OfficeApp.Access,
		OfficeApp.OneDrive
	};

	private const string ConsumerPortal = "https://account.microsoft.com/services";

	private const string BusinessPortal = "https://portal.office.com/account";

	public static IReadOnlyList<OfficeProduct> All { get; } = new OfficeProduct[10]
	{
		new OfficeProduct
		{
			Key = "m365-personal",
			NameVi = "Microsoft 365 Personal",
			NameEn = "Microsoft 365 Personal",
			Audience = OfficeAudience.Personal,
			Method = OfficeInstallMethod.AccountPortal,
			PortalUrl = "https://account.microsoft.com/services",
			Apps = M365Apps,
			NoteVi = "Cài từ trang tài khoản Microsoft của bạn (đăng nhập bằng tài khoản đã mua gói). Microsoft chưa công bố mã sản phẩm ODT cho gói này.",
			NoteEn = "Install from your Microsoft account page (sign in with the account that owns the plan). Microsoft has not published an ODT product ID for this plan."
		},
		new OfficeProduct
		{
			Key = "m365-family",
			NameVi = "Microsoft 365 Family",
			NameEn = "Microsoft 365 Family",
			Audience = OfficeAudience.Personal,
			Method = OfficeInstallMethod.AccountPortal,
			PortalUrl = "https://account.microsoft.com/services",
			Apps = M365Apps,
			NoteVi = "Cài từ trang tài khoản Microsoft của bạn (người được chia sẻ gói cũng đăng nhập tài khoản của mình). Microsoft chưa công bố mã sản phẩm ODT cho gói này.",
			NoteEn = "Install from your Microsoft account page (people sharing the plan sign in with their own account). Microsoft has not published an ODT product ID for this plan."
		},
		new OfficeProduct
		{
			Key = "home-2024",
			NameVi = "Office Home 2024",
			NameEn = "Office Home 2024",
			ProductId = "Home2024Retail",
			Channel = "Current",
			Audience = OfficeAudience.Personal,
			Method = OfficeInstallMethod.Odt,
			SupportEnds = new DateTime(2029, 10, 9),
			Apps = HomeApps,
			PortalUrl = "https://account.microsoft.com/services",
			NoteVi = "Mua một lần, dùng cho 1 máy, chỉ dùng cá nhân (không thương mại). Không có Outlook, Access. Sau khi cài, mở Word và đăng nhập tài khoản Microsoft đã nhận mã sản phẩm.",
			NoteEn = "One-time purchase for 1 PC, personal (non-commercial) use only. No Outlook or Access. After installing, open Word and sign in with the Microsoft account the product key was redeemed to."
		},
		new OfficeProduct
		{
			Key = "home-business-2024",
			NameVi = "Office Home & Business 2024",
			NameEn = "Office Home & Business 2024",
			ProductId = "HomeBusiness2024Retail",
			Channel = "Current",
			Audience = OfficeAudience.Personal,
			Method = OfficeInstallMethod.Odt,
			SupportEnds = new DateTime(2029, 10, 9),
			Apps = HomeBusinessApps,
			PortalUrl = "https://account.microsoft.com/services",
			NoteVi = "Mua một lần, dùng cho 1 máy, được dùng cho công việc kinh doanh. Không có Access. Sau khi cài, mở Word và đăng nhập tài khoản Microsoft đã nhận mã sản phẩm.",
			NoteEn = "One-time purchase for 1 PC, commercial use allowed. No Access. After installing, open Word and sign in with the Microsoft account the product key was redeemed to."
		},
		new OfficeProduct
		{
			Key = "m365-apps-business",
			NameVi = "Microsoft 365 Apps for business",
			NameEn = "Microsoft 365 Apps for business",
			ProductId = "O365BusinessEEANoTeamsRetail",
			Channel = "Current",
			Audience = OfficeAudience.Business,
			Method = OfficeInstallMethod.Odt,
			Apps = M365Apps,
			PortalUrl = "https://portal.office.com/account",
			NoteVi = "Cần tài khoản công việc hoặc trường học có giấy phép Microsoft 365 Apps for business. Sau khi cài, đăng nhập tài khoản đó. Không kèm Teams (tải riêng).",
			NoteEn = "Requires a work or school account with a Microsoft 365 Apps for business license. Sign in with that account after installing. Teams is not included (separate download)."
		},
		new OfficeProduct
		{
			Key = "m365-apps-enterprise",
			NameVi = "Microsoft 365 Apps for enterprise",
			NameEn = "Microsoft 365 Apps for enterprise",
			ProductId = "O365ProPlusEEANoTeamsRetail",
			Channel = "Current",
			Audience = OfficeAudience.Business,
			Method = OfficeInstallMethod.Odt,
			Apps = M365Apps,
			PortalUrl = "https://portal.office.com/account",
			NoteVi = "Cần tài khoản công việc hoặc trường học có giấy phép Microsoft 365 Apps for enterprise. Sau khi cài, đăng nhập tài khoản đó. Không kèm Teams (tải riêng). Máy do tổ chức quản lý nên để bộ phận IT cài.",
			NoteEn = "Requires a work or school account with a Microsoft 365 Apps for enterprise license. Sign in with that account after installing. Teams is not included (separate download). On organization-managed PCs, let your IT department install it."
		},
		new OfficeProduct
		{
			Key = "ltsc-standard-2024",
			NameVi = "Office LTSC Standard 2024",
			NameEn = "Office LTSC Standard 2024",
			ProductId = "Standard2024Volume",
			Channel = "PerpetualVL2024",
			Audience = OfficeAudience.VolumeOrganization,
			Method = OfficeInstallMethod.Odt,
			IsVolume = true,
			SupportEnds = new DateTime(2029, 10, 9),
			Apps = new OfficeApp[5]
			{
				OfficeApp.Word,
				OfficeApp.Excel,
				OfficeApp.PowerPoint,
				OfficeApp.Outlook,
				OfficeApp.OneNote
			},
			PortalUrl = "https://learn.microsoft.com/en-us/office/ltsc/2024/overview",
			NoteVi = "Chỉ dành cho tổ chức có hợp đồng giấy phép Volume. Kích hoạt do bộ phận IT của tổ chức thực hiện (KMS / MAK của tổ chức), CA05 không kích hoạt.",
			NoteEn = "Only for organizations with a Volume License agreement. Activation is done by the organization's IT department (its own KMS / MAK); CA05 does not activate."
		},
		new OfficeProduct
		{
			Key = "ltsc-proplus-2024",
			NameVi = "Office LTSC Professional Plus 2024",
			NameEn = "Office LTSC Professional Plus 2024",
			ProductId = "ProPlus2024Volume",
			Channel = "PerpetualVL2024",
			Audience = OfficeAudience.VolumeOrganization,
			Method = OfficeInstallMethod.Odt,
			IsVolume = true,
			SupportEnds = new DateTime(2029, 10, 9),
			Apps = new OfficeApp[6]
			{
				OfficeApp.Word,
				OfficeApp.Excel,
				OfficeApp.PowerPoint,
				OfficeApp.Outlook,
				OfficeApp.OneNote,
				OfficeApp.Access
			},
			PortalUrl = "https://learn.microsoft.com/en-us/office/ltsc/2024/overview",
			NoteVi = "Chỉ dành cho tổ chức có hợp đồng giấy phép Volume. Kích hoạt do bộ phận IT của tổ chức thực hiện (KMS / MAK của tổ chức), CA05 không kích hoạt.",
			NoteEn = "Only for organizations with a Volume License agreement. Activation is done by the organization's IT department (its own KMS / MAK); CA05 does not activate."
		},
		new OfficeProduct
		{
			Key = "office-2021",
			NameVi = "Office 2021",
			NameEn = "Office 2021",
			Audience = OfficeAudience.Personal,
			Method = OfficeInstallMethod.Locked,
			SupportEnds = new DateTime(2026, 10, 13),
			Apps = HomeBusinessApps,
			PortalUrl = "https://learn.microsoft.com/en-us/lifecycle/products/office-2021",
			NoteVi = "Đã hết hỗ trợ ngày 13/10/2026: không còn bản vá bảo mật. Không cài mới. Hãy chọn Office 2024 hoặc Microsoft 365.",
			NoteEn = "Support ended on October 13, 2026: no more security updates. New installs are blocked. Choose Office 2024 or Microsoft 365 instead."
		},
		new OfficeProduct
		{
			Key = "ltsc-2021",
			NameVi = "Office LTSC 2021",
			NameEn = "Office LTSC 2021",
			Audience = OfficeAudience.VolumeOrganization,
			Method = OfficeInstallMethod.Locked,
			IsVolume = true,
			SupportEnds = new DateTime(2026, 10, 13),
			Apps = new OfficeApp[6]
			{
				OfficeApp.Word,
				OfficeApp.Excel,
				OfficeApp.PowerPoint,
				OfficeApp.Outlook,
				OfficeApp.OneNote,
				OfficeApp.Access
			},
			PortalUrl = "https://learn.microsoft.com/en-us/lifecycle/products/office-ltsc-2021",
			NoteVi = "Đã hết hỗ trợ ngày 13/10/2026: không còn bản vá bảo mật. Không cài mới. Tổ chức nên chuyển sang Office LTSC 2024.",
			NoteEn = "Support ended on October 13, 2026: no more security updates. New installs are blocked. Organizations should move to Office LTSC 2024."
		}
	};

	public static IReadOnlyList<string> AddOns { get; } = new string[3] { "visio", "project", "proofing" };

	public static OfficeProduct Find(string key)
	{
		if (!string.IsNullOrEmpty(key))
		{
			return All.FirstOrDefault((OfficeProduct p) => string.Equals(p.Key, key, StringComparison.Ordinal));
		}
		return null;
	}

	public static string AddOnProductId(string addOnKey, OfficeProduct main)
	{
		if (main == null || string.IsNullOrEmpty(main.ProductId) || main.Method != OfficeInstallMethod.Odt)
		{
			return null;
		}
		string text;
		if (main.IsVolume)
		{
			text = "2024Volume";
		}
		else
		{
			text = ((main.Audience == OfficeAudience.Business) ? "Retail" : "2024Retail");
		}
		return addOnKey switch
		{
			"visio" => "VisioPro" + text, 
			"project" => "ProjectPro" + text, 
			"proofing" => "ProofingTools", 
			_ => null, 
		};
	}
}
