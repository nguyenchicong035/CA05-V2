using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace SysInfoWpf.Services;

public static class ToolsI18n
{
	private static readonly DependencyProperty OrigTextProp;

	private static readonly DependencyProperty OrigContentProp;

	private static readonly DependencyProperty OrigHeaderProp;

	private static readonly DependencyProperty OrigTipProp;

	private static readonly DependencyProperty OrigTitleProp;

	private static bool _hooksRegistered;

	private static readonly DependencyProperty LiveHookedProp;

	private static readonly DependencyPropertyDescriptor TextDesc;

	private static readonly DependencyPropertyDescriptor ContentDesc;

	private static readonly DependencyPropertyDescriptor ToolTipDesc;

	private static bool _liveGuard;

	private static bool _inTimer;

	private static readonly HashSet<string> _lateSeen;

	private static readonly DependencyPropertyDescriptor RunDesc;

	private static readonly string[] HeroProps;

	private static readonly ConditionalWeakTable<object, string[]> _heroOrig;

	private static readonly DependencyPropertyDescriptor TitleDesc;

	static ToolsI18n()
	{
		OrigTextProp = DependencyProperty.RegisterAttached("I18nOrigText", typeof(string), typeof(ToolsI18n), new PropertyMetadata(null));
		OrigContentProp = DependencyProperty.RegisterAttached("I18nOrigContent", typeof(string), typeof(ToolsI18n), new PropertyMetadata(null));
		OrigHeaderProp = DependencyProperty.RegisterAttached("I18nOrigHeader", typeof(string), typeof(ToolsI18n), new PropertyMetadata(null));
		OrigTipProp = DependencyProperty.RegisterAttached("I18nOrigTip", typeof(string), typeof(ToolsI18n), new PropertyMetadata(null));
		OrigTitleProp = DependencyProperty.RegisterAttached("I18nOrigTitle", typeof(string), typeof(ToolsI18n), new PropertyMetadata(null));
		LiveHookedProp = DependencyProperty.RegisterAttached("LiveHooked", typeof(bool), typeof(ToolsI18n), new PropertyMetadata(false));
		TextDesc = DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
		ContentDesc = DependencyPropertyDescriptor.FromProperty(ContentControl.ContentProperty, typeof(ContentControl));
		ToolTipDesc = DependencyPropertyDescriptor.FromProperty(FrameworkElement.ToolTipProperty, typeof(FrameworkElement));
		_lateSeen = new HashSet<string>(StringComparer.Ordinal);
		RunDesc = DependencyPropertyDescriptor.FromProperty(Run.TextProperty, typeof(Run));
		HeroProps = new string[8] { "Title", "Subtitle", "ActionText", "SecondaryActionText", "StatusLine", "LiveText", "StageText", "RingCaption" };
		_heroOrig = new ConditionalWeakTable<object, string[]>();
		TitleDesc = DependencyPropertyDescriptor.FromProperty(Window.TitleProperty, typeof(Window));
		EnsureGlobalHooks();
	}

	public static void EnsureGlobalHooks()
	{
		if (_hooksRegistered)
		{
			return;
		}
		_hooksRegistered = true;
		try
		{
			EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnWindowLoaded));
			EventManager.RegisterClassHandler(typeof(UserControl), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnElementLoaded));
			EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent, new RoutedEventHandler(OnElementLoaded));
			EventManager.RegisterClassHandler(typeof(ToolTip), ToolTip.OpenedEvent, new RoutedEventHandler(OnElementLoaded));
			EventManager.RegisterClassHandler(typeof(ComboBox), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnComboLoaded));
			EventManager.RegisterClassHandler(typeof(TabControl), Selector.SelectionChangedEvent, new SelectionChangedEventHandler(OnTabSelectionChanged));
			EventManager.RegisterClassHandler(typeof(Expander), Expander.ExpandedEvent, new RoutedEventHandler(OnElementLoaded));
			DispatcherTimer dispatcherTimer = new DispatcherTimer(DispatcherPriority.Background);
			dispatcherTimer.Interval = TimeSpan.FromMilliseconds(650L);
			dispatcherTimer.Tick += (object? s, EventArgs e) =>
			{
				try
				{
					if (LanguageManager.IsEnglish)
					{
						Application current = Application.Current;
						if (current != null)
						{
							_inTimer = true;
							try
							{
								foreach (Window window2 in current.Windows)
								{
									if (window2 != null && window2.IsVisible && window2.WindowState != WindowState.Minimized)
									{
										ApplyVisible(window2, english: true);
									}
								}
								return;
							}
							finally
							{
								_inTimer = false;
							}
						}
					}
				}
				catch
				{
				}
			};
			dispatcherTimer.Start();
			LanguageManager.LanguageChanged += () =>
			{
				try
				{
					Application app = Application.Current;
					if (app != null)
					{
						app.Dispatcher.BeginInvoke((Action)(() =>
						{
							try
							{
								bool isEnglish = LanguageManager.IsEnglish;
								foreach (Window window3 in app.Windows)
								{
									if (window3 != null)
									{
										Apply(window3, isEnglish);
									}
								}
							}
							catch
							{
							}
						}));
					}
				}
				catch
				{
				}
			};
		}
		catch
		{
		}
	}

	private static void ReportLate(FrameworkElement fe)
	{
		if (!LanguageManager.LogMissing)
		{
			return;
		}
		try
		{
			string text = ((fe is TextBlock textBlock) ? textBlock.Text : ((fe as ContentControl)?.Content as string));
			if (string.IsNullOrEmpty(text) || !LanguageManager.HasVietnamese(text))
			{
				return;
			}
			string text2 = LanguageManager.Translate(text, toEnglish: true);
			if (text2 == text || LanguageManager.HasVietnamese(text2))
			{
				return;
			}
			string text3 = "";
			DependencyObject dependencyObject = fe;
			while (dependencyObject != null && text3.Length == 0)
			{
				if (dependencyObject is FrameworkElement frameworkElement && !string.IsNullOrEmpty(frameworkElement.Name))
				{
					text3 = frameworkElement.Name;
				}
				dependencyObject = VisualTreeHelper.GetParent(dependencyObject) ?? LogicalTreeHelper.GetParent(dependencyObject);
			}
			bool flag = (bool)fe.GetValue(LiveHookedProp);
			string line = (flag ? "[hooked] " : "[not hooked] ") + fe.GetType().Name + " · " + text3 + " · " + text.Replace("\n", "\\n");
			lock (_lateSeen)
			{
				if (_lateSeen.Count >= 2000 || !_lateSeen.Add(line))
				{
					return;
				}
			}
			string path = Path.Combine(AppPaths.Temp, "i18n_late.txt");
			Task.Run(() =>
			{
				try
				{
					lock (_lateSeen)
					{
						Directory.CreateDirectory(AppPaths.Temp);
						File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss ") + line + Environment.NewLine);
					}
				}
				catch
				{
				}
			});
		}
		catch
		{
		}
	}

	private static void LiveHook(FrameworkElement fe)
	{
		if (!(bool)fe.GetValue(LiveHookedProp))
		{
			fe.Loaded -= OnLiveLoaded;
			fe.Loaded += OnLiveLoaded;
			fe.Unloaded -= OnLiveUnloaded;
			fe.Unloaded += OnLiveUnloaded;
			if (fe.IsLoaded)
			{
				OnLiveLoaded(fe, null);
			}
		}
	}

	private static void OnLiveLoaded(object sender, RoutedEventArgs e)
	{
		if (!LanguageManager.IsEnglish || !(sender is FrameworkElement frameworkElement) || (bool)frameworkElement.GetValue(LiveHookedProp))
		{
			return;
		}
		frameworkElement.SetValue(LiveHookedProp, true);
		if (frameworkElement is TextBlock textBlock)
		{
			TextDesc.AddValueChanged(textBlock, OnLiveTextChanged);
			OnLiveTextChanged(textBlock, EventArgs.Empty);
			foreach (Run item in Runs(textBlock.Inlines))
			{
				RunDesc.AddValueChanged(item, OnLiveRunChanged);
				OnLiveRunChanged(item, EventArgs.Empty);
			}
		}
		else if (frameworkElement is ContentControl contentControl && !(frameworkElement is Window))
		{
			ContentDesc.AddValueChanged(contentControl, OnLiveContentChanged);
			OnLiveContentChanged(contentControl, EventArgs.Empty);
		}
		ToolTipDesc.AddValueChanged(frameworkElement, OnLiveToolTipChanged);
		OnLiveToolTipChanged(frameworkElement, EventArgs.Empty);
	}

	private static void OnLiveUnloaded(object sender, RoutedEventArgs e)
	{
		if (!(sender is FrameworkElement frameworkElement) || !(bool)frameworkElement.GetValue(LiveHookedProp))
		{
			return;
		}
		frameworkElement.SetValue(LiveHookedProp, false);
		if (frameworkElement is TextBlock textBlock)
		{
			TextDesc.RemoveValueChanged(textBlock, OnLiveTextChanged);
			foreach (Run item in Runs(textBlock.Inlines))
			{
				RunDesc.RemoveValueChanged(item, OnLiveRunChanged);
			}
		}
		else if (frameworkElement is ContentControl component)
		{
			ContentDesc.RemoveValueChanged(component, OnLiveContentChanged);
		}
		ToolTipDesc.RemoveValueChanged(frameworkElement, OnLiveToolTipChanged);
	}

	private static string LiveTr(string s)
	{
		if (!string.IsNullOrEmpty(s) && LanguageManager.HasVietnamese(s))
		{
			string text = LanguageManager.Translate(s, toEnglish: true);
			if (text == null || !(text != s))
			{
				return null;
			}
			return text;
		}
		return null;
	}

	private static void OnLiveTextChanged(object sender, EventArgs e)
	{
		if (_liveGuard || !(sender is TextBlock textBlock) || textBlock.Inlines.Count > 1 || textBlock.Inlines.FirstInline is Span || textBlock.Inlines.FirstInline is InlineUIContainer)
		{
			return;
		}
		string text = LiveTr(textBlock.Text);
		if (text == null)
		{
			return;
		}
		_liveGuard = true;
		try
		{
			textBlock.SetCurrentValue(TextBlock.TextProperty, text);
		}
		catch
		{
		}
		finally
		{
			_liveGuard = false;
		}
	}

	private static IEnumerable<Run> Runs(InlineCollection inlines)
	{
		if (inlines == null)
		{
			yield break;
		}
		foreach (Inline inline in inlines)
		{
			if (inline is Run run)
			{
				yield return run;
			}
			else
			{
				if (!(inline is Span span))
				{
					continue;
				}
				foreach (Run item in Runs(span.Inlines))
				{
					yield return item;
				}
			}
		}
	}

	private static void OnLiveRunChanged(object sender, EventArgs e)
	{
		if (_liveGuard || !(sender is Run run))
		{
			return;
		}
		string text = LiveTr(run.Text);
		if (text == null)
		{
			return;
		}
		_liveGuard = true;
		try
		{
			run.SetCurrentValue(Run.TextProperty, text);
		}
		catch
		{
		}
		finally
		{
			_liveGuard = false;
		}
	}

	private static void OnLiveContentChanged(object sender, EventArgs e)
	{
		if (_liveGuard || !(sender is ContentControl { Content: string content } contentControl))
		{
			return;
		}
		string text = LiveTr(content);
		if (text == null)
		{
			return;
		}
		_liveGuard = true;
		try
		{
			contentControl.SetCurrentValue(ContentControl.ContentProperty, text);
		}
		catch
		{
		}
		finally
		{
			_liveGuard = false;
		}
	}

	private static void OnLiveToolTipChanged(object sender, EventArgs e)
	{
		if (_liveGuard || !(sender is FrameworkElement { ToolTip: string toolTip } frameworkElement))
		{
			return;
		}
		string text = LiveTr(toolTip);
		if (text == null)
		{
			return;
		}
		_liveGuard = true;
		try
		{
			frameworkElement.SetCurrentValue(FrameworkElement.ToolTipProperty, text);
		}
		catch
		{
		}
		finally
		{
			_liveGuard = false;
		}
	}

	private static void OnWindowLoaded(object sender, RoutedEventArgs e)
	{
		try
		{
			if (sender is Window root)
			{
				if (LanguageManager.IsEnglish)
				{
					Apply(root, english: true);
				}
				FillAccessibleNames(root);
			}
		}
		catch
		{
		}
	}

	public static int FillAccessibleNames(DependencyObject root)
	{
		AccessibleNames.StartSweep();
		return AccessibleNames.Fill(root);
	}

	private static void OnElementLoaded(object sender, RoutedEventArgs e)
	{
		try
		{
			if (sender is DependencyObject root)
			{
				if (LanguageManager.IsEnglish)
				{
					Apply(root, english: true);
				}
				FillAccessibleNames(root);
			}
		}
		catch
		{
		}
	}

	private static void OnComboLoaded(object sender, RoutedEventArgs e)
	{
		if (sender is ComboBox comboBox)
		{
			comboBox.DropDownOpened -= OnComboDropDownOpened;
			comboBox.DropDownOpened += OnComboDropDownOpened;
		}
	}

	private static void OnComboDropDownOpened(object sender, EventArgs e)
	{
		try
		{
			if (sender is ComboBox root && LanguageManager.IsEnglish)
			{
				Apply(root, english: true);
			}
		}
		catch
		{
		}
	}

	private static void OnTabSelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		try
		{
			if (sender is TabControl root && LanguageManager.IsEnglish)
			{
				Apply(root, english: true);
			}
		}
		catch
		{
		}
	}

	public static void ApplyIn(DependencyObject root)
	{
		Apply(root, LanguageManager.IsEnglish);
	}

	public static void Apply(DependencyObject root, bool english)
	{
		if (root == null)
		{
			return;
		}
		EnsureGlobalHooks();
		try
		{
			HashSet<DependencyObject> visited = new HashSet<DependencyObject>();
			Walk(root, english, visited);
		}
		catch (Exception ex)
		{
			Diag.Silent("ToolsI18n.Apply", ex);
		}
	}

	public static void ApplyVisible(DependencyObject root, bool english)
	{
		if (root == null)
		{
			return;
		}
		EnsureGlobalHooks();
		try
		{
			HashSet<DependencyObject> visited = new HashSet<DependencyObject>();
			Walk(root, english, visited, visibleOnly: true);
		}
		catch (Exception ex)
		{
			Diag.Silent("ToolsI18n.ApplyVisible", ex);
		}
	}

	private static void Walk(DependencyObject d, bool en, HashSet<DependencyObject> visited, bool visibleOnly = false)
	{
		if (d == null || !visited.Add(d) || (visibleOnly && d is UIElement { Visibility: not Visibility.Visible }))
		{
			return;
		}
		TranslateOne(d, en, visited);
		if (d is FrameworkElement frameworkElement)
		{
			if (frameworkElement.ToolTip is string cur)
			{
				SwapToolTip(frameworkElement, cur, en);
			}
			else if (frameworkElement.ToolTip is DependencyObject d2)
			{
				Walk(d2, en, visited, visibleOnly);
			}
			if (frameworkElement.ContextMenu != null)
			{
				Walk(frameworkElement.ContextMenu, en, visited);
			}
			if (en && frameworkElement.ReadLocalValue(AutomationProperties.NameProperty) is string { Length: >0 } text && LanguageManager.HasVietnamese(text))
			{
				string text2 = Tr(text);
				if (text2 != text)
				{
					frameworkElement.SetCurrentValue(AutomationProperties.NameProperty, text2);
				}
			}
		}
		if (d is Popup { Child: not null } popup)
		{
			Walk(popup.Child, en, visited, visibleOnly);
		}
		if (d is DataGrid dataGrid)
		{
			foreach (DataGridColumn column in dataGrid.Columns)
			{
				if (column != null)
				{
					if (column.Header is string cur2)
					{
						SwapColumnHeader(column, cur2, en);
					}
					else if (column.Header is DependencyObject d3)
					{
						Walk(d3, en, visited, visibleOnly);
					}
				}
			}
		}
		if (d is ListView { View: GridView view })
		{
			foreach (GridViewColumn column2 in view.Columns)
			{
				if (column2 != null)
				{
					if (column2.Header is string cur3)
					{
						SwapGridViewHeader(column2, cur3, en);
					}
					else if (column2.Header is DependencyObject d4)
					{
						Walk(d4, en, visited, visibleOnly);
					}
				}
			}
		}
		if (d is ItemsControl itemsControl && !(d is DataGrid) && !(d is TreeView))
		{
			try
			{
				if (!itemsControl.IsGrouping && itemsControl.ItemsSource == null && itemsControl.Items.Count > 0 && itemsControl.Items.Count <= 200)
				{
					foreach (object item in (IEnumerable)itemsControl.Items)
					{
						if (item is DependencyObject d5)
						{
							Walk(d5, en, visited, visibleOnly);
						}
					}
				}
			}
			catch
			{
			}
		}
		if (d is Visual || d is Visual3D)
		{
			int num = 0;
			try
			{
				num = VisualTreeHelper.GetChildrenCount(d);
			}
			catch
			{
			}
			for (int i = 0; i < num; i++)
			{
				DependencyObject dependencyObject = null;
				try
				{
					dependencyObject = VisualTreeHelper.GetChild(d, i);
				}
				catch
				{
				}
				if (dependencyObject != null)
				{
					Walk(dependencyObject, en, visited, visibleOnly);
				}
			}
		}
		try
		{
			foreach (object child in LogicalTreeHelper.GetChildren(d))
			{
				if (child is DependencyObject d6)
				{
					Walk(d6, en, visited, visibleOnly);
				}
			}
		}
		catch
		{
		}
	}

	private static void TranslateOne(DependencyObject d, bool en, HashSet<DependencyObject> visited)
	{
		if (en && (d is TextBlock || (d is ContentControl && !(d is Window))))
		{
			if (_inTimer)
			{
				ReportLate((FrameworkElement)d);
			}
			LiveHook((FrameworkElement)d);
		}
		if (d is Window win)
		{
			SwapWindowTitle(win, en);
		}
		if (d.GetType().Name == "HeroBanner")
		{
			TranslateHero(d, en);
			return;
		}
		if (d is TextBlock textBlock)
		{
			if (BindingOperations.IsDataBound(textBlock, TextBlock.TextProperty))
			{
				SwapTextBlock(textBlock, en, isBound: true);
			}
			else if (textBlock.Inlines.Count > 1 || textBlock.Inlines.FirstInline is Span || textBlock.Inlines.FirstInline is InlineUIContainer)
			{
				TranslateInlines(textBlock.Inlines, en, visited);
			}
			else if (textBlock.Inlines.Count == 1 && textBlock.Inlines.FirstInline is Run run && run.GetValue(OrigTextProp) != null)
			{
				SwapRun(run, en);
			}
			else
			{
				SwapTextBlock(textBlock, en, isBound: false);
			}
			return;
		}
		if (d is Run r)
		{
			SwapRun(r, en);
			return;
		}
		if (d is Span span)
		{
			TranslateInlines(span.Inlines, en, visited);
			return;
		}
		if (d is HeaderedContentControl headeredContentControl)
		{
			if (headeredContentControl.Header is string cur)
			{
				SwapHeaderedContentHeader(headeredContentControl, cur, en);
			}
			else if (headeredContentControl.Header is DependencyObject d2)
			{
				Walk(d2, en, visited);
			}
		}
		if (d is HeaderedItemsControl headeredItemsControl)
		{
			if (headeredItemsControl.Header is string cur2)
			{
				SwapHeaderedItemsHeader(headeredItemsControl, cur2, en);
			}
			else if (headeredItemsControl.Header is DependencyObject d3)
			{
				Walk(d3, en, visited);
			}
		}
		if (d is ContentControl contentControl && !(d is Window))
		{
			if (contentControl.Content is string cur3)
			{
				SwapContent(contentControl, cur3, en);
			}
			else if (contentControl.Content is DependencyObject d4)
			{
				Walk(d4, en, visited);
			}
		}
	}

	private static void TranslateInlines(InlineCollection inlines, bool en, HashSet<DependencyObject> visited)
	{
		if (inlines == null)
		{
			return;
		}
		foreach (Inline inline in inlines)
		{
			if (inline is Run r)
			{
				SwapRun(r, en);
			}
			else if (inline is Span span)
			{
				TranslateInlines(span.Inlines, en, visited);
			}
			else if (inline is InlineUIContainer { Child: not null } inlineUIContainer)
			{
				Walk(inlineUIContainer.Child, en, visited);
			}
		}
	}

	private static void TranslateHero(DependencyObject d, bool en)
	{
		try
		{
			Type type = d.GetType();
			if (!_heroOrig.TryGetValue(d, out var value))
			{
				value = new string[HeroProps.Length];
				_heroOrig.Add(d, value);
			}
			for (int i = 0; i < HeroProps.Length; i++)
			{
				PropertyInfo property = type.GetProperty(HeroProps[i]);
				if (!(property == null) && property.CanWrite && property.GetValue(d) is string text && en && LanguageManager.HasVietnamese(text))
				{
					string text2 = Tr(text);
					if (text != text2)
					{
						property.SetValue(d, text2);
					}
				}
			}
		}
		catch
		{
		}
	}

	private static string Resolve(ref string orig, string cur, bool en)
	{
		if (string.IsNullOrEmpty(cur))
		{
			return cur ?? "";
		}
		orig = cur;
		if (!en || !LanguageManager.HasVietnamese(cur))
		{
			return cur;
		}
		return Tr(cur);
	}

	private static void SwapTextBlock(TextBlock tb, bool en, bool isBound)
	{
		string orig = (string)tb.GetValue(OrigTextProp);
		string text = tb.Text ?? "";
		if (text.Length == 0)
		{
			return;
		}
		string text2 = Resolve(ref orig, text, en);
		tb.SetValue(OrigTextProp, orig);
		if (text != text2)
		{
			if (isBound)
			{
				tb.SetCurrentValue(TextBlock.TextProperty, text2);
			}
			else
			{
				tb.Text = text2;
			}
		}
	}

	private static void SwapRun(Run r, bool en)
	{
		if (BindingOperations.IsDataBound(r, Run.TextProperty))
		{
			string orig = (string)r.GetValue(OrigTextProp);
			string text = r.Text ?? "";
			if (text.Length != 0)
			{
				string text2 = Resolve(ref orig, text, en);
				r.SetValue(OrigTextProp, orig);
				if (text != text2)
				{
					r.SetCurrentValue(Run.TextProperty, text2);
				}
			}
			return;
		}
		string orig2 = (string)r.GetValue(OrigTextProp);
		string text3 = r.Text ?? "";
		if (text3.Length != 0)
		{
			string text4 = Resolve(ref orig2, text3, en);
			r.SetValue(OrigTextProp, orig2);
			if (text3 != text4)
			{
				r.Text = text4;
			}
		}
	}

	private static void SwapContent(ContentControl cc, string cur, bool en)
	{
		if (cur.Length != 0)
		{
			string orig = (string)cc.GetValue(OrigContentProp);
			string text = Resolve(ref orig, cur, en);
			cc.SetValue(OrigContentProp, orig);
			if (cur != text)
			{
				cc.SetCurrentValue(ContentControl.ContentProperty, text);
			}
		}
	}

	private static void SwapHeaderedContentHeader(HeaderedContentControl hcc, string cur, bool en)
	{
		if (cur.Length != 0)
		{
			string orig = (string)hcc.GetValue(OrigHeaderProp);
			string text = Resolve(ref orig, cur, en);
			hcc.SetValue(OrigHeaderProp, orig);
			if (cur != text)
			{
				hcc.SetCurrentValue(HeaderedContentControl.HeaderProperty, text);
			}
		}
	}

	private static void SwapHeaderedItemsHeader(HeaderedItemsControl hic, string cur, bool en)
	{
		if (cur.Length != 0)
		{
			string orig = (string)hic.GetValue(OrigHeaderProp);
			string text = Resolve(ref orig, cur, en);
			hic.SetValue(OrigHeaderProp, orig);
			if (cur != text)
			{
				hic.SetCurrentValue(HeaderedItemsControl.HeaderProperty, text);
			}
		}
	}

	private static void SwapColumnHeader(DataGridColumn col, string cur, bool en)
	{
		if (cur.Length != 0)
		{
			string orig = (string)col.GetValue(OrigHeaderProp);
			string text = Resolve(ref orig, cur, en);
			col.SetValue(OrigHeaderProp, orig);
			if (cur != text)
			{
				col.Header = text;
			}
		}
	}

	private static void SwapGridViewHeader(GridViewColumn col, string cur, bool en)
	{
		if (cur.Length != 0)
		{
			string orig = (string)col.GetValue(OrigHeaderProp);
			string text = Resolve(ref orig, cur, en);
			col.SetValue(OrigHeaderProp, orig);
			if (cur != text)
			{
				col.Header = text;
			}
		}
	}

	private static void SwapToolTip(FrameworkElement fe, string cur, bool en)
	{
		if (cur.Length != 0)
		{
			string orig = (string)fe.GetValue(OrigTipProp);
			string text = Resolve(ref orig, cur, en);
			fe.SetValue(OrigTipProp, orig);
			if (cur != text)
			{
				fe.SetCurrentValue(FrameworkElement.ToolTipProperty, text);
			}
		}
	}

	private static void OnLiveTitleChanged(object sender, EventArgs e)
	{
		if (_liveGuard || !(sender is Window window))
		{
			return;
		}
		string text = LiveTr(window.Title);
		if (text == null)
		{
			return;
		}
		_liveGuard = true;
		try
		{
			window.SetCurrentValue(Window.TitleProperty, text);
		}
		catch
		{
		}
		finally
		{
			_liveGuard = false;
		}
	}

	private static void SwapWindowTitle(Window win, bool en)
	{
		if (en && !(bool)win.GetValue(LiveHookedProp))
		{
			win.SetValue(LiveHookedProp, true);
			TitleDesc.AddValueChanged(win, OnLiveTitleChanged);
			win.Closed += (object? s, EventArgs a) =>
			{
				try
				{
					TitleDesc.RemoveValueChanged(win, OnLiveTitleChanged);
				}
				catch
				{
				}
			};
		}
		string text = win.Title ?? "";
		if (text.Length != 0)
		{
			string orig = (string)win.GetValue(OrigTitleProp);
			string text2 = Resolve(ref orig, text, en);
			win.SetValue(OrigTitleProp, orig);
			if (text != text2)
			{
				win.SetCurrentValue(Window.TitleProperty, text2);
			}
		}
	}

	public static string Tr(string vi)
	{
		if (string.IsNullOrEmpty(vi))
		{
			return vi;
		}
		return LanguageManager.Translate(vi, toEnglish: true);
	}
}
