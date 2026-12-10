using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views.Controls;

public partial class HeroBanner : UserControl, IComponentConnector
{
	public static readonly Geometry GeoShield = Geo("M12,1L3,5V11C3,16.55 6.84,21.74 12,23C17.16,21.74 21,16.55 21,11V5L12,1Z");

	public static readonly Geometry GeoShieldOff = Geo("M12,1L3,5V11C3,16.55 6.84,21.74 12,23C17.16,21.74 21,16.55 21,11V5L12,1M12,3.2L19,6.3V11C19,15.5 16,19.7 12,20.9C8,19.7 5,15.5 5,11V6.3L12,3.2Z");

	public static readonly Geometry GeoLock = Geo("M12,17A2,2 0 0,0 14,15C14,13.89 13.1,13 12,13A2,2 0 0,0 10,15A2,2 0 0,0 12,17M18,8A2,2 0 0,1 20,10V20A2,2 0 0,1 18,22H6A2,2 0 0,1 4,20V10C4,8.89 4.9,8 6,8H7V6A5,5 0 0,1 12,1A5,5 0 0,1 17,6V8H18M12,3A3,3 0 0,0 9,6V8H15V6A3,3 0 0,0 12,3Z");

	public static readonly Geometry GeoUnlock = Geo("M18,1C15.24,1 13,3.24 13,6V8H4A2,2 0 0,0 2,10V20A2,2 0 0,0 4,22H16A2,2 0 0,0 18,20V10A2,2 0 0,0 16,8H15V6A3,3 0 0,1 18,3A3,3 0 0,1 21,6V8H23V6C23,3.24 20.76,1 18,1M10,13A2,2 0 0,1 12,15C12,16.11 11.11,17 10,17A2,2 0 0,1 8,15A2,2 0 0,1 10,13Z");

	public static readonly Geometry GeoHourglass = Geo("M6,2H18V8H18L14,12L18,16H18V22H6V16H6L10,12L6,8H6V2M16,16.5L12,12.5L8,16.5V20H16V16.5M12,11.5L16,7.5V4H8V7.5L12,11.5Z");

	public static readonly Geometry GeoCheck = Geo("M21,7L9,19L3.5,13.5L4.93,12.07L9,16.14L19.57,5.57L21,7Z");

	public static readonly Geometry GeoAlert = Geo("M13,14H11V9H13M13,18H11V16H13M1,21H23L12,2L1,21Z");

	public static readonly Geometry GeoBattery = Geo("M16.67,4H15V2H9V4H7.33C6.6,4 6,4.6 6,5.33V20.67C6,21.4 6.6,22 7.33,22H16.67C17.4,22 18,21.4 18,20.67V5.33C18,4.6 17.4,4 16.67,4Z");

	public static readonly Geometry GeoDisk = Geo("M6,2H18A2,2 0 0,1 20,4V20A2,2 0 0,1 18,22H6A2,2 0 0,1 4,20V4A2,2 0 0,1 6,2M12,4A1,1 0 0,0 11,5A1,1 0 0,0 12,6A1,1 0 0,0 13,5A1,1 0 0,0 12,4M7,8V20H17V8H7Z");

	public static readonly Geometry GeoThermometer = Geo("M15,13V5A3,3 0 0,0 9,5V13A5,5 0 0,0 7,17A5,5 0 0,0 12,22A5,5 0 0,0 17,17A5,5 0 0,0 15,13M12,20A3,3 0 0,1 9,17A3,3 0 0,1 10,14.59V5A2,2 0 0,1 14,5V14.59A3,3 0 0,1 15,17A3,3 0 0,1 12,20Z");

	public static readonly Geometry GeoClean = Geo("M9.5,2L11.38,4.72L14.55,5.59L12.5,8.2L13.05,11.42L9.5,10.09L5.95,11.42L6.5,8.2L4.45,5.59L7.62,4.72L9.5,2M15.5,9L17.38,11.72L20.55,12.59L18.5,15.2L19.05,18.42L15.5,17.09L11.95,18.42L12.5,15.2L10.45,12.59L13.62,11.72L15.5,9Z");

	public static readonly Geometry GeoWrench = Geo("M22.7,19L13.6,9.9C14.5,7.6 14,4.9 12.1,3C10.1,1 7.1,0.6 4.7,1.7L9,6L6,9L1.6,4.7C0.4,7.1 0.9,10.1 2.9,12.1C4.8,14 7.5,14.5 9.8,13.6L18.9,22.7C19.3,23.1 19.9,23.1 20.3,22.7L22.6,20.4C23.1,20 23.1,19.3 22.7,19Z");

	public static readonly Geometry GeoRefresh = Geo("M17.65,6.35C16.2,4.9 14.21,4 12,4A8,8 0 0,0 4,12A8,8 0 0,0 12,20C15.73,20 18.84,17.45 19.73,14H17.65C16.83,16.33 14.61,18 12,18A6,6 0 0,1 6,12A6,6 0 0,1 12,6C13.66,6 15.14,6.69 16.22,7.78L13,11H20V4L17.65,6.35Z");

	public static readonly Geometry GeoPlay = Geo("M8,5.14V19.14L19,12.14L8,5.14Z");

	public static readonly Geometry GeoDownload = Geo("M5,20H19V18H5M19,9H15V3H9V9H5L12,16L19,9Z");

	public static readonly Geometry GeoSettings = Geo("M12,15.5A3.5,3.5 0 0,1 8.5,12A3.5,3.5 0 0,1 12,8.5A3.5,3.5 0 0,1 15.5,12A3.5,3.5 0 0,1 12,15.5M19.43,12.97C19.47,12.65 19.5,12.33 19.5,12C19.5,11.67 19.47,11.34 19.43,11L21.54,9.37C21.73,9.22 21.78,8.95 21.66,8.73L19.66,5.27C19.54,5.05 19.27,4.96 19.05,5.05L16.56,6.05C16.04,5.66 15.5,5.32 14.87,5.07L14.49,2.42C14.46,2.18 14.25,2 14,2H10C9.75,2 9.54,2.18 9.51,2.42L9.13,5.07C8.5,5.32 7.96,5.66 7.44,6.05L4.95,5.05C4.73,4.96 4.46,5.05 4.34,5.27L2.34,8.73C2.21,8.95 2.27,9.22 2.46,9.37L4.57,11C4.53,11.34 4.5,11.67 4.5,12C4.5,12.33 4.53,12.65 4.57,12.97L2.46,14.63C2.27,14.78 2.21,15.05 2.34,15.27L4.34,18.73C4.46,18.95 4.73,19.03 4.95,18.95L7.44,17.94C7.96,18.34 8.5,18.68 9.13,18.93L9.51,21.58C9.54,21.82 9.75,22 10,22H14C14.25,22 14.46,21.82 14.49,21.58L14.87,18.93C15.5,18.68 16.04,18.34 16.56,17.94L19.05,18.95C19.27,19.03 19.54,18.95 19.66,18.73L21.66,15.27C21.78,15.05 21.73,14.78 21.54,14.63L19.43,12.97Z");

	public static readonly DependencyProperty KindProperty = DependencyProperty.Register("Kind", typeof(HeroKind), typeof(HeroBanner), new PropertyMetadata(HeroKind.Idle, (DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		((HeroBanner)d).ApplyKind();
	}));

	public static readonly DependencyProperty TitleProperty = DependencyProperty.Register("Title", typeof(string), typeof(HeroBanner), new PropertyMetadata("Đang kiểm tra trạng thái thật...", (DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		((HeroBanner)d).SyncText();
	}));

	public static readonly DependencyProperty SubtitleProperty = DependencyProperty.Register("Subtitle", typeof(string), typeof(HeroBanner), new PropertyMetadata("CA05 đang đọc trạng thái thật của hệ thống.", (DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		((HeroBanner)d).SyncText();
	}));

	public static readonly DependencyProperty PercentProperty = DependencyProperty.Register("Percent", typeof(double), typeof(HeroBanner), new PropertyMetadata(100.0, (DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		((HeroBanner)d).OnPercentChanged((double)e.NewValue);
	}));

	public static readonly DependencyProperty IsBusyProperty = DependencyProperty.Register("IsBusy", typeof(bool), typeof(HeroBanner), new PropertyMetadata(false, (DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		((HeroBanner)d).SyncBusy();
	}));

	public static readonly DependencyProperty ActionTextProperty = DependencyProperty.Register("ActionText", typeof(string), typeof(HeroBanner), new PropertyMetadata("Đang kiểm tra...", (DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		((HeroBanner)d).SyncText();
	}));

	public static readonly DependencyProperty ActionIconProperty = DependencyProperty.Register("ActionIcon", typeof(Geometry), typeof(HeroBanner), new PropertyMetadata(null, (DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		((HeroBanner)d).SyncText();
	}));

	public static readonly DependencyProperty SecondaryActionTextProperty = DependencyProperty.Register("SecondaryActionText", typeof(string), typeof(HeroBanner), new PropertyMetadata("", (DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		((HeroBanner)d).SyncText();
	}));

	public static readonly DependencyProperty ShowSecondaryActionProperty = DependencyProperty.Register("ShowSecondaryAction", typeof(bool), typeof(HeroBanner), new PropertyMetadata(false, (DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		((HeroBanner)d).SyncText();
	}));

	public static readonly DependencyProperty ActionEnabledProperty = DependencyProperty.Register("ActionEnabled", typeof(bool), typeof(HeroBanner), new PropertyMetadata(false, (DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		((HeroBanner)d).SyncText();
	}));

	public static readonly DependencyProperty SecondaryActionEnabledProperty = DependencyProperty.Register("SecondaryActionEnabled", typeof(bool), typeof(HeroBanner), new PropertyMetadata(false, (DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		((HeroBanner)d).SyncText();
	}));

	public static readonly DependencyProperty LiveTextProperty = DependencyProperty.Register("LiveText", typeof(string), typeof(HeroBanner), new PropertyMetadata("TRỰC TIẾP · đang đọc...", (DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		((HeroBanner)d).SyncText();
	}));

	public static readonly DependencyProperty StatusLineProperty = DependencyProperty.Register("StatusLine", typeof(string), typeof(HeroBanner), new PropertyMetadata("...", (DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		((HeroBanner)d).SyncText();
	}));

	public static readonly DependencyProperty StageTextProperty = DependencyProperty.Register("StageText", typeof(string), typeof(HeroBanner), new PropertyMetadata("...", (DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		((HeroBanner)d).SyncText();
	}));

	public static readonly DependencyProperty RingCaptionProperty = DependencyProperty.Register("RingCaption", typeof(string), typeof(HeroBanner), new PropertyMetadata("ĐANG CHẠY", (DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		((HeroBanner)d).SyncText();
	}));

	public static readonly DependencyProperty ShowActionProperty = DependencyProperty.Register("ShowAction", typeof(bool), typeof(HeroBanner), new PropertyMetadata(true, (DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		((HeroBanner)d).SyncText();
	}));

	public static readonly DependencyProperty ShowLiveProperty = DependencyProperty.Register("ShowLive", typeof(bool), typeof(HeroBanner), new PropertyMetadata(true, (DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		((HeroBanner)d).SyncText();
	}));

	public static readonly DependencyProperty ShowProgressProperty = DependencyProperty.Register("ShowProgress", typeof(bool), typeof(HeroBanner), new PropertyMetadata(false, (DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		((HeroBanner)d).SyncBusy();
	}));

	public static readonly DependencyProperty CompactProperty = DependencyProperty.Register("Compact", typeof(bool), typeof(HeroBanner), new PropertyMetadata(true, (DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		((HeroBanner)d).ApplyCompact();
	}));

	public static readonly DependencyProperty ActionsInlineProperty = DependencyProperty.Register("ActionsInline", typeof(bool), typeof(HeroBanner), new PropertyMetadata(false, (DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		((HeroBanner)d).ApplyCompact();
	}));

	public static readonly DependencyProperty SecondaryActionIconProperty = DependencyProperty.Register("SecondaryActionIcon", typeof(Geometry), typeof(HeroBanner), new PropertyMetadata(null, (DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		((HeroBanner)d).SyncText();
	}));

	public static readonly DependencyProperty ShowRingPercentProperty = DependencyProperty.Register("ShowRingPercent", typeof(bool), typeof(HeroBanner), new PropertyMetadata(false, (DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		((HeroBanner)d).SyncBusy();
	}));

	private GradientStop _stopA;

	private GradientStop _stopB;

	private double _pctTarget;

	private bool _loaded;

	private bool _shineRunning;

	private string _statusText;

	private const string StatusSep = " · ";

	private bool _hasSnap;

	private string _snapTitle;

	private string _snapActionText;

	private string _snapStatus;

	private string _snapLive;

	private string _snapRing;

	private Geometry _snapActionIcon;

	private bool _snapActionEnabled;

	private bool _snapShowSecondary;

	private bool _snapSecondaryEnabled;

	private HeroKind _snapKind;

	public HeroKind Kind
	{
		get
		{
			return (HeroKind)GetValue(KindProperty);
		}
		set
		{
			SetValue(KindProperty, value);
		}
	}

	public string Title
	{
		get
		{
			return (string)GetValue(TitleProperty);
		}
		set
		{
			SetValue(TitleProperty, value);
		}
	}

	public string Subtitle
	{
		get
		{
			return (string)GetValue(SubtitleProperty);
		}
		set
		{
			SetValue(SubtitleProperty, value);
		}
	}

	public double Percent
	{
		get
		{
			return (double)GetValue(PercentProperty);
		}
		set
		{
			SetValue(PercentProperty, value);
		}
	}

	public bool IsBusy
	{
		get
		{
			return (bool)GetValue(IsBusyProperty);
		}
		set
		{
			SetValue(IsBusyProperty, value);
		}
	}

	public string ActionText
	{
		get
		{
			return (string)GetValue(ActionTextProperty);
		}
		set
		{
			SetValue(ActionTextProperty, value);
		}
	}

	public Geometry ActionIcon
	{
		get
		{
			return (Geometry)GetValue(ActionIconProperty);
		}
		set
		{
			SetValue(ActionIconProperty, value);
		}
	}

	public string SecondaryActionText
	{
		get
		{
			return (string)GetValue(SecondaryActionTextProperty);
		}
		set
		{
			SetValue(SecondaryActionTextProperty, value);
		}
	}

	public bool ShowSecondaryAction
	{
		get
		{
			return (bool)GetValue(ShowSecondaryActionProperty);
		}
		set
		{
			SetValue(ShowSecondaryActionProperty, value);
		}
	}

	public bool ActionEnabled
	{
		get
		{
			return (bool)GetValue(ActionEnabledProperty);
		}
		set
		{
			SetValue(ActionEnabledProperty, value);
		}
	}

	public bool SecondaryActionEnabled
	{
		get
		{
			return (bool)GetValue(SecondaryActionEnabledProperty);
		}
		set
		{
			SetValue(SecondaryActionEnabledProperty, value);
		}
	}

	public string LiveText
	{
		get
		{
			return (string)GetValue(LiveTextProperty);
		}
		set
		{
			SetValue(LiveTextProperty, value);
		}
	}

	public string StatusLine
	{
		get
		{
			return (string)GetValue(StatusLineProperty);
		}
		set
		{
			SetValue(StatusLineProperty, value);
		}
	}

	public string StageText
	{
		get
		{
			return (string)GetValue(StageTextProperty);
		}
		set
		{
			SetValue(StageTextProperty, value);
		}
	}

	public string RingCaption
	{
		get
		{
			return (string)GetValue(RingCaptionProperty);
		}
		set
		{
			SetValue(RingCaptionProperty, value);
		}
	}

	public bool ShowAction
	{
		get
		{
			return (bool)GetValue(ShowActionProperty);
		}
		set
		{
			SetValue(ShowActionProperty, value);
		}
	}

	public bool ShowLive
	{
		get
		{
			return (bool)GetValue(ShowLiveProperty);
		}
		set
		{
			SetValue(ShowLiveProperty, value);
		}
	}

	public bool ShowProgress
	{
		get
		{
			return (bool)GetValue(ShowProgressProperty);
		}
		set
		{
			SetValue(ShowProgressProperty, value);
		}
	}

	public bool Compact
	{
		get
		{
			return (bool)GetValue(CompactProperty);
		}
		set
		{
			SetValue(CompactProperty, value);
		}
	}

	public bool ActionsInline
	{
		get
		{
			return (bool)GetValue(ActionsInlineProperty);
		}
		set
		{
			SetValue(ActionsInlineProperty, value);
		}
	}

	public Geometry SecondaryActionIcon
	{
		get
		{
			return (Geometry)GetValue(SecondaryActionIconProperty);
		}
		set
		{
			SetValue(SecondaryActionIconProperty, value);
		}
	}

	public bool ShowRingPercent
	{
		get
		{
			return (bool)GetValue(ShowRingPercentProperty);
		}
		set
		{
			SetValue(ShowRingPercentProperty, value);
		}
	}

	public event RoutedEventHandler ActionClick;

	public event RoutedEventHandler SecondaryActionClick;

	public static event Action<HeroBanner, string, int, bool?> BusyChanged;

	private static Geometry Geo(string d)
	{
		Geometry geometry = Geometry.Parse(d);
		geometry.Freeze();
		return geometry;
	}

	public HeroBanner()
	{
		InitializeComponent();
		_stopA = new GradientStop(Color.FromRgb(51, 65, 85), 0.0);
		_stopB = new GradientStop(Color.FromRgb(100, 116, 139), 1.0);
		HeroCardBorder.Background = new LinearGradientBrush(new GradientStopCollection { _stopA, _stopB }, new Point(0.0, 0.0), new Point(1.0, 1.0));
		ApplyRing(100.0);
		ApplyCompact();
		SyncText();
		SyncBusy();
		ApplyKind();
	}

	private void ApplyCompact()
	{
		if (HeroCardBorder != null && RingHost != null)
		{
			bool compact = Compact;
			HeroCardBorder.CornerRadius = new CornerRadius(8.0);
			HeroCardBorder.Padding = (compact ? new Thickness(16.0, 10.0, 16.0, 10.0) : new Thickness(24.0, 20.0, 24.0, 20.0));
			HeroCardBorder.Margin = new Thickness(0.0, 0.0, 0.0, compact ? 10 : 12);
			HeroShade.CornerRadius = new CornerRadius(8.0);
			HeroShade.Margin = (compact ? new Thickness(-16.0, -10.0, -16.0, -10.0) : new Thickness(-24.0, -20.0, -24.0, -20.0));
			CardShadow.BlurRadius = 0.0;
			CardShadow.ShadowDepth = 0.0;
			CardShadow.Opacity = 0.0;
			Ellipse decoA = DecoA;
			Visibility visibility = (DecoB.Visibility = (compact ? Visibility.Collapsed : Visibility.Visible));
			decoA.Visibility = visibility;
			RingHost.LayoutTransform = (compact ? new ScaleTransform(0.4, 0.4) : Transform.Identity);
			PnlText.Margin = (compact ? new Thickness(12.0, 0.0, 12.0, 0.0) : new Thickness(24.0, 0.0, 20.0, 0.0));
			TxtTitle.FontSize = (compact ? 16 : 26);
			TxtTitle.LineHeight = (compact ? 22 : 32);
			TxtSubtitle.FontSize = (compact ? 12 : 13);
			TxtSubtitle.LineHeight = (compact ? 17 : 19);
			TxtSubtitle.Margin = new Thickness(0.0, compact ? 1 : 6, 0.0, 0.0);
			PnlLive.Margin = new Thickness(0.0, 0.0, 0.0, compact ? 3 : 8);
			PnlLive.Padding = (compact ? new Thickness(7.0, 1.0, 7.0, 1.0) : new Thickness(9.0, 3.0, 9.0, 3.0));
			TxtLiveInfo.FontSize = (compact ? 10 : 11);
			BtnAction.MinWidth = (compact ? 150 : 250);
			BtnAction.Height = (compact ? 40 : 64);
			BtnAction.FontSize = (compact ? 13 : 15);
			BtnSecondary.MinWidth = (compact ? 150 : 250);
			BtnSecondary.Height = (compact ? 34 : 44);
			BtnSecondary.FontSize = (compact ? 12.5 : 15.0);
			BtnSecondary.Margin = (ActionsInline ? new Thickness(8.0, 0.0, 0.0, 0.0) : new Thickness(0.0, compact ? 6 : 10, 0.0, 0.0));
			if (ActionsInline)
			{
				BtnSecondary.Height = BtnAction.Height;
			}
			PnlButtons.Orientation = ((!ActionsInline) ? Orientation.Vertical : Orientation.Horizontal);
			TxtStatusLine.Margin = new Thickness(0.0, compact ? 4 : 10, 0.0, compact ? 2 : 6);
			TxtStatusLine.FontSize = (compact ? 11 : 12);
			BalanceStatusLine();
			PnlProgress.Margin = new Thickness(0.0, compact ? 6 : 14, 0.0, 0.0);
		}
	}

	private void OnLanguageChanged()
	{
		try
		{
			Dispatcher.BeginInvoke(new Action(SyncText));
		}
		catch
		{
		}
	}

	private void OnLoaded(object sender, RoutedEventArgs e)
	{
		_loaded = true;
		LanguageManager.LanguageChanged -= OnLanguageChanged;
		LanguageManager.LanguageChanged += OnLanguageChanged;
		ApplyKind();
		SyncText();
		SyncBusy();
		if (IsVisible)
		{
			StartLiveDot();
		}
		if (IsVisible && IsBusy)
		{
			StartShine();
		}
	}

	private void OnUnloaded(object sender, RoutedEventArgs e)
	{
		_loaded = false;
		LanguageManager.LanguageChanged -= OnLanguageChanged;
		StopLiveDot();
		StopShine();
	}

	private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
	{
		if (!IsVisible)
		{
			StopLiveDot();
			StopShine();
		}
		else if (_loaded)
		{
			StartLiveDot();
			if (IsBusy)
			{
				StartShine();
			}
		}
	}

	private static Color HC(string hex)
	{
		return (Color)ColorConverter.ConvertFromString(hex);
	}

	private static void Palette(HeroKind kind, out string a, out string b, out string fg)
	{
		switch (kind)
		{
		case HeroKind.Open:
			a = "#005FB8";
			b = a;
			fg = "#005FB8";
			break;
		case HeroKind.Locked:
			a = "#0F7B0F";
			b = a;
			fg = "#0F7B0F";
			break;
		case HeroKind.Partial:
		case HeroKind.Warning:
			a = "#9D5D00";
			b = a;
			fg = "#9D5D00";
			break;
		case HeroKind.Busy:
			a = "#2B4C7E";
			b = a;
			fg = "#2B4C7E";
			break;
		case HeroKind.Error:
			a = "#C42B1C";
			b = a;
			fg = "#C42B1C";
			break;
		default:
			a = "#4A4A4A";
			b = a;
			fg = "#4A4A4A";
			break;
		}
	}

	public static HeroKind ParseKind(string kind)
	{
		switch ((kind ?? "").Trim().ToLowerInvariant())
		{
		case "open":
			return HeroKind.Open;
		case "locked":
			return HeroKind.Locked;
		case "warn":
		case "partial":
		case "warning":
			return HeroKind.Partial;
		case "busy":
			return HeroKind.Busy;
		case "noadmin":
		case "error":
		case "err":
			return HeroKind.Error;
		default:
			return HeroKind.Idle;
		}
	}

	private void ApplyKind()
	{
		if (_stopA != null && _stopB != null)
		{
			Palette(Kind, out var a, out var b, out var fg);
			TimeSpan timeSpan = TimeSpan.FromMilliseconds(500L);
			_stopA.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(HC(a), timeSpan));
			_stopB.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(HC(b), timeSpan));
			SolidColorBrush foreground = new SolidColorBrush(HC(fg));
			if (BtnAction != null)
			{
				BtnAction.Foreground = foreground;
				BtnAction.Effect = null;
			}
			if (BtnSecondary != null)
			{
				BtnSecondary.Foreground = new SolidColorBrush(HC(fg));
			}
			SyncRingIcon();
		}
	}

	private void SyncRingIcon()
	{
		if (HeroIcon != null)
		{
			if (ActionIcon == GeoLock)
			{
				HeroIcon.Data = GeoUnlock;
			}
			else if (ActionIcon == GeoUnlock)
			{
				HeroIcon.Data = GeoLock;
			}
			else if (ActionIcon != null)
			{
				HeroIcon.Data = ActionIcon;
			}
			else
			{
				HeroIcon.Data = ((Kind == HeroKind.Open) ? GeoShieldOff : GeoShield);
			}
		}
	}

	private static string Tr(string s)
	{
		if (!string.IsNullOrEmpty(s))
		{
			return LanguageManager.Translate(s);
		}
		return "";
	}

	internal static string StripLeadingGlyph(string s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return s;
		}
		int num = 0;
		while (num < s.Length)
		{
			char c = s[num];
			if (char.IsWhiteSpace(c) || char.IsSurrogate(c))
			{
				num++;
				continue;
			}
			UnicodeCategory unicodeCategory = char.GetUnicodeCategory(c);
			if (unicodeCategory != UnicodeCategory.OtherSymbol && unicodeCategory != UnicodeCategory.MathSymbol && unicodeCategory != UnicodeCategory.NonSpacingMark && unicodeCategory != UnicodeCategory.Format && unicodeCategory != UnicodeCategory.EnclosingMark)
			{
				break;
			}
			num++;
		}
		if (num != 0)
		{
			if (num < s.Length)
			{
				return s.Substring(num);
			}
			return s;
		}
		return s;
	}

	private string PackStatusSegments(string s, TextBlock tb, double maxW)
	{
		if (s.IndexOf(" · ", StringComparison.Ordinal) < 0 || s.IndexOf('\n') >= 0)
		{
			return null;
		}
		string[] segs = s.Split(new string[1] { " · " }, StringSplitOptions.RemoveEmptyEntries);
		if (segs.Length < 2)
		{
			return null;
		}
		double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
		Typeface face = new Typeface(tb.FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch);
		if (W(s) <= maxW)
		{
			return null;
		}
		List<string> list = Pack(maxW);
		int count = list.Count;
		double num = maxW * 0.4;
		double num2 = maxW;
		for (int i = 0; i < 10; i++)
		{
			double num3 = (num + num2) / 2.0;
			List<string> list2 = Pack(num3);
			if (list2.Count <= count)
			{
				num2 = num3;
				list = list2;
			}
			else
			{
				num = num3;
			}
		}
		return string.Join("\n", list);
		List<string> Pack(double width)
		{
			List<string> list3 = new List<string>();
			string text = "";
			string[] array = segs;
			foreach (string text2 in array)
			{
				string text3 = ((text.Length == 0) ? text2 : (text + " · " + text2));
				if (text.Length > 0 && W(text3) > width)
				{
					list3.Add(text);
					text = text2;
				}
				else
				{
					text = text3;
				}
			}
			if (text.Length > 0)
			{
				list3.Add(text);
			}
			return list3;
		}
		double W(string t)
		{
			return new FormattedText(t, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, tb.FontSize, Brushes.White, dip).WidthIncludingTrailingWhitespace;
		}
	}

	private void BalanceStatusLine()
	{
		TextBlock txtStatusLine = TxtStatusLine;
		if (txtStatusLine == null)
		{
			return;
		}
		txtStatusLine.ClearValue(FrameworkElement.WidthProperty);
		string text = _statusText ?? txtStatusLine.Text;
		double num = ((double.IsInfinity(txtStatusLine.MaxWidth) || txtStatusLine.MaxWidth <= 0.0) ? 260.0 : txtStatusLine.MaxWidth);
		if (string.IsNullOrWhiteSpace(text))
		{
			txtStatusLine.Text = text;
			return;
		}
		try
		{
			string text2 = PackStatusSegments(text, txtStatusLine, num);
			if (text2 != null)
			{
				txtStatusLine.Text = text2;
				return;
			}
			txtStatusLine.Text = text;
			double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
			FormattedText formattedText = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(txtStatusLine.FontFamily, txtStatusLine.FontStyle, txtStatusLine.FontWeight, txtStatusLine.FontStretch), txtStatusLine.FontSize, Brushes.White, pixelsPerDip)
			{
				TextAlignment = TextAlignment.Center
			};
			if (formattedText.WidthIncludingTrailingWhitespace <= num)
			{
				return;
			}
			formattedText.MaxTextWidth = num;
			double height = formattedText.Height;
			double num2 = num * 0.5;
			double num3 = num;
			for (int i = 0; i < 10; i++)
			{
				double num4 = (formattedText.MaxTextWidth = (num2 + num3) / 2.0);
				if (formattedText.Height <= height + 0.5)
				{
					num3 = num4;
				}
				else
				{
					num2 = num4;
				}
			}
			txtStatusLine.Width = Math.Min(num, Math.Ceiling(num3) + 2.0);
		}
		catch (Exception)
		{
			txtStatusLine.ClearValue(FrameworkElement.WidthProperty);
		}
	}

	private void SyncText()
	{
		if (TxtTitle == null)
		{
			return;
		}
		TxtTitle.Text = Tr(Title);
		TxtSubtitle.Text = Tr(Subtitle);
		TxtLiveInfo.Text = Tr(LiveText);
		_statusText = Tr(StatusLine);
		TxtStatusLine.Text = _statusText;
		BalanceStatusLine();
		TxtStage.Text = Tr(StageText);
		TxtRingCaption.Text = Tr(RingCaption);
		if (PnlLive != null)
		{
			PnlLive.Visibility = ((!ShowLive) ? Visibility.Collapsed : Visibility.Visible);
		}
		if (BtnAction != null)
		{
			string text = StripLeadingGlyph(Tr(ActionText));
			if (TxtActionLabel != null)
			{
				TxtActionLabel.Text = text;
			}
			BtnAction.ToolTip = (string.IsNullOrWhiteSpace(text) ? null : text);
			BtnAction.Tag = ActionIcon ?? ((Kind == HeroKind.Open) ? GeoShieldOff : GeoShield);
			BtnAction.IsEnabled = ActionEnabled;
			AutomationProperties.SetName(BtnAction, string.IsNullOrWhiteSpace(text) ? Tr("Hành động chính") : text);
		}
		if (BtnSecondary != null)
		{
			string text2 = StripLeadingGlyph(Tr(SecondaryActionText));
			if (TxtSecondaryLabel != null)
			{
				TxtSecondaryLabel.Text = text2;
			}
			BtnSecondary.Tag = SecondaryActionIcon ?? GeoLock;
			BtnSecondary.Visibility = ((!ShowSecondaryAction) ? Visibility.Collapsed : Visibility.Visible);
			BtnSecondary.IsEnabled = SecondaryActionEnabled;
			AutomationProperties.SetName(BtnSecondary, string.IsNullOrWhiteSpace(text2) ? Tr("Hành động phụ") : text2);
		}
		if (PnlAction != null)
		{
			PnlAction.Visibility = ((!ShowAction) ? Visibility.Collapsed : Visibility.Visible);
		}
		SyncRingIcon();
	}

	private void SyncBusy()
	{
		if (PnlPercent != null)
		{
			bool isBusy = IsBusy;
			bool flag = isBusy || ShowProgress;
			bool flag2 = isBusy || ShowRingPercent;
			HeroIcon.Visibility = (flag2 ? Visibility.Collapsed : Visibility.Visible);
			PnlPercent.Visibility = ((!flag2) ? Visibility.Collapsed : Visibility.Visible);
			PnlProgress.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
			if (isBusy && IsVisible && _loaded)
			{
				StartShine();
			}
			else if (!isBusy)
			{
				StopShine();
			}
		}
	}

	private void ApplyRing(double pct)
	{
		if (RingArc != null)
		{
			double strokeThickness = RingArc.StrokeThickness;
			double num = Math.PI * (RingArc.Width - strokeThickness) / strokeThickness;
			double value = Math.Max(0.0001, num * Math.Max(0.0, Math.Min(100.0, pct)) / 100.0);
			RingArc.StrokeDashArray = new DoubleCollection { value, 1000.0 };
			RingArc.Opacity = ((!(pct <= 0.5)) ? 1 : 0);
		}
	}

	private void OnPercentChanged(double v)
	{
		if (RingArc != null && BarScale != null)
		{
			ApplyRing(v);
			BarScale.ScaleX = Math.Max(0.0, Math.Min(1.0, v / 100.0));
			TxtPercent.Text = Math.Round(v).ToString("0") + "%";
			AutomationProperties.SetName(PnlPercent, "Tiến trình " + Math.Round(v).ToString("0") + " phần trăm");
		}
	}

	public void AnimatePercent(double target)
	{
		DoubleAnimation animation = new DoubleAnimation(target, TimeSpan.FromMilliseconds(520L))
		{
			EasingFunction = new CubicEase
			{
				EasingMode = EasingMode.EaseOut
			}
		};
		BeginAnimation(PercentProperty, animation);
	}

	private void StartLiveDot()
	{
		if (LiveDot != null && ShowLive)
		{
			DoubleAnimation doubleAnimation = new DoubleAnimation(1.0, 0.2, TimeSpan.FromMilliseconds(850L))
			{
				AutoReverse = true,
				RepeatBehavior = RepeatBehavior.Forever
			};
			Timeline.SetDesiredFrameRate(doubleAnimation, 10);
			LiveDot.BeginAnimation(UIElement.OpacityProperty, doubleAnimation);
		}
	}

	private void StopLiveDot()
	{
		LiveDot?.BeginAnimation(UIElement.OpacityProperty, null);
	}

	private void StartShine()
	{
		if (BarShineMove != null && PnlProgress != null && !_shineRunning)
		{
			_shineRunning = true;
			double num = Math.Max(320.0, PnlProgress.ActualWidth);
			DoubleAnimation doubleAnimation = new DoubleAnimation(-100.0, num + 20.0, TimeSpan.FromMilliseconds(1300L))
			{
				RepeatBehavior = RepeatBehavior.Forever
			};
			Timeline.SetDesiredFrameRate(doubleAnimation, 30);
			BarShineMove.BeginAnimation(TranslateTransform.XProperty, doubleAnimation);
		}
	}

	private void StopShine()
	{
		_shineRunning = false;
		BarShineMove?.BeginAnimation(TranslateTransform.XProperty, null);
	}

	public void SetLastAction(string text)
	{
		TxtLastAction.Text = text ?? "";
		TxtLastAction.ToolTip = text;
		TxtLastAction.Visibility = (string.IsNullOrWhiteSpace(text) ? Visibility.Collapsed : Visibility.Visible);
	}

	public void BeginBusy(string title, string stage)
	{
		BusyChanged?.Invoke(this, title, -1, null);
		if (!IsBusy)
		{
			_hasSnap = true;
			_snapTitle = Title;
			_snapActionText = ActionText;
			_snapStatus = StatusLine;
			_snapLive = LiveText;
			_snapRing = RingCaption;
			_snapActionIcon = ActionIcon;
			_snapActionEnabled = ActionEnabled;
			_snapShowSecondary = ShowSecondaryAction;
			_snapSecondaryEnabled = SecondaryActionEnabled;
			_snapKind = Kind;
		}
		_pctTarget = 0.0;
		BeginAnimation(PercentProperty, null);
		Percent = 0.0;
		Title = title;
		StageText = stage;
		RingCaption = "ĐANG CHẠY";
		StatusLine = "Đang xử lý…";
		ActionText = "ĐANG XỬ LÝ...";
		ActionIcon = GeoHourglass;
		ActionEnabled = false;
		ShowSecondaryAction = false;
		IsBusy = true;
		Kind = HeroKind.Busy;
		SyncText();
		SyncBusy();
		StartShine();
	}

	public void UpdateStage(int pct, string text)
	{
		if (!Dispatcher.CheckAccess())
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				UpdateStage(pct, text);
			}));
		}
		else if (IsBusy)
		{
			if ((double)pct > _pctTarget)
			{
				_pctTarget = pct;
				AnimatePercent(pct);
			}
			if (!string.IsNullOrEmpty(text))
			{
				StageText = text;
			}
			BusyChanged?.Invoke(this, text, (_pctTarget > 0.0) ? ((int)_pctTarget) : (-1), null);
		}
	}

	public async Task EndBusyAsync(bool success, string doneText)
	{
		BusyChanged?.Invoke(this, doneText, success ? 100 : (-1), success);
		_pctTarget = (success ? 100.0 : _pctTarget);
		if (success)
		{
			AnimatePercent(100.0);
		}
		StageText = (success ? ("✓ " + doneText) : "Chưa hoàn tất — xem nhật ký bên dưới");
		RingCaption = (success ? "HOÀN TẤT" : "CHƯA XONG");
		await Task.Delay(success ? 1100 : 600);
		StopShine();
		BeginAnimation(PercentProperty, null);
		Percent = 100.0;
		IsBusy = false;
		ShowProgress = false;
		if (_hasSnap)
		{
			_hasSnap = false;
			Title = _snapTitle;
			ActionText = _snapActionText;
			StatusLine = _snapStatus;
			LiveText = _snapLive;
			ActionIcon = _snapActionIcon;
			ActionEnabled = _snapActionEnabled;
			ShowSecondaryAction = _snapShowSecondary;
			SecondaryActionEnabled = _snapSecondaryEnabled;
			Kind = _snapKind;
			RingCaption = _snapRing;
			SyncText();
			ApplyKind();
		}
		SyncBusy();
	}

	public void ApplyState(HeroKind kind, string title, string subtitle, string actionText, Geometry actionIcon, string statusLine, bool showSecondary = false, bool actionEnabled = true)
	{
		Kind = kind;
		Title = title;
		Subtitle = subtitle;
		ActionText = actionText;
		ActionIcon = actionIcon;
		StatusLine = statusLine;
		ShowSecondaryAction = showSecondary;
		ActionEnabled = actionEnabled;
		SecondaryActionEnabled = showSecondary & actionEnabled;
		Percent = 100.0;
		IsBusy = false;
		SyncText();
		SyncBusy();
		ApplyKind();
	}

	private void BtnAction_Click(object sender, RoutedEventArgs e)
	{
		ActionClick?.Invoke(this, e);
	}

	private void BtnSecondary_Click(object sender, RoutedEventArgs e)
	{
		SecondaryActionClick?.Invoke(this, e);
	}
}
