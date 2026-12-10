namespace SysInfoWpf.Services;

public sealed class BlockedDriverEntry
{
	private string _classDisplay = "Thiết bị phần cứng";

	public string HardwareId { get; set; }

	public string DeviceName { get; set; }

	public string ClassDisplay
	{
		get
		{
			if (!LanguageManager.IsEnglish)
			{
				return _classDisplay;
			}
			return LanguageManager.Translate(_classDisplay, toEnglish: true);
		}
		set
		{
			_classDisplay = value;
		}
	}

	public string IconKey { get; set; } = "driver";
}
