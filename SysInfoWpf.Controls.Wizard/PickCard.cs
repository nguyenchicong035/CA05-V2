using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Wizard;

namespace SysInfoWpf.Controls.Wizard;

public class PickCard : Border
{
	private sealed class Peer : FrameworkElementAutomationPeer, IToggleProvider
	{
		private readonly PickCard _c;

		public ToggleState ToggleState
		{
			get
			{
				if (!_c.IsOn())
				{
					return ToggleState.Off;
				}
				return ToggleState.On;
			}
		}

		public Peer(PickCard c)
			: base(c)
		{
			_c = c;
		}

		protected override AutomationControlType GetAutomationControlTypeCore()
		{
			return AutomationControlType.CheckBox;
		}

		protected override string GetClassNameCore()
		{
			return "PickCard";
		}

		protected override bool IsEnabledCore()
		{
			if (!_c.CanToggle())
			{
				return _c.IsOn();
			}
			return true;
		}

		public override object GetPattern(PatternInterface p)
		{
			if (p != PatternInterface.Toggle)
			{
				return base.GetPattern(p);
			}
			return this;
		}

		public void Toggle()
		{
			if (_c.CanToggle())
			{
				_c.Toggle();
			}
		}
	}

	public static readonly Thickness TilePad = new Thickness(12.0, 10.0, 12.0, 10.0);

	public const double Gap = 10.0;

	public const double LogoSize = 44.0;

	public const double TileMinHeight = 126.0;

	public Thickness Pad = TilePad;

	public Func<bool> IsOn = () => false;

	public Func<bool> CanToggle = () => false;

	public Action Toggle = () =>
	{
	};

	private bool _last;

	public Border TickBox { get; private set; }

	public PickCard()
	{
		Margin = new Thickness(0.0, 0.0, 10.0, 10.0);
		Padding = TilePad;
		CornerRadius = new CornerRadius(14.0);
		BorderThickness = new Thickness(1.0);
		Cursor = Cursors.Hand;
		Focusable = true;
		FocusVisualStyle = null;
	}

	public Border MakeTick()
	{
		Path path = new Path
		{
			Data = Geometry.Parse("M 1,5 L 4.2,8.2 L 11,1.5"),
			StrokeThickness = 2.0,
			StrokeStartLineCap = PenLineCap.Round,
			StrokeEndLineCap = PenLineCap.Round,
			StrokeLineJoin = PenLineJoin.Round,
			Width = 12.0,
			Height = 10.0,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		path.SetResourceReference(Shape.StrokeProperty, "CheckTickBrush");
		TickBox = new Border
		{
			Width = 20.0,
			Height = 20.0,
			CornerRadius = new CornerRadius(5.0),
			HorizontalAlignment = HorizontalAlignment.Right,
			VerticalAlignment = VerticalAlignment.Top,
			BorderThickness = new Thickness(1.5),
			Child = path
		};
		Grid.SetRowSpan(TickBox, 2);
		Grid.SetColumnSpan(TickBox, 2);
		return TickBox;
	}

	public void PaintFrame(bool selected, bool running, bool showTick)
	{
		SetResourceReference(Border.BackgroundProperty, "HubCardBrush");
		bool isKeyboardFocused = IsKeyboardFocused;
		SetResourceReference(Border.BorderBrushProperty, (selected | isKeyboardFocused | running) ? "HubAccentBrush" : "HubCardBorderBrush");
		BorderThickness = new Thickness((!(isKeyboardFocused | selected)) ? 1 : 2);
		double num = BorderThickness.Left - 1.0;
		Padding = new Thickness(Pad.Left - num, Pad.Top - num, Pad.Right - num, Pad.Bottom - num);
		if (TickBox != null)
		{
			TickBox.SetResourceReference(Border.BackgroundProperty, "HubAccentBrush");
			TickBox.SetResourceReference(Border.BorderBrushProperty, "HubAccentBrush");
			TickBox.Visibility = ((!showTick) ? Visibility.Hidden : Visibility.Visible);
		}
	}

	public void NotifyToggle()
	{
		bool flag = IsOn();
		if (flag != _last)
		{
			_last = flag;
			UIElementAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty, (!flag) ? ToggleState.On : ToggleState.Off, flag ? ToggleState.On : ToggleState.Off);
		}
	}

	protected override AutomationPeer OnCreateAutomationPeer()
	{
		return new Peer(this);
	}

	public static Border Logo(string id, string title, ImageSource icon, double size)
	{
		Border border = new Border
		{
			Width = size,
			Height = size,
			CornerRadius = new CornerRadius((size >= 48.0) ? 12 : 8),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Top
		};
		if (icon != null)
		{
			border.Child = new Image
			{
				Source = icon,
				Stretch = Stretch.Uniform
			};
			return border;
		}
		double num = Math.Round(size * 0.62);
		border.Child = new Image
		{
			Source = Icons.Get("apps"),
			Width = num,
			Height = num,
			Stretch = Stretch.Uniform
		};
		border.BorderThickness = new Thickness(1.0);
		border.SetResourceReference(Border.BackgroundProperty, "HubCardBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "HubCardBorderBrush");
		return border;
	}

	public static Border PickPill(HorizontalAlignment align)
	{
		TextBlock textBlock = new TextBlock
		{
			Text = (LanguageManager.IsEnglish ? "Author's pick" : "Gợi ý của tác giả"),
			FontSize = 12.0,
			FontWeight = FontWeights.SemiBold
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "HubPillOkFg");
		Border border = new Border();
		border.Child = textBlock;
		border.CornerRadius = new CornerRadius(10.0);
		border.Padding = new Thickness(8.0, 2.0, 8.0, 3.0);
		border.Margin = new Thickness(0.0, 5.0, 0.0, 0.0);
		border.HorizontalAlignment = align;
		border.SetResourceReference(Border.BackgroundProperty, "HubPillOkBg");
		return border;
	}

	public static PickCard ForItem(PickCardItem it, PickMode mode)
	{
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = it.Title,
			FontSize = 13.5,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap,
			TextTrimming = TextTrimming.CharacterEllipsis,
			MaxHeight = 37.0,
			TextAlignment = TextAlignment.Center,
			HorizontalAlignment = HorizontalAlignment.Center
		});
		if (it.Sub.Length > 0)
		{
			stackPanel.Children.Add(WizardLook.Muted(new TextBlock
			{
				Text = it.Sub,
				FontSize = 12.5,
				TextTrimming = TextTrimming.CharacterEllipsis,
				Margin = new Thickness(0.0, 1.0, 0.0, 0.0),
				HorizontalAlignment = HorizontalAlignment.Center
			}));
		}
		if (it.Badge.Length > 0)
		{
			TextBlock textBlock = new TextBlock
			{
				Text = it.Badge,
				FontSize = 12.0,
				FontWeight = FontWeights.SemiBold,
				TextTrimming = TextTrimming.CharacterEllipsis
			};
			var (name, name2) = it.BadgeTone switch
			{
				"warn" => ("WarnBrush", "WarnBgBrush"), 
				"err" => ("ErrBrush", "ErrBgBrush"), 
				"ok" => ("HubPillOkFg", "HubPillOkBg"), 
				_ => ("HubPillNeutralFg", "HubPillNeutralBg"), 
			};
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, name);
			Border border = new Border
			{
				Child = textBlock,
				CornerRadius = new CornerRadius(10.0),
				Padding = new Thickness(8.0, 2.0, 8.0, 3.0),
				Margin = new Thickness(0.0, 5.0, 0.0, 0.0),
				HorizontalAlignment = HorizontalAlignment.Center
			};
			border.SetResourceReference(Border.BackgroundProperty, name2);
			stackPanel.Children.Add(border);
		}
		if (it.Pick)
		{
			stackPanel.Children.Add(PickPill(HorizontalAlignment.Center));
		}
		Grid grid = new Grid();
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		Grid.SetRow(stackPanel, 1);
		grid.Children.Add(Logo(it.Id, it.Title, it.Icon, 44.0));
		grid.Children.Add(stackPanel);
		PickCard pickCard = new PickCard
		{
			Child = grid,
			MinHeight = 126.0,
			Width = 180.0,
			ToolTip = it.Title
		};
		if (mode != PickMode.Action)
		{
			grid.Children.Add(pickCard.MakeTick());
		}
		AutomationProperties.SetName(pickCard, it.Title);
		if (it.Sub.Length > 0)
		{
			AutomationProperties.SetHelpText(pickCard, it.Sub);
		}
		pickCard.Opacity = (it.Enabled ? 1.0 : 0.72);
		return pickCard;
	}
}
