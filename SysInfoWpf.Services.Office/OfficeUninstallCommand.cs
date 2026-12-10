using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.Office;

public sealed class OfficeUninstallCommand
{
	public string FileName = "";

	public IReadOnlyList<string> Args = Array.Empty<string>();

	public bool NeedsMicrosoftSignature;

	public bool IsMsiexec;
}
