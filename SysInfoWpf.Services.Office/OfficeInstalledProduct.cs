using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.Office;

public sealed class OfficeInstalledProduct
{
	public string Id = "";

	public string DisplayName = "";

	public string Version = "";

	public OfficeProductSource Source = OfficeProductSource.Unknown;

	public string Platform = "";

	public bool IsVisio;

	public bool IsProject;

	public bool IsLanguagePack;

	public IReadOnlyList<string> Languages = Array.Empty<string>();

	public bool LooksBroken;

	public string BrokenReason = "";

	public string UninstallString = "";
}
