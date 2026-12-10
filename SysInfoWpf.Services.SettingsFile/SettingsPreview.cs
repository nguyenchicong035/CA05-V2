using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.SettingsFile;

public sealed class SettingsPreview
{
	public SettingsFileModel Model;

	public SettingsSource Source;

	public bool SameMachine;

	public List<PreviewGroup> Groups = new List<PreviewGroup>();

	public int Unsupported;

	public int Invalid;

	public IEnumerable<string> DefaultGroups => from g in Groups
		where g.DefaultChecked
		select g.Group.Id;

	public int ChangesIn(IEnumerable<string> groups)
	{
		HashSet<string> set = new HashSet<string>(groups ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
		return Groups.Where((PreviewGroup g) => set.Contains(g.Group.Id) && !g.Damaged).Sum((PreviewGroup g) => g.Changes);
	}
}
