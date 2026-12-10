namespace SysInfoWpf.Services;

public sealed class LegalBundle
{
	public string Hash { get; set; }

	public LegalDocument License { get; set; }

	public LegalDocument Disclaimer { get; set; }

	public LegalDocument Privacy { get; set; }
}
