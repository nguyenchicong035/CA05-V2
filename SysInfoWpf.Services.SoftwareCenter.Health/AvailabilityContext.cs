using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.SoftwareCenter.Health;

public sealed class AvailabilityContext
{
	public long CatalogRevision;

	public string CatalogSha256 = "";

	public int PackageCount;

	public bool Disabled;

	public IReadOnlyCollection<string> RevokedKids = Array.Empty<string>();
}
