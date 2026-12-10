using System.Collections.Generic;

namespace SysInfoWpf.Services;

public sealed class PnpDeviceItem
{
	private string _deviceClassDisplay;

	public string Name { get; set; }

	public string DeviceClass { get; set; }

	public string PnpClassRaw { get; set; }

	public string DeviceClassDisplay
	{
		get
		{
			if (!LanguageManager.IsEnglish)
			{
				return _deviceClassDisplay;
			}
			return LanguageManager.Translate(_deviceClassDisplay, toEnglish: true);
		}
		set
		{
			_deviceClassDisplay = value;
		}
	}

	public string DeviceManagerCategory { get; set; }

	public string Manufacturer { get; set; }

	public string HardwareId { get; set; }

	public List<string> AllHardwareIds { get; set; } = new List<string>();

	public string DriverVersion { get; set; }

	public string DriverDate { get; set; }

	public string DriverProvider { get; set; }

	public string DeviceStatus { get; set; } = "OK";

	public string IconKey { get; set; } = "pc";

	public bool IsBlocked { get; set; }

	public string ManufacturerAndDriver
	{
		get
		{
			bool isEnglish = LanguageManager.IsEnglish;
			string text;
			if (string.IsNullOrWhiteSpace(Manufacturer))
			{
				text = (isEnglish ? "Unknown vendor" : "Không rõ hãng");
			}
			else
			{
				text = Manufacturer;
			}
			string text2 = (string.IsNullOrWhiteSpace(DriverVersion) ? "" : (" · v" + DriverVersion));
			string text3 = (string.IsNullOrWhiteSpace(DriverDate) ? "" : (" (" + DriverDate + ")"));
			if (!isEnglish)
			{
				return "Hãng: " + text + text2 + text3;
			}
			return "Vendor: " + text + text2 + text3;
		}
	}

	public string HardwareIdDisplay
	{
		get
		{
			if (!string.IsNullOrWhiteSpace(HardwareId))
			{
				return "Hardware ID: " + HardwareId;
			}
			if (!LanguageManager.IsEnglish)
			{
				return "Hardware ID: (Không có)";
			}
			return "Hardware ID: (None)";
		}
	}

	public string ActionButtonText
	{
		get
		{
			if (!IsBlocked)
			{
				if (!LanguageManager.IsEnglish)
				{
					return "Chặn cập nhật";
				}
				return "Block updates";
			}
			if (!LanguageManager.IsEnglish)
			{
				return "Bỏ chặn driver";
			}
			return "Unblock driver";
		}
	}

	public string StatusBadgeText
	{
		get
		{
			if (!IsBlocked)
			{
				if (!LanguageManager.IsEnglish)
				{
					return "ĐANG MỞ UPDATE";
				}
				return "UPDATES ALLOWED";
			}
			if (!LanguageManager.IsEnglish)
			{
				return "ĐÃ CHẶN UPDATE";
			}
			return "UPDATES BLOCKED";
		}
	}

	public string StatusBadgeColor
	{
		get
		{
			if (!IsBlocked)
			{
				return "#10B981";
			}
			return "#EF4444";
		}
	}

	public override string ToString()
	{
		return Name ?? "";
	}
}
