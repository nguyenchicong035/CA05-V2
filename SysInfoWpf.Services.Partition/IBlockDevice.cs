using System;

namespace SysInfoWpf.Services.Partition;

public interface IBlockDevice : IDisposable
{
	long Length { get; }

	bool WriteThrough { get; }

	void Read(long offset, byte[] buf, int count);

	void Write(long offset, byte[] buf, int count);

	void Flush();
}
