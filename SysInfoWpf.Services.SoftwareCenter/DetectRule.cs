namespace SysInfoWpf.Services.SoftwareCenter;

public sealed class DetectRule
{
	public string DisplayName = "";

	public string Publisher = "";

	public string MsiProductCode = "";

	public string WingetId = "";

	public bool IsEmpty
	{
		get
		{
			if (DisplayName.Length == 0 && MsiProductCode.Length == 0)
			{
				return WingetId.Length == 0;
			}
			return false;
		}
	}
}
