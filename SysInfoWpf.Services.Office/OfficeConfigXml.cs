using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace SysInfoWpf.Services.Office;

public static class OfficeConfigXml
{
	public static IReadOnlyList<string> AllowedLanguages { get; } = new string[3] { "vi-vn", "en-us", "MatchOS" };

	public static IReadOnlyList<string> DeployChannels { get; } = new string[3] { "Current", "MonthlyEnterprise", "SemiAnnual" };

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static bool CanPickChannel(OfficeProduct p)
	{
		if (p != null && p.Audience == OfficeAudience.Business)
		{
			return !p.IsVolume;
		}
		return false;
	}

	private static string OdtAppId(OfficeApp app)
	{
		return app switch
		{
			OfficeApp.Word => "Word", 
			OfficeApp.Excel => "Excel", 
			OfficeApp.PowerPoint => "PowerPoint", 
			OfficeApp.Outlook => "Outlook", 
			OfficeApp.OneNote => "OneNote", 
			OfficeApp.Access => "Access", 
			OfficeApp.Publisher => "Publisher", 
			OfficeApp.Teams => "Teams", 
			OfficeApp.OneDrive => "OneDrive", 
			_ => throw new ArgumentOutOfRangeException("app"), 
		};
	}

	public static OfficeErrorCode Validate(OfficeInstallRequest request, bool os64Bit, out string reason)
	{
		reason = "";
		OfficeProduct officeProduct = request?.Product;
		OfficeProduct cat = ((officeProduct == null) ? null : OfficeCatalog.Find(officeProduct.Key));
		if (cat == null || cat.ProductId != officeProduct.ProductId || cat.Channel != officeProduct.Channel || cat.IsVolume != officeProduct.IsVolume || cat.Method != officeProduct.Method)
		{
			reason = L("Sản phẩm không có trong danh mục của CA05.", "The product is not in the CA05 catalog.");
			return OfficeErrorCode.InvalidProductId;
		}
		if (cat.Method == OfficeInstallMethod.Locked)
		{
			reason = L(cat.NameVi + " đang bị khóa: " + cat.NoteVi, cat.NameEn + " is locked: " + cat.NoteEn);
			return OfficeErrorCode.ProductLocked;
		}
		if (cat.Method != OfficeInstallMethod.Odt || string.IsNullOrEmpty(cat.ProductId))
		{
			reason = L(cat.NameVi + " cài từ trang tài khoản Microsoft, không cài bằng ODT.", cat.NameEn + " is installed from the Microsoft account page, not with ODT.");
			return OfficeErrorCode.InvalidConfig;
		}
		if (cat.IsVolume && !request.VolumeLicenseConfirmed)
		{
			reason = L("Bản Volume / LTSC chỉ dành cho tổ chức có giấy phép Volume. Cần xác nhận trước khi cài.", "Volume / LTSC editions are only for organizations with a Volume License. Confirmation is required before installing.");
			return OfficeErrorCode.VolumeNotConfirmed;
		}
		IReadOnlyList<OfficeApp> readOnlyList = request.Apps ?? Array.Empty<OfficeApp>();
		if (readOnlyList.Count == 0)
		{
			reason = L("Chưa chọn ứng dụng nào để cài.", "No app selected to install.");
			return OfficeErrorCode.InvalidConfig;
		}
		List<OfficeApp> list = readOnlyList.Where((OfficeApp a) => !cat.Apps.Contains(a)).Distinct().ToList();
		if (list.Count > 0)
		{
			string text = string.Join(", ", list);
			reason = L("Ứng dụng không thuộc " + cat.NameVi + ": " + text, "Apps not included in " + cat.NameEn + ": " + text);
			return OfficeErrorCode.InvalidConfig;
		}
		IReadOnlyList<string> readOnlyList2 = request.Languages ?? Array.Empty<string>();
		if (readOnlyList2.Count == 0)
		{
			reason = L("Chưa chọn ngôn ngữ.", "No language selected.");
			return OfficeErrorCode.InvalidConfig;
		}
		string text2 = readOnlyList2.FirstOrDefault((string l) => CanonicalLanguage(l) == null);
		if (text2 != null || readOnlyList2.Any((string l) => l == null))
		{
			reason = L("Ngôn ngữ không hỗ trợ: " + text2, "Unsupported language: " + text2);
			return OfficeErrorCode.InvalidConfig;
		}
		if (request.Arch == OfficeArch.X64 && !os64Bit)
		{
			reason = L("Windows 32-bit không cài được Office 64-bit.", "64-bit Office cannot be installed on 32-bit Windows.");
			return OfficeErrorCode.WrongArchitecture;
		}
		if (request.Arch == OfficeArch.X86 && !cat.Supports32Bit)
		{
			reason = L(cat.NameVi + " không có bản 32-bit.", cat.NameEn + " has no 32-bit edition.");
			return OfficeErrorCode.WrongArchitecture;
		}
		if (!Enum.IsDefined(request.Arch))
		{
			reason = L("Kiến trúc không hợp lệ.", "Invalid architecture.");
			return OfficeErrorCode.WrongArchitecture;
		}
		string text3 = request.Channel ?? "";
		if (text3.Length > 0 && (!CanPickChannel(cat) || !DeployChannels.Contains(text3)))
		{
			reason = L("Kênh cập nhật không dùng được cho " + cat.NameVi + ": " + text3, "Update channel not available for " + cat.NameEn + ": " + text3);
			return OfficeErrorCode.IncompatibleChannel;
		}
		string text4 = (request.AddOns ?? Array.Empty<string>()).FirstOrDefault((string k) => OfficeCatalog.AddOnProductId(k, cat) == null);
		if (text4 != null || (request.AddOns ?? Array.Empty<string>()).Any((string k) => k == null))
		{
			reason = L("Sản phẩm kèm không hợp lệ: " + text4, "Invalid add-on product: " + text4);
			return OfficeErrorCode.InvalidConfig;
		}
		return OfficeErrorCode.None;
	}

	private static string CanonicalLanguage(string lang)
	{
		if (lang != null)
		{
			return AllowedLanguages.FirstOrDefault((string a) => string.Equals(a, lang.Trim(), StringComparison.OrdinalIgnoreCase));
		}
		return null;
	}

	public static string ResolveArch(OfficeArch arch, bool os64Bit, InstalledOffice existing)
	{
		if (!os64Bit)
		{
			return "32";
		}
		switch (arch)
		{
		case OfficeArch.X64:
			return "64";
		case OfficeArch.X86:
			return "32";
		default:
			if (existing != null && (existing.Kind == OfficeInstallKind.ClickToRun || existing.Kind == OfficeInstallKind.Both))
			{
				if (string.Equals(existing.Platform, "x86", StringComparison.OrdinalIgnoreCase))
				{
					return "32";
				}
				string.Equals(existing.Platform, "x64", StringComparison.OrdinalIgnoreCase);
				return "64";
			}
			return "64";
		}
	}

	public static string Build(OfficeInstallRequest request, string resolvedArch, string sourcePath)
	{
		return Build(request, resolvedArch, sourcePath, portable: false);
	}

	public static string Build(OfficeInstallRequest request, string resolvedArch, string sourcePath, bool portable)
	{
		if (resolvedArch != "64" && resolvedArch != "32")
		{
			throw new ArgumentException(L("Kiến trúc phải là \"64\" hoặc \"32\".", "Architecture must be \"64\" or \"32\"."), "resolvedArch");
		}
		if (Validate(request, os64Bit: true, out var reason) != OfficeErrorCode.None)
		{
			throw new ArgumentException(reason, "request");
		}
		if ((request.Arch == OfficeArch.X64 && resolvedArch != "64") || (request.Arch == OfficeArch.X86 && resolvedArch != "32"))
		{
			throw new ArgumentException(L("Kiến trúc đã chọn không khớp kiến trúc sẽ cài.", "The selected architecture does not match the resolved one."), "resolvedArch");
		}
		if (string.IsNullOrWhiteSpace(sourcePath) || !Path.IsPathFullyQualified(sourcePath))
		{
			throw new ArgumentException(L("Thư mục bộ cài phải là đường dẫn đầy đủ.", "The installer folder must be a full path."), "sourcePath");
		}
		OfficeProduct officeProduct = OfficeCatalog.Find(request.Product.Key);
		XElement xElement = new XElement("Product", new XAttribute("ID", officeProduct.ProductId));
		foreach (string item in request.Languages.Select(CanonicalLanguage).Distinct())
		{
			XElement xElement2 = new XElement("Language", new XAttribute("ID", item));
			if (item == "MatchOS")
			{
				xElement2.Add(new XAttribute("Fallback", "en-us"));
			}
			xElement.Add(xElement2);
		}
		foreach (string item2 in ExcludedAppIds(request.Apps))
		{
			xElement.Add(new XElement("ExcludeApp", new XAttribute("ID", item2)));
		}
		XElement xElement3 = new XElement("Add", new XAttribute("OfficeClientEdition", resolvedArch), new XAttribute("Channel", ((request.Channel ?? "").Length > 0) ? request.Channel : officeProduct.Channel));
		if (!portable)
		{
			xElement3.Add(new XAttribute("SourcePath", sourcePath));
		}
		xElement3.Add(xElement);
		foreach (string item3 in (request.AddOns ?? Array.Empty<string>()).Distinct())
		{
			XElement xElement4 = new XElement("Product", new XAttribute("ID", OfficeCatalog.AddOnProductId(item3, officeProduct)));
			foreach (string item4 in request.Languages.Select(CanonicalLanguage).Distinct())
			{
				XElement xElement5 = new XElement("Language", new XAttribute("ID", item4));
				if (item4 == "MatchOS")
				{
					xElement5.Add(new XAttribute("Fallback", "en-us"));
				}
				xElement4.Add(xElement5);
			}
			xElement3.Add(xElement4);
		}
		XElement xElement6 = new XElement("Configuration", xElement3, new XElement("Display", new XAttribute("Level", "Full"), new XAttribute("AcceptEULA", "FALSE")));
		StringBuilder stringBuilder = new StringBuilder();
		using (XmlWriter writer = XmlWriter.Create(stringBuilder, new XmlWriterSettings
		{
			Indent = true,
			OmitXmlDeclaration = true
		}))
		{
			xElement6.WriteTo(writer);
		}
		return stringBuilder.ToString();
	}

	public static IReadOnlyList<string> ExcludedAppIds(IReadOnlyList<OfficeApp> selected)
	{
		IReadOnlyList<OfficeApp> sel = selected ?? Array.Empty<OfficeApp>();
		List<string> list = (from a in Enum.GetValues<OfficeApp>()
			where !sel.Contains(a)
			select a).Select(OdtAppId).ToList();
		if (!sel.Contains(OfficeApp.Outlook))
		{
			list.Add("OutlookForWindows");
		}
		list.Add("Groove");
		list.Add("Lync");
		return list;
	}
}
