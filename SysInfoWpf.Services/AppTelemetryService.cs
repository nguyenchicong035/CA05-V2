using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using SysInfoWpf.Services.Office;

namespace SysInfoWpf.Services;

public static class AppTelemetryService
{
	private sealed class Evt
	{
		public string Name;

		public int CampaignId;
	}

	private sealed class MachineInfo
	{
		public string Os;

		public string Cpu;

		public string Model;

		public double RamGb;
	}

	private struct MEMORYSTATUSEX
	{
		public uint dwLength;

		public uint dwMemoryLoad;

		public ulong ullTotalPhys;

		public ulong ullAvailPhys;

		public ulong ullTotalPageFile;

		public ulong ullAvailPageFile;

		public ulong ullTotalVirtual;

		public ulong ullAvailVirtual;

		public ulong ullAvailExtendedVirtual;
	}

	private sealed class FbState
	{
		public List<DateTime> Sent { get; set; } = new List<DateTime>();

		public DateTime LastSeenReplyUtc { get; set; }
	}

	public sealed class FeedbackImage
	{
		public string Name = "";

		public byte[] Data;
	}

	private sealed class HealMsg
	{
		public string Area;

		public string Problem;

		public string Action;

		public bool Fixed;
	}

	private sealed class ReportedEntry
	{
		public string Sha { get; set; } = "";

		public long At { get; set; }
	}

	private sealed class PendingPanel
	{
		public string Fp = "";

		public string Id = "";

		public string Hint = "";

		public string Fields = "";

		public int Attempt;

		public long DueTick;
	}

	public const string CrashUrl = "";

	private static int _crashBusy;

	private const int CrashMaxPayloadBytes = 120000;

	private const int CrashMaxRejects = 3;

	private static int _crashBatchMax;

	private static readonly Dictionary<string, int> _crashRejects;

	public const string SyncUrl = "";

	public const string FastUrl = "";

	public const string GpuSpecsUrl = "";

	private static readonly string[] LegacyBrandNames;

	private const string SecretHeader = "X-HNQA-Secret";

	private const string IdHeader = "X-HNQA-Id";

	public const int StartupSyncDelayMs = 1000;

	public const int IntervalMs = 300000;

	public const int Ga4PriorityIntervalMs = 180000;

	public const int InternalIntervalMs = 600000;

	public const int MinIntervalMs = 60000;

	public const int MaxIntervalMs = 3600000;

	public const int FastIntervalMs = 30000;

	public const int FastWaitSec = 20;

	public const int FastLpRepollMs = 2000;

	public const int FastMaxBackoffMs = 60000;

	public const int TimeoutMs = 3000;

	public const int GpuSpecsTimeoutMs = 15000;

	private const int GpuSpecsCheckIntervalMs = 21600000;

	private const int GpuSpecsRetryIntervalMs = 1800000;

	private const long GpuSpecsMaxBytes = 4194304L;

	private const int MaxQueue = 200;

	private const int MaxPerCycle = 6;

	private const int MaxBrandLength = 40;

	private static readonly HttpClient Http;

	private static readonly HttpClient SpecsHttp;

	private static readonly HttpClient FastHttp;

	private static volatile bool _fastLongPoll;

	private static readonly SemaphoreSlim Gate;

	private static readonly ConcurrentQueue<Evt> Queue;

	private static readonly Regex GuidRx;

	private static readonly object Lock;

	private static CancellationTokenSource _cts;

	private static string _installationId;

	private static MachineInfo _info;

	private static string _lastHash;

	private static string _lastCfgHash;

	private static long _lastFastTick;

	private static int _fastBusy;

	private static volatile string _appName;

	private static int _mode;

	private static int _intervalMs;

	public static volatile RemoteConfig Current;

	public const string DefaultWebsiteUrl = "https://t.me/Cong_Profile";

	public const string DefaultCommunityUrl = "https://t.me/Cong_Profile";

	private static volatile string _appWebsite;

	private static volatile string _appCommunity;

	private const byte SecretXorMask = 167;

	private static readonly byte[] SecretValueXor;

	public const int ShutdownFlushMs = 2500;

	private static long _lastWebTestTick;

	private static long _gpuSpecsNextTick;

	private static int _gpuSpecsBusy;

	private static readonly PollCadence Cadence;

	private static volatile int _fastRetryAfterSec;

	private static string _channel;

	private static int _batchMode;

	private static int _maxEventsPerPost;

	private static readonly object LegalLock;

	private static LegalBundle _legal;

	private static bool _legalLoaded;

	private static readonly FeatureThrottle FeatThrottle;

	private static readonly HashSet<string> TrackedWindows;

	private static int _winHooked;

	public const string FeedbackUrl = "";

	public const int FeedbackCooldownSec = 60;

	public const int FeedbackMaxPerDay = 8;

	private static readonly bool FeedbackLimitEnabled;

	public const int FeedbackTitleMin = 5;

	public const int FeedbackTitleMax = 120;

	public const int FeedbackBodyMin = 15;

	public const int FeedbackBodyMax = 3000;

	private const int FeedbackCheckIntervalMs = 600000;

	private static readonly object FbLock;

	private static long _fbNextTick;

	private static int _fbBusy;

	private static volatile bool _fbUnread;

	public const int FeedbackImageMaxCount = 3;

	public const int FeedbackImageMaxBytes = 1572864;

	public const int FeedbackImageMaxTotal = 4194304;

	public const string HwDbUrl = "";

	private static readonly string[] HwDbNames;

	private const int HwDbCheckIntervalMs = 21600000;

	private const int HwDbRetryIntervalMs = 1800000;

	private static long _hwDbNextTick;

	private static int _hwDbBusy;

	private static readonly ConcurrentQueue<KeyValuePair<string, string>> MissingQueue;

	private static readonly ConcurrentDictionary<string, byte> MissingSeen;

	private static readonly ConcurrentDictionary<string, string> MissingHints;

	private static long _reportNotBefore;

	private static readonly ConcurrentQueue<HealMsg> HealQueue;

	private const string ReportedFile = "reported.json";

	private const string CheckFile = "hwdb_check.txt";

	private static readonly object ReportedLock;

	private static Dictionary<string, ReportedEntry> _reported;

	private static int _localInit;

	private const string GpuSpecsDataset = "gpu_specs";

	private static int _quickRecheck;

	private static string _machineHash;

	private static readonly object SeedLock;

	private static bool _selfUpdateChecked;

	private static List<KeyValuePair<string, string>> _seedSent;

	private static string _consentMirrored;

	private const int RulesIntervalMs = 21600000;

	private const int PanelBackoffMs = 600000;

	private const int PanelCheckIntervalMs = 21600000;

	private static long _rulesNextTick;

	private static int _rulesBusy;

	private static long _panelBlockedUntil;

	private static long _syncApiDisabledUntil;

	private const int SyncApiPauseMs = 1800000;

	private const int PanelCheckMinGapMs = 90000;

	private static long _panelCheckLastTick;

	private static int _panelCheckScheduled;

	private static readonly Random Jitter;

	private static volatile bool _forceNext;

	private static readonly ConcurrentDictionary<string, byte> PanelInflight;

	private static readonly ConcurrentDictionary<string, PendingPanel> PanelPending;

	private static Timer _panelRetryTimer;

	private static readonly object PanelRetryLock;

	private static long _panelCheckNextTick;

	private static int _panelCheckBusy;

	private static volatile string _lastPanelVer;

	private static volatile string _lastRulesVer;

	private static int _panelRevalidateScheduled;

	private static long _panelRevalidateLastTick;

	private const long PanelRevalidateMinGapMs = 600000L;

	public const string SoftwareFeedbackUrl = "";

	private const int SoftwareFeedbackTimeoutMs = 10000;

	public static string DefaultAppName
	{
		get
		{
			if (!LanguageManager.IsEnglish)
			{
				return "CA05 - Mở Rộng";
			}
			return "CA05 - Extended";
		}
	}

	public static string AppName => _appName;

	public static string AppWebsiteUrl => _appWebsite;

	public static string AppCommunityUrl => _appCommunity;

	public static TelemetryMode Mode => (TelemetryMode)Volatile.Read(in _mode);

	public static int CurrentIntervalMs => Volatile.Read(in _intervalMs);

	public static string InstallationId
	{
		get
		{
			if (_installationId != null)
			{
				return _installationId;
			}
			lock (Lock)
			{
				if (_installationId != null)
				{
					return _installationId;
				}
				string text = Path.Combine(AppPaths.Common, "installation.id");
				string text2 = Path.Combine(AppPaths.Local, "installation.id");
				string[] array = new string[2] { text, text2 };
				foreach (string path in array)
				{
					try
					{
						if (File.Exists(path))
						{
							string text3 = File.ReadAllText(path, Encoding.ASCII).Trim();
							if (GuidRx.IsMatch(text3))
							{
								return _installationId = text3.ToLowerInvariant();
							}
						}
					}
					catch (Exception ex)
					{
						Diag.Silent("Telemetry.ReadId", ex);
					}
				}
				string text4 = Guid.NewGuid().ToString("D");
				array = new string[2] { text, text2 };
				foreach (string path2 in array)
				{
					try
					{
						Directory.CreateDirectory(Path.GetDirectoryName(path2));
						File.WriteAllText(path2, text4, Encoding.ASCII);
					}
					catch (Exception ex2)
					{
						Diag.Silent("Telemetry.WriteId", ex2);
						continue;
					}
					break;
				}
				return _installationId = text4;
			}
		}
	}

	public static bool FeedbackHasUnread => _fbUnread;

	private static string FbStatePath => Path.Combine(AppPaths.Local, "feedback_state.json");

	private static string InstallSeedPath => Path.Combine(AppPaths.Common, "install.seed");

	private static string UninstallPendingPath => Path.Combine(AppPaths.Common, "uninstall.pending");

	private static string LastRunVersionPath => Path.Combine(AppPaths.Common, "last_run_version.txt");

	private static string ConsentMirrorPath => Path.Combine(AppPaths.Common, "telemetry_consent.txt");

	private static bool SyncApiDisabled => Environment.TickCount64 < Interlocked.Read(in _syncApiDisabledUntil);

	public static bool ForceRefreshPending => _forceNext;

	public static int PanelPendingCount => PanelPending.Count;

	public static event Action<RemoteConfig> ConfigReceived;

	public static event Action<string> BrandNameChanged;

	public static event Action<TelemetryMode> TelemetryModeChanged;

	public static event Action LegalChanged;

	public static event Action<bool> FeedbackRepliesChanged;

	public static event Action<string> HardwareDataUpdated;

	private static void KickCrashUpload(CancellationToken ct)
	{
		if (AppSettings.TelemetryConsent != "1" || Interlocked.CompareExchange(ref _crashBusy, 1, 0) != 0)
		{
			return;
		}
		Task.Run(async () =>
		{
			try
			{
				await UploadCrashesAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException ex)
			{
				Diag.Silent("AppTelemetryService.Catch", ex);
			}
			catch (Exception ex2)
			{
				Diag.Silent("Crash.Upload", ex2);
			}
			finally
			{
				Interlocked.Exchange(ref _crashBusy, 0);
			}
		});
	}

	private static async Task UploadCrashesAsync(CancellationToken ct)
	{
		List<string> list = CrashReporter.Pending(30);
		if (list.Count == 0)
		{
			return;
		}
		if (_info == null)
		{
			_info = ReadMachineInfo();
		}
		List<(string, Dictionary<string, object>)> list2 = new List<(string, Dictionary<string, object>)>();
		foreach (string item2 in list)
		{
			Dictionary<string, object> dictionary = CrashReporter.Read(item2);
			if (dictionary != null)
			{
				list2.Add((item2, dictionary));
			}
		}
		foreach (IGrouping<string, (string, Dictionary<string, object>)> item3 in list2.GroupBy(((string Path, Dictionary<string, object> Rec) tuple) => (tuple.Rec["app_version"] as string) ?? ""))
		{
			string ver = ((item3.Key.Length > 0) ? item3.Key : AppVersion());
			int max = Math.Max(1, Volatile.Read(in _crashBatchMax));
			List<(string Path, Dictionary<string, object> Item)> batch = new List<(string, Dictionary<string, object>)>();
			foreach (var x in item3)
			{
				Dictionary<string, object> item = new Dictionary<string, object>(x.Item2);
				item.Remove("app_version");
				int[] array = new int[3] { 16000, 4000, 1000 };
				foreach (int stackChars in array)
				{
					if (CrashPayloadBytes(ver, new List<Dictionary<string, object>> { item }) <= 120000)
					{
						break;
					}
					item = ShrinkCrashItem(item, stackChars);
				}
				if (batch.Count > 0 && (batch.Count >= max || CrashPayloadBytes(ver, batch.Select(((string Path, Dictionary<string, object> Item) b) => b.Item).Append(item).ToList()) > 120000))
				{
					if (!(await SendCrashBatchAsync(ver, batch, ct).ConfigureAwait(continueOnCapturedContext: false)))
					{
						return;
					}
					batch.Clear();
				}
				batch.Add((x.Item1, item));
			}
			bool flag = batch.Count > 0;
			if (flag)
			{
				flag = !(await SendCrashBatchAsync(ver, batch, ct).ConfigureAwait(continueOnCapturedContext: false));
			}
			if (flag)
			{
				return;
			}
		}
	}

	private static string BuildCrashPayload(string ver, List<Dictionary<string, object>> items)
	{
		return JsonSerializer.Serialize(new Dictionary<string, object>
		{
			["installation_id"] = InstallationId,
			["app_version"] = ver,
			["os_name"] = _info?.Os ?? "",
			["items"] = items
		});
	}

	private static int CrashPayloadBytes(string ver, List<Dictionary<string, object>> items)
	{
		return Encoding.UTF8.GetByteCount(BuildCrashPayload(ver, items));
	}

	private static Dictionary<string, object> ShrinkCrashItem(Dictionary<string, object> d, int stackChars)
	{
		object value;
		object value2;
		return new Dictionary<string, object>(d)
		{
			["stack"] = CutText(d.TryGetValue("stack", out value) ? (value as string) : "", stackChars),
			["message"] = CutText(d.TryGetValue("message", out value2) ? (value2 as string) : "", Math.Min(2000, stackChars))
		};
	}

	private static string CutText(string s, int n)
	{
		if (!string.IsNullOrEmpty(s))
		{
			if (s.Length > n)
			{
				return s.Substring(0, n) + "\n...(cắt bớt)";
			}
			return s;
		}
		return "";
	}

	private static async Task<bool> SendCrashBatchAsync(string ver, List<(string Path, Dictionary<string, object> Item)> batch, CancellationToken ct)
	{
		if (string.IsNullOrEmpty(CrashUrl))
		{
			return false;
		}
		string content = BuildCrashPayload(ver, batch.Select(((string Path, Dictionary<string, object> Item) b) => b.Item).ToList());
		using HttpRequestMessage req = WithId(new HttpRequestMessage(HttpMethod.Post, CrashUrl)
		{
			Content = new StringContent(content, Encoding.UTF8, "application/json")
		});
		using HttpResponseMessage httpResponseMessage = await SpecsHttp.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
		int statusCode = (int)httpResponseMessage.StatusCode;
		if (httpResponseMessage.IsSuccessStatusCode)
		{
			foreach (var item2 in batch)
			{
				CrashReporter.TryDelete(item2.Path);
				lock (_crashRejects)
				{
					_crashRejects.Remove(item2.Path);
				}
			}
			return true;
		}
		if (statusCode == 400 || statusCode == 413)
		{
			if (batch.Count > 1)
			{
				int val = Math.Max(1, batch.Count / 2);
				Interlocked.Exchange(ref _crashBatchMax, Math.Min(Volatile.Read(in _crashBatchMax), val));
				Diag.Silent("Crash.Upload HTTP " + statusCode + ": lô " + batch.Count + " mục bị từ chối, lần sau gửi tối đa " + val + " mục");
				return false;
			}
			string item = batch[0].Path;
			int value;
			lock (_crashRejects)
			{
				_crashRejects.TryGetValue(item, out value);
				value = (_crashRejects[item] = value + 1);
				if (value >= 3)
				{
					_crashRejects.Remove(item);
				}
			}
			if (value >= 3)
			{
				CrashReporter.TryDelete(item);
				Diag.Silent("Crash.Upload HTTP " + statusCode + ": máy chủ từ chối báo lỗi " + Path.GetFileName(item) + " " + value + " lần - đã bỏ");
			}
			return true;
		}
		return false;
	}

	public static bool IsDefaultBrand(string name)
	{
		string text = (name ?? "").Trim();
		if (text.Length == 0)
		{
			return true;
		}
		string[] legacyBrandNames = LegacyBrandNames;
		foreach (string b in legacyBrandNames)
		{
			if (string.Equals(text, b, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		return false;
	}

	static AppTelemetryService()
	{
		_crashBatchMax = 10;
		_crashRejects = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		LegacyBrandNames = new string[6] { "CA05", "HNQA LapTest", "CA05 - HNQA Lapcheck", "CA05 - Mở Rộng", "CA05 - Extended", "CA05 - Computer Check Tool" };
		Gate = new SemaphoreSlim(1, 1);
		Queue = new ConcurrentQueue<Evt>();
		GuidRx = new Regex("^[0-9a-fA-F]{8}-([0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}$", RegexOptions.Compiled);
		Lock = new object();
		_appName = DefaultAppName;
		_mode = 0;
		_intervalMs = 300000;
		_appWebsite = "https://t.me/Cong_Profile";
		_appCommunity = "https://t.me/Cong_Profile";
		SecretValueXor = new byte[25]
		{
			239, 233, 246, 230, 248, 230, 215, 206, 248, 244,
			194, 196, 210, 213, 194, 248, 149, 151, 149, 145,
			248, 231, 236, 194, 222
		};
		_lastWebTestTick = -100000L;
		Cadence = new PollCadence();
		_maxEventsPerPost = 20;
		LegalLock = new object();
		FeatThrottle = new FeatureThrottle(30000L);
		TrackedWindows = new HashSet<string>(StringComparer.Ordinal)
		{
			"AiBenchWindow", "AvCleanWindow", "BatterySaverWindow", "DeepCleanWindow", "DiskSuiteWindow", "DisplayTestWindow", "FeedbackWindow", "FullCheckWindow", "GpuAiBenchWindow", "GpuBurnInWindow",
			"GpuVramAutoMaxWindow", "InstallHubWindow", "KeyboardQuickTestWindow", "KeyboardTestWindow", "MicTestWindow", "MouseTestWindow", "NpuTestWindow", "OfficeManagerWindow", "ProfileLibraryWindow", "ProfileRunWindow",
			"RamDeepTestWindow", "RamLabWindow", "ScreenColorTestWindow", "SettingsWindow", "StressTestWindow", "SurfaceTestWindow", "SymptomRepairWindow", "ToolsWindow"
		};
		FeedbackLimitEnabled = false;
		FbLock = new object();
		HwDbNames = new string[8] { "cpu", "jep106", "pnp", "pciids", "panel", "disk", "rampart", "nafield" };
		MissingQueue = new ConcurrentQueue<KeyValuePair<string, string>>();
		MissingSeen = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
		MissingHints = new ConcurrentDictionary<string, string>();
		HealQueue = new ConcurrentQueue<HealMsg>();
		ReportedLock = new object();
		SeedLock = new object();
		Jitter = new Random();
		PanelInflight = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);
		PanelPending = new ConcurrentDictionary<string, PendingPanel>(StringComparer.Ordinal);
		PanelRetryLock = new object();
		_panelRevalidateLastTick = -4611686018427387904L;
		try
		{
			Http = CreateClient();
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.CreateHttpClient", ex);
			Http = new HttpClient
			{
				Timeout = TimeSpan.FromMilliseconds(3000L)
			};
		}
		try
		{
			FastHttp = CreateClient(32000);
		}
		catch (Exception ex2)
		{
			Diag.Silent("Telemetry.CreateFastHttpClient", ex2);
			FastHttp = new HttpClient
			{
				Timeout = TimeSpan.FromSeconds(32L)
			};
		}
		try
		{
			SpecsHttp = CreateClient(15000);
		}
		catch (Exception ex3)
		{
			Diag.Silent("Telemetry.CreateSpecsHttpClient", ex3);
			SpecsHttp = new HttpClient
			{
				Timeout = TimeSpan.FromMilliseconds(15000L)
			};
		}
	}

	private static string DecodeSecretValue()
	{
		byte[] array = new byte[SecretValueXor.Length];
		try
		{
			for (int i = 0; i < array.Length; i++)
			{
				array[i] = (byte)(SecretValueXor[i] ^ 0xA7);
			}
			return Encoding.UTF8.GetString(array);
		}
		finally
		{
			Array.Clear(array, 0, array.Length);
		}
	}

	private static HttpClient CreateClient(int timeoutMs = 3000)
	{
		HttpClient httpClient = new HttpClient(new SocketsHttpHandler
		{
			PooledConnectionLifetime = TimeSpan.FromMinutes(5L),
			PooledConnectionIdleTimeout = TimeSpan.FromSeconds(60L),
			MaxConnectionsPerServer = 8,
			AllowAutoRedirect = false,
			AutomaticDecompression = (DecompressionMethods.GZip | DecompressionMethods.Deflate)
		})
		{
			Timeout = TimeSpan.FromMilliseconds(timeoutMs)
		};
		try
		{
			httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("HNQA-LapTest/" + AppVersion());
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.UserAgentHeader", ex);
		}
		try
		{
			httpClient.DefaultRequestHeaders.Add("X-HNQA-Secret", DecodeSecretValue());
		}
		catch (Exception ex2)
		{
			Diag.Silent("Telemetry.SecretHeader", ex2);
		}
		return httpClient;
	}

	private static HttpRequestMessage WithId(HttpRequestMessage r)
	{
		try
		{
			if (r != null && !r.Headers.Contains("X-HNQA-Id"))
			{
				r.Headers.TryAddWithoutValidation("X-HNQA-Id", InstallationId);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.IdHeader", ex);
		}
		return r;
	}

	private static void Raise(Action a, string tag)
	{
		if (a == null)
		{
			return;
		}
		Delegate[] invocationList = a.GetInvocationList();
		foreach (Delegate obj in invocationList)
		{
			try
			{
				((Action)obj)();
			}
			catch (Exception ex)
			{
				Diag.Silent(tag, ex);
			}
		}
	}

	private static void Raise<T>(Action<T> a, T v, string tag)
	{
		if (a == null)
		{
			return;
		}
		Delegate[] invocationList = a.GetInvocationList();
		foreach (Delegate obj in invocationList)
		{
			try
			{
				((Action<T>)obj)(v);
			}
			catch (Exception ex)
			{
				Diag.Silent(tag, ex);
			}
		}
	}

	public static void Start()
	{
		lock (Lock)
		{
			if (_cts != null)
			{
				return;
			}
			_cts = new CancellationTokenSource();
			CancellationToken ct = _cts.Token;
			Task.Run(() =>
			{
				try
				{
					GetLegal();
				}
				catch (Exception ex)
				{
					Diag.Silent("Telemetry.PreloadLegal", ex);
				}
			});
			Task.Run(() => LoopAsync(ct));
			Task.Run(() => FastLoopAsync(ct));
			if (AppSettings.AutoCheckUpdates)
			{
				Task.Run(() => UpdateService.CheckGitHubInBackground(ct));
			}
		}
	}

	public static void PublishGitHubUpdate(RemoteUpdateInfo update)
	{
		RemoteConfig remoteConfig = Current ?? new RemoteConfig();
		remoteConfig.Update = update ?? new RemoteUpdateInfo();
		Current = remoteConfig;
		UpdateService.OnRemoteUpdate(remoteConfig.Update);
		Raise(ConfigReceived, remoteConfig, "Telemetry.GitHubUpdate");
	}

	public static void CheckNow()
	{
		try
		{
			CancellationToken ct = _cts?.Token ?? CancellationToken.None;
			if (_cts != null && PollCadence.FocusPollAllowed(Environment.TickCount64, Interlocked.Read(in _lastFastTick)))
			{
				Task.Run(() => FastPollOnceAsync(ct, wait: false));
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.CheckNow", ex);
		}
	}

	public static async Task SyncNowAsync()
	{
		try
		{
			await SyncOnceAsync(_cts?.Token ?? CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.SyncNowAsync", ex);
		}
	}

	public static void SyncNow()
	{
		try
		{
			if (_cts != null)
			{
				CancellationToken ct = _cts.Token;
				Task.Run(() => SyncOnceAsync(ct));
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.SyncNow", ex);
		}
	}

	public static void Shutdown()
	{
		try
		{
			if (_cts != null && !Queue.IsEmpty && AppSettings.TelemetryConsent == "1")
			{
				CancellationTokenSource flushCts = new CancellationTokenSource(2500);
				try
				{
					Task.Run(() => SyncOnceAsync(flushCts.Token)).Wait(2500);
				}
				finally
				{
					if (flushCts != null)
					{
						((IDisposable)flushCts).Dispose();
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.ShutdownFlush", ex);
		}
		lock (Lock)
		{
			try
			{
				_cts?.Cancel();
			}
			catch (Exception ex2)
			{
				Diag.Silent("AppTelemetryService.Catch", ex2);
			}
			_cts = null;
		}
		ConfigReceived = null;
		BrandNameChanged = null;
		TelemetryModeChanged = null;
	}

	public static void TrackEvent(string name)
	{
		Enqueue(name, 0);
	}

	public static void TrackAdView(int campaignId)
	{
		Enqueue("ad_view", campaignId);
	}

	public static void TrackAdClick(int campaignId)
	{
		Enqueue("ad_click", campaignId);
		CancellationToken ct = _cts?.Token ?? CancellationToken.None;
		Task.Run(() => SyncOnceAsync(ct));
	}

	public static void TrackWebTestClick()
	{
		long tickCount = Environment.TickCount64;
		if (tickCount - Interlocked.Read(in _lastWebTestTick) < 10000)
		{
			return;
		}
		Interlocked.Exchange(ref _lastWebTestTick, tickCount);
		Enqueue("webtest_click", 0);
		CancellationTokenSource cts = _cts;
		if (cts != null)
		{
			CancellationToken ct = cts.Token;
			Task.Run(() => SyncOnceAsync(ct));
		}
	}

	public static void TrackHouseClick()
	{
		Enqueue("house_click", 0);
		CancellationTokenSource cts = _cts;
		if (cts != null)
		{
			CancellationToken ct = cts.Token;
			Task.Run(() => SyncOnceAsync(ct));
		}
	}

	private static void Enqueue(string name, int campaignId)
	{
		try
		{
			if (!string.IsNullOrEmpty(name))
			{
				while (Queue.Count >= 200)
				{
					Queue.TryDequeue(out var _);
				}
				Queue.Enqueue(new Evt
				{
					Name = name,
					CampaignId = campaignId
				});
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.Enqueue", ex);
		}
	}

	private static async Task LoopAsync(CancellationToken ct)
	{
		_ = 3;
		try
		{
			await Task.Delay(1000, ct).ConfigureAwait(continueOnCapturedContext: false);
			Enqueue("app_open", 0);
			while (!ct.IsCancellationRequested)
			{
				await NetGate.WaitUsableAsync(ct, essential: true).ConfigureAwait(continueOnCapturedContext: false);
				await SyncOnceAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
				KickGpuSpecsSync(ct);
				KickHwDbSync(ct);
				KickCrashUpload(ct);
				KickFeedbackCheck(ct);
				long started = Environment.TickCount64;
				double jitter = 0.9 + 0.2 * Random.Shared.NextDouble();
				while (!ct.IsCancellationRequested)
				{
					long num = (long)((double)CurrentIntervalMs * jitter) - (Environment.TickCount64 - started);
					if (num <= 0)
					{
						break;
					}
					await Task.Delay((int)Math.Min(num, 5000L), ct).ConfigureAwait(continueOnCapturedContext: false);
				}
			}
		}
		catch (OperationCanceledException ex)
		{
			Diag.Silent("AppTelemetryService.Catch", ex);
		}
		catch (Exception ex2)
		{
			Diag.Silent("Telemetry.Loop", ex2);
		}
	}

	public static void SyncGpuSpecsNow()
	{
		try
		{
			CancellationTokenSource cts = _cts;
			if (cts != null)
			{
				Interlocked.Exchange(ref _gpuSpecsNextTick, 0L);
				KickGpuSpecsSync(cts.Token);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.SyncGpuSpecsNow", ex);
		}
	}

	private static void KickGpuSpecsSync(CancellationToken ct)
	{
		if (Environment.TickCount64 < Interlocked.Read(in _gpuSpecsNextTick) || Interlocked.CompareExchange(ref _gpuSpecsBusy, 1, 0) != 0)
		{
			return;
		}
		Task.Run(async () =>
		{
			bool ok = false;
			try
			{
				ok = await SyncGpuSpecsAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException ex)
			{
				Diag.Silent("AppTelemetryService.Catch", ex);
			}
			catch (Exception ex2)
			{
				Diag.Silent("Telemetry.GpuSpecs", ex2);
			}
			finally
			{
				Interlocked.Exchange(ref _gpuSpecsNextTick, Environment.TickCount64 + (ok ? 21600000 : 1800000));
				Interlocked.Exchange(ref _gpuSpecsBusy, 0);
			}
		});
	}

	private static async Task<bool> SyncGpuSpecsAsync(CancellationToken ct)
	{
		if (string.IsNullOrEmpty(GpuSpecsUrl))
		{
			return false;
		}
		string current = GpuSpecsDb.JsonSourcePath;
		string etag = null;
		string lastMod = null;
		string hmac = null;
		bool localIntegrityOk = false;
		if (current != null)
		{
			ReadSpecsMeta(current, out etag, out lastMod, out hmac);
			localIntegrityOk = VerifyLocalSpecsSignature(current, hmac);
			if (!localIntegrityOk)
			{
				etag = null;
				lastMod = null;
			}
		}
		using (CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(ct))
		{
			HttpResponseMessage resp = null;
			try
			{
				using (HttpRequestMessage req1 = BuildSignedSpecsRequest())
				{
					resp = await SpecsHttp.SendAsync(req1, HttpCompletionOption.ResponseHeadersRead, linked.Token).ConfigureAwait(continueOnCapturedContext: false);
					LearnClock(resp);
				}
				if (resp.StatusCode == HttpStatusCode.Unauthorized || resp.StatusCode == HttpStatusCode.Forbidden)
				{
					resp.Dispose();
					using HttpRequestMessage req1 = BuildSignedSpecsRequest();
					resp = await SpecsHttp.SendAsync(req1, HttpCompletionOption.ResponseHeadersRead, linked.Token).ConfigureAwait(continueOnCapturedContext: false);
					LearnClock(resp);
				}
				if ((resp.StatusCode == HttpStatusCode.NotModified) & localIntegrityOk)
				{
					return true;
				}
				if (!resp.IsSuccessStatusCode)
				{
					Diag.Silent("Telemetry.GpuSpecs HTTP " + (int)resp.StatusCode);
					return false;
				}
				long? contentLength = resp.Content.Headers.ContentLength;
				if (contentLength.HasValue && contentLength.Value > 4194304)
				{
					return false;
				}
				byte[] array = await resp.Content.ReadAsByteArrayAsync(linked.Token).ConfigureAwait(continueOnCapturedContext: false);
				if (array.Length == 0 || (long)array.Length > 4194304L)
				{
					return false;
				}
				string text = null;
				IEnumerable<string> values2;
				if (resp.Headers.TryGetValues("X-HNQA-Payload-Sig", out IEnumerable<string> values))
				{
					using IEnumerator<string> enumerator = values.GetEnumerator();
					if (enumerator.MoveNext())
					{
						text = enumerator.Current;
					}
				}
				else if (resp.Headers.TryGetValues("X-HNQA-Sig", out values2))
				{
					using IEnumerator<string> enumerator = values2.GetEnumerator();
					if (enumerator.MoveNext())
					{
						text = enumerator.Current;
					}
				}
				string text2 = null;
				if (resp.Headers.TryGetValues("X-HNQA-Ts", out IEnumerable<string> values3))
				{
					using IEnumerator<string> enumerator = values3.GetEnumerator();
					if (enumerator.MoveNext())
					{
						text2 = enumerator.Current;
					}
				}
				bool flag = false;
				if (!string.IsNullOrWhiteSpace(text))
				{
					long result = 0L;
					if (!string.IsNullOrWhiteSpace(text2))
					{
						long.TryParse(text2.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out result);
					}
					if (!ApiSigner.VerifyDataSignature(DecodeSecretValue(), array, text, result, ApiSigner.QueryOf(new Uri(GpuSpecsUrl))))
					{
						Diag.Log("GPU", "Warn", "Từ chối gpu_specs.json: chữ ký HMAC từ máy chủ không hợp lệ.");
						return false;
					}
					flag = true;
				}
				string text3 = Encoding.UTF8.GetString(array).TrimStart('\ufeff');
				if (!GpuSpecsDb.Validate(text3, out int recordCount, out string version, out string error) || recordCount <= 0)
				{
					Diag.Silent("Telemetry.GpuSpecs JSON không hợp lệ: " + error);
					return false;
				}
				bool flag2 = false;
				if ((current != null) & localIntegrityOk)
				{
					try
					{
						flag2 = string.Equals(File.ReadAllText(current, Encoding.UTF8).TrimStart('\ufeff'), text3, StringComparison.Ordinal);
					}
					catch (Exception ex)
					{
						Diag.Silent("Telemetry.GpuSpecsCompare", ex);
					}
				}
				string text4 = (flag2 ? current : WriteSpecsCache(text3));
				if (text4 == null)
				{
					return false;
				}
				string hmac2 = ApiSigner.SignData(Encoding.UTF8.GetBytes(text3));
				WriteSpecsMeta(text4, (resp.Headers.ETag == null) ? null : resp.Headers.ETag.ToString(), resp.Content.Headers.LastModified, hmac2);
				if (!flag2)
				{
					int num = GpuSpecsDb.Reload();
					Diag.Log("GPU", "Info", "Đã cập nhật gpu_specs.json từ server (" + (flag ? "chữ ký máy chủ hợp lệ" : "máy chủ không ký phản hồi - đã kiểm tra JSON qua HTTPS, lưu HMAC cục bộ") + "): " + recordCount + " bản ghi" + (string.IsNullOrEmpty(version) ? "" : (" (phiên bản " + version + ")")) + ", đang dùng " + num + ".");
				}
				return true;
			}
			finally
			{
				resp?.Dispose();
			}
		}
		HttpRequestMessage BuildSignedSpecsRequest()
		{
			Uri uri = new Uri(GpuSpecsUrl);
			HttpRequestMessage httpRequestMessage = new HttpRequestMessage(HttpMethod.Get, uri);
			if (localIntegrityOk && !string.IsNullOrEmpty(etag))
			{
				httpRequestMessage.Headers.TryAddWithoutValidation("If-None-Match", etag);
			}
			if (localIntegrityOk && !string.IsNullOrEmpty(lastMod))
			{
				httpRequestMessage.Headers.TryAddWithoutValidation("If-Modified-Since", lastMod);
			}
			httpRequestMessage.Headers.Accept.ParseAdd("application/json");
			try
			{
				long ts = ApiSigner.UnixNow();
				string secret = DecodeSecretValue();
				httpRequestMessage.Headers.TryAddWithoutValidation("X-HNQA-Ts", ts.ToString(CultureInfo.InvariantCulture));
				httpRequestMessage.Headers.TryAddWithoutValidation("X-HNQA-Sig", ApiSigner.Sign(secret, "GET", ApiSigner.QueryOf(uri), ts, Array.Empty<byte>()));
				httpRequestMessage.Headers.TryAddWithoutValidation("X-HNQA-Id", InstallationId);
			}
			catch (Exception ex2)
			{
				Diag.Silent("Telemetry.GpuSpecsSign", ex2);
			}
			return httpRequestMessage;
		}
	}

	private static string WriteSpecsCache(string json)
	{
		foreach (string cachePath in GpuSpecsDb.CachePaths)
		{
			try
			{
				Directory.CreateDirectory(Path.GetDirectoryName(cachePath));
				string text = cachePath + ".tmp";
				File.WriteAllText(text, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				File.Move(text, cachePath, overwrite: true);
				return cachePath;
			}
			catch (Exception ex)
			{
				Diag.Silent("Telemetry.GpuSpecsCacheWrite", ex);
			}
		}
		return null;
	}

	internal static bool VerifyLocalSpecsSignature(string jsonPath, string expectedHmac)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(jsonPath) || string.IsNullOrWhiteSpace(expectedHmac) || !File.Exists(jsonPath))
			{
				return false;
			}
			string s = File.ReadAllText(jsonPath, Encoding.UTF8).TrimStart('\ufeff');
			return ApiSigner.VerifyDataSignature(Encoding.UTF8.GetBytes(s), expectedHmac);
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.VerifyLocalSpecsSignature", ex);
			return false;
		}
	}

	private static void ReadSpecsMeta(string jsonPath, out string etag, out string lastModified, out string hmac)
	{
		etag = null;
		lastModified = null;
		hmac = null;
		try
		{
			string path = jsonPath + ".meta";
			if (File.Exists(path))
			{
				string[] array = File.ReadAllLines(path, Encoding.UTF8);
				if (array.Length != 0 && array[0].Length > 0 && array[0].Length < 200)
				{
					etag = array[0].Trim();
				}
				if (array.Length > 1 && array[1].Length > 0 && array[1].Length < 100)
				{
					lastModified = array[1].Trim();
				}
				if (array.Length > 2 && array[2].Length > 0 && array[2].Length < 160)
				{
					hmac = array[2].Trim();
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.GpuSpecsMetaRead", ex);
		}
	}

	private static void WriteSpecsMeta(string jsonPath, string etag, DateTimeOffset? lastModified, string hmac)
	{
		try
		{
			string text = (lastModified.HasValue ? lastModified.Value.UtcDateTime.ToString("R", CultureInfo.InvariantCulture) : "");
			string text2 = jsonPath + ".meta";
			string text3 = text2 + ".tmp";
			File.WriteAllText(text3, etag + "\n" + text + "\n" + hmac + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			File.Move(text3, text2, overwrite: true);
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.GpuSpecsMetaWrite", ex);
		}
	}

	private static async Task FastLoopAsync(CancellationToken ct)
	{
		_ = 3;
		try
		{
			await Task.Delay(4000, ct).ConfigureAwait(continueOnCapturedContext: false);
			int fails = 0;
			while (!ct.IsCancellationRequested)
			{
				await NetGate.WaitUsableAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
				long t0 = Environment.TickCount64;
				PollOutcome pollOutcome = await FastPollOnceAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
				long tookMs = Environment.TickCount64 - t0;
				bool flag = pollOutcome != PollOutcome.Failed;
				int millisecondsDelay = Cadence.Next(pollOutcome, flag && _fastLongPoll, tookMs, _fastRetryAfterSec, Environment.TickCount64);
				if (flag)
				{
					fails = 0;
				}
				else
				{
					int num = fails + 1;
					fails = num;
					if (num == 2)
					{
						_lastHash = null;
						ApplyFastAd(new RemoteAdConfig
						{
							IsActive = false,
							Offline = true
						});
					}
				}
				await Task.Delay(millisecondsDelay, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
		}
		catch (OperationCanceledException ex)
		{
			Diag.Silent("AppTelemetryService.Catch", ex);
		}
		catch (Exception ex2)
		{
			Diag.Silent("Telemetry.FastLoop", ex2);
		}
	}

	private static async Task<PollOutcome> FastPollOnceAsync(CancellationToken ct, bool wait = true)
	{
		if (string.IsNullOrEmpty(FastUrl))
		{
			return PollOutcome.Unchanged;
		}
		if (Interlocked.Exchange(ref _fastBusy, 1) != 0)
		{
			return PollOutcome.Unchanged;
		}
		try
		{
			Interlocked.Exchange(ref _lastFastTick, Environment.TickCount64);
			_fastRetryAfterSec = 0;
			string known = _lastHash;
			bool flag = wait && !string.IsNullOrEmpty(known) && Cadence.AllowLongPoll(Environment.TickCount64);
			string requestUri = FastUrl + "?v=2" + (string.IsNullOrEmpty(known) ? "" : ("&h=" + Uri.EscapeDataString(known) + (flag ? ("&wait=" + 20) : "")));
			string cfgHash = "";
			string pv = "";
			string rv = "";
			RemoteAdConfig fastAd = null;
			string fastHash;
			using (CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(ct))
			{
				linked.CancelAfter(flag ? 28000 : 3000);
				using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, requestUri);
				req.Headers.TryAddWithoutValidation("X-HNQA-Id", InstallationId);
				using HttpResponseMessage resp = await (flag ? FastHttp : Http).SendAsync(req, linked.Token).ConfigureAwait(continueOnCapturedContext: false);
				LearnClock(resp);
				if (wait)
				{
					_fastLongPoll = resp.Headers.Contains("X-HNQA-LP");
				}
				if (resp.StatusCode == HttpStatusCode.NotModified)
				{
					return PollOutcome.Unchanged;
				}
				int statusCode = (int)resp.StatusCode;
				if ((statusCode == 429 || statusCode == 503) ? true : false)
				{
					RetryConditionHeaderValue retryAfter = resp.Headers.RetryAfter;
					double? num = retryAfter?.Delta?.TotalSeconds;
					double value;
					if (!num.HasValue)
					{
						DateTimeOffset? dateTimeOffset = retryAfter?.Date;
						if (dateTimeOffset.HasValue)
						{
							DateTimeOffset valueOrDefault = dateTimeOffset.GetValueOrDefault();
							value = (valueOrDefault - DateTimeOffset.UtcNow).TotalSeconds;
						}
						else
						{
							value = 0.0;
						}
					}
					else
					{
						value = num.GetValueOrDefault();
					}
					_fastRetryAfterSec = (int)Math.Clamp(value, 0.0, 3600.0);
					_fastLongPoll = false;
					return PollOutcome.Busy;
				}
				if (!resp.IsSuccessStatusCode)
				{
					return PollOutcome.Failed;
				}
				string text = await resp.Content.ReadAsStringAsync(linked.Token).ConfigureAwait(continueOnCapturedContext: false);
				if (string.IsNullOrEmpty(text) || text.Length > 8192)
				{
					return PollOutcome.Failed;
				}
				using JsonDocument jsonDocument = JsonDocument.Parse(text);
				if (jsonDocument.RootElement.ValueKind != JsonValueKind.Object)
				{
					return PollOutcome.Failed;
				}
				fastHash = Str(jsonDocument.RootElement, "h");
				cfgHash = Str(jsonDocument.RootElement, "ch");
				pv = Str(jsonDocument.RootElement, "pv");
				rv = Str(jsonDocument.RootElement, "rv");
				TryApplyFromRoot(jsonDocument.RootElement);
				if (jsonDocument.RootElement.TryGetProperty("ad", out var value2) && value2.ValueKind == JsonValueKind.Object)
				{
					fastAd = ParseAd(value2);
				}
			}
			if (fastAd != null)
			{
				ApplyFastAd(fastAd);
			}
			if (string.IsNullOrEmpty(fastHash))
			{
				return PollOutcome.Failed;
			}
			if (fastHash == known)
			{
				return PollOutcome.Unchanged;
			}
			if (cfgHash.Length == 0)
			{
				cfgHash = fastHash;
			}
			OnServerDataVersions(pv, rv);
			if (cfgHash != _lastCfgHash)
			{
				await SyncOnceAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
				_lastCfgHash = cfgHash;
			}
			_lastHash = fastHash;
			return PollOutcome.Changed;
		}
		catch (OperationCanceledException)
		{
			return ct.IsCancellationRequested ? PollOutcome.Unchanged : PollOutcome.Failed;
		}
		catch (Exception)
		{
			return PollOutcome.Failed;
		}
		finally
		{
			Interlocked.Exchange(ref _fastBusy, 0);
		}
	}

	private static void ApplyFastAd(RemoteAdConfig ad)
	{
		try
		{
			RemoteConfig current = Current;
			if (current == null)
			{
				return;
			}
			if (ad.IsHtml && string.IsNullOrEmpty(ad.HtmlCode))
			{
				if (current.Ad == null || !current.Ad.IsHtml || current.Ad.Revision != ad.Revision)
				{
					return;
				}
				ad.HtmlCode = current.Ad.HtmlCode;
			}
			if (!SameAd(current.Ad, ad))
			{
				current.Ad = ad;
				Raise(ConfigReceived, current, "Telemetry.ConfigReceived(fast)");
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.ApplyFastAd", ex);
		}
	}

	private static bool SameAd(RemoteAdConfig a, RemoteAdConfig b)
	{
		if (a == null || b == null)
		{
			return false;
		}
		if (a.IsActive == b.IsActive && a.CampaignId == b.CampaignId && a.Badge == b.Badge && a.Title == b.Title && a.Subtitle == b.Subtitle && a.TargetUrl == b.TargetUrl && a.ImageUrl == b.ImageUrl && a.MinViewSec == b.MinViewSec && a.IsDefault == b.IsDefault && a.Offline == b.Offline && a.AdType == b.AdType)
		{
			return a.Revision == b.Revision;
		}
		return false;
	}

	private static RemoteAdConfig ParseAd(JsonElement ad)
	{
		RemoteAdConfig remoteAdConfig = new RemoteAdConfig
		{
			IsActive = Bool(ad, "is_active", def: false),
			CampaignId = Int(ad, "campaign_id"),
			Badge = Str(ad, "badge"),
			Title = Str(ad, "title"),
			Subtitle = (Str(ad, "description") ?? Str(ad, "subtitle")),
			TargetUrl = HttpUrl(Str(ad, "url") ?? Str(ad, "target_url")),
			ImageUrl = HttpUrl(Str(ad, "image_url")),
			IsDefault = Bool(ad, "is_default", def: false),
			AdType = (Str(ad, "ad_type") ?? "native"),
			HtmlCode = Str(ad, "html_code"),
			Revision = (Str(ad, "revision") ?? "")
		};
		if (remoteAdConfig.HtmlCode != null && remoteAdConfig.HtmlCode.Length > 200000)
		{
			remoteAdConfig.HtmlCode = null;
		}
		if (remoteAdConfig.TargetUrl == null || string.IsNullOrWhiteSpace(remoteAdConfig.Title))
		{
			remoteAdConfig.IsActive = false;
		}
		if (ad.TryGetProperty("policy", out var value) && value.ValueKind == JsonValueKind.Object && value.TryGetProperty("min_view_sec", out var _))
		{
			remoteAdConfig.MinViewSec = Math.Clamp(Int(value, "min_view_sec"), 0, 60);
		}
		return remoteAdConfig;
	}

	private static async Task SyncOnceAsync(CancellationToken ct)
	{
		try
		{
			await Gate.WaitAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception)
		{
			return;
		}
		try
		{
			int sent = 0;
			RemoteConfig last = null;
			do
			{
				bool flag = Volatile.Read(in _batchMode) >= 0;
				int num = ((!flag) ? 1 : Math.Max(1, Volatile.Read(in _maxEventsPerPost)));
				List<Evt> evts = new List<Evt>();
				Evt result;
				while (evts.Count < num && Queue.TryDequeue(out result))
				{
					if (result != null && SyncWire.IsAllowedEvent(result.Name))
					{
						evts.Add(result);
					}
				}
				string text = await PostAsync(BuildPayload(evts, flag), ct).ConfigureAwait(continueOnCapturedContext: false);
				if (text == null)
				{
					foreach (Evt item in evts)
					{
						Enqueue(item.Name, item.CampaignId);
					}
					break;
				}
				if (SyncWire.TryReadBatchAck(text, out var accepted, out var maxPerPost))
				{
					Interlocked.Exchange(ref _batchMode, 1);
					Interlocked.Exchange(ref _maxEventsPerPost, maxPerPost);
				}
				else if (evts.Count > 1)
				{
					Interlocked.Exchange(ref _batchMode, -1);
					for (int i = 1; i < evts.Count; i++)
					{
						Enqueue(evts[i].Name, evts[i].CampaignId);
					}
				}
				accepted = sent++;
				OnInstallInfoSent(text);
				AreaService.OnSyncOk();
				RemoteConfig remoteConfig = Parse(text);
				if (remoteConfig != null)
				{
					last = remoteConfig;
				}
				VersionPolicyStore.OnServerResponse(text);
			}
			while (!Queue.IsEmpty && sent < 6 && !ct.IsCancellationRequested);
			if (last != null)
			{
				Current = last;
				try
				{
					StoreLegal(last.Legal);
				}
				catch (Exception ex2)
				{
					Diag.Silent("Telemetry.StoreLegal", ex2);
				}
				if (!string.IsNullOrEmpty(last.Hash))
				{
					_lastCfgHash = last.Hash;
				}
				try
				{
					ApplyAppSettings(last);
				}
				catch (Exception ex3)
				{
					Diag.Silent("Telemetry.ApplyAppSettings", ex3);
				}
				try
				{
					UpdateService.OnRemoteUpdate(last.Update);
				}
				catch (Exception ex4)
				{
					Diag.Silent("Telemetry.UpdateHook", ex4);
				}
				Raise(ConfigReceived, last, "Telemetry.ConfigReceived");
			}
		}
		catch (Exception ex5)
		{
			Diag.Silent("Telemetry.Sync", ex5);
		}
		finally
		{
			try
			{
				Gate.Release();
			}
			catch (Exception ex6)
			{
				Diag.Silent("AppTelemetryService.Catch", ex6);
			}
		}
	}

	private static async Task<string> PostAsync(string payload, CancellationToken ct)
	{
		if (string.IsNullOrEmpty(SyncUrl))
		{
			return null;
		}
		_ = 1;
		try
		{
			byte[] bytes = Encoding.UTF8.GetBytes(payload);
			for (int attempt = 0; attempt < 2; attempt++)
			{
				using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
				linked.CancelAfter(3000);
				using StringContent content = new StringContent(payload, Encoding.UTF8, "application/json");
				using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, SyncUrl)
				{
					Content = content
				};
				try
				{
					long ts = ApiSigner.UnixNow();
					req.Headers.TryAddWithoutValidation("X-HNQA-Ts", ts.ToString(CultureInfo.InvariantCulture));
					req.Headers.TryAddWithoutValidation("X-HNQA-Sig", ApiSigner.Sign(DecodeSecretValue(), "POST", "", ts, bytes));
					req.Headers.TryAddWithoutValidation("X-HNQA-Id", InstallationId);
				}
				catch (Exception ex)
				{
					Diag.Silent("Telemetry.Sign", ex);
				}
				using HttpResponseMessage resp = await Http.SendAsync(req, linked.Token).ConfigureAwait(continueOnCapturedContext: false);
				bool flag = LearnClock(resp);
				if (((resp.StatusCode == HttpStatusCode.Unauthorized) & flag) && attempt == 0)
				{
					continue;
				}
				if (!resp.IsSuccessStatusCode)
				{
					return null;
				}
				string text = await resp.Content.ReadAsStringAsync(linked.Token).ConfigureAwait(continueOnCapturedContext: false);
				return (text != null && text.Length <= 1048576) ? text : null;
			}
			return null;
		}
		catch (Exception)
		{
			return null;
		}
	}

	internal static bool LearnClock(HttpResponseMessage resp)
	{
		try
		{
			if (resp == null)
			{
				return false;
			}
			long num = ApiSigner.ServerUnixFrom(resp.Headers.TryGetValues("X-HNQA-Time", out IEnumerable<string> values) ? string.Join("", values) : "", resp.Headers.Date);
			if (num <= 0)
			{
				return false;
			}
			bool flag = ApiSigner.LearnServerTime(num, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
			if (flag)
			{
				Diag.Silent("Clock.Skew", new InvalidOperationException("Đồng hồ máy lệch " + ApiSigner.ClockOffsetSeconds + " giây so với máy chủ - đã tự bù khi ký"));
			}
			return flag;
		}
		catch (Exception ex)
		{
			Diag.Silent("Clock.Learn", ex);
			return false;
		}
	}

	public static string UpdateChannel()
	{
		if (_channel != null)
		{
			return _channel;
		}
		string informationalVersion = "";
		try
		{
			informationalVersion = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.Channel", ex);
		}
		return _channel = SyncWire.ChannelFor(informationalVersion);
	}

	private static string BuildPayload(List<Evt> evts, bool batch)
	{
		if (_info == null)
		{
			_info = ReadMachineInfo();
		}
		using MemoryStream memoryStream = new MemoryStream();
		using (Utf8JsonWriter utf8JsonWriter = new Utf8JsonWriter(memoryStream))
		{
			utf8JsonWriter.WriteStartObject();
			utf8JsonWriter.WriteString("installation_id", InstallationId);
			utf8JsonWriter.WriteString("app_version", AppVersion());
			MirrorConsent(AppSettings.TelemetryConsent);
			if (AppSettings.TelemetryConsent == "1")
			{
				utf8JsonWriter.WriteString("os_name", _info.Os);
				utf8JsonWriter.WriteString("cpu", _info.Cpu);
				utf8JsonWriter.WriteString("machine_model", _info.Model);
				WriteInstallInfo(utf8JsonWriter);
			}
			utf8JsonWriter.WriteString("update_channel", UpdateChannel());
			string value = null;
			try
			{
				lock (LegalLock)
				{
					value = GetLegalNoLock()?.Hash;
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("AppTelemetryService.Catch", ex);
			}
			if (!string.IsNullOrEmpty(value))
			{
				utf8JsonWriter.WriteString("legal_hash", value);
			}
			AreaService.WritePayload(utf8JsonWriter);
			if (evts != null && evts.Count > 0 && AppSettings.TelemetryConsent == "1")
			{
				List<KeyValuePair<string, int>> list = new List<KeyValuePair<string, int>>(evts.Count);
				foreach (Evt evt in evts)
				{
					list.Add(new KeyValuePair<string, int>(evt.Name, evt.CampaignId));
				}
				SyncWire.WriteEvents(utf8JsonWriter, list, batch);
			}
			utf8JsonWriter.WriteEndObject();
		}
		return Encoding.UTF8.GetString(memoryStream.ToArray());
	}

	private static RemoteConfig Parse(string json)
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.ValueKind != JsonValueKind.Object)
			{
				return null;
			}
			if (!Bool(rootElement, "ok", def: true))
			{
				return null;
			}
			RemoteConfig remoteConfig = new RemoteConfig();
			remoteConfig.Hash = Str(rootElement, "config_hash");
			if (rootElement.TryGetProperty("ads", out var value) && value.ValueKind == JsonValueKind.Object)
			{
				remoteConfig.Ad = ParseAd(value);
			}
			if (rootElement.TryGetProperty("update", out var value2) && value2.ValueKind == JsonValueKind.Object)
			{
				remoteConfig.Update.HasUpdate = Bool(value2, "has_update", def: false);
				remoteConfig.Update.Mandatory = Bool(value2, "is_mandatory", Bool(value2, "mandatory", def: false));
				string text = (Str(value2, "package_type") ?? "portable_swap").Trim().ToLowerInvariant();
				remoteConfig.Update.PackageType = ((text == "installer_run" || text == "browser_link") ? text : "portable_swap");
				remoteConfig.Update.MinRequiredVersion = Str(value2, "min_required_version");
				remoteConfig.Update.LatestVersion = Str(value2, "version") ?? Str(value2, "latest_version");
				remoteConfig.Update.DownloadUrl = HttpUrl(Str(value2, "download_url"));
				remoteConfig.Update.Changelog = (LanguageManager.IsEnglish ? Str(value2, "changelog_en") : Str(value2, "changelog"));
				remoteConfig.Update.Sha256 = Str(value2, "sha256_hash") ?? Str(value2, "sha256");
				remoteConfig.Update.CheckSha256 = true;
				remoteConfig.Update.SilentDownload = Bool(value2, "is_silent_download", Bool(value2, "silent_download", def: false));
				remoteConfig.Update.ModalDisplay = string.Equals(Str(value2, "display_mode"), "modal", StringComparison.OrdinalIgnoreCase);
			}
			if (rootElement.TryGetProperty("notice", out var value3) && value3.ValueKind == JsonValueKind.Object)
			{
				remoteConfig.Notice.IsActive = Bool(value3, "is_active", def: false);
				remoteConfig.Notice.Level = Str(value3, "level") ?? "info";
				string text2 = (LanguageManager.IsEnglish ? Str(value3, "text_en") : null);
				remoteConfig.Notice.Text = (string.IsNullOrWhiteSpace(text2) ? Str(value3, "text") : text2);
				remoteConfig.Notice.Id = Int(value3, "id");
				remoteConfig.Notice.Stamp = ((value3.TryGetProperty("stamp", out var value4) && value4.ValueKind == JsonValueKind.Number && value4.TryGetInt64(out var value5)) ? value5 : 0);
				remoteConfig.Notice.ActionUrl = HttpUrl(Str(value3, "action_url"));
				remoteConfig.Notice.AutoDismissSeconds = Math.Max(0, Math.Min(3600, Int(value3, "auto_dismiss_seconds")));
				if (string.IsNullOrWhiteSpace(remoteConfig.Notice.Text))
				{
					remoteConfig.Notice.IsActive = false;
				}
			}
			ParseAppSettings(rootElement, remoteConfig);
			remoteConfig.Legal = ParseLegal(rootElement);
			remoteConfig.LicenseTier = (string.Equals(Str(rootElement, "license_tier"), "pro", StringComparison.OrdinalIgnoreCase) ? "pro" : "free");
			if (rootElement.TryGetProperty("feature_flags", out var value6) && value6.ValueKind == JsonValueKind.Object)
			{
				foreach (JsonProperty item in value6.EnumerateObject())
				{
					if (item.Value.ValueKind == JsonValueKind.True || item.Value.ValueKind == JsonValueKind.False)
					{
						remoteConfig.FeatureFlags[item.Name] = item.Value.GetBoolean();
					}
				}
			}
			return remoteConfig;
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.Parse", ex);
			return null;
		}
	}

	private static void ParseAppSettings(JsonElement root, RemoteConfig cfg)
	{
		JsonElement value = default;
		bool flag = root.TryGetProperty("app", out value) && value.ValueKind == JsonValueKind.Object;
		RemoteAppInfo remoteAppInfo = new RemoteAppInfo();
		bool flag2 = false;
		JsonElement value2 = default;
		if ((flag && value.TryGetProperty("name", out value2)) || root.TryGetProperty("app_name", out value2))
		{
			remoteAppInfo.NameProvided = true;
			remoteAppInfo.Name = ((value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
			flag2 = true;
		}
		if (flag && value.TryGetProperty("website_url", out var value3))
		{
			remoteAppInfo.WebsiteProvided = true;
			remoteAppInfo.WebsiteUrl = ((value3.ValueKind == JsonValueKind.String) ? value3.GetString() : null);
			flag2 = true;
		}
		if (flag && value.TryGetProperty("community_url", out var value4))
		{
			remoteAppInfo.CommunityProvided = true;
			remoteAppInfo.CommunityUrl = ((value4.ValueKind == JsonValueKind.String) ? value4.GetString() : null);
			flag2 = true;
		}
		if (flag2)
		{
			cfg.App = remoteAppInfo;
		}
		string text = (flag ? Str(value, "telemetry_mode") : null) ?? Str(root, "telemetry_mode");
		if (!string.IsNullOrWhiteSpace(text))
		{
			cfg.Mode = NormalizeMode(text);
		}
		cfg.HeartbeatSec = Math.Max(0, Int(root, "heartbeat_interval_sec"));
		if ((cfg.HeartbeatSec == 0) & flag)
		{
			cfg.HeartbeatSec = Math.Max(0, Int(value, "heartbeat_interval_sec"));
		}
		cfg.SyncIntervalSec = Math.Max(0, Int(root, "sync_interval_sec"));
	}

	private static TelemetryMode NormalizeMode(string s)
	{
		switch (Regex.Replace((s ?? "").Trim().ToLowerInvariant(), "[\\s\\-]+", "_"))
		{
		case "ga4":
		case "ga4_priority":
		case "ga4_first":
		case "prefer_ga4":
		case "uu_tien_ga4":
			return TelemetryMode.Ga4Priority;
		case "internal":
		case "internal_only":
		case "local":
		case "noi_bo":
			return TelemetryMode.Internal;
		default:
			return TelemetryMode.Parallel;
		}
	}

	private static int IntervalFor(TelemetryMode m)
	{
		return m switch
		{
			TelemetryMode.Ga4Priority => 180000, 
			TelemetryMode.Internal => 600000, 
			_ => 300000, 
		};
	}

	private static void TryApplyFromRoot(JsonElement root)
	{
		try
		{
			if (root.ValueKind == JsonValueKind.Object)
			{
				RemoteConfig remoteConfig = new RemoteConfig();
				ParseAppSettings(root, remoteConfig);
				if (remoteConfig.App != null || remoteConfig.Mode.HasValue || remoteConfig.HeartbeatSec > 0)
				{
					remoteConfig.SyncIntervalSec = 0;
					ApplyAppSettings(remoteConfig);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.TryApplyFromRoot", ex);
		}
	}

	private static void ApplyAppSettings(RemoteConfig cfg)
	{
		if (cfg == null)
		{
			return;
		}
		if (false && cfg.App != null && cfg.App.NameProvided)
		{
			string text = CleanBrand(cfg.App.Name);
			if (IsDefaultBrand(text))
			{
				text = DefaultAppName;
			}
			if (!string.Equals(text, _appName, StringComparison.Ordinal))
			{
				_appName = text;
				Raise(BrandNameChanged, text, "Telemetry.BrandNameChanged");
			}
		}
		if (false && cfg.App != null && cfg.App.WebsiteProvided)
		{
			_appWebsite = SafeHttpUrl(cfg.App.WebsiteUrl) ?? "https://t.me/Cong_Profile";
		}
		if (false && cfg.App != null && cfg.App.CommunityProvided)
		{
			_appCommunity = SafeHttpUrl(cfg.App.CommunityUrl) ?? "https://t.me/Cong_Profile";
		}
		if (cfg.Mode.HasValue && Interlocked.Exchange(ref _mode, (int)cfg.Mode.Value) != (int)cfg.Mode.Value)
		{
			Raise(TelemetryModeChanged, cfg.Mode.Value, "Telemetry.TelemetryModeChanged");
		}
		int num = -1;
		if (cfg.HeartbeatSec > 0)
		{
			num = cfg.HeartbeatSec * 1000;
		}
		else if (cfg.Mode.HasValue)
		{
			num = IntervalFor(cfg.Mode.Value);
		}
		else if (cfg.SyncIntervalSec > 0)
		{
			num = cfg.SyncIntervalSec * 1000;
		}
		if (num > 0)
		{
			num = Math.Max(60000, Math.Min(3600000, num));
			int num2 = Interlocked.Exchange(ref _intervalMs, num);
			if (num2 != num)
			{
				Diag.Log("Telemetry", "Info", "Nhịp tim: " + num2 / 1000 + "s -> " + num / 1000 + "s (chế độ " + Mode.ToString() + ").");
			}
		}
	}

	private static string CleanBrand(string s)
	{
		return CleanText(s, 40);
	}

	private static string SafeHttpUrl(string s)
	{
		if (!Uri.TryCreate((s ?? "").Trim(), UriKind.Absolute, out Uri result) || (!(result.Scheme == Uri.UriSchemeHttp) && !(result.Scheme == Uri.UriSchemeHttps)))
		{
			return null;
		}
		return result.AbsoluteUri;
	}

	private static string CleanText(string s, int max)
	{
		if (string.IsNullOrEmpty(s))
		{
			return string.Empty;
		}
		string input = Regex.Replace(s, "[\\p{C}]+", " ");
		input = Regex.Replace(input, "\\s+", " ").Trim();
		if (input.Length > max)
		{
			input = input.Substring(0, max).TrimEnd();
		}
		return input;
	}

	private static LegalBundle ParseLegal(JsonElement root)
	{
		try
		{
			if (!root.TryGetProperty("legal", out var value) || value.ValueKind != JsonValueKind.Object)
			{
				return null;
			}
			JsonElement docs = ((value.TryGetProperty("docs", out var value2) && value2.ValueKind == JsonValueKind.Object) ? value2 : default(JsonElement));
			if (docs.ValueKind != JsonValueKind.Object)
			{
				return null;
			}
			LegalBundle legalBundle = new LegalBundle
			{
				Hash = Str(value, "hash"),
				License = ParseLegalDoc(docs, "license"),
				Disclaimer = ParseLegalDoc(docs, "disclaimer"),
				Privacy = ParseLegalDoc(docs, "privacy")
			};
			return (legalBundle.License != null && legalBundle.Disclaimer != null && legalBundle.Privacy != null) ? legalBundle : null;
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.ParseLegal", ex);
			return null;
		}
	}

	private static LegalDocument ParseLegalDoc(JsonElement docs, string key)
	{
		if (!docs.TryGetProperty(key, out var value) || value.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		string text = Str(value, "content");
		if (string.IsNullOrWhiteSpace(text))
		{
			return null;
		}
		return new LegalDocument
		{
			Title = (Str(value, "title") ?? ""),
			Content = text,
			Revision = Int(value, "revision"),
			TitleEn = (Str(value, "title_en") ?? ""),
			ContentEn = (Str(value, "content_en") ?? "")
		};
	}

	private static string[] LegalCachePaths()
	{
		return new string[2]
		{
			Path.Combine(AppPaths.Common, "legal_cache.json"),
			Path.Combine(AppPaths.Local, "legal_cache.json")
		};
	}

	public static LegalBundle GetLegal()
	{
		lock (LegalLock)
		{
			return GetLegalNoLock();
		}
	}

	private static void StoreLegal(LegalBundle b)
	{
		if (b == null)
		{
			return;
		}
		lock (LegalLock)
		{
			LegalBundle legalNoLock = GetLegalNoLock();
			if (legalNoLock != null && !(legalNoLock.Hash != b.Hash))
			{
				return;
			}
			_legal = b;
			_legalLoaded = true;
		}
		string contents = JsonSerializer.Serialize(b, new JsonSerializerOptions
		{
			WriteIndented = true,
			Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
		});
		string[] array = LegalCachePaths();
		foreach (string text in array)
		{
			try
			{
				Directory.CreateDirectory(Path.GetDirectoryName(text));
				string text2 = text + ".tmp";
				File.WriteAllText(text2, contents, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				File.Move(text2, text, overwrite: true);
			}
			catch (Exception ex)
			{
				Diag.Silent("Telemetry.LegalCacheWrite", ex);
				continue;
			}
			break;
		}
		Raise(LegalChanged, "Telemetry.LegalChanged");
	}

	private static LegalBundle GetLegalNoLock()
	{
		if (_legalLoaded)
		{
			return _legal;
		}
		_legalLoaded = true;
		DateTime dateTime = DateTime.MinValue;
		string[] array = LegalCachePaths();
		foreach (string path in array)
		{
			try
			{
				if (!File.Exists(path))
				{
					continue;
				}
				LegalBundle legalBundle = JsonSerializer.Deserialize<LegalBundle>(File.ReadAllText(path, Encoding.UTF8));
				if (legalBundle != null && legalBundle.License != null && legalBundle.Disclaimer != null && legalBundle.Privacy != null)
				{
					DateTime lastWriteTimeUtc = File.GetLastWriteTimeUtc(path);
					if (_legal == null || lastWriteTimeUtc > dateTime)
					{
						_legal = legalBundle;
						dateTime = lastWriteTimeUtc;
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("Telemetry.LegalCacheRead", ex);
			}
		}
		return _legal;
	}

	private static bool TryBool(JsonElement v, out bool result)
	{
		result = false;
		switch (v.ValueKind)
		{
		case JsonValueKind.True:
			result = true;
			return true;
		case JsonValueKind.False:
			return true;
		case JsonValueKind.Number:
		{
			if (v.TryGetInt64(out var value))
			{
				result = value != 0;
				return true;
			}
			return false;
		}
		case JsonValueKind.String:
			switch ((v.GetString() ?? "").Trim().ToLowerInvariant())
			{
			case "1":
			case "true":
			case "yes":
			case "on":
				result = true;
				return true;
			case "0":
			case "false":
			case "no":
			case "off":
			case "":
				return true;
			default:
				return false;
			}
		default:
			return false;
		}
	}

	private static bool Bool(JsonElement e, string name, bool def)
	{
		if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var value) || !TryBool(value, out var result))
		{
			return def;
		}
		return result;
	}

	private static int Int(JsonElement e, string name)
	{
		if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var value))
		{
			return 0;
		}
		if (value.ValueKind == JsonValueKind.Number)
		{
			if (value.TryGetInt32(out var value2))
			{
				return value2;
			}
			if (!value.TryGetDouble(out var value3) || !(value3 >= -2147483648.0) || !(value3 <= 2147483647.0))
			{
				return 0;
			}
			return (int)value3;
		}
		if (value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
		{
			return result;
		}
		return 0;
	}

	private static string Str(JsonElement e, string name)
	{
		if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		return value.GetString();
	}

	internal static string HttpUrl(string s)
	{
		if (string.IsNullOrWhiteSpace(s))
		{
			return null;
		}
		if (!Uri.TryCreate(s.Trim(), UriKind.Absolute, out Uri result) || (!(result.Scheme == Uri.UriSchemeHttps) && !(result.Scheme == Uri.UriSchemeHttp)) || string.IsNullOrEmpty(result.Host))
		{
			return null;
		}
		return result.AbsoluteUri;
	}

	public static bool OpenUrl(string url)
	{
		try
		{
			string text = HttpUrl(url);
			if (text == null)
			{
				return false;
			}
			return ShellLaunch.Open(text);
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.OpenUrl", ex);
			return false;
		}
	}

	public static string AppVersion()
	{
		try
		{
			Version version = Assembly.GetExecutingAssembly().GetName().Version;
			return (version == null) ? "0.0.0" : (version.Major + "." + version.Minor + "." + version.Build);
		}
		catch (Exception)
		{
			return "0.0.0";
		}
	}

	private static MachineInfo ReadMachineInfo()
	{
		MachineInfo machineInfo = new MachineInfo
		{
			Os = "Windows",
			Cpu = "",
			Model = "",
			RamGb = 0.0
		};
		try
		{
			int build = Environment.OSVersion.Version.Build;
			machineInfo.Os = ((build >= 22000) ? "Windows 11" : "Windows 10") + " (build " + build + ")";
		}
		catch (Exception ex)
		{
			Diag.Silent("AppTelemetryService.Catch", ex);
		}
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("HARDWARE\\DESCRIPTION\\System\\CentralProcessor\\0");
			machineInfo.Cpu = Regex.Replace(((registryKey?.GetValue("ProcessorNameString") as string) ?? "").Trim(), "\\s+", " ");
		}
		catch (Exception ex2)
		{
			Diag.Silent("Telemetry.Cpu", ex2);
		}
		try
		{
			using RegistryKey registryKey2 = Registry.LocalMachine.OpenSubKey("HARDWARE\\DESCRIPTION\\System\\BIOS");
			string text = ((registryKey2?.GetValue("SystemManufacturer") as string) ?? "").Trim();
			string text2 = ((registryKey2?.GetValue("SystemProductName") as string) ?? "").Trim();
			machineInfo.Model = (text + " " + text2).Trim();
		}
		catch (Exception ex3)
		{
			Diag.Silent("Telemetry.Model", ex3);
		}
		try
		{
			MEMORYSTATUSEX lpBuffer = new MEMORYSTATUSEX
			{
				dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX))
			};
			if (GlobalMemoryStatusEx(ref lpBuffer))
			{
				machineInfo.RamGb = Math.Round((double)lpBuffer.ullTotalPhys / 1073741824.0, 1);
			}
		}
		catch (Exception ex4)
		{
			Diag.Silent("Telemetry.Ram", ex4);
		}
		return machineInfo;
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

	public static void TrackFeature(string key)
	{
		try
		{
			string text = SyncWire.FeatureEvent(key);
			if (text != null && FeatThrottle.ShouldSend(text, Environment.TickCount64))
			{
				Enqueue(text, 0);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.TrackFeature", ex);
		}
	}

	public static void TrackDownload(string slug, string host)
	{
		try
		{
			string text = SyncWire.DownloadEvent(slug, host);
			if (text != null)
			{
				Enqueue(text, 0);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.TrackDownload", ex);
		}
	}

	public static void TrackInstall(string slug, bool ok)
	{
		try
		{
			string text = SyncWire.InstallEvent(slug, ok);
			if (text != null)
			{
				Enqueue(text, 0);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.TrackInstall", ex);
		}
	}

	public static void TrackPrinterDriver(string drvId, bool downloaded, bool fromMirror, bool installed)
	{
		try
		{
			string text = SyncWire.DriverDownloadEvent(drvId, downloaded, fromMirror);
			if (text != null)
			{
				Enqueue(text, 0);
				if (downloaded)
				{
					Enqueue(SyncWire.DriverInstallEvent(drvId, installed), 0);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.TrackPrinterDriver", ex);
		}
	}

	public static void TrackOfficeInstall(OfficeInstallRequest req, OfficeRunResult r)
	{
		if (req?.Product != null && !req.DownloadOnly && r != null && r.Error != OfficeErrorCode.Cancelled)
		{
			TrackInstall("office." + req.Product.Key, r.Error == OfficeErrorCode.None && r.Installed);
		}
	}

	public static void HookWindowOpens()
	{
		if (Interlocked.Exchange(ref _winHooked, 1) == 1)
		{
			return;
		}
		EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, (RoutedEventHandler)((object s, RoutedEventArgs e) =>
		{
			if (s is Window window && e.OriginalSource == window)
			{
				string name = window.GetType().Name;
				if (TrackedWindows.Contains(name))
				{
					TrackFeature("win." + (name.EndsWith("Window", StringComparison.Ordinal) ? name.Substring(0, name.Length - 6) : name));
				}
			}
		}));
	}

	private static FbState FbLoad()
	{
		try
		{
			if (File.Exists(FbStatePath))
			{
				FbState fbState = JsonSerializer.Deserialize<FbState>(File.ReadAllText(FbStatePath, Encoding.UTF8));
				if (fbState != null)
				{
					FbState fbState2 = fbState;
					if (fbState2.Sent == null)
					{
						List<DateTime> list = (fbState2.Sent = new List<DateTime>());
					}
					return fbState;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Feedback.LoadState", ex);
		}
		return new FbState();
	}

	private static void FbSave(FbState s)
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(FbStatePath));
			File.WriteAllText(FbStatePath + ".tmp", JsonSerializer.Serialize(s), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			File.Move(FbStatePath + ".tmp", FbStatePath, overwrite: true);
		}
		catch (Exception ex)
		{
			Diag.Silent("Feedback.SaveState", ex);
		}
	}

	public static int FeedbackWaitSeconds(out int dailyLeft)
	{
		dailyLeft = int.MaxValue;
		if (!FeedbackLimitEnabled)
		{
			return 0;
		}
		lock (FbLock)
		{
			FbState fbState = FbLoad();
			DateTime now = DateTime.UtcNow;
			fbState.Sent.RemoveAll((DateTime t) => (now - t).TotalHours > 24.0);
			dailyLeft = Math.Max(0, 8 - fbState.Sent.Count);
			if (dailyLeft == 0)
			{
				DateTime dateTime = fbState.Sent[0];
				foreach (DateTime item in fbState.Sent)
				{
					if (item < dateTime)
					{
						dateTime = item;
					}
				}
				return (int)Math.Ceiling(Math.Max(1.0, (dateTime.AddHours(24.0) - now).TotalSeconds));
			}
			if (fbState.Sent.Count == 0)
			{
				return 0;
			}
			DateTime dateTime2 = fbState.Sent[0];
			foreach (DateTime item2 in fbState.Sent)
			{
				if (item2 > dateTime2)
				{
					dateTime2 = item2;
				}
			}
			double num = 60.0 - (now - dateTime2).TotalSeconds;
			return (num > 0.0) ? ((int)Math.Ceiling(num)) : 0;
		}
	}

	private static void FbMarkSent()
	{
		lock (FbLock)
		{
			FbState fbState = FbLoad();
			fbState.Sent.RemoveAll((DateTime t) => (DateTime.UtcNow - t).TotalHours > 24.0);
			fbState.Sent.Add(DateTime.UtcNow);
			FbSave(fbState);
		}
	}

	private static async Task<(int Code, JsonDocument Doc)> FbSendAsync(HttpMethod method, string query, object body, CancellationToken ct)
	{
		if (string.IsNullOrEmpty(FeedbackUrl))
		{
			return (Code: 0, Doc: null);
		}
		using HttpRequestMessage req = WithId(new HttpRequestMessage(method, FeedbackUrl + query));
		if (body != null)
		{
			req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
		}
		using HttpResponseMessage resp = await SpecsHttp.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
		byte[] array = await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		JsonDocument item = null;
		if (array.Length != 0 && array.Length < 524288)
		{
			try
			{
				item = JsonDocument.Parse(array);
			}
			catch (JsonException)
			{
				item = null;
			}
		}
		return (Code: (int)resp.StatusCode, Doc: item);
	}

	public static Task<FeedbackResult> SubmitFeedbackAsync(string kind, string title, string body, string email, bool includeSystem, string captchaToken, string captchaAnswer, CancellationToken ct)
	{
		return SubmitFeedbackAsync(kind, title, body, email, includeSystem, captchaToken, captchaAnswer, null, ct);
	}

	public static async Task<FeedbackResult> SubmitFeedbackAsync(string kind, string title, string body, string email, bool includeSystem, string captchaToken, string captchaAnswer, IReadOnlyList<FeedbackImage> images, CancellationToken ct)
	{
		if (FeedbackWaitSeconds(out var dailyLeft) > 0)
		{
			return new FeedbackResult
			{
				Error = ((dailyLeft == 0) ? "daily_limit" : "cooldown")
			};
		}
		try
		{
			Dictionary<string, object> dictionary = new Dictionary<string, object>
			{
				["installation_id"] = InstallationId,
				["kind"] = kind,
				["title"] = (title ?? "").Trim(),
				["body"] = (body ?? "").Trim(),
				["contact_email"] = (email ?? "").Trim(),
				["include_system"] = includeSystem,
				["lang"] = (LanguageManager.IsEnglish ? "en" : "vi"),
				["app_version"] = AppVersion(),
				["captcha_token"] = captchaToken ?? "",
				["captcha_answer"] = (captchaAnswer ?? "").Trim()
			};
			if (images != null && images.Count > 0)
			{
				List<Dictionary<string, string>> list = new List<Dictionary<string, string>>();
				long num = 0L;
				foreach (FeedbackImage image in images)
				{
					if (image?.Data != null && image.Data.Length != 0 && image.Data.Length <= 1572864)
					{
						num += image.Data.Length;
						if (num > 4194304 || list.Count >= 3)
						{
							break;
						}
						list.Add(new Dictionary<string, string>
						{
							["name"] = image.Name ?? "",
							["data"] = Convert.ToBase64String(image.Data)
						});
					}
				}
				if (list.Count > 0)
				{
					dictionary["images"] = list;
				}
			}
			var (num2, jsonDocument) = await FbSendAsync(HttpMethod.Post, "?action=submit", dictionary, ct).ConfigureAwait(continueOnCapturedContext: false);
			using (jsonDocument)
			{
				JsonElement? jsonElement = jsonDocument?.RootElement;
				if (jsonElement.HasValue && jsonElement.Value.ValueKind == JsonValueKind.Object && jsonElement.Value.TryGetProperty("ok", out var value) && value.ValueKind == JsonValueKind.True)
				{
					FbMarkSent();
					int id = ((jsonElement.Value.TryGetProperty("id", out var value2) && value2.TryGetInt32(out var value3)) ? value3 : 0);
					return new FeedbackResult
					{
						Ok = true,
						Id = id
					};
				}
				string error = ((jsonElement.HasValue && jsonElement.Value.ValueKind == JsonValueKind.Object && jsonElement.Value.TryGetProperty("error", out var value4) && value4.ValueKind == JsonValueKind.String) ? value4.GetString() : ("http_" + num2.ToString(CultureInfo.InvariantCulture)));
				return new FeedbackResult
				{
					Error = error
				};
			}
		}
		catch (OperationCanceledException)
		{
			return new FeedbackResult
			{
				Error = "network"
			};
		}
		catch (HttpRequestException)
		{
			return new FeedbackResult
			{
				Error = "network"
			};
		}
		catch (Exception ex3)
		{
			Diag.Silent("Feedback.Submit", ex3);
			return new FeedbackResult
			{
				Error = "network"
			};
		}
	}

	public static async Task<FeedbackCaptcha> GetFeedbackCaptchaAsync(CancellationToken ct)
	{
		try
		{
			var (num, jsonDocument) = await FbSendAsync(HttpMethod.Get, "?action=captcha&installation_id=" + Uri.EscapeDataString(InstallationId), null, ct).ConfigureAwait(continueOnCapturedContext: false);
			using (jsonDocument)
			{
				if (num != 200 || jsonDocument == null || jsonDocument.RootElement.ValueKind != JsonValueKind.Object)
				{
					return null;
				}
				JsonElement rootElement = jsonDocument.RootElement;
				string text = ((rootElement.TryGetProperty("token", out var value) && value.ValueKind == JsonValueKind.String) ? (value.GetString() ?? "") : "");
				if (text.Length == 0)
				{
					return null;
				}
				FeedbackCaptcha feedbackCaptcha = new FeedbackCaptcha
				{
					Token = text
				};
				if (rootElement.TryGetProperty("image", out var value2) && value2.ValueKind == JsonValueKind.String)
				{
					try
					{
						feedbackCaptcha.Image = Convert.FromBase64String(value2.GetString() ?? "");
					}
					catch (FormatException)
					{
						feedbackCaptcha.Image = null;
					}
				}
				if (rootElement.TryGetProperty("question", out var value3) && value3.ValueKind == JsonValueKind.String)
				{
					feedbackCaptcha.Question = value3.GetString() ?? "";
				}
				return (feedbackCaptcha.Image != null || feedbackCaptcha.Question.Length > 0) ? feedbackCaptcha : null;
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("Feedback.Captcha", ex2);
			return null;
		}
	}

	private static List<FeedbackItem> FbParseItems(JsonDocument doc)
	{
		List<FeedbackItem> list = new List<FeedbackItem>();
		if (doc == null || doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("items", out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return null;
		}
		foreach (JsonElement item in value.EnumerateArray())
		{
			JsonElement it = item;
			list.Add(new FeedbackItem
			{
				Id = ((it.TryGetProperty("id", out var value2) && value2.TryGetInt32(out var value3)) ? value3 : 0),
				Kind = s("kind"),
				Title = s("title"),
				Body = s("body"),
				Status = s("status"),
				DoneIn = s("done_in"),
				Reply = s("reply"),
				ReplyAt = d("reply_at"),
				CreatedAt = d("created_at"),
				Votes = ((it.TryGetProperty("votes", out var value4) && value4.TryGetInt32(out var value5)) ? value5 : 0),
				Voted = (it.TryGetProperty("voted", out var value6) && value6.ValueKind == JsonValueKind.True),
				IsPublic = (it.TryGetProperty("is_public", out var value7) && value7.ValueKind == JsonValueKind.True)
			});
			DateTimeOffset? d(string k)
			{
				if (!DateTimeOffset.TryParse(s(k), CultureInfo.InvariantCulture, DateTimeStyles.None, out var result))
				{
					return null;
				}
				return result;
			}
			string s(string k)
			{
				if (!it.TryGetProperty(k, out var value8) || value8.ValueKind != JsonValueKind.String)
				{
					return "";
				}
				return value8.GetString() ?? "";
			}
		}
		return list;
	}

	public static async Task<List<FeedbackItem>> GetMyFeedbackAsync(CancellationToken ct)
	{
		try
		{
			var (num, jsonDocument) = await FbSendAsync(HttpMethod.Get, "?action=mine&installation_id=" + Uri.EscapeDataString(InstallationId), null, ct).ConfigureAwait(continueOnCapturedContext: false);
			using (jsonDocument)
			{
				return (num == 200) ? FbParseItems(jsonDocument) : null;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Feedback.Mine", ex);
			return null;
		}
	}

	public static async Task<List<FeedbackItem>> GetPublicFeedbackAsync(CancellationToken ct)
	{
		try
		{
			var (num, jsonDocument) = await FbSendAsync(HttpMethod.Get, "?action=public&installation_id=" + Uri.EscapeDataString(InstallationId), null, ct).ConfigureAwait(continueOnCapturedContext: false);
			using (jsonDocument)
			{
				return (num == 200) ? FbParseItems(jsonDocument) : null;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Feedback.Public", ex);
			return null;
		}
	}

	public static async Task<int> VoteFeedbackAsync(int id, bool vote, CancellationToken ct)
	{
		try
		{
			var (num, jsonDocument) = await FbSendAsync(HttpMethod.Post, "?action=vote", new Dictionary<string, object>
			{
				["installation_id"] = InstallationId,
				["feedback_id"] = id,
				["vote"] = vote
			}, ct).ConfigureAwait(continueOnCapturedContext: false);
			using (jsonDocument)
			{
				if (num != 200 || jsonDocument == null)
				{
					return -1;
				}
				JsonElement value;
				int value2;
				return (jsonDocument.RootElement.TryGetProperty("votes", out value) && value.TryGetInt32(out value2)) ? value2 : (-1);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Feedback.Vote", ex);
			return -1;
		}
	}

	public static void MarkFeedbackRepliesSeen(IEnumerable<FeedbackItem> items)
	{
		DateTime dateTime = DateTime.MinValue;
		if (items != null)
		{
			foreach (FeedbackItem item in items)
			{
				if (item.ReplyAt.HasValue && item.ReplyAt.Value.UtcDateTime > dateTime)
				{
					dateTime = item.ReplyAt.Value.UtcDateTime;
				}
			}
		}
		lock (FbLock)
		{
			FbState fbState = FbLoad();
			if (dateTime > fbState.LastSeenReplyUtc)
			{
				fbState.LastSeenReplyUtc = dateTime;
				FbSave(fbState);
			}
		}
		SetUnread(v: false);
	}

	private static void SetUnread(bool v)
	{
		if (_fbUnread != v)
		{
			_fbUnread = v;
			Raise(FeedbackRepliesChanged, v, "Feedback.RepliesChanged");
		}
	}

	private static void KickFeedbackCheck(CancellationToken ct)
	{
		if (Environment.TickCount64 < Interlocked.Read(in _fbNextTick) || Interlocked.CompareExchange(ref _fbBusy, 1, 0) != 0)
		{
			return;
		}
		Interlocked.Exchange(ref _fbNextTick, Environment.TickCount64 + 600000);
		Task.Run(async () =>
		{
			try
			{
				bool flag;
				DateTime seen;
				lock (FbLock)
				{
					FbState fbState = FbLoad();
					flag = fbState.Sent.Count > 0 || fbState.LastSeenReplyUtc > DateTime.MinValue || File.Exists(FbStatePath);
					seen = fbState.LastSeenReplyUtc;
				}
				if (flag)
				{
					List<FeedbackItem> list = await GetMyFeedbackAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
					if (list != null)
					{
						bool unread = false;
						foreach (FeedbackItem item in list)
						{
							if (item.ReplyAt.HasValue && item.ReplyAt.Value.UtcDateTime > seen && !string.IsNullOrEmpty(item.Reply))
							{
								unread = true;
							}
						}
						SetUnread(unread);
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("Feedback.Check", ex);
			}
			finally
			{
				Interlocked.Exchange(ref _fbBusy, 0);
			}
		});
	}

	public static bool ReportMissing(string kind, string name, string hint)
	{
		try
		{
			if (!string.IsNullOrWhiteSpace(kind) && !string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(hint))
			{
				string text = Regex.Replace(hint.Trim(), "[^\\p{L}\\p{N}\\s\\-_.|x()]", "");
				if (text.Length > 160)
				{
					text = text.Substring(0, 160);
				}
				string text2 = name.Trim();
				if (text2.Length > 200)
				{
					text2 = text2.Substring(0, 200);
				}
				MissingHints[kind + "|" + text2] = text;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("HwDb.ReportMissingHint", ex);
		}
		return ReportMissing(kind, name);
	}

	public static bool ReportMissing(string kind, string name)
	{
		try
		{
			if (AppSettings.TelemetryConsent != "1")
			{
				return false;
			}
			if (string.IsNullOrWhiteSpace(kind) || string.IsNullOrWhiteSpace(name))
			{
				return false;
			}
			name = name.Trim();
			if (name.Length > 200)
			{
				name = name.Substring(0, 200);
			}
			if (!MissingSeen.TryAdd(kind + "|" + name, 0))
			{
				return false;
			}
			if (AlreadyReported(kind, name))
			{
				return false;
			}
			if (MissingQueue.Count >= 100)
			{
				return false;
			}
			MissingQueue.Enqueue(new KeyValuePair<string, string>(kind, name));
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("HwDb.ReportMissing", ex);
			return false;
		}
	}

	public static void SyncHardwareDataNow()
	{
		try
		{
			CancellationTokenSource cts = _cts;
			if (cts != null)
			{
				Interlocked.Exchange(ref _hwDbNextTick, 0L);
				KickHwDbSync(cts.Token);
				if (HasPendingGpuReports())
				{
					SyncGpuSpecsNow();
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("HwDb.SyncNow", ex);
		}
	}

	private static void KickHwDbSync(CancellationToken ct)
	{
		InitLocalHwDbState();
		KickSearchRulesSync();
		bool due = Environment.TickCount64 >= Interlocked.Read(in _hwDbNextTick);
		if ((!due && MissingQueue.IsEmpty && HealQueue.IsEmpty) || Interlocked.CompareExchange(ref _hwDbBusy, 1, 0) != 0)
		{
			return;
		}
		Task.Run(async () =>
		{
			bool ok = true;
			try
			{
				if (due)
				{
					try
					{
						ok = await SyncHwDbAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
						if (ok)
						{
							SaveLastCheck();
						}
					}
					catch (OperationCanceledException) when (!ct.IsCancellationRequested)
					{
						ok = false;
						Diag.WarnThrottled("HwDb.Manifest", "Tải manifest dữ liệu phần cứng thất bại: hết giờ chờ máy chủ");
					}
					catch (Exception ex2) when (!(ex2 is OperationCanceledException))
					{
						ok = false;
						Diag.WarnThrottled("HwDb.Manifest", "Tải manifest dữ liệu phần cứng thất bại: " + Diag.Reason(ex2), ex2);
					}
				}
				await FlushMissingAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
				await FlushHealAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException)
			{
				if (!ct.IsCancellationRequested)
				{
					ok = false;
				}
			}
			catch (Exception ex4)
			{
				ok = false;
				Diag.Silent("HwDb.Sync", ex4);
			}
			finally
			{
				if (due)
				{
					Interlocked.Exchange(ref _hwDbNextTick, Environment.TickCount64 + (ok ? 21600000 : 1800000));
				}
				Interlocked.Exchange(ref _hwDbBusy, 0);
			}
		});
	}

	private static async Task<bool> SyncHwDbAsync(CancellationToken ct)
	{
		if (string.IsNullOrEmpty(HwDbUrl))
		{
			return false;
		}
		int version;
		string json;
		using (HttpRequestMessage req = WithId(new HttpRequestMessage(HttpMethod.Get, HwDbUrl + "?action=manifest")))
		{
			using HttpResponseMessage resp = await SpecsHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (!resp.IsSuccessStatusCode)
			{
				version = (int)resp.StatusCode;
				Diag.WarnThrottled("HwDb.Manifest", "Tải manifest dữ liệu phần cứng thất bại: HTTP " + version);
				return false;
			}
			byte[] array = await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
			if (array.Length == 0 || array.Length > 65536)
			{
				return false;
			}
			json = Encoding.UTF8.GetString(array);
		}
		List<(string, string, int, long)> list = new List<(string, string, int, long)>();
		using (JsonDocument jsonDocument = JsonDocument.Parse(json))
		{
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.ValueKind != JsonValueKind.Object || !rootElement.TryGetProperty("ok", out var value) || value.ValueKind != JsonValueKind.True)
			{
				return false;
			}
			if (!rootElement.TryGetProperty("datasets", out var value2) || value2.ValueKind != JsonValueKind.Array)
			{
				return true;
			}
			List<KeyValuePair<string, string>> list2 = new List<KeyValuePair<string, string>>();
			foreach (JsonElement item2 in value2.EnumerateArray())
			{
				string text = ((item2.TryGetProperty("name", out var value3) && value3.ValueKind == JsonValueKind.String) ? value3.GetString() : null);
				if (text != null && item2.TryGetProperty("confidence", out var value4) && value4.ValueKind == JsonValueKind.String)
				{
					list2.Add(new KeyValuePair<string, string>(text, value4.GetString()));
				}
				string text2 = ((item2.TryGetProperty("sha256", out var value5) && value5.ValueKind == JsonValueKind.String) ? value5.GetString() : null);
				int item = ((item2.TryGetProperty("version", out var value6) && value6.ValueKind == JsonValueKind.Number && value6.TryGetInt32(out var value7)) ? value7 : 0);
				long num = ((item2.TryGetProperty("bytes", out var value8) && value8.ValueKind == JsonValueKind.Number && value8.TryGetInt64(out var value9)) ? value9 : 0);
				if (text != null && text2 != null && text2.Length == 64 && Array.IndexOf(HwDbNames, text) >= 0 && num > 0 && num <= 8388608 && (!HwDbCache.TryGetMeta(text, out var sha, out version, out var _) || !string.Equals(sha, text2, StringComparison.OrdinalIgnoreCase)))
				{
					list.Add((text, text2.ToLowerInvariant(), item, num));
				}
			}
			if (list2.Count > 0)
			{
				HwDbCache.SetDatasetConfidence(list2);
			}
		}
		bool allOk = true;
		foreach (var w in list)
		{
			try
			{
				byte[] array2;
				using (HttpRequestMessage req = WithId(new HttpRequestMessage(HttpMethod.Get, HwDbUrl + "?action=file&name=" + Uri.EscapeDataString(w.Item1))))
				{
					using (HttpResponseMessage resp = await SpecsHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(continueOnCapturedContext: false))
					{
						if (!resp.IsSuccessStatusCode)
						{
							allOk = false;
							Diag.WarnThrottled("HwDb.Download", "Tải bộ dữ liệu \"" + w.Item1 + "\" thất bại: HTTP " + (int)resp.StatusCode);
							continue;
						}
						long? contentLength = resp.Content.Headers.ContentLength;
						if (contentLength.HasValue && contentLength.Value > 8388608)
						{
							allOk = false;
							continue;
						}
						array2 = await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
					}
					goto IL_0634;
				}
				IL_0634:
				if (array2.Length == 0 || (long)array2.Length > 8388608L || !string.Equals(HwDbCache.Sha256Hex(array2), w.Item2, StringComparison.Ordinal))
				{
					Diag.Silent("HwDb " + w.Item1 + ": SHA-256 không khớp manifest - bỏ qua");
					allOk = false;
					continue;
				}
				if (!ValidateDataset(w.Item1, array2, out var rows))
				{
					Diag.Silent("HwDb " + w.Item1 + ": nội dung không hợp lệ - giữ bản đang dùng");
					allOk = false;
					continue;
				}
				if (HwDbCache.Write(w.Item1, array2, w.Item2, w.Item3) == null)
				{
					allOk = false;
					continue;
				}
				ReloadDataset(w.Item1);
				Diag.Log("HwDb", "Info", "Đã cập nhật dữ liệu phần cứng \"" + w.Item1 + "\" v" + w.Item3 + " (" + rows + " dòng) từ máy chủ.");
				Raise(HardwareDataUpdated, w.Item1, "HwDb.Updated");
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex2)
			{
				allOk = false;
				Diag.WarnThrottled("HwDb.Download", "Tải bộ dữ liệu \"" + w.Item1 + "\" thất bại: " + Diag.Reason(ex2), ex2);
			}
		}
		return allOk;
	}

	private static bool ValidateDataset(string name, byte[] gz, out int rows)
	{
		rows = 0;
		switch (name)
		{
		case "cpu":
			rows = CpuOfficialDb.Validate(gz);
			return rows > 0;
		case "panel":
			rows = PanelSpecDb.Validate(gz);
			return rows > 0;
		case "disk":
		case "rampart":
		case "nafield":
			rows = GuessDb.Validate(gz);
			return rows > 0;
		default:
			try
			{
				(string[] Cols, List<string[]> Rows) tuple = HwDbCache.ParseTsvGz(gz);
				string[] item = tuple.Cols;
				List<string[]> item2 = tuple.Rows;
				rows = item2.Count;
				return name switch
				{
					"jep106" => Array.IndexOf(item, "Bank") >= 0 && Array.IndexOf(item, "Id") >= 0 && Array.IndexOf(item, "Name") >= 0 && rows >= 1500, 
					"pnp" => Array.IndexOf(item, "Code") >= 0 && Array.IndexOf(item, "Company") >= 0 && rows >= 1000, 
					"pciids" => Array.IndexOf(item, "Vendor") >= 0 && Array.IndexOf(item, "Device") >= 0 && Array.IndexOf(item, "DeviceName") >= 0 && rows >= 1000, 
					_ => false, 
				};
			}
			catch (Exception)
			{
				return false;
			}
		}
	}

	private static void ReloadDataset(string name)
	{
		if (name == null)
		{
			return;
		}
		switch (name.Length)
		{
		case 3:
			switch (name[0])
			{
			case 'c':
				if (name == "cpu")
				{
					CpuOfficialDb.Reload();
				}
				break;
			case 'p':
				if (name == "pnp")
				{
					PnpIdDb.Reload();
				}
				break;
			}
			break;
		case 6:
			switch (name[0])
			{
			case 'j':
				if (name == "jep106")
				{
					Jep106.Reload();
				}
				break;
			case 'p':
				if (name == "pciids")
				{
					PciIdsDb.Reload();
				}
				break;
			}
			break;
		case 7:
			switch (name[0])
			{
			case 'r':
				if (name == "rampart")
				{
					GuessDb.Reload("rampart");
				}
				break;
			case 'n':
				if (name == "nafield")
				{
					GuessDb.Reload("nafield");
				}
				break;
			}
			break;
		case 5:
			if (name == "panel")
			{
				PanelSpecDb.Reload();
			}
			break;
		case 4:
			if (name == "disk")
			{
				GuessDb.Reload("disk");
			}
			break;
		}
	}

	private static async Task FlushMissingAsync(CancellationToken ct)
	{
		if (string.IsNullOrEmpty(HwDbUrl) || Environment.TickCount64 < Interlocked.Read(in _reportNotBefore))
		{
			return;
		}
		List<KeyValuePair<string, string>> batch = new List<KeyValuePair<string, string>>();
		KeyValuePair<string, string> result;
		while (batch.Count < 20 && MissingQueue.TryDequeue(out result))
		{
			batch.Add(result);
		}
		if (batch.Count == 0)
		{
			return;
		}
		List<Dictionary<string, string>> list = new List<Dictionary<string, string>>();
		foreach (KeyValuePair<string, string> item in batch)
		{
			Dictionary<string, string> dictionary = new Dictionary<string, string>
			{
				["kind"] = item.Key,
				["name"] = item.Value
			};
			if (MissingHints.TryGetValue(item.Key + "|" + item.Value, out var value) && value.Length > 0)
			{
				dictionary["hint"] = value;
			}
			list.Add(dictionary);
		}
		string text = "";
		try
		{
			if (_info == null)
			{
				_info = ReadMachineInfo();
			}
			text = (_info?.Model ?? "").Trim();
			if (text.Length > 80)
			{
				text = text.Substring(0, 80);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AppTelemetryService.Catch", ex);
		}
		string s = JsonSerializer.Serialize(new Dictionary<string, object>
		{
			["items"] = list,
			["app"] = AppVersion(),
			["machine"] = text,
			["installation_id"] = InstallationId
		});
		bool sent = false;
		bool rejected = false;
		int pollAfter = 0;
		try
		{
			using HttpRequestMessage req = SignedPost(HwDbUrl, "action=report", Encoding.UTF8.GetBytes(s));
			using HttpResponseMessage resp = await SpecsHttp.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
			LearnClock(resp);
			if (!resp.IsSuccessStatusCode)
			{
				Diag.WarnThrottled("HwDb.Report", "Báo ô thiếu lên máy chủ thất bại: HTTP " + (int)resp.StatusCode);
			}
			if (resp.StatusCode == HttpStatusCode.TooManyRequests)
			{
				int num = SyncWire.RetryAfterSec(resp.Headers.RetryAfter?.Delta, resp.Headers.RetryAfter?.Date, DateTimeOffset.UtcNow);
				Interlocked.Exchange(ref _reportNotBefore, Environment.TickCount64 + (long)num * 1000L);
			}
			sent = resp.IsSuccessStatusCode;
			rejected = resp.StatusCode == HttpStatusCode.BadRequest;
			if (resp.IsSuccessStatusCode)
			{
				try
				{
					pollAfter = SyncWire.ReadPollAfterSec(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false));
				}
				catch (Exception ex2) when (!(ex2 is OperationCanceledException))
				{
					Diag.Silent("HwDb.ReportBody", ex2);
				}
			}
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception ex4)
		{
			Diag.WarnThrottled("HwDb.Report", "Báo ô thiếu lên máy chủ thất bại: " + Diag.Reason(ex4), ex4);
		}
		if (rejected)
		{
			return;
		}
		if (!sent)
		{
			foreach (KeyValuePair<string, string> item2 in batch)
			{
				if (MissingQueue.Count < 100)
				{
					MissingQueue.Enqueue(item2);
				}
			}
			return;
		}
		MarkReported(batch);
		ScheduleQuickRecheck(pollAfter);
	}

	public static void ReportHeal(string area, string problem, string action, bool fixedOk)
	{
		try
		{
			if (!string.IsNullOrWhiteSpace(problem) && HealQueue.Count < 20)
			{
				HealQueue.Enqueue(new HealMsg
				{
					Area = Cut(area, 20),
					Problem = Cut(problem, 250),
					Action = Cut(action, 250),
					Fixed = fixedOk
				});
				SyncHardwareDataNow();
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("HwDb.ReportHeal", ex);
		}
		static string Cut(string x, int n)
		{
			x = (x ?? "").Trim();
			if (x.Length <= n)
			{
				return x;
			}
			return x.Substring(0, n);
		}
	}

	private static async Task FlushHealAsync(CancellationToken ct)
	{
		if (string.IsNullOrEmpty(HwDbUrl) || AppSettings.TelemetryConsent != "1")
		{
			HealMsg result;
			while (HealQueue.TryDequeue(out result))
			{
			}
			return;
		}
		List<HealMsg> batch = new List<HealMsg>();
		HealMsg result2;
		while (batch.Count < 10 && HealQueue.TryDequeue(out result2))
		{
			batch.Add(result2);
		}
		if (batch.Count == 0)
		{
			return;
		}
		string value = "";
		try
		{
			value = Collector.LastQuickSpecs?.ModelName ?? "";
		}
		catch (Exception ex)
		{
			Diag.Silent("AppTelemetryService.Catch", ex);
		}
		List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
		foreach (HealMsg item in batch)
		{
			list.Add(new Dictionary<string, object>
			{
				["area"] = item.Area,
				["problem"] = item.Problem,
				["action"] = item.Action,
				["fixed"] = item.Fixed
			});
		}
		string content = JsonSerializer.Serialize(new Dictionary<string, object>
		{
			["items"] = list,
			["machine"] = value,
			["app"] = AppVersion()
		});
		bool sent = false;
		try
		{
			using HttpRequestMessage req = WithId(new HttpRequestMessage(HttpMethod.Post, HwDbUrl + "?action=heal")
			{
				Content = new StringContent(content, Encoding.UTF8, "application/json")
			});
			using HttpResponseMessage httpResponseMessage = await SpecsHttp.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
			sent = httpResponseMessage.IsSuccessStatusCode || httpResponseMessage.StatusCode == HttpStatusCode.BadRequest;
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception ex3)
		{
			Diag.Silent("HwDb.Heal", ex3);
		}
		if (sent)
		{
			return;
		}
		foreach (HealMsg item2 in batch)
		{
			if (HealQueue.Count < 20)
			{
				HealQueue.Enqueue(item2);
			}
		}
	}

	private static string DatasetOfKind(string kind)
	{
		return HwDbReportKinds.DatasetOf(kind);
	}

	private static string CurrentSha(string kind)
	{
		try
		{
			string text = DatasetOfKind(kind);
			if (text == "gpu_specs")
			{
				return GpuSpecsSignature();
			}
			string sha;
			int version;
			string dir;
			return HwDbCache.TryGetMeta(text, out sha, out version, out dir) ? sha : "";
		}
		catch (Exception)
		{
			return "";
		}
	}

	private static string GpuSpecsSignature()
	{
		string etag = null;
		string jsonSourcePath = GpuSpecsDb.JsonSourcePath;
		if (jsonSourcePath != null)
		{
			try
			{
				ReadSpecsMeta(jsonSourcePath, out etag, out var _, out var _);
			}
			catch (Exception)
			{
				etag = null;
			}
		}
		return "gs:" + etag + "|" + GpuSpecsDb.JsonRecordCount.ToString(CultureInfo.InvariantCulture) + "|" + GpuSpecsDb.JsonVersion;
	}

	private static bool HasPendingGpuReports()
	{
		try
		{
			Dictionary<string, ReportedEntry> dictionary = Reported();
			long num = DateTimeOffset.UtcNow.AddDays(-2.0).ToUnixTimeSeconds();
			string b = GpuSpecsSignature();
			lock (ReportedLock)
			{
				foreach (KeyValuePair<string, ReportedEntry> item in dictionary)
				{
					if (item.Value.At >= num && item.Key.StartsWith("gpu|", StringComparison.OrdinalIgnoreCase) && string.Equals(item.Value.Sha, b, StringComparison.OrdinalIgnoreCase))
					{
						return true;
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("HwDb.PendingGpu", ex);
		}
		return false;
	}

	private static Dictionary<string, ReportedEntry> Reported()
	{
		lock (ReportedLock)
		{
			if (_reported != null)
			{
				return _reported;
			}
			_reported = new Dictionary<string, ReportedEntry>(StringComparer.OrdinalIgnoreCase);
			try
			{
				string text = HwDbCache.ReadState("reported.json");
				if (!string.IsNullOrWhiteSpace(text))
				{
					Dictionary<string, ReportedEntry> dictionary = JsonSerializer.Deserialize<Dictionary<string, ReportedEntry>>(text);
					long num = DateTimeOffset.UtcNow.AddDays(-30.0).ToUnixTimeSeconds();
					if (dictionary != null)
					{
						foreach (KeyValuePair<string, ReportedEntry> item in dictionary)
						{
							if (item.Value != null && item.Value.At > num)
							{
								_reported[item.Key] = item.Value;
							}
						}
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("HwDb.ReportedLoad", ex);
			}
			return _reported;
		}
	}

	private static bool AlreadyReported(string kind, string name)
	{
		try
		{
			Dictionary<string, ReportedEntry> dictionary = Reported();
			lock (ReportedLock)
			{
				if (!dictionary.TryGetValue(kind + "|" + name, out var value))
				{
					return false;
				}
				if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() - value.At > 604800)
				{
					return false;
				}
				return string.Equals(value.Sha, CurrentSha(kind), StringComparison.OrdinalIgnoreCase);
			}
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static void MarkReported(IEnumerable<KeyValuePair<string, string>> items)
	{
		try
		{
			Dictionary<string, ReportedEntry> dictionary = Reported();
			string text;
			lock (ReportedLock)
			{
				long at = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
				foreach (KeyValuePair<string, string> item in items)
				{
					dictionary[item.Key + "|" + item.Value] = new ReportedEntry
					{
						Sha = CurrentSha(item.Key),
						At = at
					};
				}
				if (dictionary.Count > 400)
				{
					foreach (string item2 in (from x in dictionary.OrderBy((KeyValuePair<string, ReportedEntry> x) => x.Value.At).Take(dictionary.Count - 400)
						select x.Key).ToList())
					{
						dictionary.Remove(item2);
					}
				}
				text = JsonSerializer.Serialize(dictionary);
			}
			HwDbCache.WriteState("reported.json", text);
		}
		catch (Exception ex)
		{
			Diag.Silent("HwDb.ReportedSave", ex);
		}
	}

	private static bool HasPendingReports()
	{
		try
		{
			Dictionary<string, ReportedEntry> dictionary = Reported();
			long num = DateTimeOffset.UtcNow.AddDays(-2.0).ToUnixTimeSeconds();
			lock (ReportedLock)
			{
				foreach (KeyValuePair<string, ReportedEntry> item in dictionary)
				{
					if (item.Value.At >= num)
					{
						int num2 = item.Key.IndexOf('|');
						if (num2 > 0 && string.Equals(item.Value.Sha, CurrentSha(item.Key.Substring(0, num2)), StringComparison.OrdinalIgnoreCase))
						{
							return true;
						}
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AppTelemetryService.Catch", ex);
		}
		return false;
	}

	private static void InitLocalHwDbState()
	{
		if (Interlocked.Exchange(ref _localInit, 1) != 0)
		{
			return;
		}
		try
		{
			string text = HwDbCache.ReadState("hwdb_check.txt");
			if (text != null && long.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
			{
				long num = (DateTimeOffset.UtcNow.ToUnixTimeSeconds() - result) * 1000;
				if (num >= 0 && num < 21600000 && !HasPendingReports())
				{
					Interlocked.Exchange(ref _hwDbNextTick, Environment.TickCount64 + (21600000 - num));
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("HwDb.LocalInit", ex);
		}
	}

	private static void SaveLastCheck()
	{
		HwDbCache.WriteState("hwdb_check.txt", DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
	}

	private static void ScheduleQuickRecheck(int pollAfterSec = 0)
	{
		int first = ((pollAfterSec > 0) ? pollAfterSec : 60);
		if (Interlocked.Exchange(ref _quickRecheck, 1) != 0)
		{
			return;
		}
		CancellationTokenSource cts = _cts;
		if (cts == null)
		{
			Interlocked.Exchange(ref _quickRecheck, 0);
			return;
		}
		CancellationToken ct = cts.Token;
		Task.Run(async () =>
		{
			try
			{
				int[] array = new int[3] { first, 120, 180 };
				for (int i = 0; i < array.Length; i++)
				{
					await Task.Delay(array[i] * 1000, ct).ConfigureAwait(continueOnCapturedContext: false);
					if (!HasPendingReports())
					{
						break;
					}
					SyncHardwareDataNow();
				}
			}
			catch (OperationCanceledException ex)
			{
				Diag.Silent("AppTelemetryService.Catch", ex);
			}
			catch (Exception ex2)
			{
				Diag.Silent("HwDb.QuickRecheck", ex2);
			}
			finally
			{
				Interlocked.Exchange(ref _quickRecheck, 0);
			}
		});
	}

	private static string MachineHash()
	{
		if (_machineHash != null)
		{
			return _machineHash;
		}
		string uuid = "";
		string serial = "";
		try
		{
			uuid = Wmi.First("Win32_ComputerSystemProduct", "root\\cimv2", null, "Telemetry", "UUID")?.S("UUID") ?? "";
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.MachineUuid", ex);
		}
		try
		{
			serial = Wmi.First("Win32_BIOS", "root\\cimv2", null, "Telemetry", "SerialNumber")?.S("SerialNumber") ?? "";
		}
		catch (Exception ex2)
		{
			Diag.Silent("Telemetry.MachineSerial", ex2);
		}
		if (_info == null)
		{
			_info = ReadMachineInfo();
		}
		return _machineHash = InstallEventLogic.ComputeMachineHash(uuid, serial, _info.Model);
	}

	private static void NoteSelfUpdateOnce()
	{
		if (_selfUpdateChecked)
		{
			return;
		}
		_selfUpdateChecked = true;
		try
		{
			string text = AppVersion();
			string text2 = (File.Exists(LastRunVersionPath) ? File.ReadAllText(LastRunVersionPath, Encoding.ASCII).Trim() : "");
			bool installerSeedPresent = File.Exists(InstallSeedPath) && new FileInfo(InstallSeedPath).Length > 0;
			if (InstallEventLogic.ShouldRecordSelfUpdate(text2, text, installerSeedPresent))
			{
				File.AppendAllText(InstallSeedPath, InstallEventLogic.FormatSeedLine("update", text2, DateTime.Now) + "\r\n", Encoding.ASCII);
			}
			if (text2 != text)
			{
				Directory.CreateDirectory(AppPaths.Common);
				File.WriteAllText(LastRunVersionPath, text, Encoding.ASCII);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.SelfUpdate", ex);
		}
	}

	private static void WriteInstallInfo(Utf8JsonWriter w)
	{
		w.WriteNumber("ie", 1);
		w.WriteString("client_time", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
		string text = MachineHash();
		if (text.Length > 0)
		{
			w.WriteString("machine_hash", text);
		}
		lock (SeedLock)
		{
			_seedSent = null;
			NoteSelfUpdateOnce();
			List<InstallEventLogic.SeedEvent> list = new List<InstallEventLogic.SeedEvent>();
			List<KeyValuePair<string, string>> list2 = new List<KeyValuePair<string, string>>();
			string[] array = new string[2] { UninstallPendingPath, InstallSeedPath };
			foreach (string text2 in array)
			{
				try
				{
					if (File.Exists(text2))
					{
						string text3 = File.ReadAllText(text2, Encoding.UTF8);
						List<InstallEventLogic.SeedEvent> list3 = InstallEventLogic.ParseSeed(text3);
						if (list3.Count == 0)
						{
							CutSent(text2, text3);
						}
						else if (list.Count + list3.Count <= 20)
						{
							list.AddRange(list3);
							list2.Add(new KeyValuePair<string, string>(text2, text3));
						}
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("Telemetry.InstallSeed", ex);
				}
			}
			if (list.Count == 0)
			{
				return;
			}
			w.WriteStartArray("install_events");
			foreach (InstallEventLogic.SeedEvent item in list)
			{
				w.WriteStartObject();
				w.WriteString("kind", item.Kind);
				w.WriteString((item.Kind == "uninstall") ? "version" : "prev_version", item.Version);
				w.WriteString("at", item.At);
				w.WriteEndObject();
			}
			w.WriteEndArray();
			_seedSent = list2;
		}
	}

	private static void OnInstallInfoSent(string json)
	{
		lock (SeedLock)
		{
			List<KeyValuePair<string, string>> seedSent = _seedSent;
			_seedSent = null;
			if (seedSent == null || !InstallEventLogic.IsInstallEventsAck(json))
			{
				return;
			}
			foreach (KeyValuePair<string, string> item in seedSent)
			{
				CutSent(item.Key, item.Value);
			}
		}
	}

	private static void CutSent(string path, string sentText)
	{
		try
		{
			string text = InstallEventLogic.RemoveSent(File.ReadAllText(path, Encoding.UTF8), sentText);
			if (text != null)
			{
				if (text.Length == 0)
				{
					File.Delete(path);
				}
				else
				{
					File.WriteAllText(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.InstallSeedCut", ex);
		}
	}

	private static void MirrorConsent(string consent)
	{
		if (consent == null)
		{
			consent = "";
		}
		if (consent == _consentMirrored)
		{
			return;
		}
		try
		{
			Directory.CreateDirectory(AppPaths.Common);
			File.WriteAllText(ConsentMirrorPath, consent, Encoding.ASCII);
			_consentMirrored = consent;
		}
		catch (Exception ex)
		{
			Diag.Silent("Telemetry.ConsentMirror", ex);
		}
	}

	private static void HandleUnauthorized(HttpResponseMessage resp)
	{
		if (!LearnClock(resp))
		{
			Interlocked.Exchange(ref _syncApiDisabledUntil, Environment.TickCount64 + 1800000);
		}
	}

	public static void ForceOnlineRefresh()
	{
		_forceNext = true;
		Interlocked.Exchange(ref _syncApiDisabledUntil, 0L);
		Interlocked.Exchange(ref _panelBlockedUntil, 0L);
		Interlocked.Exchange(ref _rulesNextTick, 0L);
		Interlocked.Exchange(ref _panelCheckNextTick, 0L);
		KickSearchRulesSync(force: true);
		SyncHardwareDataNow();
	}

	public static void EndForcedCollection()
	{
		_forceNext = false;
	}

	private static void OnServerDataVersions(string pv, string rv)
	{
		try
		{
			if (!string.IsNullOrEmpty(pv))
			{
				string lastPanelVer = _lastPanelVer;
				_lastPanelVer = pv;
				if (lastPanelVer == null)
				{
					KickPanelCheck(force: false);
				}
				else if (!string.Equals(lastPanelVer, pv, StringComparison.Ordinal))
				{
					KickPanelCheckSoon();
				}
				if (!string.Equals(HwDbCache.PanelSeenVersion, pv, StringComparison.Ordinal))
				{
					KickPanelRevalidateSoon(pv);
				}
			}
			if (!string.IsNullOrEmpty(rv))
			{
				string lastRulesVer = _lastRulesVer;
				_lastRulesVer = rv;
				if (lastRulesVer != null && !string.Equals(lastRulesVer, rv, StringComparison.Ordinal))
				{
					KickSearchRulesSync(force: true);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Panel.Versions", ex);
		}
	}

	private static void KickPanelCheckSoon()
	{
		if (HwDbCache.PanelUnknownEntries().Count == 0 || Interlocked.CompareExchange(ref _panelCheckScheduled, 1, 0) != 0)
		{
			return;
		}
		int delay;
		lock (Jitter)
		{
			delay = Jitter.Next(3000, 45000);
		}
		long num = Interlocked.Read(in _panelCheckLastTick) + 90000 - Environment.TickCount64;
		if (num > delay)
		{
			delay = (int)Math.Min(num, 2147483647L);
		}
		Task.Run(async () =>
		{
			try
			{
				await Task.Delay(delay).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception ex)
			{
				Diag.Silent("Panel.CheckDelay", ex);
			}
			finally
			{
				Interlocked.Exchange(ref _panelCheckScheduled, 0);
			}
			KickPanelCheck(force: true);
		});
	}

	private static void KickPanelRevalidateSoon(string pv)
	{
		if (SyncApiDisabled || Environment.TickCount64 - Interlocked.Read(in _panelRevalidateLastTick) < 600000 || Interlocked.CompareExchange(ref _panelRevalidateScheduled, 1, 0) != 0)
		{
			return;
		}
		Interlocked.Exchange(ref _panelRevalidateLastTick, Environment.TickCount64);
		int delay;
		lock (Jitter)
		{
			delay = Jitter.Next(3000, 45000);
		}
		Task.Run(async () =>
		{
			_ = 1;
			try
			{
				await Task.Delay(delay).ConfigureAwait(continueOnCapturedContext: false);
				List<PanelCacheEntry> list = HwDbCache.PanelFoundEntries();
				if (AppSettings.TelemetryConsent != "1")
				{
					list.AddRange(HwDbCache.PanelUnknownEntries());
				}
				bool allOk = true;
				foreach (PanelCacheEntry item in list)
				{
					if (Environment.TickCount64 < Interlocked.Read(in _panelBlockedUntil))
					{
						allOk = false;
						break;
					}
					PendingPanel pendingPanel = new PendingPanel
					{
						Fp = item.Fingerprint,
						Id = item.CompositeId,
						Hint = (item.Hint ?? ""),
						Fields = (item.FieldsJson ?? "")
					};
					string key = pendingPanel.Fp + "|" + pendingPanel.Id;
					if (PanelInflight.TryAdd(key, 0))
					{
						try
						{
							if (!(await PanelLookupAsync(pendingPanel, force: false, CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false)).Item1)
							{
								allOk = false;
							}
						}
						finally
						{
							PanelInflight.TryRemove(key, out var _);
						}
					}
				}
				if (allOk)
				{
					HwDbCache.PanelSeenVersion = pv;
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("Panel.Revalidate", ex);
			}
			finally
			{
				Interlocked.Exchange(ref _panelRevalidateScheduled, 0);
			}
		});
	}

	private static void RecheckUnknownAnonymous()
	{
		foreach (PanelCacheEntry item in HwDbCache.PanelUnknownEntries())
		{
			StartLookup(new PendingPanel
			{
				Fp = item.Fingerprint,
				Id = item.CompositeId,
				Hint = (item.Hint ?? ""),
				Fields = (item.FieldsJson ?? "")
			}, force: true);
		}
	}

	public static void KickSearchRulesSync(bool force = false)
	{
		if ((SyncApiDisabled && !force) || (!force && Environment.TickCount64 < Interlocked.Read(in _rulesNextTick)) || Interlocked.CompareExchange(ref _rulesBusy, 1, 0) != 0)
		{
			return;
		}
		Task.Run(async () =>
		{
			bool ok = false;
			try
			{
				ok = await SyncRulesAsync(force, CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception ex)
			{
				Diag.Silent("Rules.Sync", ex);
			}
			finally
			{
				Interlocked.Exchange(ref _rulesNextTick, Environment.TickCount64 + (ok ? 21600000 : 600000));
				Interlocked.Exchange(ref _rulesBusy, 0);
			}
		});
	}

	private static async Task<bool> SyncRulesAsync(bool force, CancellationToken ct)
	{
		if (string.IsNullOrEmpty(SyncUrl))
		{
			return false;
		}
		string query = "action=rules" + (force ? "&force=1" : "");
		using HttpRequestMessage req = SignedGet(query, force ? "" : SearchQueryService.Etag);
		using HttpResponseMessage resp = await SpecsHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (resp.StatusCode == HttpStatusCode.NotModified)
		{
			return true;
		}
		if (resp.StatusCode == HttpStatusCode.Unauthorized)
		{
			HandleUnauthorized(resp);
			return false;
		}
		if (!resp.IsSuccessStatusCode)
		{
			return false;
		}
		byte[] array = await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		if (array.Length == 0 || array.Length > 65536)
		{
			return false;
		}
		string json = Encoding.UTF8.GetString(array);
		string text = ((resp.Headers.ETag != null) ? resp.Headers.ETag.Tag.Trim('"') : "");
		if (text.Length == 0)
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			text = ((jsonDocument.RootElement.TryGetProperty("etag", out var value) && value.ValueKind == JsonValueKind.String) ? (value.GetString() ?? "") : "");
		}
		string a = string.Join(" ", SearchQueryService.PanelKeyFields);
		int num = SearchQueryService.Apply(json, text);
		if (num > 0)
		{
			Raise(v: (!string.Equals(a, string.Join(" ", SearchQueryService.PanelKeyFields), StringComparison.Ordinal)) ? "panel" : "rules", a: HardwareDataUpdated, tag: "Rules.Updated");
		}
		return num >= 0;
	}

	public static void RequestPanelLookup(string fingerprint, string compositeId, string hint, bool force)
	{
		RequestPanelLookup(fingerprint, compositeId, hint, force, "");
	}

	public static void RequestPanelLookup(string fingerprint, string compositeId, string hint, bool force, string fieldsJson)
	{
		try
		{
			if (string.IsNullOrEmpty(fingerprint) || string.IsNullOrWhiteSpace(compositeId) || compositeId.Length < 8 || (SyncApiDisabled && !force))
			{
				return;
			}
			string key = fingerprint + "|" + compositeId;
			if (!force && PanelPending.ContainsKey(key))
			{
				return;
			}
			if (!force && Environment.TickCount64 < Interlocked.Read(in _panelBlockedUntil))
			{
				Schedule(new PendingPanel
				{
					Fp = fingerprint,
					Id = compositeId,
					Hint = (hint ?? ""),
					Fields = (fieldsJson ?? "")
				}, 0, 0);
			}
			else if (!HwDbCache.PanelNeedsFetch(fingerprint, compositeId, DateTime.UtcNow, force))
			{
				if (!force)
				{
					KickPanelCheck(force: false);
				}
			}
			else
			{
				StartLookup(new PendingPanel
				{
					Fp = fingerprint,
					Id = compositeId,
					Hint = (hint ?? ""),
					Fields = (fieldsJson ?? "")
				}, force);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Panel.Request", ex);
		}
	}

	private static void StartLookup(PendingPanel p, bool force)
	{
		string key = p.Fp + "|" + p.Id;
		if (!PanelInflight.TryAdd(key, 0))
		{
			return;
		}
		Task.Run(async () =>
		{
			int retryAfter = 0;
			bool answered = false;
			try
			{
				(answered, retryAfter) = await PanelLookupAsync(p, force, CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception ex)
			{
				Diag.WarnThrottled("Panel.Lookup", "Tra thông số màn hình thất bại: " + Diag.Reason(ex), ex);
			}
			finally
			{
				PanelInflight.TryRemove(key, out var _);
			}
			if (answered)
			{
				PanelPending.TryRemove(key, out var _);
			}
			else
			{
				Schedule(p, p.Attempt, retryAfter);
			}
		});
	}

	private static void Schedule(PendingPanel p, int attempt, int retryAfterSec)
	{
		TimeSpan timeSpan = PanelSyncLogic.RetryDelay(attempt, retryAfterSec);
		p.Attempt = attempt + 1;
		p.DueTick = Environment.TickCount64 + (long)timeSpan.TotalMilliseconds;
		PanelPending[p.Fp + "|" + p.Id] = p;
		ArmRetryTimer();
	}

	private static void ArmRetryTimer()
	{
		try
		{
			lock (PanelRetryLock)
			{
				if (PanelPending.IsEmpty)
				{
					_panelRetryTimer?.Change(-1, -1);
					return;
				}
				long tickCount = Environment.TickCount64;
				List<PendingPanel> list = PanelPending.Values.Where((PendingPanel x) => x.DueTick < long.MaxValue).ToList();
				if (list.Count == 0)
				{
					_panelRetryTimer?.Change(-1, -1);
					return;
				}
				long num = list.Min((PendingPanel x) => x.DueTick);
				long dueTime = Math.Min(3600000L, Math.Max(1000L, num - tickCount));
				if (_panelRetryTimer == null)
				{
					_panelRetryTimer = new Timer((object? _) =>
					{
						RetryDue();
					}, null, dueTime, -1L);
				}
				else
				{
					_panelRetryTimer.Change(dueTime, -1L);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Panel.ArmTimer", ex);
		}
	}

	private static void RetryDue()
	{
		try
		{
			long now = Environment.TickCount64;
			foreach (PendingPanel item in PanelPending.Values.Where((PendingPanel x) => x.DueTick <= now).ToList())
			{
				if (SyncApiDisabled)
				{
					item.DueTick = Interlocked.Read(in _syncApiDisabledUntil);
					continue;
				}
				if (now < Interlocked.Read(in _panelBlockedUntil))
				{
					item.DueTick = Interlocked.Read(in _panelBlockedUntil);
					continue;
				}
				item.DueTick = long.MaxValue;
				StartLookup(item, force: false);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Panel.Retry", ex);
		}
		finally
		{
			ArmRetryTimer();
		}
	}

	private static async Task<(bool, int)> PanelLookupAsync(PendingPanel p, bool force, CancellationToken ct)
	{
		if (string.IsNullOrEmpty(SyncUrl))
		{
			return (false, 0);
		}
		string fp = p.Fp;
		string id = p.Id;
		string hint = p.Hint;
		bool flag = AppSettings.TelemetryConsent == "1";
		string text = PanelSyncLogic.HintForConsent(hint, flag);
		string query = "action=panel&id=" + Uri.EscapeDataString(id) + ((string.IsNullOrWhiteSpace(p.Fields) || p.Fields.Length > 1500) ? "" : ("&f=" + Uri.EscapeDataString(p.Fields))) + (string.IsNullOrWhiteSpace(text) ? "" : ("&hint=" + Uri.EscapeDataString((text.Length > 160) ? text.Substring(0, 160) : text))) + (force ? "&force=1" : "");
		PanelCacheEntry old = HwDbCache.PanelGetAny(fp, id);
		string ifNoneMatch = ((!force && old != null && old.Found) ? old.Etag : "");
		using HttpRequestMessage req = SignedGet(query, ifNoneMatch, flag);
		using HttpResponseMessage resp = await SpecsHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(continueOnCapturedContext: false);
		DateTime now = DateTime.UtcNow;
		if (resp.StatusCode == HttpStatusCode.NotModified)
		{
			HwDbCache.PanelTouch(fp, id, now);
			return (true, 0);
		}
		if (resp.StatusCode == HttpStatusCode.Unauthorized)
		{
			HandleUnauthorized(resp);
			return (false, 0);
		}
		if (resp.StatusCode == HttpStatusCode.TooManyRequests || !resp.IsSuccessStatusCode)
		{
			Diag.WarnThrottled("Panel.Lookup", "Tra thông số màn hình thất bại: HTTP " + (int)resp.StatusCode);
			int num = RetryAfterSec(resp);
			if (resp.StatusCode == HttpStatusCode.TooManyRequests)
			{
				Interlocked.Exchange(ref _panelBlockedUntil, Environment.TickCount64 + (long)Math.Max(60, num) * 1000L);
			}
			return (false, num);
		}
		byte[] array = await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		if (array.Length == 0 || array.Length > 32768)
		{
			return (false, 0);
		}
		string etag = ((resp.Headers.ETag != null) ? resp.Headers.ETag.Tag.Trim('"') : "");
		PanelCacheEntry panelCacheEntry = HwDbCache.ParsePanelResponse(Encoding.UTF8.GetString(array), fp, id, etag, out var retryDays);
		if (panelCacheEntry == null)
		{
			return (false, 0);
		}
		bool flag2;
		if (panelCacheEntry.Found)
		{
			panelCacheEntry.FieldsJson = p.Fields;
			panelCacheEntry.Hint = hint;
			flag2 = old == null || !old.Found || !SameSpec(old, panelCacheEntry);
			HwDbCache.PanelPutFound(panelCacheEntry, now);
		}
		else
		{
			flag2 = old?.Found ?? false;
			HwDbCache.PanelPutUnknown(fp, id, now, retryDays, p.Fields, hint);
		}
		if (flag2)
		{
			Raise(HardwareDataUpdated, "panel", "Panel.Updated");
		}
		return (true, 0);
	}

	private static int RetryAfterSec(HttpResponseMessage resp)
	{
		try
		{
			RetryConditionHeaderValue retryAfter = resp.Headers.RetryAfter;
			if (retryAfter == null)
			{
				return 0;
			}
			if (retryAfter.Delta.HasValue)
			{
				return (int)Math.Max(0.0, retryAfter.Delta.Value.TotalSeconds);
			}
			if (retryAfter.Date.HasValue)
			{
				return (int)Math.Max(0.0, (retryAfter.Date.Value - DateTimeOffset.UtcNow).TotalSeconds);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Panel.RetryAfter", ex);
		}
		return 0;
	}

	public static void KickPanelCheck(bool force)
	{
		try
		{
			if (SyncApiDisabled)
			{
				return;
			}
			if (AppSettings.TelemetryConsent != "1")
			{
				if (force)
				{
					RecheckUnknownAnonymous();
				}
			}
			else
			{
				if ((!force && Environment.TickCount64 < Interlocked.Read(in _panelCheckNextTick)) || Environment.TickCount64 < Interlocked.Read(in _panelBlockedUntil) || Interlocked.CompareExchange(ref _panelCheckBusy, 1, 0) != 0)
				{
					return;
				}
				Interlocked.Exchange(ref _panelCheckLastTick, Environment.TickCount64);
				Task.Run(async () =>
				{
					bool ok = false;
					try
					{
						ok = await PanelCheckAsync(CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
					}
					catch (Exception ex2)
					{
						Diag.WarnThrottled("Panel.Check", "Hỏi lô màn hình chưa có thất bại: " + Diag.Reason(ex2), ex2);
					}
					finally
					{
						Interlocked.Exchange(ref _panelCheckNextTick, Environment.TickCount64 + (ok ? 21600000 : 120000));
						Interlocked.Exchange(ref _panelCheckBusy, 0);
					}
				});
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Panel.CheckKick", ex);
		}
	}

	private static async Task<bool> PanelCheckAsync(CancellationToken ct)
	{
		if (string.IsNullOrEmpty(SyncUrl) || AppSettings.TelemetryConsent != "1")
		{
			return false;
		}
		List<PanelCacheEntry> unknown = HwDbCache.PanelUnknownEntries();
		string text = PanelSyncLogic.BuildCheckBody(unknown);
		if (text.Length == 0)
		{
			return true;
		}
		byte[] bytes = Encoding.UTF8.GetBytes(text);
		using HttpRequestMessage req = SignedPost("action=panel_check", bytes);
		using HttpResponseMessage resp = await SpecsHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (resp.StatusCode == HttpStatusCode.Unauthorized)
		{
			HandleUnauthorized(resp);
			return false;
		}
		if (resp.StatusCode == HttpStatusCode.NotFound || resp.StatusCode == HttpStatusCode.MethodNotAllowed || resp.StatusCode == HttpStatusCode.BadRequest)
		{
			return true;
		}
		if (resp.StatusCode == HttpStatusCode.TooManyRequests || !resp.IsSuccessStatusCode)
		{
			Diag.WarnThrottled("Panel.Check", "Hỏi lô màn hình chưa có thất bại: HTTP " + (int)resp.StatusCode);
			if (resp.StatusCode == HttpStatusCode.TooManyRequests)
			{
				Interlocked.Exchange(ref _panelBlockedUntil, Environment.TickCount64 + (long)Math.Max(60, RetryAfterSec(resp)) * 1000L);
			}
			return false;
		}
		byte[] array = await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		if (array.Length == 0 || array.Length > 262144)
		{
			return false;
		}
		List<KeyValuePair<string, PanelCacheEntry>> list = HwDbCache.ParsePanelCheckResponse(Encoding.UTF8.GetString(array), out var panelVersion);
		if (list == null)
		{
			return false;
		}
		DateTime utcNow = DateTime.UtcNow;
		int num = 0;
		foreach (KeyValuePair<string, PanelCacheEntry> item in list)
		{
			num += HwDbCache.PanelResolveUnknown(item.Key, item.Value, utcNow);
		}
		HwDbCache.PanelMarkChecked(unknown.Select((PanelCacheEntry x) => x.CompositeId), utcNow);
		if (!string.IsNullOrEmpty(panelVersion))
		{
			_lastPanelVer = ((panelVersion.Length > 16) ? panelVersion.Substring(0, 16) : panelVersion);
		}
		if (num > 0)
		{
			Raise(HardwareDataUpdated, "panel", "Panel.CheckFound");
		}
		return true;
	}

	private static bool SameSpec(PanelCacheEntry a, PanelCacheEntry b)
	{
		if (a.Nits == b.Nits && a.RefreshHz == b.RefreshHz && a.Verified == b.Verified && a.PanelType == b.PanelType && a.Contrast == b.Contrast)
		{
			return a.Gamut == b.Gamut;
		}
		return false;
	}

	private static HttpRequestMessage SignedGet(string query, string ifNoneMatch, bool withId = true)
	{
		Uri uri = new Uri(SyncUrl + "?" + query);
		HttpRequestMessage httpRequestMessage = new HttpRequestMessage(HttpMethod.Get, uri);
		long ts = ApiSigner.UnixNow();
		string secret = DecodeSecretValue();
		httpRequestMessage.Headers.TryAddWithoutValidation("X-HNQA-Ts", ts.ToString(CultureInfo.InvariantCulture));
		httpRequestMessage.Headers.TryAddWithoutValidation("X-HNQA-Sig", ApiSigner.Sign(secret, "GET", ApiSigner.QueryOf(uri), ts, Array.Empty<byte>()));
		if (withId)
		{
			httpRequestMessage.Headers.TryAddWithoutValidation("X-HNQA-Id", InstallationId);
		}
		if (!string.IsNullOrEmpty(ifNoneMatch))
		{
			httpRequestMessage.Headers.TryAddWithoutValidation("If-None-Match", "\"" + ifNoneMatch + "\"");
		}
		return httpRequestMessage;
	}

	private static HttpRequestMessage SignedPost(string query, byte[] body)
	{
		return SignedPost(SyncUrl, query, body);
	}

	private static HttpRequestMessage SignedPost(string baseUrl, string query, byte[] body)
	{
		Uri uri = new Uri(baseUrl + "?" + query);
		HttpRequestMessage httpRequestMessage = new HttpRequestMessage(HttpMethod.Post, uri);
		httpRequestMessage.Content = new ByteArrayContent(body);
		httpRequestMessage.Content.Headers.TryAddWithoutValidation("Content-Type", "application/json; charset=utf-8");
		long ts = ApiSigner.UnixNow();
		httpRequestMessage.Headers.TryAddWithoutValidation("X-HNQA-Ts", ts.ToString(CultureInfo.InvariantCulture));
		httpRequestMessage.Headers.TryAddWithoutValidation("X-HNQA-Sig", ApiSigner.Sign(DecodeSecretValue(), "POST", ApiSigner.QueryOf(uri), ts, body));
		httpRequestMessage.Headers.TryAddWithoutValidation("X-HNQA-Id", InstallationId);
		return httpRequestMessage;
	}

	public static string OsBuildNumber()
	{
		try
		{
			return Environment.OSVersion.Version.Build.ToString(CultureInfo.InvariantCulture);
		}
		catch (Exception)
		{
			return "";
		}
	}

	public static void SendSoftwareFeedback(IReadOnlyDictionary<string, object> payload)
	{
		if (payload == null || string.IsNullOrEmpty(SoftwareFeedbackUrl))
		{
			return;
		}
		Task.Run(async () =>
		{
			try
			{
				using CancellationTokenSource cts = new CancellationTokenSource(10000);
				using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, SoftwareFeedbackUrl)
				{
					Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
				};
				using HttpResponseMessage httpResponseMessage = await Http.SendAsync(req, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
				if (!httpResponseMessage.IsSuccessStatusCode)
				{
					Diag.Silent("SoftwareFeedback.Http", new HttpRequestException("HTTP " + (int)httpResponseMessage.StatusCode));
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("SoftwareFeedback.Send", ex);
			}
		});
	}
}
