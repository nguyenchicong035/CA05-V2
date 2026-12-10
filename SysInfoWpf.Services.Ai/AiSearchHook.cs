using System;
using System.Windows;

namespace SysInfoWpf.Services.Ai;

internal static class AiSearchHook
{
	public static void Attach(FrameworkElement owner, Action refilter)
	{
		bool last;
		if (owner != null && refilter != null)
		{
			last = SemanticSearchService.Instance.IsReady;
			owner.Loaded += (object _, RoutedEventArgs __) =>
			{
				SemanticSearchService.Instance.Changed -= OnChanged;
				SemanticSearchService.Instance.Changed += OnChanged;
			};
			owner.Unloaded += (object _, RoutedEventArgs __) =>
			{
				SemanticSearchService.Instance.Changed -= OnChanged;
			};
			if (owner.IsLoaded)
			{
				SemanticSearchService.Instance.Changed += OnChanged;
			}
		}
		void OnChanged()
		{
			bool flag = SemanticSearchService.Instance.IsReady && SemanticSearchService.Instance.Enabled;
			if (flag != last)
			{
				last = flag;
				refilter();
			}
		}
	}
}
