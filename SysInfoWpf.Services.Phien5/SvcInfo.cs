using System;

namespace SysInfoWpf.Services.Phien5;

internal sealed class SvcInfo
{
	public bool Exists { get; init; }

	public int StartType { get; init; } = -1;

	public string State { get; init; } = "";

	public bool Running => string.Equals(State, "Running", StringComparison.OrdinalIgnoreCase);

	public bool Disabled => StartType == 4;

	public static SvcInfo Missing => new SvcInfo
	{
		Exists = false
	};
}
