using System;

namespace SysInfoWpf.Services.Partition;

public sealed class LayoutEntry
{
	public long Offset;

	public long Length;

	public byte MbrType = 7;

	public Guid GptType = BasicData;

	public Guid GptId = Guid.NewGuid();

	public ulong Attributes;

	public string Name = "Basic data partition";

	public static readonly Guid BasicData = new Guid("ebd0a0a2-b9e5-4433-87c0-68b6b72699c7");

	public static readonly Guid Recovery = new Guid("de94bba4-06d1-4d40-a16a-bfd50179d6ac");
}
