using System.Collections.Generic;

namespace SysInfoWpf.Services.Uninstall;

internal sealed class DeepSystemView
{
	public List<DeepService> Services = new List<DeepService>();

	public List<DeepTask> Tasks = new List<DeepTask>();

	public List<DeepFirewallRule> Firewall = new List<DeepFirewallRule>();
}
