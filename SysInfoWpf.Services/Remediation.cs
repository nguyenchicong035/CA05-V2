using System;

namespace SysInfoWpf.Services;

public sealed class Remediation
{
	public string Title = "";

	public string Cause = "";

	public string[] Steps = Array.Empty<string>();

	public string UpdateHint = "";

	public string SearchQuery = "";
}
