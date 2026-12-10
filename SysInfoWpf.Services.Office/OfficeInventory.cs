using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.Office;

public sealed class OfficeInventory
{
	public IReadOnlyList<OfficeInstalledProduct> Products = Array.Empty<OfficeInstalledProduct>();

	public IReadOnlyList<string> RunningApps = Array.Empty<string>();

	public OfficeLicenseState License = OfficeLicenseState.Unknown;

	public string LicenseDetailVi = "";

	public string LicenseDetailEn = "";

	public bool PstFilesFound;

	public string Error = "";
}
