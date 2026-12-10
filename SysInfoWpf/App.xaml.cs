using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Ai;
using SysInfoWpf.Services.AutoUpdate;
using SysInfoWpf.Services.Licensing;
using SysInfoWpf.Services.LunarClock;
using SysInfoWpf.Services.Partition;
using SysInfoWpf.Services.Prefs;
using SysInfoWpf.Services.Profiles;
using SysInfoWpf.Services.SettingsFile;
using SysInfoWpf.Services.Uninstall;
using SysInfoWpf.Views;

namespace SysInfoWpf;

public partial class App : Application
{
	private static MainWindow _mainWindow;

	private const string InstanceMutexName = "Local\\CA05.HNQA.LapCheck.Instance";

	private const string ActivateEventName = "Local\\CA05.HNQA.LapCheck.Activate";

	private static Mutex _instanceMutex;

	private static EventWaitHandle _activateEvent;

	public const string TrayOnlyArg = "--tray-only";

	public const string OpenBatterySaverArg = "--open-battery-saver";

	public const string OpenTraySettingsArg = "--open-tray-settings";

	private static bool _trayOnly;

	private static bool _relaunchTrayOnly;

	private DispatcherTimer _trayTrimTimer;

	private int _uiErrBurst;

	private DateTime _uiErrWindowStart = DateTime.MinValue;

	private DateTime _lastUiErrDlg = DateTime.MinValue;

	public static SensorService Sensors { get; } = new SensorService();

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	[DllImport("kernel32.dll")]
	private static extern bool AllocConsole();

	public App()
	{
		StartupCrashReporter.Install();
		try
		{
			string[] array = Environment.GetCommandLineArgs().Skip(1).ToArray();
			if (!HeadlessReport.IsRequested(array) && !array.Contains("--tray-only", StringComparer.OrdinalIgnoreCase) && !array.Contains("--guard-update", StringComparer.OrdinalIgnoreCase) && !array.Contains("--partition-selftest", StringComparer.OrdinalIgnoreCase) && !array.Contains("--partition-suite", StringComparer.OrdinalIgnoreCase) && !array.Contains("--auto-update", StringComparer.OrdinalIgnoreCase) && !array.Contains("--evkey-uninstall", StringComparer.OrdinalIgnoreCase) && !array.Contains("--lunar-clock", StringComparer.OrdinalIgnoreCase) && !array.Contains("--lunar-sample", StringComparer.OrdinalIgnoreCase) && !array.Contains("--lunar-tools", StringComparer.OrdinalIgnoreCase) && ElevationService.IsElevated)
			{
				new SplashScreen(LanguageManager.IsEnglish ? "Assets/Splash.en.png" : "Assets/Splash.png").Show(autoClose: true);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("App.Splash", ex);
		}
	}

	private bool AcquireSingleInstance(string[] args)
	{
		try
		{
			_instanceMutex = new Mutex(initiallyOwned: false, "Local\\CA05.HNQA.LapCheck.Instance");
			bool flag = args != null && (args.Contains("--post-update", StringComparer.OrdinalIgnoreCase) || args.Contains("--tray-only", StringComparer.OrdinalIgnoreCase) || args.Contains("--lang-restart", StringComparer.OrdinalIgnoreCase));
			bool flag2;
			try
			{
				flag2 = _instanceMutex.WaitOne(TimeSpan.FromSeconds(flag ? 20 : 2));
			}
			catch (AbandonedMutexException)
			{
				flag2 = true;
			}
			if (!flag2)
			{
				if (ProfileLaunch.TryHandle(args, out var profilePath, out var _) && !ProfileHandoff.TrySend(profilePath))
				{
					Diag.Log("App", "Warn", "Không giao được --profile cho bản CA05 đang chạy");
				}
				try
				{
					using EventWaitHandle eventWaitHandle = EventWaitHandle.OpenExisting("Local\\CA05.HNQA.LapCheck.Activate");
					eventWaitHandle.Set();
				}
				catch (Exception ex2)
				{
					Diag.Silent("App.SingleInstance.Signal", ex2);
				}
				List<Process> list = WaitOtherInstanceWindow(TimeSpan.FromSeconds(6L), out var alive);
				if (alive)
				{
					return false;
				}
				Diag.Log("App", "Warn", "Bản CA05 đang chạy không có cửa sổ phản hồi (PID " + string.Join(", ", list.Select((Process p) => p.Id)) + ")");
				if (list.Count > 0)
				{
					if (AppDialog.Show(L("CA05 đang chạy ngầm nhưng không phản hồi (có thể bị treo ở lần mở trước).\n\nĐóng bản đó và mở lại CA05?", "CA05 is running in the background but not responding (it may have hung on the last launch).\n\nClose it and reopen CA05?"), AppTelemetryService.DefaultAppName, MessageBoxButton.YesNo, MessageBoxImage.Exclamation) != MessageBoxResult.Yes)
					{
						return false;
					}
					foreach (Process item in list)
					{
						try
						{
							item.Kill(entireProcessTree: true);
							item.WaitForExit(5000);
						}
						catch (Exception ex3)
						{
							Diag.Silent("App.SingleInstance.Kill", ex3);
						}
					}
				}
				try
				{
					flag2 = _instanceMutex.WaitOne(TimeSpan.FromSeconds(5L));
				}
				catch (AbandonedMutexException)
				{
					flag2 = true;
				}
				if (!flag2)
				{
					AppDialog.Show(L("Không đóng được bản CA05 đang chạy. Hãy đăng xuất hoặc khởi động lại máy rồi mở lại.", "Could not close the running CA05. Sign out or restart the PC, then open it again."), AppTelemetryService.DefaultAppName, MessageBoxButton.OK, MessageBoxImage.Hand);
					return false;
				}
			}
			_activateEvent = new EventWaitHandle(initialState: false, EventResetMode.AutoReset, "Local\\CA05.HNQA.LapCheck.Activate");
			Thread thread = new Thread(() =>
			{
				while (true)
				{
					try
					{
						_activateEvent.WaitOne();
					}
					catch
					{
						break;
					}
					Dispatcher.BeginInvoke((Action)(() =>
					{
						if (_trayOnly)
						{
							OpenFullAppFromTray();
						}
						else
						{
							MainWindow mainWindow = _mainWindow;
							if (mainWindow != null)
							{
								try
								{
									if (!mainWindow.IsVisible)
									{
										mainWindow.Show();
									}
									if (mainWindow.WindowState == WindowState.Minimized)
									{
										mainWindow.WindowState = WindowState.Normal;
									}
									mainWindow.Activate();
									mainWindow.Topmost = true;
									mainWindow.Topmost = false;
								}
								catch (Exception ex6)
								{
									Diag.Silent("App.SingleInstance.Activate", ex6);
								}
							}
						}
					}));
				}
			});
			thread.IsBackground = true;
			thread.Name = "CA05.SingleInstance";
			thread.Start();
			ProfileHandoff.Listen((string path) =>
			{
				Dispatcher.BeginInvoke((Action)(() =>
				{
					if (_trayOnly)
					{
						OpenFullAppFromTray("--profile \"" + path + "\"");
					}
					else
					{
						MainWindow mainWindow = _mainWindow;
						if (mainWindow != null)
						{
							try
							{
								if (!mainWindow.IsVisible)
								{
									mainWindow.Show();
								}
							}
							catch (Exception ex6)
							{
								Diag.Silent("App.ProfileHandoff.Show", ex6);
								return;
							}
							ProfileLaunch.Open(mainWindow, path, unattended: false);
						}
					}
				}));
			}, CancellationToken.None);
			return true;
		}
		catch (Exception ex5)
		{
			Diag.Silent("App.SingleInstance", ex5);
			return true;
		}
	}

	[DllImport("kernel32.dll")]
	private static extern bool SetProcessWorkingSetSize(nint process, nint min, nint max);

	public static void RequestTrayOnlyAfterExit()
	{
		_relaunchTrayOnly = true;
	}

	private static void StartSelf(string arg)
	{
		string processPath = Environment.ProcessPath;
		if (!string.IsNullOrEmpty(processPath))
		{
			Process.Start(new ProcessStartInfo(processPath, arg)
			{
				UseShellExecute = true,
				WorkingDirectory = AppContext.BaseDirectory
			});
		}
	}

	public static void OpenFullAppFromTray(string thenOpen = null)
	{
		try
		{
			StartSelf((thenOpen == null) ? "--lang-restart" : ("--lang-restart " + thenOpen));
			Application.Current.Shutdown();
		}
		catch (Exception ex)
		{
			Diag.Log("App", "Warn", "Không mở lại được CA05 từ khay: " + ex.Message, ex);
		}
	}

	private static bool VersionLockedNow()
	{
		try
		{
			return VersionPolicyStore.Evaluate().Kind == VpLockKind.Version;
		}
		catch (Exception ex)
		{
			Diag.Silent("App.VersionLockedNow", ex);
			return false;
		}
	}

	private static bool FeatureAllowedCli(string featureId)
	{
		try
		{
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("App.FeatureAllowedCli", ex);
			return false;
		}
	}

	private void StartTrayOnly()
	{
		ShutdownMode = ShutdownMode.OnExplicitShutdown;
		_trayOnly = true;
		try
		{
			if (VersionLockedNow())
			{
				Shutdown();
				return;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("App.TrayOnly.Version", ex);
		}
		SystemTrayService.StartTrayOnly(Dispatcher);
		_trayTrimTimer = new DispatcherTimer(DispatcherPriority.Background)
		{
			Interval = TimeSpan.FromSeconds(10L)
		};
		_trayTrimTimer.Tick += (object? s, EventArgs a) =>
		{
			Trim();
			_trayTrimTimer.Interval = TimeSpan.FromMinutes(2L);
		};
		_trayTrimTimer.Start();
		static void Trim()
		{
			try
			{
				GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
				SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, -1, -1);
			}
			catch (Exception ex2)
			{
				Diag.Silent("App.TrayOnly.Trim", ex2);
			}
		}
	}

	private static List<Process> WaitOtherInstanceWindow(TimeSpan max, out bool alive)
	{
		alive = false;
		int me = Environment.ProcessId;
		string[] source = new string[3]
		{
			Process.GetCurrentProcess().ProcessName,
			"CA05",
			"HNQA_LapTest"
		}.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
		List<Process> list = new List<Process>();
		Stopwatch stopwatch = Stopwatch.StartNew();
		while (true)
		{
			list = (from p in source.SelectMany((string n) =>
				{
					try
					{
						return Process.GetProcessesByName(n);
					}
					catch
					{
						return Array.Empty<Process>();
					}
				})
				where p.Id != me
				group p by p.Id into g
				select g.First()).ToList();
			foreach (Process item in list)
			{
				try
				{
					item.Refresh();
					if (item.MainWindowHandle != IntPtr.Zero && item.Responding)
					{
						alive = true;
						return list;
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("App.SingleInstance.Probe", ex);
				}
			}
			bool flag = list.Any((Process p) =>
			{
				try
				{
					return DateTime.Now - p.StartTime < TimeSpan.FromSeconds(20L);
				}
				catch
				{
					return false;
				}
			});
			if (stopwatch.Elapsed >= max && (!flag || !(stopwatch.Elapsed < TimeSpan.FromSeconds(20L))))
			{
				break;
			}
			Thread.Sleep(300);
		}
		return list;
	}

	protected override void OnExit(ExitEventArgs e)
	{
		try
		{
			_mainWindow?.ShutdownGpuModule();
		}
		catch (Exception ex)
		{
			Diag.Log("App", "Warn", "Đóng module GPU (PDH / NVML) lỗi: " + ex.Message, ex);
		}
		try
		{
			SystemMetricService.Shutdown();
		}
		catch (Exception ex2)
		{
			Diag.Log("App", "Warn", "Dừng SystemMetricService lỗi: " + ex2.Message, ex2);
		}
		try
		{
			AppTelemetryService.Shutdown();
		}
		catch (Exception ex3)
		{
			Diag.Log("App", "Warn", "Dừng AppTelemetryService lỗi: " + ex3.Message, ex3);
		}
		try
		{
			DeviceWatcherService.Stop();
		}
		catch (Exception ex4)
		{
			Diag.Log("App", "Warn", "Dừng DeviceWatcherService lỗi: " + ex4.Message, ex4);
		}
		try
		{
			PrefsSyncService.Shutdown();
		}
		catch (Exception ex5)
		{
			Diag.Log("App", "Warn", "Dừng đồng bộ tuỳ chọn lỗi: " + ex5.Message, ex5);
		}
		try
		{
			SystemTrayService.Instance?.Dispose();
		}
		catch (Exception ex6)
		{
			Diag.Log("App", "Warn", "Đóng System Tray lỗi: " + ex6.Message, ex6);
		}
		try
		{
			Sensors.Dispose();
		}
		catch (Exception ex7)
		{
			Diag.Log("App", "Warn", "Đóng SensorService lỗi: " + ex7.Message, ex7);
		}
		if (_relaunchTrayOnly)
		{
			try
			{
				StartSelf("--tray-only");
			}
			catch (Exception ex8)
			{
				Diag.Log("App", "Warn", "Không mở được tiến trình khay: " + ex8.Message, ex8);
			}
		}
		base.OnExit(e);
		int code = e.ApplicationExitCode;
		Thread thread = new Thread(() =>
		{
			Thread.Sleep(5000);
			Environment.Exit(code);
		});
		thread.IsBackground = true;
		thread.Name = "CA05.ExitGuard";
		thread.Start();
	}

	private void ApplyDefaultFont()
	{
		try
		{
			FontFamily fontFamily = TryFindResource("UiFont") as FontFamily;
			TextOptions.TextFormattingModeProperty.OverrideMetadata(typeof(DependencyObject), new FrameworkPropertyMetadata(TextFormattingMode.Ideal, FrameworkPropertyMetadataOptions.Inherits));
			TextOptions.TextRenderingModeProperty.OverrideMetadata(typeof(DependencyObject), new FrameworkPropertyMetadata(TextRenderingMode.ClearType, FrameworkPropertyMetadataOptions.Inherits));
			if (fontFamily != null)
			{
				TextElement.FontFamilyProperty.OverrideMetadata(typeof(TextElement), new FrameworkPropertyMetadata(fontFamily, FrameworkPropertyMetadataOptions.Inherits));
				TextBlock.FontFamilyProperty.OverrideMetadata(typeof(TextBlock), new FrameworkPropertyMetadata(fontFamily));
				Control.FontFamilyProperty.OverrideMetadata(typeof(Control), new FrameworkPropertyMetadata(fontFamily));
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("App.Catch", ex);
		}
	}

	protected override void OnStartup(StartupEventArgs e)
	{
		SecurityShield.Initialize();
		AppWindowTitle.Install();
		if (e.Args == null || !e.Args.Contains("--lunar-clock", StringComparer.OrdinalIgnoreCase))
		{
			Task.Run(() =>
			{
				IntegrityGuard.Prime();
			});
		}
		try
		{
			List<string> list = new List<string> { AppContext.BaseDirectory };
			if (AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") is string text)
			{
				list.AddRange(text.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
			}
			string[] array = new string[2] { "vcruntime140_cor3.dll", "msvcp140_cor3.dll" };
			foreach (string path in array)
			{
				foreach (string item in list)
				{
					string text2 = Path.Combine(item, path);
					if (File.Exists(text2))
					{
						nint handle;
						if (!string.Equals(Path.GetFullPath(item).TrimEnd('\\'), Path.GetFullPath(AppContext.BaseDirectory).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) && !UpdateSignature.IsMicrosoftSigned(text2))
						{
							Diag.Log("App", "Warn", "Bỏ qua " + text2 + ": không có chữ ký Microsoft hợp lệ.");
						}
						else if (NativeLibrary.TryLoad(text2, out handle))
						{
							break;
						}
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("App.PreloadCrt", ex);
		}
		NativeLibrary.SetDllImportResolver(typeof(App).Assembly, (string name, Assembly asm, DllImportSearchPath? searchPath) =>
		{
			if (string.Equals(name, "d3dcompiler_47.dll", StringComparison.OrdinalIgnoreCase))
			{
				string text3 = Path.Combine(AppContext.BaseDirectory, "D3DCompiler_47_cor3.dll");
				if (File.Exists(text3) && NativeLibrary.TryLoad(text3, out var handle2))
				{
					return handle2;
				}
				if (NativeLibrary.TryLoad("D3DCompiler_47_cor3.dll", asm, searchPath, out var handle3))
				{
					return handle3;
				}
			}
			return IntPtr.Zero;
		});
		if (e.Args == null || !e.Args.Contains("--lunar-clock", StringComparer.OrdinalIgnoreCase))
		{
			AppPathsMigration.Run();
		}
		if (!IsBackgroundLaunch(e.Args))
		{
			SettingsFileApp.RunEarly(e.Args);
		}
		LanguageManager.ApplyCulture();
		LicensingHost.LogSink = (string a, string l, string m, Exception x) =>
		{
			Diag.Log(a, l, m, x);
		};
		LicensingHost.SilentSink = (string w, Exception x) =>
		{
			Diag.Silent(w, x);
		};
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		LanguageManager.LogMissing = true;
		ToolsI18n.EnsureGlobalHooks();
		AppDomain.CurrentDomain.UnhandledException += (object s, UnhandledExceptionEventArgs e2) =>
		{
			if (e2.ExceptionObject is Exception ex14)
			{
				CrashReporter.Capture(ex14, "AppDomain", e2.IsTerminating);
			}
		};
		TaskScheduler.UnobservedTaskException += (object? s, UnobservedTaskExceptionEventArgs e2) =>
		{
			CrashReporter.Capture(e2.Exception, "Task", fatal: false);
			e2.SetObserved();
		};
		DispatcherUnhandledException += (object s, DispatcherUnhandledExceptionEventArgs e2) =>
		{
			CrashReporter.Capture(e2.Exception, "UI", fatal: false);
			string text3 = "";
			try
			{
				IEnumerable<string> values = (from l in (e2.Exception.StackTrace ?? "").Split(new char[2] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
					select l.Trim() into l
					where l.Length > 0
					select l).Take(3);
				text3 = string.Join(" ← ", values);
			}
			catch
			{
			}
			Diag.Log("App", "Error", "Lỗi giao diện: " + Diag.Reason(e2.Exception) + ((text3.Length > 0) ? (" @ " + text3) : ""), e2.Exception);
			DateTime utcNow = DateTime.UtcNow;
			if ((utcNow - _uiErrWindowStart).TotalSeconds > 5.0)
			{
				_uiErrWindowStart = utcNow;
				_uiErrBurst = 0;
			}
			_uiErrBurst++;
			if (_uiErrBurst >= 12)
			{
				Diag.Log("App", "Error", "Lỗi giao diện lặp liên tục → thoát an toàn để tránh treo (zombie).");
				try
				{
					CrashReporter.Capture(e2.Exception, "UI-Flood", fatal: true);
				}
				catch (Exception ex14)
				{
					Diag.Silent("App.UiFlood", ex14);
				}
				Environment.Exit(2);
			}
			else
			{
				if ((utcNow - _lastUiErrDlg).TotalSeconds >= 3.0)
				{
					_lastUiErrDlg = utcNow;
					AppDialog.Show(L("Có lỗi nhỏ, CA05 đã ghi lại. Bạn có thể tiếp tục dùng.", "Something went wrong. CA05 logged it. You can keep working."), L("CA05 - Lỗi", "CA05 - Error"), MessageBoxButton.OK, MessageBoxImage.Hand);
				}
				e2.Handled = true;
			}
		};
		if (e.Args != null && e.Args.Contains("--evkey-uninstall", StringComparer.OrdinalIgnoreCase))
		{
			ShutdownMode = ShutdownMode.OnExplicitShutdown;
			Environment.Exit((!EvKeySetup.Uninstall(EvKeySetup.RealEnv())) ? 1 : 0);
			return;
		}
		if (e.Args != null && e.Args.Contains("--ensure-winget", StringComparer.OrdinalIgnoreCase))
		{
			ShutdownMode = ShutdownMode.OnExplicitShutdown;
			bool flag = false;
			try
			{
				flag = Task.Run((Func<bool>)AppCenterService.EnsureWinget).GetAwaiter().GetResult();
			}
			catch (Exception ex2)
			{
				Diag.Silent("App.EnsureWinget", ex2);
			}
			Environment.Exit((!flag) ? 1 : 0);
			return;
		}
		if (e.Args != null && e.Args.Contains("--guard-update", StringComparer.OrdinalIgnoreCase))
		{
			ShutdownMode = ShutdownMode.OnExplicitShutdown;
			if (VersionLockedNow() || !FeatureAllowedCli("tools.page.update"))
			{
				Environment.Exit(3);
				return;
			}
			int num2 = 0;
			try
			{
				num2 = Task.Run(() => WindowsUpdateControlService.GuardReapplyAsync()).GetAwaiter().GetResult();
			}
			catch (Exception ex3)
			{
				Diag.Silent("App.Guard", ex3);
				num2 = 1;
			}
			Environment.Exit(num2);
			return;
		}
		if (e.Args != null && e.Args.Contains("--fix-printers", StringComparer.OrdinalIgnoreCase))
		{
			ShutdownMode = ShutdownMode.OnExplicitShutdown;
			if (VersionLockedNow() || !FeatureAllowedCli("tools.page.printer"))
			{
				Environment.Exit(3);
				return;
			}
			try
			{
				Thread.Sleep(5000);
				Task.Run(() => PrinterFixService.RediscoverPrintersAsync()).GetAwaiter().GetResult();
			}
			catch (Exception ex4)
			{
				Diag.Silent("App.FixPrinters", ex4);
			}
			Environment.Exit(0);
			return;
		}
		if (e.Args != null && e.Args.Contains("--auto-update", StringComparer.OrdinalIgnoreCase))
		{
			ShutdownMode = ShutdownMode.OnExplicitShutdown;
			int exitCode;
			try
			{
				exitCode = ((VersionPolicyStore.Evaluate().Kind == VpLockKind.Version) ? 3 : Task.Run(() => AutoUpdateRunner.RunAsync(e.Args)).GetAwaiter().GetResult());
			}
			catch (Exception ex5)
			{
				Diag.Silent("App.AutoUpdate", ex5);
				exitCode = 1;
			}
			Environment.Exit(exitCode);
			return;
		}
		bool flag2 = HeadlessReport.IsRequested(e.Args);
		if (e.Args != null && ((e.Args.Contains("--partition-selftest", StringComparer.OrdinalIgnoreCase) || e.Args.Contains("--partition-suite", StringComparer.OrdinalIgnoreCase)) | flag2))
		{
			VpVerdict vpVerdict = VpVerdict.Open;
			try
			{
				vpVerdict = VersionPolicyStore.Evaluate();
			}
			catch (Exception ex6)
			{
				Diag.Silent("App.VersionLock.Cli", ex6);
			}
			if (vpVerdict.Locked && (!flag2 || vpVerdict.Kind == VpLockKind.Version))
			{
				ShutdownMode = ShutdownMode.OnExplicitShutdown;
				try
				{
					Console.Error.WriteLine("VERSION_LOCKED: " + vpVerdict.Title + " - " + vpVerdict.Reason);
				}
				catch (Exception ex7)
				{
					Diag.Silent("App.Catch", ex7);
				}
				Shutdown(3);
				return;
			}
		}
		if (e.Args != null && e.Args.Contains("--partition-selftest", StringComparer.OrdinalIgnoreCase))
		{
			ShutdownMode = ShutdownMode.OnExplicitShutdown;
			AllocConsole();
			try
			{
				Console.OutputEncoding = Encoding.UTF8;
			}
			catch (Exception ex8)
			{
				Diag.Silent("App.Catch", ex8);
			}
			Console.WriteLine(L("CA05 - Mở Rộng · Kiểm thử chia ổ trên ổ ảo VHDX (không đụng ổ thật)", "CA05 - Extended · Partition test on VHDX virtual disks (real disks untouched)"));
			int result = Task.Run(() => PartitionSelfTest.RunAsync((string line) =>
			{
				Console.WriteLine(line);
			})).GetAwaiter().GetResult();
			Console.WriteLine((result == 0) ? "==> ĐẠT" : "==> KHÔNG ĐẠT");
			Console.WriteLine(L("Nhấn Enter để đóng...", "Press Enter to close..."));
			try
			{
				Console.ReadLine();
			}
			catch (Exception ex9)
			{
				Diag.Silent("App.Catch", ex9);
			}
			Environment.Exit(result);
			return;
		}
		if (e.Args != null && e.Args.Contains("--partition-suite", StringComparer.OrdinalIgnoreCase))
		{
			ShutdownMode = ShutdownMode.OnExplicitShutdown;
			AllocConsole();
			try
			{
				Console.OutputEncoding = Encoding.UTF8;
			}
			catch (Exception ex10)
			{
				Diag.Silent("App.Catch", ex10);
			}
			Console.WriteLine(L("CA05 - Mở Rộng · Tự kiểm tra chia ổ đầy đủ trên 2 ổ ảo (không đụng ổ thật)", "CA05 - Extended · Full partition self-test on 2 virtual disks (real disks untouched)"));
			PartitionSuite.Report result2 = Task.Run(() => PartitionSuite.Run((string line) =>
			{
				Console.WriteLine(line);
			})).GetAwaiter().GetResult();
			Console.WriteLine(result2.Passed ? L("==> ĐẠT", "==> PASSED") : L("==> KHÔNG ĐẠT", "==> FAILED"));
			Console.WriteLine(L("Nhấn Enter để đóng...", "Press Enter to close..."));
			try
			{
				Console.ReadLine();
			}
			catch (Exception ex11)
			{
				Diag.Silent("App.Catch", ex11);
			}
			Environment.Exit((!result2.Passed) ? 1 : 0);
			return;
		}
		if (HeadlessReport.IsRequested(e.Args))
		{
			ShutdownMode = ShutdownMode.OnExplicitShutdown;
			int exitCode2 = HeadlessReport.Run(e.Args);
			Shutdown(exitCode2);
			return;
		}
		bool flag3 = e.Args != null && (e.Args.Contains("--lunar-clock", StringComparer.OrdinalIgnoreCase) || e.Args.Contains("--lunar-tools", StringComparer.OrdinalIgnoreCase) || e.Args.Contains("--lunar-sample", StringComparer.OrdinalIgnoreCase));
		if (flag3 && VersionLockedNow())
		{
			ShutdownMode = ShutdownMode.OnExplicitShutdown;
			Shutdown(3);
			return;
		}
		if (flag3)
		{
			try
			{
				ThemeManager.Load();
			}
			catch (Exception ex12)
			{
				Diag.Silent("App.LunarTheme", ex12);
			}
		}
		if (e.Args != null && e.Args.Contains("--lunar-clock", StringComparer.OrdinalIgnoreCase))
		{
			ShutdownMode = ShutdownMode.OnExplicitShutdown;
			if (!LunarClockHost.Run(this))
			{
				Shutdown(0);
			}
			return;
		}
		int num3 = ((e.Args == null) ? (-1) : Array.FindIndex(e.Args, (string x) => string.Equals(x, "--lunar-tools", StringComparison.OrdinalIgnoreCase)));
		if (num3 >= 0)
		{
			ShutdownMode = ShutdownMode.OnLastWindowClose;
			LunarToolsWindow.Tab result3 = LunarToolsWindow.Tab.Day;
			if (num3 + 1 < e.Args.Length)
			{
				Enum.TryParse<LunarToolsWindow.Tab>(e.Args[num3 + 1], ignoreCase: true, out result3);
			}
			LunarToolsWindow.Open(result3);
			return;
		}
		if (e.Args != null && e.Args.Contains("--lunar-sample", StringComparer.OrdinalIgnoreCase))
		{
			ShutdownMode = ShutdownMode.OnLastWindowClose;
			foreach (LunarReminder item2 in LunarReminderStore.Load().Items.Where((LunarReminder i) => i.Enabled))
			{
				LunarToolsWindow.ShowSample(item2);
			}
			LunarReminderRunner.FireHealth(HealthKind.Water, new HealthSettings());
			LunarReminderRunner.FireHealth(HealthKind.Eyes, new HealthSettings
			{
				Sound = false
			});
			if (Windows.Count == 0)
			{
				Shutdown(0);
			}
			return;
		}
		base.OnStartup(e);
		ApplyDefaultFont();
		WindowFitAll.Register();
		HnqaDpi.Install();
		ThemeManager.Load();
		Diag.Log("App", "Info", "Mở CA05 " + Assembly.GetExecutingAssembly().GetName().Version?.ToString() + " · Windows " + Environment.OSVersion.Version?.ToString() + " · " + Environment.ProcessPath);
		if (ElevationService.IsElevated)
		{
			Task.Run((Action)SleepS3Service.VerifyAfterReboot);
		}
		if (ElevationService.IsElevated)
		{
			Task.Run((Action)AvCleanService.OnAppStart);
		}
		if (!AcquireSingleInstance(e.Args))
		{
			Shutdown(0);
			return;
		}
		if (e.Args != null && e.Args.Contains("--tray-only", StringComparer.OrdinalIgnoreCase))
		{
			StartTrayOnly();
			return;
		}
		try
		{
			StartMainWindow(e);
		}
		catch (Exception ex13)
		{
			Diag.Log("App", "Error", "Không mở được cửa sổ chính: " + Diag.Reason(ex13) + " @ " + FirstFrames(ex13), ex13);
			try
			{
				CrashReporter.Capture(ex13, "Startup", fatal: true);
			}
			catch
			{
			}
			AppDialog.Show("CA05 không mở được trên máy này.\n\nLỗi: " + ex13.Message + "\n\nNhật ký: " + Diag.LogPath, L("CA05 - Mở Rộng - lỗi khởi động", "CA05 - Extended - startup error"), MessageBoxButton.OK, MessageBoxImage.Hand);
			Shutdown(1);
		}
	}

	private static bool IsBackgroundLaunch(string[] args)
	{
		if (args == null || args.Length == 0)
		{
			return false;
		}
		string[] bg = new string[8] { "--guard-update", "--fix-printers", "--auto-update", "--tray-only", "--evkey-uninstall", "--lunar-clock", "--partition-selftest", "--partition-suite" };
		if (!args.Any((string a) => bg.Contains(a, StringComparer.OrdinalIgnoreCase)))
		{
			return HeadlessReport.IsRequested(args);
		}
		return true;
	}

	private static string FirstFrames(Exception ex)
	{
		try
		{
			return string.Join(" ← ", (from l in (ex.StackTrace ?? "").Split(new char[2] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
				select l.Trim() into l
				where l.Length > 0
				select l).Take(3));
		}
		catch
		{
			return "";
		}
	}

	private void StartMainWindow(StartupEventArgs e)
	{
		Sensors.Start();
		Win11Chrome.Register();
		AppSettings.QueryStartWithWindowsAsync();
		Task.Run((Action)AutoUpdateService.EnsureRegisteredIfEnabled);
		Task.Run((Func<bool>)LunarClockHost.EnsureRunningIfInstalled);
		ProfileService.CreateRestorePoint = (string desc) => Task.Run(() =>
		{
			List<RestorePointInfo> before = AutoUpdateService.ListRestorePoints();
			AutoUpdateService.CreateRestorePoint(desc);
			return AutoUpdateSession.Verify(before, AutoUpdateService.ListRestorePoints(), DateTime.UtcNow) switch
			{
				RestoreOutcome.Created => (true, "Đã tạo điểm khôi phục", "Restore point created"), 
				RestoreOutcome.ExistingRecent => (true, "Đã có điểm khôi phục trong 24 giờ qua (Windows không tạo thêm)", "A restore point from the last 24 hours already exists (Windows did not create another)"), 
				_ => (false, "Không tạo được điểm khôi phục", "Could not create a restore point"), 
			};
		});
		UiStallWatch.Start(Dispatcher);
		try
		{
			ShopLicenseUi.HookActivatedToast(Dispatcher);
			ShopLicenseService.Instance.StartBackground();
		}
		catch (Exception ex)
		{
			Diag.Silent("App.ShopLicense", ex);
		}
		try
		{
			HiddenAdminWindow.RegisterHotkey();
		}
		catch (Exception ex2)
		{
			Diag.Silent("App.HiddenAdmin", ex2);
		}
		try
		{
			VpVerdict vpVerdict = VersionPolicyStore.Evaluate();
			if (vpVerdict.Locked)
			{
				ShutdownMode shutdownMode = ShutdownMode;
				ShutdownMode = ShutdownMode.OnExplicitShutdown;
				if (!VersionLockWindow.ShowBlocking(vpVerdict))
				{
					Shutdown();
					return;
				}
				ShutdownMode = shutdownMode;
			}
		}
		catch (Exception ex3)
		{
			Diag.Silent("App.VersionLock", ex3);
		}
		bool isResumeLaunch = e.Args != null && (e.Args.Contains("--post-update", StringComparer.OrdinalIgnoreCase) || e.Args.Contains("--lang-restart", StringComparer.OrdinalIgnoreCase) || e.Args.Contains("--boot-resume", StringComparer.OrdinalIgnoreCase) || e.Args.Contains("--pagefile-resume", StringComparer.OrdinalIgnoreCase) || e.Args.Any((string a) => a.StartsWith("--ram-deep-resume=", StringComparison.OrdinalIgnoreCase)));
		try
		{
			ShutdownMode savedShutdown = ShutdownMode;
			ShutdownMode = ShutdownMode.OnExplicitShutdown;
			var (licOk, _, devId, devDesc, licReason) = SharedLicenseService.Check();
			if (!licOk && !LicenseActivationWindow.ShowActivation(devId, licReason, devDesc))
			{
				Shutdown();
				return;
			}
			if (!isResumeLaunch && AppLockService.IsLoginRequiredOnStartup() && !AppLoginWindow.ShowLogin())
			{
				Shutdown();
				return;
			}
			ShutdownMode = savedShutdown;
		}
		catch (Exception exAuth)
		{
			Diag.Log("App", "Error", "Lỗi kiểm tra bản quyền / đăng nhập: " + Diag.Reason(exAuth), exAuth);
			Shutdown(1);
			return;
		}
		Stopwatch swWin = Stopwatch.StartNew();
		MainWindow win = new MainWindow();
		long tCtor = swWin.ElapsedMilliseconds;
		win.ContentRendered += (object? s, EventArgs a) =>
		{
			Diag.Log("Perf", "Info", $"Khởi động cửa sổ chính: dựng (constructor) = {tCtor} ms, hiện + vẽ lần đầu = {swWin.ElapsedMilliseconds - tCtor} ms");
			Task.Delay(700).ContinueWith((Task _) =>
			{
				UiStallWatch.StartupDone();
			});
		};
		_mainWindow = win;
		PrefsSyncService.Start(ShopLicenseService.Instance.SignDeviceProofAsync, () => ShopLicenseService.Instance.IsSignedOut);
		SettingsFilePreviewDialog.WireApp(win, (string text4) =>
		{
			try
			{
				win.TxtStatus.Text = text4;
			}
			catch (Exception ex5)
			{
				Diag.Silent("App.SettingsStatus", ex5);
			}
		});
		try
		{
			SemanticSearchService.Instance.Initialize();
		}
		catch (Exception ex4)
		{
			Diag.Silent("App.AiSearch", ex4);
		}
		SystemTrayService.Start(win);
		Task.Delay(15000).ContinueWith((Task _) =>
		{
			UpdateService.SyncInstalledVersion();
		});
		Task.Delay(20000).ContinueWith((Task _) => NetMonitorPanel.ExpireTempBlocks());
		if (e.Args != null && e.Args.Contains("--post-update", StringComparer.OrdinalIgnoreCase))
		{
			win.ContentRendered += (object? s, EventArgs a) =>
			{
				UpdateService.ConfirmPostUpdate();
				Task.Delay(30000).ContinueWith((Task _) =>
				{
					UpdateService.CleanupOldBackup(afterUpdate: true);
				});
			};
		}
		else
		{
			Task.Delay(30000).ContinueWith((Task _) =>
			{
				UpdateService.CleanupOldBackup(afterUpdate: false);
			});
		}
		Task.Delay(20000).ContinueWith((Task _) =>
		{
			Thread thread = new Thread(() =>
			{
				try
				{
					SolarScene.Prewarm();
				}
				catch (Exception ex5)
				{
					Diag.Silent("App.ShaderPrewarm", ex5);
				}
			});
			thread.IsBackground = true;
			thread.Name = "ShaderPrewarm";
			thread.Priority = ThreadPriority.Lowest;
			thread.Start();
		});
		if (e.Args != null && (e.Args.Contains("--boot-resume", StringComparer.OrdinalIgnoreCase) || e.Args.Contains("--pagefile-resume", StringComparer.OrdinalIgnoreCase)))
		{
			win.ContentRendered += (object? s, EventArgs a) =>
			{
				win.OpenPartitionPage();
			};
		}
		string text = null;
		if (e.Args != null)
		{
			string[] args = e.Args;
			foreach (string text2 in args)
			{
				if (text2.StartsWith("--ram-deep-resume=", StringComparison.OrdinalIgnoreCase))
				{
					string text3 = text2.Substring("--ram-deep-resume".Length + 1);
					if (Guid.TryParse(text3, out var _))
					{
						text = text3;
					}
				}
			}
		}
		if (e.Args != null && e.Args.Contains("--open-battery-saver", StringComparer.OrdinalIgnoreCase))
		{
			win.ContentRendered += (object? s, EventArgs a) =>
			{
				try
				{
					BatterySaverWindow.Open(win);
				}
				catch (Exception ex5)
				{
					Diag.Silent("App.OpenBatterySaver", ex5);
				}
			};
		}
		if (e.Args != null && e.Args.Contains("--open-tray-settings", StringComparer.OrdinalIgnoreCase))
		{
			win.ContentRendered += (object? s, EventArgs a) =>
			{
				try
				{
					ToolsWindow.ShowSingle(win, "Tray");
				}
				catch (Exception ex5)
				{
					Diag.Silent("App.OpenTraySettings", ex5);
				}
			};
		}
		if (DefenderService.FollowupPending)
		{
			win.ContentRendered += (object? s, EventArgs a) =>
			{
				try
				{
					ToolsWindow.ShowSingle(win, "Defender");
				}
				catch (Exception ex5)
				{
					Diag.Silent("App.DefenderFollowup", ex5);
				}
			};
		}
		if (text != null)
		{
			string id = text;
			win.ContentRendered += (object? s, EventArgs a) =>
			{
				RamDeepTestWindow.ShowFor(win, id);
			};
		}
		if (ProfileLaunch.TryHandle(e.Args, out var profilePath, out var profileUnattended))
		{
			win.ContentRendered += (object? s, EventArgs a) =>
			{
				ProfileLaunch.Open(win, profilePath, profileUnattended);
			};
		}
		win.Show();
	}
}
