using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SysInfoWpf.Views.Partition;

public sealed class PMsg : PDialog
{
	public MessageBoxResult Result;

	private bool _ync;

	protected override bool AutoCard => false;

	protected override void CloseButtonClicked()
	{
		if (_ync)
		{
			Result = MessageBoxResult.Cancel;
		}
		else
		{
			base.CloseButtonClicked();
		}
	}

	private PMsg(Window owner, string title, string text, MessageBoxButton btn, MessageBoxImage img)
		: base(owner, title, (btn == MessageBoxButton.OK) ? "OK" : "Có", 480.0)
	{
		Color value = img switch
		{
			MessageBoxImage.Hand => Color.FromRgb(220, 38, 38), 
			MessageBoxImage.Exclamation => Color.FromRgb(217, 119, 6), 
			_ => Color.FromRgb(0, 103, 192), 
		};
		SetIcon(img switch
		{
			MessageBoxImage.Question => "\ue9ce", 
			MessageBoxImage.Hand => "\uea39", 
			MessageBoxImage.Exclamation => "\ue7ba", 
			_ => "\ue946", 
		}, value);
		TextBlock textBlock = new TextBlock
		{
			Text = text,
			FontSize = 13.0,
			TextWrapping = TextWrapping.Wrap,
			LineHeight = 20.0
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		Body.Children.Add(textBlock);
		if (btn == MessageBoxButton.OK)
		{
			Cancel.Visibility = Visibility.Collapsed;
		}
		else
		{
			Cancel.Content = ((btn == MessageBoxButton.YesNoCancel) ? "Không" : "Không");
		}
		if (btn == MessageBoxButton.YesNoCancel)
		{
			_ync = true;
			Button button = new Button
			{
				Content = "Hủy",
				MinWidth = 96.0,
				MinHeight = 32.0,
				Padding = new Thickness(18.0, 4.0, 18.0, 4.0),
				Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
			};
			button.Click += (object s, RoutedEventArgs e) =>
			{
				Result = MessageBoxResult.Cancel;
				DialogResult = false;
			};
			((StackPanel)Cancel.Parent).Children.Insert(0, button);
			Cancel.IsCancel = false;
			button.IsCancel = true;
		}
		Cancel.Click += (object s, RoutedEventArgs e) =>
		{
			if (Result == MessageBoxResult.None)
			{
				Result = MessageBoxResult.No;
			}
			DialogResult = false;
		};
		Ok.Click += (object s, RoutedEventArgs e) =>
		{
		};
	}

	protected override bool Validate()
	{
		Result = MessageBoxResult.Yes;
		return true;
	}

	public static void Info(Window owner, string text, string title = "Quản lý phân vùng")
	{
		new PMsg(owner, title, text, MessageBoxButton.OK, MessageBoxImage.Asterisk).ShowDialog();
	}

	public static void Warn(Window owner, string text, string title = "Quản lý phân vùng")
	{
		new PMsg(owner, title, text, MessageBoxButton.OK, MessageBoxImage.Exclamation).ShowDialog();
	}

	public static bool Ask(Window owner, string text, string title = "Quản lý phân vùng", bool warning = false)
	{
		return new PMsg(owner, title, text, MessageBoxButton.YesNo, warning ? MessageBoxImage.Exclamation : MessageBoxImage.Question).ShowDialog() == true;
	}

	public static MessageBoxResult YesNoCancel(Window owner, string text, string title, MessageBoxImage img = MessageBoxImage.Question)
	{
		PMsg pMsg = new PMsg(owner, title, text, MessageBoxButton.YesNoCancel, img);
		pMsg.ShowDialog();
		if (pMsg.Result != MessageBoxResult.None)
		{
			return pMsg.Result;
		}
		return MessageBoxResult.Cancel;
	}
}
