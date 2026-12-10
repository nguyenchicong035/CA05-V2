using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace SysInfoWpf.Services;

public static class LunarMarks
{
	public static readonly (string Vi, string En, uint Rgb)[] Colors = new (string, string, uint)[5]
	{
		("Đỏ", "Red", 15680580u),
		("Vàng", "Yellow", 15381256u),
		("Xanh lá", "Green", 2278750u),
		("Xanh dương", "Blue", 3900150u),
		("Tím", "Purple", 11032055u)
	};

	private static Dictionary<string, int> _marks;

	private static readonly object _gate = new object();

	private static string FilePath => Path.Combine(AppPaths.Local, "lunar_marks.json");

	private static Dictionary<string, int> Marks
	{
		get
		{
			lock (_gate)
			{
				if (_marks != null)
				{
					return _marks;
				}
				try
				{
					if (File.Exists(FilePath))
					{
						_marks = JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(FilePath));
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("LunarMarks.Load", ex);
				}
				return _marks ?? (_marks = new Dictionary<string, int>());
			}
		}
	}

	private static string Key(DateTime d)
	{
		return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
	}

	public static int Get(DateTime d)
	{
		if (!Marks.TryGetValue(Key(d.Date), out var value) || value < 0 || value >= Colors.Length)
		{
			return -1;
		}
		return value;
	}

	public static void Set(DateTime d, int color)
	{
		Dictionary<string, int> marks = Marks;
		lock (_gate)
		{
			if (color < 0)
			{
				marks.Remove(Key(d.Date));
			}
			else
			{
				marks[Key(d.Date)] = color;
			}
			try
			{
				Directory.CreateDirectory(AppPaths.Local);
				string text = FilePath + ".tmp";
				File.WriteAllText(text, JsonSerializer.Serialize(marks));
				File.Move(text, FilePath, overwrite: true);
			}
			catch (Exception ex)
			{
				Diag.Silent("LunarMarks.Save", ex);
			}
		}
	}
}
