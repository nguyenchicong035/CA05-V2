using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace SysInfoWpf.Services.Ai;

internal static class AiPanelFilter
{
	public static void Apply<T>(IReadOnlyList<T> rows, Func<T, FrameworkElement> el, AiListAssist<T> ai, Func<T, bool> textMatch, string query, Action refilter)
	{
		if (rows == null || rows.Count == 0)
		{
			return;
		}
		List<T> list = ai.Apply(rows, rows, textMatch, query, refilter);
		HashSet<T> on = new HashSet<T>(list);
		if (el(rows[0])?.Parent is Panel panel)
		{
			panel.Children.Clear();
			foreach (T item in list.Concat(rows.Where((T r) => !on.Contains(r))))
			{
				panel.Children.Add(el(item));
			}
		}
		foreach (T row in rows)
		{
			el(row).Visibility = ((!on.Contains(row)) ? Visibility.Collapsed : Visibility.Visible);
		}
	}
}
