using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.SoftwareCenter.Install;

public sealed class InstallCommand
{
	public InstallTool Tool;

	public string FilePath = "";

	public List<string> Args = new List<string>();

	public string WorkingDir = "";

	public Action<int> Started;
}
