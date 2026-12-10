using System.Collections.Generic;

namespace SysInfoWpf.Services;

public sealed class VpDoc
{
	public long Seq;

	public long Issued;

	public string MinVersion = "";

	public string Message = "";

	public string DownloadUrl = "";

	public List<string> Blocked = new List<string>();

	public int LeaseDays;
}
