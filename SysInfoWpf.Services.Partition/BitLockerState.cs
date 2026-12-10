namespace SysInfoWpf.Services.Partition;

public sealed class BitLockerState
{
	public char Letter;

	public int Conversion = -1;

	public int Protection = -1;

	public bool Locked;

	public bool Unknown;

	public bool MaybeEncrypted
	{
		get
		{
			if (!Unknown && !Locked && Protection != 1)
			{
				return Conversion > 0;
			}
			return true;
		}
	}
}
