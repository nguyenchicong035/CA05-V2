using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using SysInfoWpf.Services.Wizard;

namespace SysInfoWpf.Controls.Wizard;

public sealed class ProgressRow : Border
{
	public new readonly TextBlock Name = new TextBlock
	{
		FontSize = 13.5,
		FontWeight = FontWeights.SemiBold,
		TextTrimming = TextTrimming.CharacterEllipsis
	};

	public readonly TextBlock Status = new TextBlock
	{
		FontSize = 12.5,
		TextWrapping = TextWrapping.Wrap
	};

	public readonly ProgressBar Bar = new ProgressBar
	{
		Height = 4.0,
		Maximum = 100.0,
		Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
		Visibility = Visibility.Collapsed
	};

	public readonly Button DetailButton = new Button
	{
		Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
		VerticalAlignment = VerticalAlignment.Center,
		Visibility = Visibility.Collapsed
	};

	public readonly TextBlock Detail = new TextBlock
	{
		FontSize = 12.5,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(42.0, 6.0, 0.0, 0.0),
		Visibility = Visibility.Collapsed
	};

	public WizardItemKind Kind { get; private set; }

	public ProgressRow(PickCardItem it)
	{
		DockPanel dockPanel = new DockPanel();
		Border border = PickCard.Logo(it.Id, it.Title, it.Icon, 32.0);
		border.Margin = new Thickness(0.0, 0.0, 10.0, 0.0);
		border.VerticalAlignment = VerticalAlignment.Center;
		DockPanel.SetDock(border, Dock.Left);
		dockPanel.Children.Add(border);
		DetailButton.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		DetailButton.Click += (object _, RoutedEventArgs __) =>
		{
			bool flag = Detail.Visibility != Visibility.Visible;
			Detail.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
			DetailButton.Content = (flag ? WizardText.HideError : WizardText.ShowError);
		};
		DockPanel.SetDock(DetailButton, Dock.Right);
		dockPanel.Children.Add(DetailButton);
		Name.Text = it.Title;
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(Name);
		stackPanel.Children.Add(Status);
		stackPanel.Children.Add(Bar);
		dockPanel.Children.Add(stackPanel);
		Bar.SetResourceReference(Control.ForegroundProperty, "HubAccentBrush");
		WizardLook.Muted(Detail);
		Child = new StackPanel
		{
			Children = 
			{
				(UIElement)dockPanel,
				(UIElement)Detail
			}
		};
		Padding = new Thickness(14.0, 10.0, 14.0, 10.0);
		CornerRadius = new CornerRadius(14.0);
		BorderThickness = new Thickness(1.0);
		Margin = new Thickness(0.0, 0.0, 0.0, 8.0);
		SetResourceReference(Border.BackgroundProperty, "HubCardBrush");
		SetResourceReference(Border.BorderBrushProperty, "HubCardBorderBrush");
		AutomationProperties.SetName(this, it.Title);
		Apply(new WizardItemState(it.Id, WizardItemKind.Waiting));
	}

	public void Apply(WizardItemState st)
	{
		Kind = st.Kind;
		Status.Text = ((st.Text.Length > 0) ? st.Text : WizardText.Kind(st.Kind));
		TextBlock status = Status;
		status.SetResourceReference(name: st.Kind switch
		{
			WizardItemKind.Running => (object)"HubAccentTextBrush", 
			WizardItemKind.Done => "HubPillOkFg", 
			WizardItemKind.Failed => "ErrBrush", 
			WizardItemKind.Stopped => "WarnBrush", 
			_ => "TextMutedBrush", 
		}, dp: TextBlock.ForegroundProperty);
		Bar.Visibility = ((st.Kind != WizardItemKind.Running) ? Visibility.Collapsed : Visibility.Visible);
		Bar.IsIndeterminate = !st.Percent.HasValue;
		Bar.Value = st.Percent.GetValueOrDefault();
		Detail.Text = st.Detail;
		bool flag = st.Detail.Length > 0;
		if (flag)
		{
			WizardItemKind kind = st.Kind;
			bool flag2 = (uint)(kind - 3) <= 1u;
			flag = flag2;
		}
		bool flag3 = flag;
		DetailButton.Visibility = ((!flag3) ? Visibility.Collapsed : Visibility.Visible);
		if (!flag3)
		{
			Detail.Visibility = Visibility.Collapsed;
		}
		if (DetailButton.Content == null || !flag3)
		{
			DetailButton.Content = WizardText.ShowError;
		}
		AutomationProperties.SetHelpText(this, Status.Text);
	}
}
