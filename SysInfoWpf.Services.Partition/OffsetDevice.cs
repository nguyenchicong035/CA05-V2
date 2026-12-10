using System;
using System.IO;

namespace SysInfoWpf.Services.Partition;

public sealed class OffsetDevice : IBlockDevice, IDisposable
{
	private readonly IBlockDevice _d;

	private readonly long _base;

	public long Length { get; }

	public bool WriteThrough => true;

	public OffsetDevice(IBlockDevice d, long baseOffset, long length)
	{
		_d = d;
		_base = baseOffset;
		Length = length;
	}

	public void Read(long o, byte[] b, int n)
	{
		if (o < 0 || o + n > Length)
		{
			throw new IOException("Đọc ngoài phân vùng.");
		}
		_d.Read(_base + o, b, n);
	}

	public void Write(long o, byte[] b, int n)
	{
		throw new NotSupportedException("Chỉ đọc.");
	}

	public void Flush()
	{
	}

	public void Dispose()
	{
	}
}
