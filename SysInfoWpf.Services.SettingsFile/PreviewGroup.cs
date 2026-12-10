using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.SettingsFile;

public sealed class PreviewGroup
{
	public SettingsGroup Group;

	public bool DefaultChecked;

	public bool Damaged;

	public List<PreviewItem> Items = new List<PreviewItem>();

	public int Images;

	public int Library;

	public int Changes => Enumerable.Count(Items, (PreviewItem i) => i.State == PreviewItemState.Change);
}
