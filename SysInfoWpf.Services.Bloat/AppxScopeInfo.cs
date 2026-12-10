using System.Collections.Generic;

namespace SysInfoWpf.Services.Bloat;

public sealed record AppxScopeInfo(string FullName, string Name, int AllUsersInstalled, IReadOnlyList<string> ProvisionedNames, bool ProvisionKnown, bool ProvisionedOnly = false)
{
	public bool Provisioned => ProvisionedNames.Count > 0;
}
