using System;
using System.IO;

namespace SysInfoWpf.Services.Partition;

public sealed class SubRangeDevice : IBlockDevice, IDisposable
{
	private readonly IBlockDevice _d;

	private readonly long _off;

	private readonly long _len;

	private readonly bool _own;

	public long Length => _len;

	public bool WriteThrough => true;

	public SubRangeDevice(IBlockDevice inner, long offset, long length, bool ownsInner)
	{
		_d = inner;
		_off = offset;
		_len = Math.Max(0L, length);
		_own = ownsInner;
	}

	public void Read(long offset, byte[] buf, int count)
	{
		if (offset < 0 || offset >= _len)
		{
			throw new IOException("Đọc ngoài vùng tại " + offset);
		}
		long num = _len - offset;
		if (count <= num)
		{
			_d.Read(_off + offset, buf, count);
			return;
		}
		int num2 = (int)num;
		if (num2 > 0)
		{
			_d.Read(_off + offset, buf, num2);
		}
		Array.Clear(buf, num2, count - num2);
	}

	public void Write(long offset, byte[] buf, int count)
	{
		throw new NotSupportedException("Cửa sổ khôi phục chỉ đọc.");
	}

	public void Flush()
	{
	}

	public void Dispose()
	{
		if (_own)
		{
			_d.Dispose();
		}
	}
}
