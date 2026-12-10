using System.Collections.Generic;

namespace SysInfoWpf.Services.Phien5;

internal sealed class WingetShowInfo
{
	public string Name { get; set; } = "";

	public string Publisher { get; set; } = "";

	public string License { get; set; } = "";

	public string LicenseUrl { get; set; } = "";

	public string PrivacyUrl { get; set; } = "";

	public List<string> Agreements { get; } = new List<string>();

	public bool Parsed
	{
		get
		{
			if (Publisher.Length <= 0 && License.Length <= 0)
			{
				return LicenseUrl.Length > 0;
			}
			return true;
		}
	}
}
