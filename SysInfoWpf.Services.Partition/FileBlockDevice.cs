using System;
using System.IO;

namespace SysInfoWpf.Services.Partition;

public sealed class FileBlockDevice : IBlockDevice, IDisposable
{
	private readonly FileStream _f;

	private readonly object _gate = new object();

	public long Length => _f.Length;

	public bool WriteThrough => true;

	public FileBlockDevice(string path)
	{
		_f = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite, 1, FileOptions.WriteThrough);
	}

	public void Read(long o, byte[] b, int n)
	{
		lock (_gate)
		{
			_f.Position = o;
			int num;
			for (int i = 0; i < n; i += num)
			{
				num = _f.Read(b, i, n - i);
				if (num <= 0)
				{
					throw new IOException("Đọc thiếu tại " + (o + i));
				}
			}
		}
	}

	public void Write(long o, byte[] b, int n)
	{
		lock (_gate)
		{
			_f.Position = o;
			_f.Write(b, 0, n);
		}
	}

	public void Flush()
	{
		_f.Flush(flushToDisk: true);
	}

	public void Dispose()
	{
		_f.Dispose();
	}
}
