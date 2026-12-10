using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public static class DcmInstallUi
{
	public static async Task RunAsync(Window owner, Button btn, TextBlock status)
	{
		if (DellCommandMonitorService.Installing || AppDialog.Show(owner, DellCommandMonitorService.ConfirmText, DellCommandMonitorService.ConfirmTitle, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
		{
			return;
		}
		if (btn != null)
		{
			btn.IsEnabled = false;
		}
		Progress<string> progress = new Progress<string>((string s) =>
		{
			if (status != null)
			{
				status.Text = s;
				status.Visibility = Visibility.Visible;
			}
		});
		try
		{
			DellCommandMonitorService.Result result = await DellCommandMonitorService.InstallAsync(progress);
			if (status != null)
			{
				status.Text = result.Message;
				status.Visibility = Visibility.Visible;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("DcmInstallUi.RunAsync", ex);
		}
		finally
		{
			if (btn != null)
			{
				btn.IsEnabled = true;
			}
		}
	}
}
