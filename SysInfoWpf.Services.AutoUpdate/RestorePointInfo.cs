using System;

namespace SysInfoWpf.Services.AutoUpdate;

public sealed class RestorePointInfo
{
	public long Sequence;

	public DateTime CreatedUtc;

	public string Description = "";
}
