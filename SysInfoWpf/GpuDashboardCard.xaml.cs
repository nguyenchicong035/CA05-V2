using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using SysInfoWpf.Controls;
using SysInfoWpf.Models;
using SysInfoWpf.Services;
using SysInfoWpf.Views;

namespace SysInfoWpf;

public partial class GpuDashboardCard : UserControl, IComponentConnector
{
	private readonly HnqaTip _tip = new HnqaTip();

	private readonly DispatcherTimer _liveTimer = new DispatcherTimer(DispatcherPriority.Background)
	{
		Interval = TimeSpan.FromMilliseconds(1000L)
	};

	private FrameworkElement _tipOwner;

	private Window _hostWindow;

	public GpuDashboardCard()
	{
		InitializeComponent();
		DetailRoot.DataContext = _tip;
		DetailRoot.CommandBindings.Add(new CommandBinding(ApplicationCommands.Close, delegate
		{
			CloseDetail();
		}));
		DetailRoot.CommandBindings.Add(new CommandBinding(NavigationCommands.Search, LookupOnline_Executed, LookupOnline_CanExecute));
		DetailRoot.PreviewKeyDown += (object s, KeyEventArgs e) =>
		{
			if (e.Key == Key.Escape)
			{
				CloseDetail();
				e.Handled = true;
			}
		};
		PreviewMouseMove += Card_PreviewMouseMove;
		PreviewMouseLeftButtonUp += Card_PreviewMouseLeftButtonUp;
		AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(HelpDot_Click));
		DetailRoot.CommandBindings.Add(new CommandBinding(NavigationCommands.Refresh, delegate
		{
			AppTelemetryService.SyncHardwareDataNow();
			CloseDetail();
		}));
		PreviewMouseWheel += (object s, MouseWheelEventArgs e) =>
		{
			if (!IsInsideDetail(e.OriginalSource as DependencyObject))
			{
				CloseDetail();
			}
		};
		DetailPopup.Closed += DetailPopup_Closed;
		_liveTimer.Tick += delegate
		{
			if (DetailPopup.IsOpen && _tipOwner != null)
			{
				RefreshTip();
			}
		};
		Loaded += delegate
		{
			GpuHelpText.Instance.PropertyChanged += OnHelpTextChanged;
			_hostWindow = Window.GetWindow(this);
			if (_hostWindow != null)
			{
				_hostWindow.Deactivated += OnHostChanged;
				_hostWindow.LocationChanged += OnHostChanged;
				_hostWindow.SizeChanged += OnHostSizeChanged;
			}
		};
		Unloaded += delegate
		{
			GpuHelpText.Instance.PropertyChanged -= OnHelpTextChanged;
			if (_hostWindow != null)
			{
				_hostWindow.Deactivated -= OnHostChanged;
				_hostWindow.LocationChanged -= OnHostChanged;
				_hostWindow.SizeChanged -= OnHostSizeChanged;
				_hostWindow = null;
			}
			CloseDetail();
		};
		IsVisibleChanged += delegate
		{
			if (!IsVisible)
			{
				CloseDetail();
			}
		};
	}

	private void DetailScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
	{
		if (sender is ScrollViewer scrollViewer)
		{
			scrollViewer.ScrollToVerticalOffset(scrollViewer.VerticalOffset - (double)e.Delta / 2.0);
			e.Handled = true;
		}
	}

	private void LookupOnline_CanExecute(object sender, CanExecuteRoutedEventArgs e)
	{
		string url = e.Parameter as string;
		e.CanExecute = InfoRow.IsSafeWebUrl(url);
		e.Handled = true;
	}

	private void LookupOnline_Executed(object sender, ExecutedRoutedEventArgs e)
	{
		e.Handled = true;
		string url = e.Parameter as string;
		CloseDetail();
		if (InfoRow.IsSafeWebUrl(url))
		{
			Task.Run(() => InfoRow.OpenExternal(url));
		}
	}

	private void BtnGpuAi_Click(object sender, RoutedEventArgs e)
	{
		e.Handled = true;
		CloseDetail();
		GpuInfo gpuInfo = ((DataContext is GpuTabViewModel gpuTabViewModel) ? gpuTabViewModel.Gpu : null);
		GpuAiBenchWindow.ShowFor(Window.GetWindow(this) ?? Application.Current?.MainWindow, gpuInfo?.Name);
	}

	private void BtnGoogle_Click(object sender, RoutedEventArgs e)
	{
		e.Handled = true;
		CloseDetail();
		string url = SpecSearch.Gpu(((DataContext is GpuTabViewModel gpuTabViewModel) ? gpuTabViewModel.Gpu : null)?.Name);
		if (!string.IsNullOrEmpty(url))
		{
			Task.Run(() => InfoRow.OpenExternal(url));
		}
	}

	private void HelpDot_Click(object sender, RoutedEventArgs e)
	{
		if (e.OriginalSource is HelpDot helpDot)
		{
			e.Handled = true;
			FrameworkElement frameworkElement = FindTipOwner(helpDot);
			if (frameworkElement != null && !HnqaDetailHost.IsSuppressed(frameworkElement))
			{
				ShowDetail(frameworkElement);
				DetailPopup.Placement = PlacementMode.Bottom;
				DetailPopup.PlacementTarget = helpDot;
			}
		}
	}

	private void OnHostChanged(object sender, EventArgs e)
	{
		CloseDetail();
	}

	private void OnHostSizeChanged(object sender, SizeChangedEventArgs e)
	{
		CloseDetail();
	}

	private void OnHelpTextChanged(object sender, PropertyChangedEventArgs e)
	{
		if (DetailPopup.IsOpen && _tipOwner != null)
		{
			RefreshTip();
		}
	}

	private void Card_PreviewMouseMove(object sender, MouseEventArgs e)
	{
		bool flag = e.OriginalSource is DependencyObject d && !IsInsideDetail(d) && !IsInsideButton(d) && FindTipOwner(d) != null;
		Cursor = (flag ? Cursors.Hand : null);
	}

	private void Card_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
	{
		if (e.OriginalSource is DependencyObject d && !IsInsideDetail(d) && !IsInsideButton(d))
		{
			FrameworkElement frameworkElement = FindTipOwner(d);
			if (frameworkElement != null && HasVisibleDot(frameworkElement) && !HnqaDetailHost.IsSuppressed(frameworkElement))
			{
				ShowDetail(frameworkElement);
			}
		}
	}

	private static bool HasVisibleDot(FrameworkElement owner)
	{
		string key = GpuHelp.GetKey(owner);
		if (string.IsNullOrEmpty(key))
		{
			return false;
		}
		if (key == "temp" || key == "type" || HelpCatalog.GpuDashboardDotKeys.Contains(key))
		{
			return true;
		}
		if ((owner as ContentControl)?.Content is string text)
		{
			if (text.IndexOf("Phỏng đoán", StringComparison.OrdinalIgnoreCase) < 0 && text.IndexOf("Guess", StringComparison.OrdinalIgnoreCase) < 0)
			{
				return text.IndexOf("Estimate", StringComparison.OrdinalIgnoreCase) >= 0;
			}
			return true;
		}
		return false;
	}

	private bool IsInsideDetail(DependencyObject d)
	{
		if (d is Visual descendant)
		{
			return DetailRoot.IsAncestorOf(descendant);
		}
		return false;
	}

	private static bool IsInsideButton(DependencyObject d)
	{
		while (d != null)
		{
			if (d is ButtonBase)
			{
				return true;
			}
			d = ((!(d is Visual) && !(d is Visual3D)) ? LogicalTreeHelper.GetParent(d) : VisualTreeHelper.GetParent(d));
		}
		return false;
	}

	private FrameworkElement FindTipOwner(DependencyObject d)
	{
		while (d != null && d != this)
		{
			if (d is FrameworkElement frameworkElement && !string.IsNullOrEmpty(GpuHelp.GetKey(frameworkElement)))
			{
				return frameworkElement;
			}
			d = ((!(d is Visual) && !(d is Visual3D)) ? LogicalTreeHelper.GetParent(d) : VisualTreeHelper.GetParent(d));
		}
		return null;
	}

	private void ShowDetail(FrameworkElement owner)
	{
		_tipOwner = owner;
		RefreshTip();
		DetailPopup.Placement = PlacementMode.MousePoint;
		DetailPopup.PlacementTarget = owner;
		_tip.FitToScreen(owner);
		HnqaDetailHost.Open(DetailPopup, owner);
		_liveTimer.Start();
	}

	private void CloseDetail()
	{
		_liveTimer.Stop();
		HnqaDetailHost.Close(DetailPopup);
	}

	private void DetailPopup_Closed(object sender, EventArgs e)
	{
		_liveTimer.Stop();
		_tipOwner = null;
	}

	private void RefreshTip()
	{
		FrameworkElement tipOwner = _tipOwner;
		if (tipOwner != null)
		{
			string key = GpuHelp.GetKey(tipOwner);
			string text;
			string text2;
			string tag;
			string text3;
			try
			{
				text = GpuMeaning.Build(key, tipOwner);
				text2 = GpuHelpConverter.CurrentValue(tipOwner);
				GpuHelpConverter.SourceInfo(key, tipOwner, out tag, out text3);
			}
			catch (Exception)
			{
				text = (text2 = (tag = (text3 = string.Empty)));
			}
			string text4 = GpuHelpConverter.TextKey(key, tipOwner);
			_tip.SetIcon(HnqaIcons.For(key));
			GpuInfo gpuInfo = GpuHelpConverter.GpuOf(tipOwner);
			string text5 = ((gpuInfo != null && !string.IsNullOrWhiteSpace(gpuInfo.Name)) ? gpuInfo.Name : null);
			_tip.SetLookup((text5 != null) ? SpecSearch.Gpu(text5) : null, GpuHelpText.T("btn.lookup"));
			string text6;
			if (key == "vramcap")
			{
				text6 = "gpu.vram";
			}
			else
			{
				text6 = ((key == "type") ? "gpu.kind" : null);
			}
			HelpVerdict helpVerdict = ((text6 != null) ? HelpCatalog.Judge(text6, text2) : null);
			string meaning = ((helpVerdict != null && !string.IsNullOrEmpty(text)) ? string.Empty : text);
			if (helpVerdict != null && !string.IsNullOrEmpty(text))
			{
				helpVerdict = new HelpVerdict(helpVerdict.Level, helpVerdict.Label.Vi, helpVerdict.Label.En, text, text);
			}
			_tip.Set(GpuHelpText.T(text4 + ".title"), GpuHelpText.T(text4 + ".abbr"), GpuHelpText.T("sec.tier1"), GpuHelpText.T(text4 + ".tech"), GpuHelpText.T("sec.value"), text2, GpuHelpText.T("sec.meaning"), meaning, string.Empty, string.Empty, GpuHelpText.T("sec.source"), tag, text3);
			_tip.SetVerdict(HelpCatalog.Ui("value", GpuHelpText.En), helpVerdict, GpuHelpText.En);
			HelpEvaluator.Enrich(_tip, text6 ?? key, GpuHelpText.T(text4 + ".title"), text2, GpuHelpText.En);
			if (!string.IsNullOrEmpty(text2) && text2.IndexOf("Phỏng đoán", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				GuessDetail guess = GuessNotice.Build(GuessContext.Gpu, GpuHelpText.T(text4 + ".title"), text2, null, (text5 != null) ? SpecSearch.Gpu(text5) : null, text5);
				_tip.SetGuess(guess, HelpCatalog.Ui("guess", GpuHelpText.En));
			}
			else if (_tip.Guess != null)
			{
				_tip.SetGuess(null, string.Empty);
			}
		}
	}

}
