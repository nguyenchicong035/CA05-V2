using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.Office;

public sealed class OfficeUninstallResult
{
	public bool ToolFinished;

	public IReadOnlyList<OfficeInstalledProduct> Remaining = Array.Empty<OfficeInstalledProduct>();

	public bool RebootRequired;

	public int? ExitCode;

	public OfficeErrorCode Error;

	public bool HandedToOfficialGuide;

	public string TechLog = "";

	public int LeftoversRemoved;

	public IReadOnlyList<string> LeftoversFailed = Array.Empty<string>();
}
