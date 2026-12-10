using System.Windows.Media;

namespace SysInfoWpf.Services;

public sealed class BloatwareItem
{
	private string _description;

	public string Name { get; set; }

	public string Description
	{
		get
		{
			if (!LanguageManager.IsEnglish)
			{
				return _description;
			}
			return LanguageManager.Translate(_description, toEnglish: true);
		}
		set
		{
			_description = value;
		}
	}

	public string Publisher { get; set; }

	public string Version { get; set; }

	public BloatwareCategory Category { get; set; }

	public BloatwareSafety Safety { get; set; }

	public bool IsSelected { get; set; }

	public bool IsAppx { get; set; }

	public string UninstallString { get; set; }

	public string QuietUninstallString { get; set; }

	public string PackageFullName { get; set; }

	public string PackageFamilyName { get; set; }

	public string InstallLocation { get; set; }

	public bool ProvisionedOnly { get; set; }

	public string WingetId { get; set; }

	public string StoreProductId { get; set; }

	public string DisplayIcon { get; set; }

	public ImageSource AppIcon { get; set; }

	public bool HasAppIcon => AppIcon != null;

	public string DefaultIconKey
	{
		get
		{
			if (!IsAppx)
			{
				return "apps";
			}
			return "g:E719:#0078D4";
		}
	}

	public string PublisherAndVersion
	{
		get
		{
			bool isEnglish = LanguageManager.IsEnglish;
			string text;
			if (string.IsNullOrWhiteSpace(Publisher))
			{
				text = (isEnglish ? "Unknown" : "Không rõ");
			}
			else
			{
				text = Publisher;
			}
			string text2 = (isEnglish ? ("  ·  Version: " + BloatwareNames.DisplayVersion(Version)) : ("  ·  Phiên bản: " + BloatwareNames.DisplayVersion(Version)));
			string text3;
			if (IsAppx)
			{
				text3 = (isEnglish ? "  ·  Microsoft Store Package (Appx)" : "  ·  Gói Microsoft Store (Appx)");
			}
			else
			{
				text3 = (isEnglish ? "  ·  Win32/MSI Application" : "  ·  Ứng dụng Win32/MSI");
			}
			if (!isEnglish)
			{
				return "Nhà phát triển: " + text + text2 + text3;
			}
			return "Publisher: " + text + text2 + text3;
		}
	}

	public string PackageTypeLabel
	{
		get
		{
			if (!IsAppx)
			{
				if (!LanguageManager.IsEnglish)
				{
					return "Ứng dụng Win32/MSI";
				}
				return "Win32/MSI Application";
			}
			if (!LanguageManager.IsEnglish)
			{
				return "Gói Microsoft Store (Appx)";
			}
			return "Microsoft Store Package (Appx)";
		}
	}

	public string CategoryName
	{
		get
		{
			bool isEnglish = LanguageManager.IsEnglish;
			switch (Category)
			{
			case BloatwareCategory.OEM:
				if (!isEnglish)
				{
					return "OEM · Hãng máy";
				}
				return "OEM · Preinstalled";
			case BloatwareCategory.TrialAV:
				if (!isEnglish)
				{
					return "Antivirus dùng thử";
				}
				return "Trial Antivirus";
			case BloatwareCategory.Sponsored:
				if (!isEnglish)
				{
					return "Quảng cáo · Tài trợ";
				}
				return "Sponsored · Promotional";
			case BloatwareCategory.WindowsBundle:
				if (!isEnglish)
				{
					return "Gói kèm Windows / AI";
				}
				return "Bundled Windows / AI Apps";
			default:
				if (!isEnglish)
				{
					return "Ứng dụng Store khác";
				}
				return "Other Store Apps";
			}
		}
	}

	public string SafetyText
	{
		get
		{
			bool isEnglish = LanguageManager.IsEnglish;
			switch (Safety)
			{
			case BloatwareSafety.Recommended:
				if (!isEnglish)
				{
					return "Khuyên gỡ";
				}
				return "Safe to remove";
			case BloatwareSafety.Caution:
				if (!isEnglish)
				{
					return "Cân nhắc";
				}
				return "Review before removing";
			default:
				if (!isEnglish)
				{
					return "Tùy chọn";
				}
				return "Optional";
			}
		}
	}

	public string SafetyColor => Safety switch
	{
		BloatwareSafety.Recommended => "#22C55E", 
		BloatwareSafety.Caution => "#F59E0B", 
		_ => "#38BDF8", 
	};

	public override string ToString()
	{
		return Name ?? "";
	}
}
