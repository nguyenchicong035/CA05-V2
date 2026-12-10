using System.Collections.Generic;

namespace SysInfoWpf.Services.BrowserExt;

public sealed class ExtWebItem
{
	public string Id = "";

	public string Name = "";

	public string IconUrl = "";

	public string Description = "";

	public string Site = "";

	public string Version = "";

	public string HeroUrl = "";

	public double Rating;

	public long Ratings;

	public long Users;

	public List<string> Permissions = new List<string>();

	public bool Curated;
}
