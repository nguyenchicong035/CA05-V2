using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using SysInfoWpf.Models;
using SysInfoWpf.Services;

namespace SysInfoWpf.Controls;

public class HelpDot : Button
{
	public static readonly DependencyProperty KeyProperty = DependencyProperty.Register("Key", typeof(string), typeof(HelpDot), new PropertyMetadata(null));

	public static readonly DependencyProperty ValueProperty = DependencyProperty.Register("Value", typeof(string), typeof(HelpDot), new PropertyMetadata(null));

	public static readonly DependencyProperty SubjectProperty = DependencyProperty.Register("Subject", typeof(string), typeof(HelpDot), new PropertyMetadata(null));

	public string Key
	{
		get
		{
			return (string)GetValue(KeyProperty);
		}
		set
		{
			SetValue(KeyProperty, value);
		}
	}

	public string Value
	{
		get
		{
			return (string)GetValue(ValueProperty);
		}
		set
		{
			SetValue(ValueProperty, value);
		}
	}

	public string Subject
	{
		get
		{
			return (string)GetValue(SubjectProperty);
		}
		set
		{
			SetValue(SubjectProperty, value);
		}
	}

	public HelpDot()
	{
		Loaded += (object s, RoutedEventArgs e) =>
		{
			RefreshLook();
		};
		DataContextChanged += (object s, DependencyPropertyChangedEventArgs e) =>
		{
			RefreshLook();
		};
	}

	private void RefreshLook()
	{
		ToolTip = HelpCatalog.Ui("dot.tip", LanguageManager.IsEnglish);
		bool flag = DataContext is InfoRow { IsGuess: not false } || (DataContext is SpecItem specItem && specItem.IsGuess);
		Tag = (flag ? "guess" : null);
		AutomationPropertiesHelper(this);
	}

	private static void AutomationPropertiesHelper(HelpDot d)
	{
		AutomationProperties.SetName(d, HelpCatalog.Ui("dot.tip", LanguageManager.IsEnglish));
	}

	protected override void OnClick()
	{
		RoutedEventArgs e = new RoutedEventArgs(ButtonBase.ClickEvent, this);
		RaiseEvent(e);
		if (e.Handled)
		{
			return;
		}
		try
		{
			object owner = ((DataContext is InfoRow || DataContext is SpecItem || DataContext is SmartRowVm) ? DataContext : this);
			if (!HnqaDetailHost.IsSuppressed(owner) && !HnqaDetailHost.IsSuppressed(this))
			{
				object obj = HelpContent.For(this);
				if (obj != null)
				{
					GuessFlyout.Show(this, obj, pinned: true, owner);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("HelpDot.Click", ex);
		}
	}
}
