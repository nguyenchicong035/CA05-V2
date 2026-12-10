using System;
using System.IO;

namespace SysInfoWpf.Services;

public sealed class RemovedBloatwareEntry
{
	private string _categoryName;

	public string Id { get; set; } = Guid.NewGuid().ToString("N");

	public string Name { get; set; }

	public string Publisher { get; set; }

	public string Version { get; set; }

	public string CategoryName
	{
		get
		{
			if (!LanguageManager.IsEnglish)
			{
				return _categoryName;
			}
			return LanguageManager.Translate(_categoryName, toEnglish: true);
		}
		set
		{
			_categoryName = value;
		}
	}

	public bool IsAppx { get; set; }

	public string PackageFullName { get; set; }

	public string PackageFamilyName { get; set; }

	public string InstallLocation { get; set; }

	public string WingetId { get; set; }

	public string StoreProductId { get; set; }

	public DateTime RemovedAt { get; set; } = DateTime.Now;

	public string RemovedScope { get; set; }

	public string UserSid { get; set; }

	public string RemovedAtFormatted => RemovedAt.ToString("dd/MM/yyyy HH:mm");

	public bool CanLocalRestore
	{
		get
		{
			if (IsAppx && !string.IsNullOrWhiteSpace(InstallLocation))
			{
				return File.Exists(Path.Combine(InstallLocation, "AppxManifest.xml"));
			}
			return false;
		}
	}

	public string RestoreMethodText
	{
		get
		{
			bool isEnglish = LanguageManager.IsEnglish;
			if (CanLocalRestore)
			{
				if (!isEnglish)
				{
					return "Khôi phục tức thì từ gói hệ thống (AppxManifest)";
				}
				return "Instant restore from system package (AppxManifest)";
			}
			if (!string.IsNullOrWhiteSpace(WingetId))
			{
				if (!isEnglish)
				{
					return "Tải & cài đặt lại tự động qua Winget (" + WingetId + ")";
				}
				return "Auto download & reinstall via Winget (" + WingetId + ")";
			}
			if (!string.IsNullOrWhiteSpace(StoreProductId))
			{
				if (!isEnglish)
				{
					return "Mở Microsoft Store để tải lại";
				}
				return "Open Microsoft Store to reinstall";
			}
			if (!isEnglish)
			{
				return "Tải lại qua Winget / Microsoft Store";
			}
			return "Reinstall via Winget / Microsoft Store";
		}
	}
}
