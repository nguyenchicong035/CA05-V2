using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.Office;

public sealed class OfficeRunResult
{
	public bool Downloaded;

	public bool Installed;

	public bool AppsVerified;

	public IReadOnlyList<OfficeApp> MissingApps = Array.Empty<OfficeApp>();

	public bool RebootRequired;

	public int? ExitCode;

	public OfficeErrorCode Error;

	public OfficeLicenseState License = OfficeLicenseState.Unknown;

	public string TechLog = "";

	public string OfflineFolder = "";

	public string TimeoutVi = "";

	public string TimeoutEn = "";
}
