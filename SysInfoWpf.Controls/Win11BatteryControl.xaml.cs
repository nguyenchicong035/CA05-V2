using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace SysInfoWpf.Controls;

public partial class Win11BatteryControl : UserControl, IComponentConnector
{
	public static readonly DependencyProperty PercentageProperty = DependencyProperty.Register("Percentage", typeof(double), typeof(Win11BatteryControl), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender, OnStateInputChanged, CoercePercentage));

	public static readonly DependencyProperty IsChargingProperty = DependencyProperty.Register("IsCharging", typeof(bool), typeof(Win11BatteryControl), new FrameworkPropertyMetadata(false, OnStateInputChanged));

	public static readonly DependencyProperty ShowPercentageTextProperty = DependencyProperty.Register("ShowPercentageText", typeof(bool), typeof(Win11BatteryControl), new FrameworkPropertyMetadata(true, OnStateInputChanged));

	private static readonly DependencyPropertyKey StatePropertyKey = DependencyProperty.RegisterReadOnly("State", typeof(BatteryIconState), typeof(Win11BatteryControl), new FrameworkPropertyMetadata(BatteryIconState.Normal));

	public static readonly DependencyProperty StateProperty = StatePropertyKey.DependencyProperty;

	public double Percentage
	{
		get
		{
			return (double)GetValue(PercentageProperty);
		}
		set
		{
			SetValue(PercentageProperty, value);
		}
	}

	public bool IsCharging
	{
		get
		{
			return (bool)GetValue(IsChargingProperty);
		}
		set
		{
			SetValue(IsChargingProperty, value);
		}
	}

	public bool ShowPercentageText
	{
		get
		{
			return (bool)GetValue(ShowPercentageTextProperty);
		}
		set
		{
			SetValue(ShowPercentageTextProperty, value);
		}
	}

	public BatteryIconState State => (BatteryIconState)GetValue(StateProperty);

	public Win11BatteryControl()
	{
		InitializeComponent();
		Refresh();
	}

	private static object CoercePercentage(DependencyObject d, object value)
	{
		double num = (double)value;
		if (double.IsNaN(num) || double.IsInfinity(num) || num < 0.0)
		{
			return -1.0;
		}
		return (num > 100.0) ? 100.0 : num;
	}

	private static void OnStateInputChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
	{
		if (d is Win11BatteryControl win11BatteryControl)
		{
			win11BatteryControl.Refresh();
		}
	}

	private void Refresh()
	{
		if (ColFill != null)
		{
			double percentage = Percentage;
			bool flag = percentage >= 0.0;
			double num = (flag ? percentage : 0.0);
			ColFill.Width = new GridLength(num, GridUnitType.Star);
			ColRest.Width = new GridLength(100.0 - num, GridUnitType.Star);
			SetValue(value: IsCharging ? BatteryIconState.Charging : ((flag && percentage <= 5.0) ? BatteryIconState.Critical : ((flag && percentage <= 20.0) ? BatteryIconState.Low : BatteryIconState.Normal)), key: StatePropertyKey);
			Bolt.Visibility = ((!IsCharging) ? Visibility.Collapsed : Visibility.Visible);
			PercentText.Visibility = ((!ShowPercentageText) ? Visibility.Collapsed : Visibility.Visible);
			PercentText.Text = (flag ? (Math.Round(percentage).ToString("0", CultureInfo.InvariantCulture) + "%") : "--%");
		}
	}
}
