namespace SysInfoWpf.Services;

public struct Bi(string vi, string en)
{
	public readonly string Vi = vi ?? "";

	public readonly string En = en ?? "";

	public bool Complete
	{
		get
		{
			if (!string.IsNullOrWhiteSpace(Vi))
			{
				return !string.IsNullOrWhiteSpace(En);
			}
			return false;
		}
	}

	public bool IsEmpty
	{
		get
		{
			if (string.IsNullOrWhiteSpace(Vi))
			{
				return string.IsNullOrWhiteSpace(En);
			}
			return false;
		}
	}

	public string Get(bool en)
	{
		if (!en)
		{
			return Vi;
		}
		return En;
	}
}
