namespace SysInfoWpf.Services.SoftwareCenter.Trust;

public interface IDeclaredDetectionProbe
{
	ProbeAnswer Arp(string displayName, string publisher, string keyName);

	ProbeAnswer MsiUpgradeCode(string upgradeCode);

	ProbeAnswer InnoUninstall(string appId);

	ProbeAnswer Squirrel(string folder);

	ProbeAnswer File(string root, string relativePath);

	ProbeAnswer Appx(string packageName)
	{
		return ProbeAnswer.Unreadable;
	}
}
