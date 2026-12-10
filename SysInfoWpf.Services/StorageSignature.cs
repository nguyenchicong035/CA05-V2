using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services;

public static class StorageSignature
{
	public struct Disk
	{
		public string Index;

		public string PnpId;

		public string Serial;

		public long Size;
	}

	public struct Partition
	{
		public int Disk;

		public int Number;

		public long Offset;

		public long Size;

		public string Letter;
	}

	public struct Volume
	{
		public string Root;

		public int DriveType;

		public string Label;

		public string FileSystem;

		public long TotalBytes;

		public uint Serial;
	}

	public sealed class RefreshThrottle
	{
		public static readonly TimeSpan MinGap = TimeSpan.FromSeconds(2L);

		public static readonly TimeSpan StormGap = TimeSpan.FromSeconds(30L);

		public const int StormCount = 8;

		private static readonly TimeSpan Window = TimeSpan.FromSeconds(60L);

		private readonly Queue<DateTime> _recent = new Queue<DateTime>();

		private DateTime _last = DateTime.MinValue;

		public TimeSpan WaitBefore(DateTime nowUtc)
		{
			while (_recent.Count > 0 && nowUtc - _recent.Peek() > Window)
			{
				_recent.Dequeue();
			}
			TimeSpan timeSpan = ((_recent.Count >= 8) ? StormGap : MinGap) - (nowUtc - _last);
			if (!(timeSpan > TimeSpan.Zero))
			{
				return TimeSpan.Zero;
			}
			return timeSpan;
		}

		public void MarkRun(DateTime nowUtc)
		{
			_last = nowUtc;
			_recent.Enqueue(nowUtc);
		}
	}

	public static string Build(IEnumerable<Disk> disks, IEnumerable<Partition> parts, IEnumerable<Volume> vols)
	{
		IOrderedEnumerable<string> values = (disks ?? Enumerable.Empty<Disk>()).Select((Disk x) => x.Index + "|" + x.PnpId + "|" + x.Size + "|" + (x.Serial ?? "").Trim()).OrderBy((string x) => x, StringComparer.Ordinal);
		IOrderedEnumerable<string> values2 = (parts ?? Enumerable.Empty<Partition>()).Select((Partition x) => x.Disk + "." + x.Number + "@" + x.Offset + "+" + x.Size + ":" + x.Letter).OrderBy((string x) => x, StringComparer.Ordinal);
		return string.Join(";", values) + "#" + string.Join(";", values2) + "#" + VolumePart(vols);
	}

	public static string VolumePart(IEnumerable<Volume> vols)
	{
		return string.Join(";", (vols ?? Enumerable.Empty<Volume>()).Select((Volume v) => (v.Root ?? "").ToUpperInvariant() + ":" + v.DriveType + ":" + v.Label + ":" + v.FileSystem + ":" + v.TotalBytes + ":" + v.Serial.ToString("X8")).OrderBy((string x) => x, StringComparer.Ordinal));
	}
}
