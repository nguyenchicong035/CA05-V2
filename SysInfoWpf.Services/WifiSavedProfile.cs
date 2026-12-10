namespace SysInfoWpf.Services;

public class WifiSavedProfile
{
	public string Ssid { get; set; }

	public string Password { get; set; }

	public string SecurityType { get; set; }

	public string Security
	{
		get
		{
			if (!string.IsNullOrWhiteSpace(SecurityType))
			{
				return SecurityType;
			}
			return "WPA2/WPA3";
		}
	}

	public string PasswordDisplay
	{
		get
		{
			if (!string.IsNullOrWhiteSpace(Password))
			{
				return Password;
			}
			return "(Mạng mở / Không có mật khẩu)";
		}
	}
}
