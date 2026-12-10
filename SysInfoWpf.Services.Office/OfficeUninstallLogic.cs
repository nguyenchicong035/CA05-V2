using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace SysInfoWpf.Services.Office;

public static class OfficeUninstallLogic
{
	public const string SupportUninstallUrl = "https://support.microsoft.com/office/9dd49b83-264a-477a-8fcc-2fdf5dbf61d8";

	public const string TroubleshooterUrl = "https://aka.ms/SaRA-officeUninstallFromPC";

	private static readonly Regex ProductIdRx = new Regex("^[A-Za-z0-9]{2,64}$", RegexOptions.CultureInvariant);

	private static readonly Regex LanguageRx = new Regex("^[a-zA-Z]{2,3}(-[a-zA-Z0-9]{2,8}){1,2}$", RegexOptions.CultureInvariant);

	private static readonly Regex StoreNameRx = new Regex("^Microsoft\\.Office\\.Desktop(\\.[A-Za-z0-9]+)*$", RegexOptions.CultureInvariant);

	private static readonly Regex MsiArgsRx = new Regex("^\\s*/[xX]\\s*(\\{[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\\})\\s*$", RegexOptions.CultureInvariant);

	private static readonly Regex SafeTokenRx = new Regex("^[A-Za-z0-9_.:\\\\/=\\-]+$", RegexOptions.CultureInvariant);

	private const string ShellMeta = "\"&|<>^%!;`$'\r\n\t";

	public static IReadOnlyList<string> DefaultAllowedRoots()
	{
		return (from d in new Environment.SpecialFolder[4]
			{
				Environment.SpecialFolder.ProgramFiles,
				Environment.SpecialFolder.ProgramFilesX86,
				Environment.SpecialFolder.CommonProgramFiles,
				Environment.SpecialFolder.CommonProgramFilesX86
			}.Select(Environment.GetFolderPath)
			where !string.IsNullOrEmpty(d)
			select d).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static bool IsValidProductId(string id)
	{
		if (!string.IsNullOrEmpty(id))
		{
			return ProductIdRx.IsMatch(id);
		}
		return false;
	}

	public static bool IsValidLanguage(string lang)
	{
		if (!string.IsNullOrEmpty(lang))
		{
			return LanguageRx.IsMatch(lang);
		}
		return false;
	}

	public static string StorePackageName(string packageFamilyName)
	{
		if (string.IsNullOrWhiteSpace(packageFamilyName))
		{
			return null;
		}
		string text = packageFamilyName.Split('_')[0];
		if (!StoreNameRx.IsMatch(text))
		{
			return null;
		}
		return text;
	}

	public static IReadOnlyList<OfficeUninstallPlanItem> Plan(OfficeUninstallMode mode, IReadOnlyList<OfficeInstalledProduct> selected)
	{
		return (from p in selected ?? Array.Empty<OfficeInstalledProduct>()
			where p != null
			select PlanFor(mode, p)).ToList();
	}

	public static OfficeUninstallPlanItem PlanFor(OfficeUninstallMode mode, OfficeInstalledProduct p)
	{
		OfficeUninstallPlanItem it = new OfficeUninstallPlanItem
		{
			Product = p
		};
		string text = (string.IsNullOrWhiteSpace(p.DisplayName) ? p.Id : p.DisplayName);
		if (p.Source == OfficeProductSource.Store)
		{
			if (StorePackageName(p.Id) == null)
			{
				return NotSupported(it, "Không nhận ra gói Microsoft Store của " + text + ". Gỡ trong Cài đặt > Ứng dụng > Ứng dụng đã cài.", "Could not recognize the Microsoft Store package of " + text + ". Remove it in Settings > Apps > Installed apps.");
			}
			return Set(it, OfficeUninstallMethod.StoreUninstall, "Gỡ gói Microsoft Store của " + text + " cho tài khoản Windows đang dùng (Remove-AppxPackage). Tài liệu, email và OneDrive không bị xóa.", "Remove the Microsoft Store package of " + text + " for the current Windows account (Remove-AppxPackage). Documents, email and OneDrive are not deleted.");
		}
		if (mode == OfficeUninstallMode.DeepOfficial && p.Source == OfficeProductSource.ClickToRun && IsValidProductId(p.Id))
		{
			return Set(it, OfficeUninstallMethod.OdtRemove, "Gỡ sạch " + text + " cùng MỌI sản phẩm Office Click-to-Run khác trên máy (kể cả Visio, Project, gói ngôn ngữ) bằng công cụ gỡ chính thức của Microsoft, tự động, chạy ẩn. Tài liệu và email giữ nguyên.", "Fully removes " + text + " and EVERY other Click-to-Run Office product on this PC (including Visio, Project, language packs) with Microsoft's official removal tool, automatically, in the background. Documents and email are kept.");
		}
		switch (p.Source)
		{
		case OfficeProductSource.ClickToRun:
			if (!IsValidProductId(p.Id) || (p.IsLanguagePack && !p.Languages.Any(IsValidLanguage)))
			{
				return NotSupported(it, "Mã sản phẩm của " + text + " không hợp lệ. Dùng chế độ gỡ sạch hoặc hướng dẫn chính thức.", "The product ID of " + text + " is not valid. Use deep removal or the official guide.");
			}
			return Set(it, OfficeUninstallMethod.OdtRemove, "Gỡ đúng sản phẩm " + text + " bằng công cụ gỡ chính thức của Microsoft. Các bản Office khác, tài liệu và email giữ nguyên.", "Remove only " + text + " with Microsoft's official removal tool. Other Office products, documents and email are kept.");
		case OfficeProductSource.Msi:
			if (ParseUninstallString(p.UninstallString, DefaultAllowedRoots(), Environment.SystemDirectory) == null)
			{
				return NotSupported(it, "Chuỗi gỡ của " + text + " không an toàn hoặc không nhận ra. Dùng chế độ gỡ sạch hoặc hướng dẫn chính thức.", "The uninstall command of " + text + " is unsafe or unrecognized. Use deep removal or the official guide.");
			}
			return Set(it, OfficeUninstallMethod.RegisteredUninstaller, "Chạy bộ gỡ do chính bộ cài " + text + " đăng ký với Windows. Tài liệu và email giữ nguyên.", "Run the uninstaller that " + text + " registered with Windows. Documents and email are kept.");
		default:
			return NotSupported(it, "Không rõ cách " + text + " được cài nên không gỡ tự động được. Hãy tự gỡ trong Cài đặt > Ứng dụng > Ứng dụng đã cài.", "Unknown install type for " + text + ", so it cannot be removed automatically. Remove it yourself in Settings > Apps > Installed apps.");
		}
	}

	private static OfficeUninstallPlanItem Set(OfficeUninstallPlanItem it, OfficeUninstallMethod m, string vi, string en)
	{
		it.Method = m;
		it.ExplainVi = vi;
		it.ExplainEn = en;
		return it;
	}

	private static OfficeUninstallPlanItem NotSupported(OfficeUninstallPlanItem it, string vi, string en)
	{
		it.Method = OfficeUninstallMethod.NotSupported;
		it.ExplainVi = vi;
		it.ExplainEn = en;
		return it;
	}

	public static string BuildRemoveXml(IEnumerable<OfficeInstalledProduct> products)
	{
		return BuildRemoveXml(products, removeAll: false);
	}

	public static string BuildRemoveXml(IEnumerable<OfficeInstalledProduct> products, bool removeAll)
	{
		XElement xElement = new XElement("Remove");
		Dictionary<string, XElement> dictionary = new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (OfficeInstalledProduct item in products ?? Enumerable.Empty<OfficeInstalledProduct>())
		{
			if (item == null || item.Source != OfficeProductSource.ClickToRun)
			{
				throw new ArgumentException("only Click-to-Run products");
			}
			if (!IsValidProductId(item.Id))
			{
				throw new ArgumentException("invalid product id");
			}
			if (!dictionary.TryGetValue(item.Id, out var value))
			{
				value = new XElement("Product", new XAttribute("ID", item.Id));
				dictionary[item.Id] = value;
				xElement.Add(value);
			}
			if (!item.IsLanguagePack)
			{
				hashSet.Add(item.Id);
				continue;
			}
			List<string> list = item.Languages.Where(IsValidLanguage).ToList();
			if (list.Count == 0)
			{
				throw new ArgumentException("language pack without language");
			}
			foreach (string l in list.Select((string x) => x.ToLowerInvariant()))
			{
				if (!value.Elements("Language").Any((XElement e) => (string?)e.Attribute("ID") == l))
				{
					value.Add(new XElement("Language", new XAttribute("ID", l)));
				}
			}
		}
		foreach (string item2 in hashSet)
		{
			dictionary[item2].Elements("Language").Remove();
		}
		if (!xElement.HasElements)
		{
			throw new ArgumentException("nothing to remove");
		}
		if (removeAll)
		{
			xElement = new XElement("Remove", new XAttribute("All", "TRUE"));
		}
		return new XElement("Configuration", xElement, new XElement("Display", new XAttribute("Level", "None"))).ToString();
	}

	public static OfficeUninstallCommand ParseUninstallString(string raw, IReadOnlyList<string> allowedRoots, string system32)
	{
		if (string.IsNullOrWhiteSpace(raw) || raw.Length > 1024)
		{
			return null;
		}
		string text = raw.Trim();
		if (text.Any(char.IsControl))
		{
			return null;
		}
		string text2;
		string text3;
		if (text[0] == '"')
		{
			int num = text.IndexOf('"', 1);
			if (num < 2)
			{
				return null;
			}
			text2 = text.Substring(1, num - 1);
			text3 = text.Substring(num + 1);
			if (text3.Length > 0 && text3[0] != ' ')
			{
				return null;
			}
		}
		else if (text.StartsWith("msiexec ", StringComparison.OrdinalIgnoreCase))
		{
			text2 = "msiexec";
			text3 = text.Substring(7);
		}
		else
		{
			int num2 = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
			if (num2 < 0)
			{
				return null;
			}
			int num3 = num2 + 4;
			if (num3 < text.Length && text[num3] != ' ' && text[num3] != '/')
			{
				return null;
			}
			text2 = text.Substring(0, num3);
			text3 = text.Substring(num3);
		}
		if (text2.IndexOfAny("\"&|<>^%!;`$'\r\n\t".ToCharArray()) >= 0)
		{
			return null;
		}
		string text4 = text2.Replace('/', '\\');
		string text5 = text4.Substring(text4.LastIndexOf('\\') + 1);
		if (text5.Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase) || text5.Equals("msiexec", StringComparison.OrdinalIgnoreCase))
		{
			if (text4.Contains('\\'))
			{
				string text6 = SafeFull(Path.GetDirectoryName(text4));
				string text7 = SafeFull(system32);
				string value = SafeFull(Path.Combine(Path.GetDirectoryName(text7) ?? "", "SysWOW64"));
				if (text6 == null || (!text6.Equals(text7, StringComparison.OrdinalIgnoreCase) && !text6.Equals(value, StringComparison.OrdinalIgnoreCase)))
				{
					return null;
				}
			}
			Match match = MsiArgsRx.Match(text3);
			if (!match.Success)
			{
				return null;
			}
			OfficeUninstallCommand officeUninstallCommand = new OfficeUninstallCommand();
			officeUninstallCommand.FileName = Path.Combine(system32, "msiexec.exe");
			officeUninstallCommand.Args = new string[4]
			{
				"/x",
				match.Groups[1].Value.ToUpperInvariant(),
				"/qn",
				"/norestart"
			};
			officeUninstallCommand.IsMsiexec = true;
			return officeUninstallCommand;
		}
		if (!text5.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !Path.IsPathRooted(text4) || text4.StartsWith("\\\\", StringComparison.Ordinal))
		{
			return null;
		}
		string full = SafeFull(text4);
		if (full == null || !(allowedRoots ?? Array.Empty<string>()).Any((string r) => IsUnder(full, r)))
		{
			return null;
		}
		if (full.IndexOf("\\Microsoft Shared\\", StringComparison.OrdinalIgnoreCase) < 0 && full.IndexOf("\\Microsoft Office\\", StringComparison.OrdinalIgnoreCase) < 0)
		{
			return null;
		}
		string[] array = text3.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		if (array.Any((string a) => !SafeTokenRx.IsMatch(a)))
		{
			return null;
		}
		return new OfficeUninstallCommand
		{
			FileName = full,
			Args = array,
			NeedsMicrosoftSignature = true
		};
	}

	private static string SafeFull(string p)
	{
		if (string.IsNullOrWhiteSpace(p))
		{
			return null;
		}
		try
		{
			return Path.GetFullPath(p).TrimEnd('\\');
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static bool IsUnder(string full, string root)
	{
		string text = SafeFull(root);
		if (text != null)
		{
			return full.StartsWith(text + "\\", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static IReadOnlyList<string> StoreRemoveArgs(string packageFamilyName)
	{
		string text = StorePackageName(packageFamilyName) ?? throw new ArgumentException("not an Office Store package");
		return new string[4]
		{
			"-NoProfile",
			"-NonInteractive",
			"-Command",
			"$ErrorActionPreference='Stop'; Get-AppxPackage -Name '" + text + "' | Remove-AppxPackage"
		};
	}

	public static (bool Ok, bool Reboot) ExitMeaning(int code)
	{
		switch (code)
		{
		default:
			return (Ok: false, Reboot: false);
		case 1641:
		case 3010:
			return (Ok: true, Reboot: true);
		case 0:
		case 1605:
			return (Ok: true, Reboot: false);
		}
	}

	private static string Key(OfficeInstalledProduct p)
	{
		return p.Source.ToString() + "|" + (p.Id ?? "").Trim().ToLowerInvariant();
	}

	public static OfficeUninstallRow RowOutcome(OfficeInstalledProduct prod, OfficeUninstallResult r, bool notSupported)
	{
		if (r.Error == OfficeErrorCode.Cancelled)
		{
			return OfficeUninstallRow.Stopped;
		}
		if (r.Error != OfficeErrorCode.None)
		{
			return OfficeUninstallRow.Failed;
		}
		if (notSupported)
		{
			return OfficeUninstallRow.NotSupported;
		}
		if (r.Remaining.Any((OfficeInstalledProduct x) => x == prod || Key(x) == Key(prod)))
		{
			return OfficeUninstallRow.StillPresent;
		}
		if (!r.ToolFinished)
		{
			return OfficeUninstallRow.ToolNotFinished;
		}
		return OfficeUninstallRow.Removed;
	}

	public static IReadOnlyList<OfficeInstalledProduct> Remaining(IEnumerable<OfficeInstalledProduct> attempted, OfficeInventory after)
	{
		List<OfficeInstalledProduct> list = (attempted ?? Enumerable.Empty<OfficeInstalledProduct>()).Where((OfficeInstalledProduct p) => p != null).ToList();
		if (after == null || !string.IsNullOrEmpty(after.Error))
		{
			return list;
		}
		HashSet<string> now = new HashSet<string>(after.Products.Where((OfficeInstalledProduct p) => p != null).Select(Key));
		return list.Where((OfficeInstalledProduct p) => now.Contains(Key(p))).ToList();
	}
}
