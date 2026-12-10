using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.Office;

public sealed class InstalledOffice
{
	public OfficeInstallKind Kind = OfficeInstallKind.Unknown;

	public string Version = "";

	public string Platform = "";

	public IReadOnlyList<string> ProductReleaseIds = Array.Empty<string>();

	public string Channel = "";

	public IReadOnlyList<string> Languages = Array.Empty<string>();

	public IReadOnlyList<string> MsiProducts = Array.Empty<string>();

	public bool HasVisio;

	public bool HasProject;

	public IReadOnlyList<string> RunningApps = Array.Empty<string>();

	public string Error = "";
}
