using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using SysInfoWpf.Services;

namespace SysInfoWpf.Controls;

public class GuessPill : Button
{
	public GuessPill()
	{
		Loaded += (object s, RoutedEventArgs e) =>
		{
			RefreshTip();
		};
	}

	private void RefreshTip()
	{
		ToolTip = GuessNotice.PillTip;
		AutomationProperties.SetHelpText(this, GuessNotice.PillTip);
	}

	protected override void OnClick()
	{
		base.OnClick();
		try
		{
			object owner = DataContext ?? this;
			if (!HnqaDetailHost.IsSuppressed(owner) && !HnqaDetailHost.IsSuppressed(this))
			{
				GuessDetail guessDetail = (DataContext as IGuessSource)?.BuildGuessDetail();
				if (guessDetail != null)
				{
					GuessFlyout.Show(this, guessDetail, pinned: true, owner);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("GuessPill.Click", ex);
		}
	}
}
