using System;

namespace SysInfoWpf.Services.Partition;

public sealed class GptEntry
{
	public Guid TypeGuid;

	public Guid UniqueGuid;

	public long FirstLba;

	public long LastLba;

	public string Name = "";

	public string TypeText
	{
		get
		{
			string text = TypeGuid.ToString("D").ToLowerInvariant();
			return text switch
			{
				"c12a7328-f81f-11d2-ba4b-00a0c93ec93b" => "EFI System", 
				"e3c9e316-0b5c-4db8-817d-f92df00215ae" => "Microsoft Reserved (MSR)", 
				"ebd0a0a2-b9e5-4433-87c0-68b6b72699c7" => "Dữ liệu cơ bản (Windows)", 
				"de94bba4-06d1-4d40-a16a-bfd50179d6ac" => "Khôi phục Windows (Recovery)", 
				"0fc63daf-8483-4772-8e79-3d69d8477de4" => "Linux filesystem", 
				_ => text, 
			};
		}
	}

	public long Offset(int sector)
	{
		return FirstLba * sector;
	}

	public long Size(int sector)
	{
		return (LastLba - FirstLba + 1) * sector;
	}
}
