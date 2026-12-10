using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using SysInfoWpf.Services.Wizard;

namespace SysInfoWpf.Controls.Wizard;

public sealed class ProgressPage : UserControl
{
	public readonly TextBlock Title = new TextBlock
	{
		FontSize = 24.0,
		FontWeight = FontWeights.Bold,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(24.0, 16.0, 24.0, 6.0)
	};

	public readonly TextBlock Summary = new TextBlock
	{
		FontSize = 13.0,
		Margin = new Thickness(24.0, 0.0, 24.0, 6.0),
		Visibility = Visibility.Collapsed
	};

	public readonly ProgressBar Overall = new ProgressBar
	{
		Height = 6.0,
		Maximum = 100.0,
		Margin = new Thickness(24.0, 0.0, 24.0, 10.0),
		Visibility = Visibility.Collapsed
	};

	public readonly StackPanel Body = new StackPanel();

	public readonly StackPanel Rows = new StackPanel
	{
		Margin = new Thickness(24.0, 0.0, 24.0, 16.0),
		Visibility = Visibility.Collapsed
	};

	public readonly Button Stop = new Button
	{
		Padding = new Thickness(16.0, 7.0, 16.0, 7.0),
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
		VerticalAlignment = VerticalAlignment.Center,
		Visibility = Visibility.Collapsed
	};

	public readonly Button Retry = new Button
	{
		Padding = new Thickness(16.0, 7.0, 16.0, 7.0),
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
		VerticalAlignment = VerticalAlignment.Center,
		Visibility = Visibility.Collapsed
	};

	public readonly Button Done = new Button
	{
		MinWidth = 120.0,
		MinHeight = 38.0,
		VerticalAlignment = VerticalAlignment.Center
	};

	public readonly Border Foot;

	public readonly StackPanel Stack = new StackPanel();

	public string WaitNote = "";

	private int _etaFinished;

	private TimeSpan _etaAt;

	private readonly Dictionary<string, ProgressRow> _rows = new Dictionary<string, ProgressRow>(StringComparer.Ordinal);

	public event Action StopRequested;

	public event Action RetryRequested;

	public event Action DoneRequested;

	public ProgressPage()
	{
		Grid grid = new Grid
		{
			RowDefinitions = 
			{
				new RowDefinition
				{
					Height = new GridLength(1.0, GridUnitType.Star)
				},
				new RowDefinition
				{
					Height = GridLength.Auto
				}
			}
		};
		WizardLook.Muted(Summary);
		Overall.SetResourceReference(Control.ForegroundProperty, "HubAccentBrush");
		Overall.SetResourceReference(Control.BackgroundProperty, "LineBrush");
		AutomationProperties.SetName(Overall, WizardText.StepRun);
		Stack.Children.Add(Title);
		Stack.Children.Add(Summary);
		Stack.Children.Add(Overall);
		Stack.Children.Add(Body);
		Stack.Children.Add(Rows);
		grid.Children.Add(new ScrollViewer
		{
			Content = Stack,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
		});
		Stop.Content = WizardText.StopAll;
		Stop.ToolTip = WizardText.StopAllTip;
		Stop.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnDanger");
		ToolTipService.SetShowOnDisabled(Stop, value: true);
		Stop.Click += (object _, RoutedEventArgs __) =>
		{
			StopRequested?.Invoke();
		};
		Retry.Content = WizardText.RetryFailed;
		Retry.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		Retry.Click += (object _, RoutedEventArgs __) =>
		{
			RetryRequested?.Invoke();
		};
		Done.Content = WizardText.Done;
		Done.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnMain");
		ToolTipService.SetShowOnDisabled(Done, value: true);
		Done.Click += (object _, RoutedEventArgs __) =>
		{
			DoneRequested?.Invoke();
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right
		};
		stackPanel.Children.Add(Stop);
		stackPanel.Children.Add(Retry);
		stackPanel.Children.Add(Done);
		Foot = WizardLook.Bar(stackPanel, new Thickness(24.0, 12.0, 24.0, 12.0), new Thickness(0.0, 1.0, 0.0, 0.0));
		Grid.SetRow(Foot, 1);
		grid.Children.Add(Foot);
		Content = grid;
	}

	public ProgressRow Row(string id)
	{
		if (!_rows.TryGetValue(id ?? "", out var value))
		{
			return null;
		}
		return value;
	}

	public void SetRows(IEnumerable<PickCardItem> items)
	{
		Rows.Children.Clear();
		_rows.Clear();
		_etaFinished = 0;
		_etaAt = TimeSpan.Zero;
		foreach (PickCardItem item in items)
		{
			ProgressRow progressRow = new ProgressRow(item);
			_rows[item.Id] = progressRow;
			Rows.Children.Add(progressRow);
		}
		Rows.Visibility = ((Rows.Children.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
	}

	public void Paint(WizardState s, TimeSpan elapsed, bool stopping = false)
	{
		Stop.IsEnabled = !stopping;
		Stop.Content = (stopping ? WizardText.Stopping : WizardText.StopAll);
		foreach (WizardItemState value in s.Items.Values)
		{
			Row(value.Id)?.Apply(value);
		}
		(int Done, int Failed, int Finished, int Total) tuple = WizardLogic.Counts(s);
		int item = tuple.Finished;
		int item2 = tuple.Total;
		if (item < _etaFinished || elapsed < _etaAt)
		{
			_etaFinished = 0;
			_etaAt = TimeSpan.Zero;
		}
		if (item != _etaFinished)
		{
			_etaFinished = item;
			_etaAt = elapsed;
		}
		Title.Text = WizardText.RunTitle(s.Running, WizardLogic.Stopped(s));
		TextBlock summary = Summary;
		Visibility visibility = (Overall.Visibility = ((item2 <= 0) ? Visibility.Collapsed : Visibility.Visible));
		summary.Visibility = visibility;
		Summary.Text = WizardText.Progress(item, item2, (s.Running && !stopping) ? WizardLogic.Eta(elapsed, item, item2, elapsed - _etaAt) : ((TimeSpan?)null)) + ((stopping && s.Running) ? (" · " + WizardText.StoppingNote) : "") + ((WaitNote.Length > 0 && s.Running) ? (" · " + WaitNote) : "");
		Overall.Value = WizardLogic.OverallPercent(s);
		Stop.Visibility = ((!s.Running) ? Visibility.Collapsed : Visibility.Visible);
		int count = WizardLogic.RetrySet(s).Count;
		Retry.Visibility = ((s.Running || count <= 0) ? Visibility.Collapsed : Visibility.Visible);
		Retry.Content = WizardText.RetryFailedN(count);
		bool flag = WizardLogic.RetryIsPrimary(s);
		Retry.SetResourceReference(FrameworkElement.StyleProperty, flag ? "HubBtnMain" : "HubBtnSoft");
		Done.SetResourceReference(FrameworkElement.StyleProperty, flag ? "HubBtnSoft" : "HubBtnMain");
		Done.IsEnabled = WizardLogic.CanFinish(s);
		Done.ToolTip = (s.Running ? WizardText.DoneBusyTip : null);
	}
}
