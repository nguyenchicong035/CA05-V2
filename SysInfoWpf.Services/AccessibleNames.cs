using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace SysInfoWpf.Services;

public static class AccessibleNames
{
	private static readonly DependencyProperty AutoNameForProp = DependencyProperty.RegisterAttached("QaAutoNameFor", typeof(object), typeof(AccessibleNames), new PropertyMetadata(null));

	private static readonly DependencyProperty AutoNamedProp = DependencyProperty.RegisterAttached("QaAutoNamed", typeof(bool), typeof(AccessibleNames), new PropertyMetadata(false));

	private static readonly object NoData = new object();

	private static DispatcherTimer _timer;

	private static string Tr(string s)
	{
		if (!LanguageManager.IsEnglish || !LanguageManager.HasVietnamese(s))
		{
			return s;
		}
		return LanguageManager.Translate(s, toEnglish: true);
	}

	private static bool HasOwnName(DependencyObject d)
	{
		if (d.ReadLocalValue(AutomationProperties.NameProperty) == DependencyProperty.UnsetValue)
		{
			return false;
		}
		return !(bool)d.GetValue(AutoNamedProp);
	}

	private static void SetAuto(DependencyObject d, string name)
	{
		d.SetValue(AutoNamedProp, true);
		d.SetValue(AutomationProperties.NameProperty, name);
	}

	private static void BindAuto(DependencyObject d, string path, object source)
	{
		d.SetValue(AutoNamedProp, true);
		BindingOperations.SetBinding(d, AutomationProperties.NameProperty, new Binding(path)
		{
			Source = source
		});
	}

	private static void CollectTexts(DependencyObject d, List<string> into, int depth, bool skipButtons = false)
	{
		if (d == null || depth > 8 || into.Count > 6 || (skipButtons && d is ButtonBase))
		{
			return;
		}
		if (d is TextBlock textBlock)
		{
			into.Add(textBlock.Text);
		}
		else
		{
			if (d is UIElement { Visibility: Visibility.Collapsed })
			{
				return;
			}
			bool flag = false;
			foreach (object child in LogicalTreeHelper.GetChildren(d))
			{
				if (child is DependencyObject d2)
				{
					flag = true;
					CollectTexts(d2, into, depth + 1, skipButtons);
				}
			}
			if (!flag && (d is Visual || d is Visual3D))
			{
				int childrenCount = VisualTreeHelper.GetChildrenCount(d);
				for (int i = 0; i < childrenCount; i++)
				{
					CollectTexts(VisualTreeHelper.GetChild(d, i), into, depth + 1, skipButtons);
				}
			}
		}
	}

	private static DependencyObject ParentOf(DependencyObject d)
	{
		DependencyObject parent = LogicalTreeHelper.GetParent(d);
		if (parent == null)
		{
			if (!(d is Visual) && !(d is Visual3D))
			{
				return null;
			}
			parent = VisualTreeHelper.GetParent(d);
		}
		return parent;
	}

	private static IEnumerable<DependencyObject> ChildrenOf(DependencyObject d)
	{
		bool any = false;
		foreach (object child in LogicalTreeHelper.GetChildren(d))
		{
			if (child is DependencyObject dependencyObject)
			{
				any = true;
				yield return dependencyObject;
			}
		}
		if (!any && d is Visual)
		{
			int n = VisualTreeHelper.GetChildrenCount(d);
			for (int i = 0; i < n; i++)
			{
				yield return VisualTreeHelper.GetChild(d, i);
			}
		}
	}

	private static bool NameOne(DependencyObject d)
	{
		if (!(d is ButtonBase buttonBase))
		{
			if (!(d is Expander expander))
			{
				if (d is ListBoxItem || d is TreeViewItem || d is DataGridRow)
				{
					FrameworkElement frameworkElement = (FrameworkElement)d;
					if (HasOwnName(frameworkElement))
					{
						return false;
					}
					object obj = ((frameworkElement is ContentControl contentControl && (!(contentControl is ListBoxItem listBoxItem) || !(listBoxItem.Content is UIElement))) ? contentControl.Content : frameworkElement.DataContext);
					if (frameworkElement is TreeViewItem { Header: var obj2 } treeViewItem)
					{
						if (obj2 == null)
						{
							obj2 = treeViewItem.DataContext;
						}
						obj = obj2;
					}
					if (frameworkElement is DataGridRow dataGridRow)
					{
						obj = dataGridRow.Item;
					}
					object obj3 = obj ?? NoData;
					if (frameworkElement.GetValue(AutoNameForProp) == obj3 && (bool)frameworkElement.GetValue(AutoNamedProp))
					{
						return false;
					}
					if (obj is string)
					{
						return false;
					}
					if (obj != null && !(obj is DependencyObject) && !AccessibleNameLogic.IsTypeNameText(obj.ToString(), obj.GetType().FullName))
					{
						if ((bool)frameworkElement.GetValue(AutoNamedProp))
						{
							frameworkElement.ClearValue(AutomationProperties.NameProperty);
							frameworkElement.SetValue(AutoNamedProp, false);
						}
						frameworkElement.SetValue(AutoNameForProp, obj3);
						return false;
					}
					List<string> list = new List<string>();
					CollectTexts(frameworkElement, list, 0);
					string text = AccessibleNameLogic.Pick(null, list, frameworkElement.ToolTip as string);
					frameworkElement.SetValue(AutoNameForProp, obj3);
					if (text == null)
					{
						return false;
					}
					SetAuto(frameworkElement, Tr(text));
					return true;
				}
			}
			else if (!(expander.Header is string) && expander.Header is DependencyObject d2 && !HasOwnName(expander) && !(bool)expander.GetValue(AutoNamedProp))
			{
				List<string> list2 = new List<string>();
				CollectTexts(d2, list2, 0);
				string text2 = AccessibleNameLogic.Pick(null, list2, expander.ToolTip as string);
				if (text2 == null)
				{
					return false;
				}
				text2 = Tr(text2);
				SetAuto(expander, text2);
				try
				{
					expander.ApplyTemplate();
					if (expander.Template?.FindName("HeaderSite", expander) is ToggleButton d3 && !HasOwnName(d3))
					{
						SetAuto(d3, text2);
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("AccessibleNames.Expander", ex);
				}
				return true;
			}
		}
		else if (!HasOwnName(buttonBase) && !(bool)buttonBase.GetValue(AutoNamedProp))
		{
			if (AccessibleNameLogic.Clean(buttonBase.Content as string) != null)
			{
				BindAuto(buttonBase, "Content", buttonBase);
				return true;
			}
			if (buttonBase is Button && buttonBase.Content == null && AccessibleNameLogic.Clean(buttonBase.ToolTip as string) == null)
			{
				return false;
			}
			List<string> list3 = new List<string>();
			CollectTexts(buttonBase.Content as DependencyObject, list3, 0);
			string text3 = AccessibleNameLogic.Pick(null, list3, null);
			if (text3 != null)
			{
				SetAuto(buttonBase, Tr(text3));
				return true;
			}
			if (AccessibleNameLogic.Clean(buttonBase.ToolTip as string) != null)
			{
				BindAuto(buttonBase, "ToolTip", buttonBase);
				return true;
			}
			if (buttonBase.DataContext != null && !(buttonBase.DataContext is string) && ParentOf(buttonBase) != null)
			{
				string text4 = buttonBase.DataContext.ToString();
				if (!AccessibleNameLogic.IsTypeNameText(text4, buttonBase.DataContext.GetType().FullName) && AccessibleNameLogic.Clean(text4) != null && !(buttonBase.DataContext is FrameworkElement))
				{
					SetAuto(buttonBase, text4);
					return true;
				}
			}
			List<string> list4 = new List<string>();
			DependencyObject dependencyObject = ParentOf(buttonBase);
			if (dependencyObject != null)
			{
				foreach (DependencyObject item in ChildrenOf(dependencyObject))
				{
					if (item != buttonBase && !(item is ButtonBase))
					{
						CollectTexts(item, list4, 0, skipButtons: true);
					}
				}
			}
			string text5 = AccessibleNameLogic.Pick(null, list4, null);
			if (text5 != null)
			{
				SetAuto(buttonBase, Tr(text5));
				return true;
			}
			return false;
		}
		return false;
	}

	public static int Fill(DependencyObject root)
	{
		int result = 0;
		try
		{
			result = WalkLogical(root, new HashSet<DependencyObject>());
		}
		catch (Exception ex)
		{
			Diag.Silent("AccessibleNames.Fill", ex);
		}
		return result;
	}

	private static int WalkLogical(DependencyObject d, HashSet<DependencyObject> seen)
	{
		if (d == null || !seen.Add(d))
		{
			return 0;
		}
		int num = (NameOne(d) ? 1 : 0);
		foreach (object child in LogicalTreeHelper.GetChildren(d))
		{
			if (child is DependencyObject d2)
			{
				num += WalkLogical(d2, seen);
			}
		}
		return num;
	}

	public static int SweepVisual(DependencyObject root, int maxNodes = 40000)
	{
		int num = 0;
		int num2 = 0;
		try
		{
			Stack<DependencyObject> stack = new Stack<DependencyObject>();
			stack.Push(root);
			while (stack.Count > 0 && num2 < maxNodes)
			{
				DependencyObject dependencyObject = stack.Pop();
				num2++;
				if (dependencyObject is UIElement { Visibility: not Visibility.Visible })
				{
					continue;
				}
				if (NameOne(dependencyObject))
				{
					num++;
				}
				if (dependencyObject is Visual)
				{
					int childrenCount = VisualTreeHelper.GetChildrenCount(dependencyObject);
					for (int i = 0; i < childrenCount; i++)
					{
						stack.Push(VisualTreeHelper.GetChild(dependencyObject, i));
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AccessibleNames.Sweep", ex);
		}
		return num;
	}

	public static void StartSweep()
	{
		if (_timer != null || Application.Current == null)
		{
			return;
		}
		_timer = new DispatcherTimer(DispatcherPriority.Background)
		{
			Interval = TimeSpan.FromMilliseconds(2500L)
		};
		int tick = 0;
		_timer.Tick += (object? s, EventArgs e) =>
		{
			try
			{
				if (!AutomationPeer.ListenerExists(AutomationEvents.AutomationFocusChanged) && ++tick % 4 != 0)
				{
					return;
				}
				foreach (Window window in Application.Current.Windows)
				{
					if (window.IsActive && window.IsVisible)
					{
						SweepVisual(window);
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("AccessibleNames.Tick", ex);
			}
		};
		_timer.Start();
	}
}
