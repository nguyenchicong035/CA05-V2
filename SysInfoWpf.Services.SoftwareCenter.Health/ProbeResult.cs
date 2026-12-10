using System.Collections.Generic;

namespace SysInfoWpf.Services.SoftwareCenter.Health;

public sealed class ProbeResult
{
	public ProbeOutcome Outcome;

	public bool Skipped;

	public string Reason = "";

	public string Note = "";

	public string Fingerprint = "";

	public bool Hashed;

	public List<string> Tried = new List<string>();
}
