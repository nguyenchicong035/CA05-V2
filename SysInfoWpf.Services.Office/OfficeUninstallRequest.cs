using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.Office;

public sealed class OfficeUninstallRequest
{
	public OfficeUninstallMode Mode;

	public IReadOnlyList<OfficeInstalledProduct> Products = Array.Empty<OfficeInstalledProduct>();

	public bool UserConfirmed;

	public bool DeepConfirmed;

	public string WorkDir = "";
}
