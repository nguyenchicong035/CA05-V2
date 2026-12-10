using System.Windows;
using System.Windows.Controls;

namespace SysInfoWpf.Views;

public sealed class NetRowTip : ContentControl
{
	public NetRowTip()
	{
		Loaded += (object _, RoutedEventArgs _) =>
		{
			Content = Build();
		};
	}

	private FrameworkElement Build()
	{
		object dataContext = DataContext;
		if (!(dataContext is NetMonitorPanel.RowVm) && Parent is ToolTip { PlacementTarget: FrameworkElement placementTarget })
		{
			dataContext = placementTarget.DataContext;
		}
		if (!(dataContext is NetMonitorPanel.RowVm rowVm))
		{
			return null;
		}
		return rowVm.BuildTip();
	}
}
