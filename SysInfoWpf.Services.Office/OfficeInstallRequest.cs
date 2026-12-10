using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.Office;

public sealed class OfficeInstallRequest
{
	public OfficeProduct Product;

	public IReadOnlyList<OfficeApp> Apps = Array.Empty<OfficeApp>();

	public IReadOnlyList<string> Languages = Array.Empty<string>();

	public OfficeArch Arch;

	public string WorkDir = "";

	public bool KeepCache;

	public bool VolumeLicenseConfirmed;

	public string Channel = "";

	public IReadOnlyList<string> AddOns = Array.Empty<string>();

	public bool DownloadOnly;
}
