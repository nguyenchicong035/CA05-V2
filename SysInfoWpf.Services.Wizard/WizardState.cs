using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.Wizard;

public sealed class WizardState
{
	public WizardStep Step;

	public PickMode Mode;

	public readonly List<string> Selected = new List<string>();

	public readonly Dictionary<string, WizardItemState> Items = new Dictionary<string, WizardItemState>(StringComparer.Ordinal);

	public bool RequireAgree = true;

	public bool Agreed;

	public bool Running;
}
