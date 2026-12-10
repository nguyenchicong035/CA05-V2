using System.Collections.Generic;

namespace SysInfoWpf.Services.Partition;

public sealed class GptTableInfo
{
	public bool PrimaryValid;

	public bool BackupValid;

	public List<GptEntry> Primary = new List<GptEntry>();

	public List<GptEntry> Backup = new List<GptEntry>();

	public List<GptEntry> Best
	{
		get
		{
			if (!PrimaryValid)
			{
				if (!BackupValid)
				{
					return new List<GptEntry>();
				}
				return Backup;
			}
			return Primary;
		}
	}
}
