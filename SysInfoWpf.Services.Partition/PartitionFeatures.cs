using System;
using System.IO;
using System.Threading;

namespace SysInfoWpf.Services.Partition;

public static class PartitionFeatures
{
	private static bool? _exp;

	private static readonly AsyncLocal<bool?> _testOverride = new AsyncLocal<bool?>();

	public static string FlagPath => Path.Combine(AppPaths.Common, "partition_experimental.flag");

	public static bool Experimental
	{
		get
		{
			bool? value = _testOverride.Value;
			if (value.HasValue)
			{
				return value.Value;
			}
			if (!_exp.HasValue)
			{
				try
				{
					_exp = File.Exists(FlagPath);
				}
				catch (Exception)
				{
					_exp = false;
				}
			}
			return _exp.Value;
		}
		set
		{
			_exp = value;
			try
			{
				if (value)
				{
					Directory.CreateDirectory(Path.GetDirectoryName(FlagPath));
					File.WriteAllText(FlagPath, "1");
				}
				else if (File.Exists(FlagPath))
				{
					File.Delete(FlagPath);
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("FsEditLog.Catch", ex);
			}
		}
	}

	public static void SetForTest(bool v)
	{
		_testOverride.Value = v;
	}
}
