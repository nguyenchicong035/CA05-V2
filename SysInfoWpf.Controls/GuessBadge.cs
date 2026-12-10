using System;
using System.Windows;
using System.Windows.Controls;
using SysInfoWpf.Services;

namespace SysInfoWpf.Controls;

public class GuessBadge : Button
{
	public GuessBadge()
	{
		Focusable = false;
		IsTabStop = false;
		Loaded += (object s, RoutedEventArgs e) =>
		{
			RefreshText();
		};
		DataContextChanged += (object s, DependencyPropertyChangedEventArgs e) =>
		{
			RefreshText();
		};
		GuessFlyout.SetHoverOpen(this, value: true);
	}

	public void RefreshText()
	{
		IGuessSource obj = DataContext as IGuessSource;
		Content = ((obj != null && obj.IsEstimateOnly) ? GuessNotice.EstimateBadgeText : GuessNotice.BadgeText);
		ToolTip = null;
	}

	protected override void OnClick()
	{
		base.OnClick();
		try
		{
			if (!HnqaDetailHost.IsSuppressed(this))
			{
				GuessDetail guessDetail = (DataContext as IGuessSource)?.BuildGuessDetail();
				if (guessDetail != null)
				{
					GuessFlyout.Show(this, guessDetail, pinned: true);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("GuessBadge.Click", ex);
		}
	}
}
