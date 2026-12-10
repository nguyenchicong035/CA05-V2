using System.Windows;
using System.Windows.Controls;
using SysInfoWpf.Models;

namespace SysInfoWpf;

public sealed class InfoValueTemplateSelector : DataTemplateSelector
{
	public DataTemplate NormalTemplate { get; set; }

	public DataTemplate LinkTemplate { get; set; }

	public DataTemplate GoogleTemplate { get; set; }

	public override DataTemplate SelectTemplate(object item, DependencyObject container)
	{
		if (item is InfoRow infoRow)
		{
			if (infoRow.HasGoogleLookup && GoogleTemplate != null)
			{
				return GoogleTemplate;
			}
			if (infoRow.IsHyperlink)
			{
				return LinkTemplate;
			}
		}
		return NormalTemplate;
	}
}
