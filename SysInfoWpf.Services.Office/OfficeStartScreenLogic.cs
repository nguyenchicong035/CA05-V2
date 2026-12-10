using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.Office;

public static class OfficeStartScreenLogic
{
	public enum Overall
	{
		Shown,
		Skipped,
		Mixed
	}

	public readonly record struct AppValue(string App, int? User, int? Policy)
	{
		public bool Managed => Policy.HasValue;

		public bool Skipped => (Policy ?? User) == 1;
	}

	public static readonly string[] Apps = new string[3] { "Word", "Excel", "PowerPoint" };

	public static string UserKey(string app)
	{
		return "Software\\Microsoft\\Office\\16.0\\" + app + "\\Options";
	}

	public static string PolicyKey(string app)
	{
		return "Software\\Policies\\Microsoft\\Office\\16.0\\" + app + "\\Options";
	}

	public static Overall Combine(IReadOnlyList<AppValue> values)
	{
		int num = Enumerable.Count(values, (AppValue v) => v.Skipped);
		if (num != 0)
		{
			if (num != values.Count)
			{
				return Overall.Mixed;
			}
			return Overall.Skipped;
		}
		return Overall.Shown;
	}

	public static IEnumerable<string> ToWrite(IReadOnlyList<AppValue> values, bool skip)
	{
		return from v in values
			where !v.Managed && v.Skipped != skip
			select v.App;
	}
}
