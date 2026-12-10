using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace SysInfoWpf.Controls.Wizard;

public sealed class StepHeader : UserControl
{
	public readonly WrapPanel Pills = new WrapPanel
	{
		VerticalAlignment = VerticalAlignment.Center
	};

	private string[] _names = new string[3]
	{
		WizardText.StepPick,
		WizardText.StepReview,
		WizardText.StepRun
	};

	private string _backTip = WizardText.BackToPick;

	public event Action BackToFirst;

	public StepHeader()
	{
		Border border = new Border
		{
			Child = Pills,
			CornerRadius = new CornerRadius(16.0),
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(14.0, 10.0, 14.0, 10.0),
			Margin = new Thickness(24.0, 14.0, 24.0, 4.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, "HubCardBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "HubCardBorderBrush");
		Content = border;
	}

	public void SetNames(string pick, string review, string run, string backTip = null)
	{
		_names = new string[3] { pick, review, run };
		if (backTip != null)
		{
			_backTip = backTip;
		}
	}

	private static string Bare(string name, int index)
	{
		string text = (name ?? "").Trim();
		string text2 = index + " ";
		if (!text.StartsWith(text2, StringComparison.Ordinal))
		{
			return text;
		}
		return text.Substring(text2.Length);
	}

	public void Paint(int current)
	{
		Pills.Children.Clear();
		int num = current + 1;
		for (int i = 1; i <= _names.Length; i++)
		{
			if (i > 1)
			{
				Pills.Children.Add(WizardLook.Muted(new TextBlock
				{
					Text = "→",
					FontSize = 14.0,
					Margin = new Thickness(10.0, 0.0, 10.0, 0.0),
					VerticalAlignment = VerticalAlignment.Center
				}));
			}
			bool flag = i < num;
			bool flag2 = i == num;
			TextBlock textBlock = new TextBlock
			{
				Text = (flag ? "✓" : i.ToString()),
				FontSize = 12.5,
				FontWeight = FontWeights.Bold,
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			};
			Border border = new Border
			{
				Child = textBlock,
				Width = 24.0,
				Height = 24.0,
				CornerRadius = new CornerRadius(12.0),
				Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			};
			Border border2 = border;
			DependencyProperty backgroundProperty = Border.BackgroundProperty;
			string name;
			if (flag)
			{
				name = "HubPillOkFg";
			}
			else
			{
				name = (flag2 ? "HubAccentBrush" : "HubPillNeutralBg");
			}
			border2.SetResourceReference(backgroundProperty, name);
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, (flag | flag2) ? "CheckTickBrush" : "HubSubTextBrush");
			TextBlock textBlock2 = new TextBlock
			{
				Text = Bare(_names[i - 1], i),
				FontSize = 14.0,
				FontWeight = (flag2 ? FontWeights.Bold : FontWeights.SemiBold),
				VerticalAlignment = VerticalAlignment.Center
			};
			TextBlock textBlock3 = textBlock2;
			DependencyProperty foregroundProperty = TextBlock.ForegroundProperty;
			string name2;
			if (flag)
			{
				name2 = "HubPillOkFg";
			}
			else
			{
				name2 = (flag2 ? "HubAccentTextBrush" : "HubSubTextBrush");
			}
			textBlock3.SetResourceReference(foregroundProperty, name2);
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal
			};
			stackPanel.Children.Add(border);
			stackPanel.Children.Add(textBlock2);
			Border border3 = new Border
			{
				Child = stackPanel,
				CornerRadius = new CornerRadius(20.0),
				Padding = new Thickness(8.0, 5.0, 16.0, 5.0),
				BorderThickness = new Thickness((!flag2) ? 1 : 2),
				VerticalAlignment = VerticalAlignment.Center
			};
			Border border4 = border3;
			DependencyProperty backgroundProperty2 = Border.BackgroundProperty;
			string name3;
			if (flag)
			{
				name3 = "HubPillOkBg";
			}
			else
			{
				name3 = (flag2 ? "HubAccentSoftBrush" : "HubCardBrush");
			}
			border4.SetResourceReference(backgroundProperty2, name3);
			Border border5 = border3;
			DependencyProperty borderBrushProperty = Border.BorderBrushProperty;
			string name4;
			if (flag)
			{
				name4 = "HubOkPanelBorderBrush";
			}
			else
			{
				name4 = (flag2 ? "HubAccentBrush" : "HubCardBorderBrush");
			}
			border5.SetResourceReference(borderBrushProperty, name4);
			AutomationProperties.SetName(border3, _names[i - 1]);
			if (flag && i == 1)
			{
				border3.Cursor = Cursors.Hand;
				border3.ToolTip = _backTip;
				border3.Focusable = true;
				border3.MouseLeftButtonUp += (object _, MouseButtonEventArgs __) =>
				{
					BackToFirst?.Invoke();
				};
				border3.KeyDown += (object _, KeyEventArgs e) =>
				{
					Key key = e.Key;
					if ((key == Key.Return || key == Key.Space) ? true : false)
					{
						BackToFirst?.Invoke();
						e.Handled = true;
					}
				};
			}
			Pills.Children.Add(border3);
		}
		AutomationProperties.SetName(this, WizardText.StepOf(num, _names.Length));
	}
}
