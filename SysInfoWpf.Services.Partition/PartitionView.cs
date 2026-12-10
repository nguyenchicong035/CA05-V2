using System;
using System.IO;

namespace SysInfoWpf.Services.Partition;

public sealed class PartitionView : IBlockDevice, IDisposable
{
	private readonly IBlockDevice _d;

	private readonly long _b;

	public long Length { get; }

	public bool WriteThrough => _d.WriteThrough;

	public PartitionView(IBlockDevice d, long baseOffset, long length)
	{
		_d = d;
		_b = baseOffset;
		Length = length;
	}

	public void Read(long o, byte[] b, int n)
	{
		if (o < 0 || o + n > Length + 4096)
		{
			throw new IOException("Đọc ngoài phân vùng.");
		}
		_d.Read(_b + o, b, n);
	}

	public void Write(long o, byte[] b, int n)
	{
		if (o < 0 || o + n > Length)
		{
			throw new IOException("Ghi ngoài phân vùng - ĐÃ CHẶN.");
		}
		_d.Write(_b + o, b, n);
	}

	public void Flush()
	{
		_d.Flush();
	}

	public void Dispose()
	{
	}
}
