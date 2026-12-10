using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services;

public sealed class DefenderSnapshot
{
	public Dictionary<string, long> PolicyValues = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

	public List<(string Key, string Item)> PolicyExclusions = new List<(string, string)>();

	public Dictionary<string, long> LocalValues = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, int?> ServiceStart = new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase);

	public List<(string Exe, string KeyPath, string Debugger)> IfeoDebuggers = new List<(string, string, string)>();

	public bool? MsMpEngExists;

	public List<string> PlatformVersions = new List<string>();

	public bool? PlatformDirExists;

	public bool? SecHealthUiInstalled;

	public List<string> ExclusionPaths = new List<string>();

	public List<string> ExclusionProcesses = new List<string>();

	public DefenderMpStatus Mp = new DefenderMpStatus();

	public List<DefenderAvProduct> AvProducts = new List<DefenderAvProduct>();

	public bool DomainJoined;

	public bool MdmEnrolled;
}
