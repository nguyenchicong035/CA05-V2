using System;
using System.Collections;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Prefs;

namespace SysInfoWpf.Controls;

public static class PrefBind
{
	private static UserPrefs P => UserPrefs.Current;

	public static void ComboTag(ComboBox box, string key)
	{
		if (box == null)
		{
			return;
		}
		try
		{
			string text = P.Get<string>(key);
			if (text != null)
			{
				foreach (object item in (IEnumerable)box.Items)
				{
					if (item is FrameworkElement frameworkElement && frameworkElement.Tag as string == text)
					{
						box.SelectedItem = item;
						break;
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("PrefBind " + key, ex);
		}
		box.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			if (e.OriginalSource == box && box.SelectedItem is FrameworkElement { Tag: string tag })
			{
				P.Set(key, tag);
			}
		};
	}

	public static void ComboIndex(ComboBox box, string key)
	{
		if (box == null)
		{
			return;
		}
		try
		{
			long num = P.Get(key, -1L);
			if (num >= 0 && num < box.Items.Count)
			{
				box.SelectedIndex = (int)num;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("PrefBind " + key, ex);
		}
		box.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			if (e.OriginalSource == box && box.SelectedIndex >= 0)
			{
				P.Set(key, (long)box.SelectedIndex);
			}
		};
	}

	public static void Check(ToggleButton box, string key)
	{
		if (box == null)
		{
			return;
		}
		try
		{
			bool? flag = P.Get<bool?>(key);
			if (flag.HasValue)
			{
				box.IsChecked = flag.Value;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("PrefBind " + key, ex);
		}
		box.Checked += (object s, RoutedEventArgs e) =>
		{
			P.Set(key, value: true);
		};
		box.Unchecked += (object s, RoutedEventArgs e) =>
		{
			P.Set(key, value: false);
		};
	}
}
