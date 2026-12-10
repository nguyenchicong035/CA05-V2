using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.Phien5;

internal sealed class RedistItem
{
	public string Key { get; init; }

	public string Name { get; init; }

	public string Url { get; init; }

	public string FileName { get; init; }

	public string[] Args { get; init; } = Array.Empty<string>();

	public List<string> MissingFiles { get; } = new List<string>();
}
