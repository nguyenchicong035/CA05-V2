using System.Collections.Generic;
using SysInfoWpf.Services.BrowserExt;

namespace SysInfoWpf.Services.SoftwareCenter;

public sealed class SoftwareCatalog
{
	public int Schema;

	public long Revision;

	public long IssuedAt;

	public long ExpiresAt;

	public bool RequiresFreshness;

	public bool AvailabilityDisabled;

	public List<string> AvailabilityRevokedKids = new List<string>();

	public List<SoftwareCategory> Categories = new List<SoftwareCategory>();

	public List<SoftwarePackage> Packages = new List<SoftwarePackage>();

	public List<BrowserExtensionGroup> BrowserExtensionGroups = new List<BrowserExtensionGroup>();

	public List<BrowserExtension> BrowserExtensions = new List<BrowserExtension>();

	public BrowserExtSearchConfig BrowserExtensionSearch = BrowserExtSearchConfig.Off;
}
