using System.Windows.Media;

namespace SysInfoWpf.Services;

public sealed class StartupAppItem
{
	private string _description;

	public string Name { get; set; }

	public string Command { get; set; }

	public string Publisher { get; set; }

	public string ExePath { get; set; }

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

	public bool ExistsOnDisk { get; set; } = true;

	public bool IsSystemCritical { get; set; }

	public bool IsRecommendedDisable { get; set; }

	public StartupImpact Impact { get; set; }

	public bool IsEnabled { get; set; }

	public StartupSource Source { get; set; }

	public ImageSource AppIcon { get; set; }

	public string PublisherDisplay
	{
		get
		{
			if (!string.IsNullOrWhiteSpace(Publisher))
			{
				if (!LanguageManager.IsEnglish)
				{
					return "Nhà phát hành: " + Publisher;
				}
				return "Publisher: " + Publisher;
			}
			if (!LanguageManager.IsEnglish)
			{
				return "Nhà phát hành: Không xác định";
			}
			return "Publisher: Unknown";
		}
	}

	public string CommandDisplay
	{
		get
		{
			if (!string.IsNullOrWhiteSpace(Command))
			{
				if (!LanguageManager.IsEnglish)
				{
					return "Lệnh: " + Command;
				}
				return "Command: " + Command;
			}
			if (!LanguageManager.IsEnglish)
			{
				return "Lệnh: (Trống)";
			}
			return "Command: (Empty)";
		}
	}

	public string RecommendationText
	{
		get
		{
			bool isEnglish = LanguageManager.IsEnglish;
			if (!ExistsOnDisk)
			{
				if (!isEnglish)
				{
					return "Đường dẫn hỏng (Nên xóa)";
				}
				return "Broken path (Should remove)";
			}
			if (IsSystemCritical)
			{
				if (!isEnglish)
				{
					return "Hệ thống / Driver (Nên giữ)";
				}
				return "System / Driver (Keep enabled)";
			}
			if (IsRecommendedDisable)
			{
				if (!isEnglish)
				{
					return "Khuyên tắt để mở máy nhanh";
				}
				return "Recommended to disable for faster boot";
			}
			if (!isEnglish)
			{
				return "Tùy chọn theo nhu cầu";
			}
			return "Optional (user preference)";
		}
	}

	public string RecommendationColor
	{
		get
		{
			if (!ExistsOnDisk)
			{
				return "#EF4444";
			}
			if (IsSystemCritical)
			{
				return "#0284C7";
			}
			if (IsRecommendedDisable)
			{
				return "#F59E0B";
			}
			return "#64748B";
		}
	}

	public string SourceDisplayName
	{
		get
		{
			bool isEnglish = LanguageManager.IsEnglish;
			switch (Source)
			{
			case StartupSource.RegistryUser:
				if (!isEnglish)
				{
					return "Registry · Người dùng";
				}
				return "Registry · Current User";
			case StartupSource.RegistryMachine:
				if (!isEnglish)
				{
					return "Registry · Máy (HKLM)";
				}
				return "Registry · Local Machine (HKLM)";
			case StartupSource.StartupFolderUser:
				if (!isEnglish)
				{
					return "Thư mục Startup · Người dùng";
				}
				return "Startup Folder · User";
			case StartupSource.StartupFolderMachine:
				if (!isEnglish)
				{
					return "Thư mục Startup · Máy";
				}
				return "Startup Folder · Common";
			default:
				if (!isEnglish)
				{
					return "Khác";
				}
				return "Other";
			}
		}
	}

	public string ImpactText
	{
		get
		{
			bool isEnglish = LanguageManager.IsEnglish;
			switch (Impact)
			{
			case StartupImpact.High:
				if (!isEnglish)
				{
					return "Ảnh hưởng cao";
				}
				return "High impact";
			case StartupImpact.Low:
				if (!isEnglish)
				{
					return "Ảnh hưởng thấp";
				}
				return "Low impact";
			default:
				if (!isEnglish)
				{
					return "Ảnh hưởng trung bình";
				}
				return "Medium impact";
			}
		}
	}

	public string ImpactColor => Impact switch
	{
		StartupImpact.High => "#EF4444", 
		StartupImpact.Low => "#22C55E", 
		_ => "#F59E0B", 
	};

	public string StatusText
	{
		get
		{
			if (!IsEnabled)
			{
				if (!LanguageManager.IsEnglish)
				{
					return "Đã tắt";
				}
				return "Disabled";
			}
			if (!LanguageManager.IsEnglish)
			{
				return "Đang bật";
			}
			return "Enabled";
		}
	}

	public string StatusColor
	{
		get
		{
			if (!IsEnabled)
			{
				return "#9CA3AF";
			}
			return "#22C55E";
		}
	}

	internal string ApprovedKeyPath { get; set; }

	internal string ApprovedValueName { get; set; }

	internal string RegistryPath { get; set; }

	internal string ValueName { get; set; }

	internal string FilePath { get; set; }

	public override string ToString()
	{
		return Name ?? "";
	}
}
