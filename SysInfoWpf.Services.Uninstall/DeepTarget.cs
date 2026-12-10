using System.Collections.Generic;

namespace SysInfoWpf.Services.Uninstall;

internal sealed class DeepTarget
{
	public string Name = "";

	public string Publisher = "";

	public string KeyName = "";

	public string KeyRoot = "";

	public string MainExe = "";

	public List<string> Dirs = new List<string>();

	public List<DeepService> Services = new List<DeepService>();

	public List<DeepTask> Tasks = new List<DeepTask>();

	public string StoreFamily = "";

	public bool Forced;
}
