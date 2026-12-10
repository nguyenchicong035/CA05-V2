using System.Collections.Generic;

namespace SysInfoWpf.Services.SoftwareCenter.Trust;

public sealed class RootDoc
{
	public int Version;

	public long IssuedAt;

	public int Threshold;

	public List<string> RootKeyPems = new List<string>();

	public List<string> CatalogKeyPems = new List<string>();
}
