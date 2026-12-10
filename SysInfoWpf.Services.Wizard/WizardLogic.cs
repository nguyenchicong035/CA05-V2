using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.Wizard;

public static class WizardLogic
{
	public const int GridChunk = 60;

	public static bool SameShown(IReadOnlyList<string> before, IReadOnlyList<string> after)
	{
		if (before != null && after != null && before.Count > 0 && before.Count == after.Count)
		{
			return before.SequenceEqual(after, StringComparer.Ordinal);
		}
		return false;
	}

	public static int RebuildCount(int builtBefore, int total, int chunk)
	{
		return Math.Max(0, Math.Min(total, Math.Max(builtBefore, Math.Min(chunk, total))));
	}

	public static bool Toggle(WizardState s, string id)
	{
		if (s == null || string.IsNullOrEmpty(id) || s.Mode == PickMode.Action)
		{
			return false;
		}
		if (s.Selected.Remove(id))
		{
			return true;
		}
		if (s.Mode == PickMode.Single)
		{
			s.Selected.Clear();
		}
		s.Selected.Add(id);
		return true;
	}

	public static bool CanNext(WizardState s)
	{
		if (s != null && s.Mode != PickMode.Action && s.Selected.Count > 0)
		{
			return !s.Running;
		}
		return false;
	}

	public static bool CanStart(WizardState s)
	{
		if (s != null && s.Selected.Count > 0 && !s.Running)
		{
			if (s.RequireAgree)
			{
				return s.Agreed;
			}
			return true;
		}
		return false;
	}

	public static bool CanFinish(WizardState s)
	{
		if (s != null)
		{
			return !s.Running;
		}
		return false;
	}

	public static WizardStep Go(WizardState s, WizardStep to)
	{
		if (s == null)
		{
			return WizardStep.Pick;
		}
		if (to == WizardStep.Review && (s.Selected.Count == 0 || s.Mode == PickMode.Action))
		{
			to = WizardStep.Pick;
		}
		if (to == WizardStep.Run && !s.Running && s.Items.Count == 0)
		{
			to = s.Step;
		}
		s.Step = to;
		return to;
	}

	public static void Begin(WizardState s, IEnumerable<string> ids)
	{
		s.Items.Clear();
		foreach (string item in ids ?? Enumerable.Empty<string>())
		{
			s.Items[item] = new WizardItemState(item, WizardItemKind.Waiting);
		}
		s.Running = true;
		s.Agreed = false;
		s.Step = WizardStep.Run;
	}

	public static void Report(WizardState s, WizardItemState st)
	{
		if (s != null && st != null && s.Items.ContainsKey(st.Id))
		{
			s.Items[st.Id] = st;
		}
	}

	public static void End(WizardState s, bool cancelled)
	{
		s.Running = false;
		foreach (string item in s.Items.Keys.ToList())
		{
			WizardItemKind kind = s.Items[item].Kind;
			if ((uint)kind <= 1u)
			{
				s.Items[item] = new WizardItemState(item, cancelled ? WizardItemKind.Stopped : WizardItemKind.Failed, "", s.Items[item].Detail);
			}
		}
	}

	public static List<string> RetrySet(WizardState s)
	{
		return s?.Items.Values.Where((WizardItemState i) =>
		{
			WizardItemKind kind = i.Kind;
			return (uint)(kind - 3) <= 1u;
		}).Select((WizardItemState i) => i.Id).ToList() ?? new List<string>();
	}

	public static (int Done, int Failed, int Finished, int Total) Counts(WizardState s)
	{
		if (s == null)
		{
			return (Done: 0, Failed: 0, Finished: 0, Total: 0);
		}
		int num = Enumerable.Count(s.Items.Values, (WizardItemState i) =>
		{
			WizardItemKind kind = i.Kind;
			return (kind == WizardItemKind.Done || kind == WizardItemKind.Skipped) ? true : false;
		});
		int num2 = Enumerable.Count(s.Items.Values, (WizardItemState i) =>
		{
			WizardItemKind kind = i.Kind;
			return (uint)(kind - 3) <= 1u;
		});
		int num3 = Enumerable.Count(s.Items.Values, (WizardItemState i) => i.Kind == WizardItemKind.Stopped);
		return (Done: num, Failed: num2, Finished: num + num2 - num3, Total: s.Items.Count);
	}

	public static bool Stopped(WizardState s)
	{
		if (s != null && !s.Running)
		{
			return s.Items.Values.Any((WizardItemState i) => i.Kind == WizardItemKind.Stopped);
		}
		return false;
	}

	public static bool RetryIsPrimary(WizardState s)
	{
		if (s != null && !s.Running)
		{
			return RetrySet(s).Count > 0;
		}
		return false;
	}

	public static double OverallPercent(WizardState s)
	{
		if (s == null || s.Items.Count == 0)
		{
			return 0.0;
		}
		return Math.Round(s.Items.Values.Sum((WizardItemState i) =>
		{
			switch (i.Kind)
			{
			case WizardItemKind.Waiting:
			case WizardItemKind.Stopped:
				return 0.0;
			case WizardItemKind.Running:
				return Math.Clamp(i.Percent.GetValueOrDefault(), 0.0, 100.0) / 100.0;
			default:
				return 1.0;
			}
		}) * 100.0 / (double)s.Items.Count, 1);
	}

	public static TimeSpan? Eta(TimeSpan elapsed, int finished, int total)
	{
		if (finished <= 0 || total <= finished || elapsed <= TimeSpan.Zero)
		{
			return null;
		}
		return TimeSpan.FromSeconds(Math.Ceiling(elapsed.TotalSeconds / (double)finished * (double)(total - finished)));
	}

	public static TimeSpan? Eta(TimeSpan elapsed, int finished, int total, TimeSpan sinceLastFinish)
	{
		if (sinceLastFinish < TimeSpan.Zero || sinceLastFinish > elapsed)
		{
			sinceLastFinish = TimeSpan.Zero;
		}
		TimeSpan timeSpan = elapsed - sinceLastFinish;
		if (finished <= 0 || total <= finished || timeSpan <= TimeSpan.Zero)
		{
			return null;
		}
		double num = timeSpan.TotalSeconds / (double)finished;
		if (sinceLastFinish.TotalSeconds > num)
		{
			return null;
		}
		double num2 = num * (double)(total - finished) - sinceLastFinish.TotalSeconds;
		if (!(num2 < 1.0))
		{
			return TimeSpan.FromSeconds(Math.Ceiling(num2));
		}
		return null;
	}

	public static string ShortNames(IEnumerable<string> names, int max = 3)
	{
		List<string> list = (names ?? Enumerable.Empty<string>()).Where((string n) => !string.IsNullOrWhiteSpace(n)).ToList();
		if (list.Count <= max)
		{
			return string.Join(", ", list);
		}
		return string.Join(", ", list.Take(max)) + $" +{list.Count - max}";
	}

	public static int VisibleChips(IReadOnlyList<double> widths, double avail, int activeIndex, double moreWidth)
	{
		if (widths == null || widths.Count == 0)
		{
			return 0;
		}
		if (widths.Sum() <= avail)
		{
			return widths.Count;
		}
		double num = Math.Max(moreWidth, (activeIndex >= 0 && activeIndex < widths.Count) ? (widths[activeIndex] + 16.0) : 0.0);
		double num2 = 0.0;
		int num3 = 0;
		while (num3 < widths.Count && num2 + widths[num3] + num <= avail)
		{
			num2 += widths[num3++];
		}
		return num3;
	}

	public static (int Cols, double CardWidth) Columns(double width, double minCell, double gap)
	{
		int num = Math.Max(1, (int)(width / Math.Max(1.0, minCell)));
		return (Cols: num, CardWidth: Math.Floor(width / (double)num) - gap);
	}

	public static double LastRowWidth(int n, int cols, double cw, double gap)
	{
		int num = ((cols > 0) ? (n % cols) : 0);
		if (num != 0)
		{
			return Math.Floor((double)cols * (cw + gap) / (double)num) - gap;
		}
		return cw;
	}
}
