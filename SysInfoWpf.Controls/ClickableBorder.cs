using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;

namespace SysInfoWpf.Controls;

public class ClickableBorder : Border
{
	private sealed class Peer : FrameworkElementAutomationPeer, IInvokeProvider
	{
		private ClickableBorder B => (ClickableBorder)Owner;

		public Peer(ClickableBorder o)
			: base(o)
		{
		}

		protected override AutomationControlType GetAutomationControlTypeCore()
		{
			return AutomationControlType.Button;
		}

		protected override string GetClassNameCore()
		{
			return "ClickableBorder";
		}

		protected override string GetNameCore()
		{
			string nameCore = base.GetNameCore();
			if (!string.IsNullOrEmpty(nameCore))
			{
				return nameCore;
			}
			return B.AccessibleName();
		}

		protected override bool IsKeyboardFocusableCore()
		{
			return true;
		}

		public override object GetPattern(PatternInterface p)
		{
			if (p != PatternInterface.Invoke)
			{
				return base.GetPattern(p);
			}
			return this;
		}

		public void Invoke()
		{
			if (!IsEnabled())
			{
				throw new ElementNotEnabledException();
			}
			B.Dispatcher.BeginInvoke(new Action(B.RaiseClick));
		}
	}

	public event RoutedEventHandler Click;

	public ClickableBorder()
	{
		Focusable = true;
		Cursor = Cursors.Hand;
		KeyboardNavigation.SetIsTabStop(this, isTabStop: true);
	}

	protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
	{
		base.OnMouseLeftButtonUp(e);
		if (IsEnabled)
		{
			RaiseClick();
			e.Handled = true;
		}
	}

	protected override void OnKeyDown(KeyEventArgs e)
	{
		base.OnKeyDown(e);
		if (!e.Handled && IsEnabled && (e.Key == Key.Return || e.Key == Key.Space))
		{
			RaiseClick();
			e.Handled = true;
		}
	}

	public void RaiseClick()
	{
		Click?.Invoke(this, new RoutedEventArgs());
	}

	protected override AutomationPeer OnCreateAutomationPeer()
	{
		return new Peer(this);
	}

	internal string AccessibleName()
	{
		string name = AutomationProperties.GetName(this);
		if (!string.IsNullOrEmpty(name))
		{
			return name;
		}
		return string.Join(" ", from t in Texts(this)
			where t.Length > 0 && (t.Length != 1 || t[0] < '\ue000' || t[0] > '\uf8ff')
			select t);
	}

	private static IEnumerable<string> Texts(DependencyObject d)
	{
		if (d is TextBlock { Text: var text })
		{
			if (text == null)
			{
				text = "";
			}
			yield return text.Trim();
			yield break;
		}
		if (d is Decorator { Child: not null } decorator)
		{
			foreach (string item in Texts(decorator.Child))
			{
				yield return item;
			}
			yield break;
		}
		if (d is Panel panel)
		{
			foreach (UIElement child in panel.Children)
			{
				foreach (string item2 in Texts(child))
				{
					yield return item2;
				}
			}
		}
		if (!(d is ContentControl { Content: DependencyObject content }))
		{
			yield break;
		}
		foreach (string item3 in Texts(content))
		{
			yield return item3;
		}
	}
}
