using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.Profiles;

public sealed class ProfileOpenResult
{
	public ProfileOpenStatus Status { get; set; }

	public Profile Profile { get; set; }

	public string ReasonVi { get; set; } = "";

	public string ReasonEn { get; set; } = "";

	public IReadOnlyList<ProfileDiff> Diff { get; set; } = Array.Empty<ProfileDiff>();

	public bool CanRun
	{
		get
		{
			ProfileOpenStatus status = Status;
			if ((uint)status <= 2u)
			{
				return true;
			}
			return false;
		}
	}
}
