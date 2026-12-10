using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.Prefs;

public sealed class PrefsSyncService : IDisposable
{
	public enum Trigger
	{
		Startup,
		SignIn,
		Periodic,
		Push,
		Manual,
		Retry
	}

	private static readonly TimeSpan[] RetrySchedule = new TimeSpan[6]
	{
		TimeSpan.FromMinutes(1L),
		TimeSpan.FromMinutes(5L),
		TimeSpan.FromMinutes(15L),
		TimeSpan.FromMinutes(60L),
		TimeSpan.FromHours(3),
		TimeSpan.FromHours(6)
	};

	private static readonly TimeSpan PullEvery = TimeSpan.FromHours(6);

	private const int PushDebounceMs = 60000;

	public const int HardDailyCap = 30;

	public const int AutoDailyCap = 24;

	private readonly UserPrefs _prefs;

	private readonly HttpClient _http;

	private readonly Func<byte[], Task<(string Pub, string Sig)>> _sign;

	private readonly Func<bool> _signedOut;

	private readonly SemaphoreSlim _run = new SemaphoreSlim(1, 1);

	private Timer _debounce;

	private Timer _periodic;

	private Timer _retry;

	private bool _whoamiOk;

	private bool _disposed;

	private bool _userRun;

	private bool _capped;

	private string _account = "";

	private HashSet<string> _namespaces;

	private int _fails;

	private DateTime _holdUntilUtc = DateTime.MinValue;

	private TimeSpan? _retryAfter;

	private SyncState _state;

	private bool _deferFirstLogin;

	public static PrefsSyncService Current { get; private set; }

	public static string HelpText => L("• Cài đặt của app luôn được lưu trên máy này, không cần đăng nhập: %AppData%\\SysInfo\\prefs.json. Mở lại app là giữ nguyên.\n• Mang sang máy khác: đóng app, chép tệp prefs.json vào đúng thư mục đó trên máy kia rồi mở app.\n• Khi đăng nhập: vẫn lưu trên máy như trên, thêm một bản trên tài khoản để các máy cùng tài khoản dùng chung. Lần đầu đăng nhập trên máy đã có tuỳ chỉnh khác, app cho xem trước và mặc định dùng cài đặt từ tài khoản; bản cũ của máy được sao lưu, Hoàn tác ở Cài đặt › Hồ sơ cài đặt.\n• Để nhẹ máy chủ, app gom thay đổi khoảng 1 phút mới gửi một lần, tối đa 30 lượt mỗi ngày; máy khác nhận khi mở app hoặc sau vài giờ - cần ngay thì bấm \"Đồng bộ ngay\".\n• Không đồng bộ và không đi theo tệp: đường dẫn thư mục, vị trí cửa sổ, lựa chọn gửi số liệu, khởi động cùng Windows, thông tin đăng nhập.", "• App settings are always saved on this PC, no sign-in needed: %AppData%\\SysInfo\\prefs.json. They are kept when you reopen the app.\n• To move them to another PC: close the app, copy prefs.json into the same folder on that PC, then open the app.\n• When signed in: settings are still saved on this PC, plus one copy on your account shared by its PCs. The first time you sign in on a PC that already has different settings, you get a preview and the account settings are chosen by default; the PC's old settings are backed up and can be undone in Settings › Settings Profile.\n• To keep the server load low, changes are sent in one batch about a minute later, at most 30 requests a day; other PCs receive them when the app opens or within a few hours - click \"Sync Now\" to do it right away.\n• Never synced and never carried by the file: folder paths, window positions, the usage data choice, start with Windows, sign-in details.");

	public Func<string, bool> SaveLanguageForNextStart { get; set; } = LanguageManager.SaveForNextStart;

	public Func<string> CurrentLanguage { get; set; } = () => LanguageManager.CurrentLanguage;

	public DateTime? LastSyncLocal { get; private set; }

	public Func<FirstLoginOffer, Task<FirstLoginDecision>> ChooseFirstLogin { get; set; }

	public Action BeforeAccountApply { get; set; }

	public Func<bool> Online { get; set; }

	public bool Enabled
	{
		get
		{
			return _prefs.Get("sync.enabled", fallback: true);
		}
		set
		{
			_prefs.Set("sync.enabled", value);
		}
	}

	public SyncState State
	{
		get
		{
			if (Enabled)
			{
				if (!SafeSignedOut())
				{
					return _state;
				}
				return SyncState.SignedOut;
			}
			return SyncState.Off;
		}
	}

	public string StatusText => State switch
	{
		SyncState.Off => L("Đồng bộ đang tắt - tuỳ chọn chỉ nhớ trên máy này.", "Sync is off - settings are kept on this PC only."), 
		SyncState.SignedOut => L("Chưa đăng nhập - tuỳ chọn chỉ nhớ trên máy này.", "Not signed in - settings are kept on this PC only."), 
		SyncState.NotLinked => L("Máy này chưa gắn với tài khoản (hoặc tài khoản đã đủ số máy) - tuỳ chọn chỉ nhớ trên máy này.", "This PC is not linked to an account (or the account has reached its device limit) - settings are kept on this PC only."), 
		SyncState.Disabled => L("Máy chủ đang tạm tắt đồng bộ - tuỳ chọn vẫn nhớ trên máy này.", "Sync is paused on the server - settings are still kept on this PC."), 
		SyncState.Waiting => L("Đang chờ mạng - sẽ tự thử lại.", "Waiting for network - will retry automatically."), 
		SyncState.RateLimited => _capped ? L("Hôm nay đã đồng bộ đủ số lần cho phép - sẽ tiếp tục vào ngày mai.", "Today's sync limit has been reached - will continue tomorrow.") : L("Máy chủ đang bận - sẽ thử lại sau.", "The server is busy - will retry later."), 
		SyncState.Error => L("Chưa đồng bộ được - sẽ thử lại sau.", "Could not sync - will retry later."), 
		SyncState.Syncing => L("Đang đồng bộ…", "Syncing…"), 
		SyncState.Ok => L("Đã đồng bộ.", "Synced."), 
		SyncState.Paused => L("Tạm dừng tự lưu trên máy này - chờ bạn chọn dùng cài đặt từ tài khoản hay giữ máy này (bấm \"Đồng bộ ngay\").", "Auto-save is paused on this PC - waiting for you to choose the account settings or this PC's (click \"Sync Now\")."), 
		_ => L("Chưa đồng bộ lần nào trong phiên này.", "Not synced yet in this session."), 
	};

	public string LastSyncText
	{
		get
		{
			DateTime? lastSyncLocal = LastSyncLocal;
			if (lastSyncLocal.HasValue)
			{
				DateTime valueOrDefault = lastSyncLocal.GetValueOrDefault();
				return L("Lần đồng bộ gần nhất: " + valueOrDefault.ToString("HH:mm", LanguageManager.Culture), "Last sync: " + valueOrDefault.ToString("h:mm tt", LanguageManager.Culture));
			}
			return L("Lần đồng bộ gần nhất: chưa có trong phiên này", "Last sync: none in this session");
		}
	}

	public event Action StateChanged;

	public event Action<string> LanguageRestartSuggested;

	public event Action AccountApplied;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static void Start(Func<byte[], Task<(string Pub, string Sig)>> sign, Func<bool> signedOut)
	{
		if (Current != null)
		{
			return;
		}
		try
		{
			Current = new PrefsSyncService(UserPrefs.Current, sign, signedOut);
			Current.Online = NetworkInterface.GetIsNetworkAvailable;
			Current.Begin();
		}
		catch (Exception ex)
		{
			Diag.Silent("PrefsSync.Start", ex);
		}
	}

	public static void Shutdown()
	{
		PrefsSyncService current = Current;
		Current = null;
		if (current != null)
		{
			try
			{
				current.FlushOnExit(TimeSpan.FromSeconds(2L));
			}
			catch (Exception ex)
			{
				Diag.Silent("PrefsSync.Exit", ex);
			}
			current.Dispose();
		}
	}

	public PrefsSyncService(UserPrefs prefs, Func<byte[], Task<(string Pub, string Sig)>> sign, Func<bool> signedOut, HttpMessageHandler handler = null)
	{
		_prefs = prefs ?? throw new ArgumentNullException("prefs");
		_sign = sign ?? ((Func<byte[], Task<(string, string)>>)((byte[] _) => Task.FromResult(("", ""))));
		_signedOut = signedOut ?? ((Func<bool>)(() => false));
		_http = ((handler == null) ? new HttpClient() : new HttpClient(handler, disposeHandler: false));
		_http.Timeout = TimeSpan.FromSeconds(20L);
	}

	private bool SafeOnline()
	{
		try
		{
			return Online();
		}
		catch (Exception ex)
		{
			Diag.Silent("PrefsSync.online", ex);
			return true;
		}
	}

	private bool SafeSignedOut()
	{
		try
		{
			return _signedOut();
		}
		catch (Exception ex)
		{
			Diag.Silent("PrefsSync.signedOut", ex);
			return false;
		}
	}

	private void SetState(SyncState s)
	{
		if (_state == s && s != SyncState.Ok)
		{
			return;
		}
		_state = s;
		try
		{
			StateChanged?.Invoke();
		}
		catch (Exception ex)
		{
			Diag.Silent("PrefsSync.state", ex);
		}
	}

	private void Begin()
	{
		_debounce = new Timer((object? _) =>
		{
			Kick(Trigger.Push);
		}, null, -1, -1);
		_retry = new Timer((object? _) =>
		{
			Kick(Trigger.Retry);
		}, null, -1, -1);
		_periodic = new Timer((object? _) =>
		{
			Kick(Trigger.Periodic);
		}, null, PullEvery, PullEvery);
		_prefs.Changed += OnPrefChanged;
		Task.Delay(8000).ContinueWith((Task _) =>
		{
			Kick(Trigger.Startup);
		}, TaskScheduler.Default);
	}

	private void OnPrefChanged(string key)
	{
		if (_disposed)
		{
			return;
		}
		if (key == "sync.enabled")
		{
			if (Enabled)
			{
				Kick(Trigger.Manual);
			}
			else
			{
				SetState(SyncState.Off);
			}
			return;
		}
		if (RoamDefaults.IsRoamed(key))
		{
			RefreshRoam();
		}
		PrefDef prefDef = PrefCatalog.Find(key);
		if (prefDef != null && prefDef.Scope == PrefScope.Sync)
		{
			_debounce?.Change(60000, -1);
		}
	}

	public void RefreshRoam()
	{
		try
		{
			_prefs.Set("ui.roam_defaults", RoamDefaults.Build(_prefs.Snapshot()));
		}
		catch (Exception ex)
		{
			Diag.Silent("PrefsSync.roam", ex);
		}
	}

	private void Kick(Trigger why)
	{
		if (!_disposed)
		{
			Task.Run(() => RunAsync(why));
		}
	}

	public Task SyncNowAsync()
	{
		return RunAsync(Trigger.Manual);
	}

	public Task AfterSignInAsync()
	{
		return RunAsync(Trigger.SignIn);
	}

	public async Task RunAsync(Trigger why, CancellationToken ct = default(CancellationToken))
	{
		if (_disposed)
		{
			return;
		}
		await _run.WaitAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			await RunCoreAsync(why, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		finally
		{
			_run.Release();
		}
	}

	private bool NamespaceOff(string key)
	{
		if (_namespaces != null)
		{
			return !_namespaces.Contains(key.Substring(0, Math.Max(0, key.IndexOf('.'))));
		}
		return false;
	}

	private bool HasDirty()
	{
		return PrefsMerge.BuildPush(_prefs.Snapshot(), 1, (string k, PrefItem _) => NamespaceOff(k)).Count > 0;
	}

	private async Task RunCoreAsync(Trigger why, CancellationToken ct)
	{
		if (!Enabled)
		{
			SetState(SyncState.Off);
			return;
		}
		if (SafeSignedOut())
		{
			_whoamiOk = false;
			SetState(SyncState.SignedOut);
			return;
		}
		bool flag = ((why == Trigger.SignIn || why == Trigger.Manual) ? true : false);
		bool flag2 = flag;
		if (_deferFirstLogin && !flag2)
		{
			SetState(SyncState.Paused);
			return;
		}
		if (!flag2 && why != Trigger.Startup)
		{
			if (DateTime.UtcNow < _holdUntilUtc)
			{
				return;
			}
			SyncState state = _state;
			if ((uint)(state - 5) <= 1u)
			{
				return;
			}
		}
		if (why == Trigger.Push && (!_whoamiOk || !HasDirty()))
		{
			return;
		}
		_userRun = flag2;
		if (Online != null && !SafeOnline())
		{
			_retry?.Change(TimeSpan.FromMinutes(5L), Timeout.InfiniteTimeSpan);
			SetState(SyncState.Waiting);
			return;
		}
		SetState(SyncState.Syncing);
		try
		{
			long? num = null;
			if ((!_whoamiOk | flag2) || why == Trigger.Startup)
			{
				WhoamiResult whoamiResult = PrefsSyncWire.ParseWhoami(await PostAsync("whoami", PrefsSyncWire.WhoamiPayload(), ct).ConfigureAwait(continueOnCapturedContext: false));
				if (!whoamiResult.Enabled)
				{
					_whoamiOk = false;
					SetState(SyncState.Disabled);
					return;
				}
				if (string.IsNullOrEmpty(whoamiResult.Account))
				{
					_whoamiOk = false;
					SetState(SyncState.NotLinked);
					return;
				}
				_account = whoamiResult.Account;
				_namespaces = ((whoamiResult.Namespaces.Count > 0) ? new HashSet<string>(whoamiResult.Namespaces, StringComparer.Ordinal) : null);
				_whoamiOk = true;
				num = whoamiResult.Rev;
			}
			PrefsDoc prefsDoc = _prefs.Snapshot();
			if (prefsDoc.Account != _account)
			{
				if (!(await FirstLoginAsync(why == Trigger.SignIn, ct).ConfigureAwait(continueOnCapturedContext: false)))
				{
					SetState(SyncState.Paused);
					return;
				}
			}
			else if (why != Trigger.Push && num != prefsDoc.ServerRev)
			{
				PullResult pull = PrefsSyncWire.ParsePull(await PostAsync("pull", PrefsSyncWire.PullPayload(prefsDoc.ServerRev), ct).ConfigureAwait(continueOnCapturedContext: false));
				List<string> changed = _prefs.Mutate((PrefsDoc doc) => (!(doc.Account == _account)) ? null : PrefsMerge.ApplyPull(doc, pull));
				LanguageArrived(changed, why == Trigger.SignIn);
			}
			await PushAllAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
			_fails = 0;
			_capped = false;
			_holdUntilUtc = DateTime.MinValue;
			LastSyncLocal = DateTime.Now;
			SetState(SyncState.Ok);
		}
		catch (PrefsWireException ex)
		{
			OnWireError(ex);
		}
		catch (Exception ex2) when ((ex2 is HttpRequestException || ex2 is TaskCanceledException || ex2 is OperationCanceledException || ex2 is IOException) ? true : false)
		{
			Diag.Silent("PrefsSync.net", ex2);
			Backoff(SyncState.Waiting);
		}
		catch (Exception ex3)
		{
			Diag.Silent("PrefsSync.run", ex3);
			Backoff(SyncState.Error);
		}
	}

	private static List<string> FirstLoginInto(PrefsDoc doc, string account, PullResult pull, ISet<string> keep, bool roam, out FirstLoginResult r)
	{
		PrefsDoc prefsDoc = doc.Clone();
		r = ((doc.Account.Length == 0) ? PrefsMerge.FirstLogin(doc, account, pull) : PrefsMerge.SwitchAccount(doc, account, pull));
		List<string> list = new List<string>(r.Changed);
		long num = UserPrefs.DefaultClock();
		if (r.ServerWon & roam)
		{
			ServerItem serverItem = pull.Items.FirstOrDefault((ServerItem s) => s.K == "ui.roam_defaults" && !s.Del);
			if (serverItem != null)
			{
				list.AddRange(RoamDefaults.ApplyInitial(doc, serverItem.V, num));
			}
		}
		if (keep != null)
		{
			foreach (string item in keep)
			{
				PrefDef prefDef = PrefCatalog.Find(item);
				if (prefDef != null)
				{
					prefsDoc.Items.TryGetValue(item, out var value);
					doc.Items.TryGetValue(item, out var value2);
					if (!JsonEq(value?.V, value2?.V))
					{
						doc.Items[item] = new PrefItem
						{
							V = value?.V?.DeepClone(),
							T = Math.Max(num, Math.Max(value?.T ?? 0, value2?.T ?? 0) + 1),
							Rev = (value2?.Rev ?? 0),
							Dirty = (prefDef.Scope == PrefScope.Sync && (value?.V != null || (value2?.Rev ?? 0) > 0))
						};
						list.Add(item);
					}
				}
			}
		}
		return list;
	}

	private static bool JsonEq(JsonNode a, JsonNode b)
	{
		return JsonNode.DeepEquals(a, b);
	}

	private async Task<bool> FirstLoginAsync(bool afterSignIn, CancellationToken ct)
	{
		PullResult pull = PrefsSyncWire.ParsePull(await PostAsync("pull", PrefsSyncWire.PullPayload(0L), ct).ConfigureAwait(continueOnCapturedContext: false));
		PrefsDoc local = _prefs.Snapshot();
		ISet<string> keep = null;
		bool roam = true;
		if (local.Account != _account)
		{
			PrefsDoc view = local.Clone();
			FirstLoginInto(view, _account, pull, null, roam: true, out var pre);
			if (pre.ServerWon && local.Items.Any((KeyValuePair<string, PrefItem> kv) =>
			{
				if (kv.Value.V != null)
				{
					PrefDef prefDef = PrefCatalog.Find(kv.Key);
					PrefItem value;
					if ((prefDef != null && prefDef.Scope == PrefScope.Sync) || RoamDefaults.IsRoamed(kv.Key))
					{
						return !JsonEq(kv.Value.V, view.Items.TryGetValue(kv.Key, out value) ? value.V : null);
					}
				}
				return false;
			}) && ChooseFirstLogin != null)
			{
				FirstLoginDecision dec = null;
				try
				{
					dec = await ChooseFirstLogin(new FirstLoginOffer
					{
						Local = local,
						Account = view
					}).ConfigureAwait(continueOnCapturedContext: false);
				}
				catch (Exception ex)
				{
					Diag.Silent("PrefsSync.choose", ex);
				}
				if (dec == null || dec.Choice == FirstLoginChoice.Later)
				{
					_deferFirstLogin = true;
					return false;
				}
				if (dec.Choice == FirstLoginChoice.KeepLocal)
				{
					roam = false;
					keep = new HashSet<string>(local.Items.Keys.Concat(pull.Items.Select((ServerItem s) => s.K)).Where((string k) =>
					{
						PrefDef prefDef = PrefCatalog.Find(k);
						return prefDef != null && prefDef.Scope == PrefScope.Sync;
					}), StringComparer.Ordinal);
				}
				else
				{
					keep = dec.KeepLocalKeys;
				}
			}
			_deferFirstLogin = false;
			if (pre.ServerWon)
			{
				try
				{
					BeforeAccountApply?.Invoke();
				}
				catch (Exception ex2)
				{
					Diag.Silent("PrefsSync.beforeApply", ex2);
				}
			}
		}
		FirstLoginResult r = null;
		List<string> list = _prefs.Mutate((PrefsDoc doc) => (doc.Account == _account) ? PrefsMerge.ApplyPull(doc, pull) : FirstLoginInto(doc, _account, pull, keep, roam, out r));
		if (r?.Backup != null)
		{
			try
			{
				PrefsFile.Write(PrefsFile.BackupPathFor(_prefs.FilePath), r.Backup);
			}
			catch (Exception ex3)
			{
				Diag.Silent("PrefsSync.backup", ex3);
			}
		}
		if ((r?.ServerWon ?? false) && list.Count > 0)
		{
			try
			{
				AccountApplied?.Invoke();
			}
			catch (Exception ex4)
			{
				Diag.Silent("PrefsSync.applied", ex4);
			}
		}
		LanguageArrived(list, afterSignIn);
		return true;
	}

	private async Task PushAllAsync(CancellationToken ct)
	{
		int max = 100;
		HashSet<(string, long)> sent = new HashSet<(string, long)>();
		for (int guard = 0; guard < 50; guard++)
		{
			List<PushItem> batch = PrefsMerge.BuildPush(_prefs.Snapshot(), max, (string text, PrefItem it) => NamespaceOff(text) || sent.Contains((text, it.T)));
			if (batch.Count == 0)
			{
				break;
			}
			PushResult res;
			try
			{
				res = PrefsSyncWire.ParsePush(await PostAsync("push", PrefsSyncWire.PushPayload(batch), ct).ConfigureAwait(continueOnCapturedContext: false));
			}
			catch (PrefsWireException ex) when (ex.Code == "too_large")
			{
				if (batch.Count > 1)
				{
					max = Math.Max(1, batch.Count / 2);
					continue;
				}
				string k = batch[0].K;
				_prefs.Mutate((PrefsDoc doc) =>
				{
					if (doc.Items.TryGetValue(k, out var value))
					{
						value.Dirty = false;
						value.Blocked = true;
					}
					return (IEnumerable<string>)null;
				});
				continue;
			}
			foreach (PushItem item in batch)
			{
				sent.Add((item.K, item.T));
			}
			_prefs.Mutate((PrefsDoc doc) =>
			{
				List<string> result = PrefsMerge.ApplyPushResult(doc, batch, res);
				if ((from a in res.Accepted
					select a.Rev into r
					where r > doc.ServerRev
					select r).Distinct().Count() == res.Rev - doc.ServerRev)
				{
					doc.ServerRev = res.Rev;
				}
				return result;
			});
		}
	}

	private void LanguageArrived(List<string> changed, bool afterSignIn)
	{
		if (changed == null || !changed.Contains("ui.language"))
		{
			return;
		}
		string text = _prefs.Get<string>("ui.language");
		bool flag = ((text == "vi" || text == "en") ? true : false);
		if (!flag || text == CurrentLanguage())
		{
			return;
		}
		try
		{
			SaveLanguageForNextStart(text);
		}
		catch (Exception ex)
		{
			Diag.Silent("PrefsSync.lang", ex);
		}
		if (!afterSignIn)
		{
			return;
		}
		try
		{
			LanguageRestartSuggested?.Invoke(text);
		}
		catch (Exception ex2)
		{
			Diag.Silent("PrefsSync.langEvt", ex2);
		}
	}

	private void OnWireError(PrefsWireException ex)
	{
		TimeSpan timeSpan;
		TimeSpan timeSpan2;
		switch (ex.Code)
		{
		case "not_linked":
		case "account_inactive":
			_whoamiOk = false;
			_prefs.Mutate((PrefsDoc doc) =>
			{
				PrefsMerge.Unlink(doc);
				return (IEnumerable<string>)null;
			});
			SetState(SyncState.NotLinked);
			break;
		case "disabled":
			_whoamiOk = false;
			SetState(SyncState.Disabled);
			break;
		case "budget":
			_capped = true;
			_holdUntilUtc = DateTime.UtcNow.Date.AddDays(1.0);
			_retry?.Change(_holdUntilUtc - DateTime.UtcNow + TimeSpan.FromSeconds(1L), Timeout.InfiniteTimeSpan);
			SetState(SyncState.RateLimited);
			break;
		case "rate_limited":
		{
			_capped = false;
			TimeSpan? retryAfter = _retryAfter;
			if (retryAfter.HasValue)
			{
				TimeSpan valueOrDefault = retryAfter.GetValueOrDefault();
				if (valueOrDefault > TimeSpan.Zero)
				{
					timeSpan = valueOrDefault;
					goto IL_01d7;
				}
			}
			timeSpan = TimeSpan.FromMinutes(60L);
			goto IL_01d7;
		}
		case "internal":
		case "http":
			Backoff(SyncState.Waiting);
			break;
		default:
			{
				Diag.Silent("PrefsSync." + ex.Code, ex);
				Backoff(SyncState.Error);
				break;
			}
			IL_01d7:
			timeSpan2 = timeSpan;
			_holdUntilUtc = DateTime.UtcNow + timeSpan2;
			_retry?.Change(timeSpan2 + TimeSpan.FromSeconds(1L), Timeout.InfiniteTimeSpan);
			SetState(SyncState.RateLimited);
			break;
		}
	}

	private void Backoff(SyncState s)
	{
		TimeSpan timeSpan = RetrySchedule[Math.Min(_fails, RetrySchedule.Length - 1)];
		_fails++;
		_holdUntilUtc = DateTime.UtcNow + timeSpan;
		_retry?.Change(timeSpan, Timeout.InfiniteTimeSpan);
		SetState(s);
	}

	public async Task<bool> WipeServerAsync()
	{
		await _run.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			PrefsSyncWire.ParsePull(await PostAsync("wipe", PrefsSyncWire.WipePayload(), default).ConfigureAwait(continueOnCapturedContext: false));
			_whoamiOk = false;
			_prefs.Mutate((PrefsDoc doc) =>
			{
				PrefsMerge.Unlink(doc);
				return (IEnumerable<string>)null;
			});
			Enabled = false;
			SetState(SyncState.Off);
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("PrefsSync.wipe", ex);
			return false;
		}
		finally
		{
			_run.Release();
		}
	}

	public async Task<string> WebLoginCodeAsync()
	{
		if (SafeSignedOut())
		{
			return "";
		}
		try
		{
			using CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromSeconds(4L));
			using JsonDocument jsonDocument = JsonDocument.Parse(await PostAsync("weblogin", "{}", cts.Token).ConfigureAwait(continueOnCapturedContext: false));
			string text = jsonDocument.RootElement.GetProperty("data").GetProperty("code").GetString() ?? "";
			return Regex.IsMatch(text, "^[0-9a-f]{64}$") ? text : "";
		}
		catch (Exception ex)
		{
			Diag.Silent("PrefsSync.weblogin", ex);
			return "";
		}
	}

	private void FlushOnExit(TimeSpan limit)
	{
		bool flag = !Enabled || SafeSignedOut() || !_whoamiOk;
		if (!flag)
		{
			SyncState state = _state;
			bool flag2 = (uint)(state - 5) <= 1u;
			flag = flag2;
		}
		if (flag || _prefs.Snapshot().Account != _account || !HasDirty())
		{
			return;
		}
		CancellationTokenSource cts = new CancellationTokenSource(limit);
		try
		{
			Task.Run(() => RunAsync(Trigger.Push, cts.Token)).Wait(limit);
		}
		finally
		{
			if (cts != null)
			{
				((IDisposable)cts).Dispose();
			}
		}
	}

	private bool Spend()
	{
		long num = long.Parse(DateTime.UtcNow.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
		long[] array = _prefs.Get<long[]>("sync.budget");
		long num2 = ((array != null && array.Length == 2 && array[0] == num) ? array[1] : 0);
		if (num2 >= (_userRun ? 30 : 24))
		{
			return false;
		}
		_prefs.Set("sync.budget", new long[2]
		{
			num,
			num2 + 1
		});
		return true;
	}

	private async Task<string> PostAsync(string action, string payload, CancellationToken ct)
	{
		int attempt = 0;
		while (true)
		{
			if (action != "wipe" && action != "weblogin" && !Spend())
			{
				throw new PrefsWireException("budget", "daily cap");
			}
			long ts = ApiSigner.UnixNow();
			string nonce = PrefsSyncWire.NewNonce();
			var (text, text2) = await _sign(PrefsSyncWire.Challenge(action, ts, nonce, payload)).ConfigureAwait(continueOnCapturedContext: false);
			if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(text2))
			{
				throw new PrefsWireException("no_key", "device key");
			}
			string text3 = PrefsSyncWire.Body(text, ts, nonce, text2, payload);
			if (Encoding.UTF8.GetByteCount(text3) > 65536)
			{
				break;
			}
			string endpointUrl = PrefsSyncWire.UrlFor(action);
			if (string.IsNullOrEmpty(endpointUrl))
			{
				throw new PrefsWireException("offline", "disabled");
			}
			using (StringContent content = new StringContent(text3, Encoding.UTF8, "application/json"))
			{
				using HttpResponseMessage resp = await _http.PostAsync(endpointUrl, content, ct).ConfigureAwait(continueOnCapturedContext: false);
				string text4 = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
				if (resp.IsSuccessStatusCode)
				{
					return text4;
				}
				int statusCode = (int)resp.StatusCode;
				if (statusCode == 429)
				{
					PrefsSyncService prefsSyncService = this;
					TimeSpan? timeSpan = resp.Headers.RetryAfter?.Delta;
					TimeSpan? retryAfter;
					if (!timeSpan.HasValue)
					{
						DateTimeOffset? dateTimeOffset = resp.Headers.RetryAfter?.Date;
						if (dateTimeOffset.HasValue)
						{
							DateTimeOffset valueOrDefault = dateTimeOffset.GetValueOrDefault();
							retryAfter = valueOrDefault - DateTimeOffset.UtcNow;
						}
						else
						{
							retryAfter = null;
						}
					}
					else
					{
						retryAfter = timeSpan;
					}
					prefsSyncService._retryAfter = retryAfter;
					throw new PrefsWireException("rate_limited", "429");
				}
				string text5 = ErrorCode(text4);
				if (text5 == "stale" && attempt == 0)
				{
					long num = ApiSigner.ServerUnixFrom(null, resp.Headers.Date);
					if (num > 0)
					{
						ApiSigner.LearnServerTime(num, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
					}
				}
				else if (!(text5 == "replay") || attempt != 0)
				{
					if (text5.Length == 0)
					{
						text5 = ((statusCode >= 500) ? "internal" : "http");
					}
					throw new PrefsWireException(text5, "HTTP " + statusCode);
				}
			}
			attempt++;
		}
		throw new PrefsWireException("too_large", "body");
	}

	private static string ErrorCode(string text)
	{
		try
		{
			PrefsSyncWire.ParsePull(text);
			return "";
		}
		catch (PrefsWireException ex)
		{
			return (ex.Code == "bad_json") ? "" : ex.Code;
		}
		catch (Exception)
		{
			return "";
		}
	}

	public void Dispose()
	{
		if (!_disposed)
		{
			_disposed = true;
			try
			{
				_prefs.Changed -= OnPrefChanged;
			}
			catch (Exception)
			{
			}
			_debounce?.Dispose();
			_periodic?.Dispose();
			_retry?.Dispose();
			_http.Dispose();
		}
	}
}
