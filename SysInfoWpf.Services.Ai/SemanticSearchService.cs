using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using SysInfoWpf.Services.AiSearch;
using SysInfoWpf.Services.BrowserExt;
using SysInfoWpf.Services.Prefs;
using SysInfoWpf.Services.SoftwareCenter;
using SysInfoWpf.Views;

namespace SysInfoWpf.Services.Ai;

public sealed class SemanticSearchService
{
	private sealed class Source
	{
		public string Id;

		public Func<(string Version, IReadOnlyList<SemanticItem> Items)> Load;

		public long Generation;

		public SemanticIndex Index;

		public long IndexGeneration = -1L;

		public bool Queued;

		public readonly List<Action> Waiters = new List<Action>();

		public readonly Dictionary<string, AiResult> Cache = new Dictionary<string, AiResult>(StringComparer.Ordinal);

		public readonly Queue<string> CacheOrder = new Queue<string>();

		public string Pending;

		public Action PendingReady;
	}

	public static readonly TimeSpan IdleUnload = TimeSpan.FromSeconds(45L);

	private const string PrefKey = "ai.search_enabled";

	private readonly object _gate = new object();

	private readonly Dictionary<string, Source> _sources = new Dictionary<string, Source>(StringComparer.Ordinal);

	private readonly SemaphoreSlim _work = new SemaphoreSlim(1, 1);

	private Dispatcher _ui;

	private BgeM3Embedder _emb;

	private DateTime _lastUse = DateTime.UtcNow;

	private DispatcherTimer _idle;

	private CancellationTokenSource _cts = new CancellationTokenSource();

	private int _building;

	private bool _initialBuild;

	private static readonly object CatGate = new object();

	private static SoftwareCatalog _cat;

	private static DateTime _catStamp;

	public static SemanticSearchService Instance { get; } = new SemanticSearchService();

	public AiSearchState State { get; private set; }

	public double Progress { get; private set; } = -1.0;

	public string Error { get; private set; } = "";

	public bool Enabled
	{
		get
		{
			try
			{
				return UserPrefs.Current.Get("ai.search_enabled", fallback: false);
			}
			catch (Exception)
			{
				return false;
			}
		}
		private set
		{
			try
			{
				UserPrefs.Current.Set("ai.search_enabled", value);
			}
			catch (Exception ex)
			{
				Diag.Silent("AiSearch.pref", ex);
			}
		}
	}

	public bool IsReady
	{
		get
		{
			if (State != AiSearchState.Ready)
			{
				if (State == AiSearchState.Indexing && _building > 0)
				{
					return !_initialBuild;
				}
				return false;
			}
			return true;
		}
	}

	public bool Busy
	{
		get
		{
			AiSearchState state = State;
			if ((uint)(state - 1) <= 1u)
			{
				return true;
			}
			return false;
		}
	}

	private static string SeedDoneMarker => Path.Combine(AppPaths.Local, "ai_seed.done");

	private static string RemoveMarker => Path.Combine(AiModelManifest.Root, "remove.pending");

	public event Action Changed;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private SemanticSearchService()
	{
	}

	public void Initialize()
	{
		if (_ui != null)
		{
			return;
		}
		_ui = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
		Register("app.features", () => ((string Version, IReadOnlyList<SemanticItem> Items))(Version: VersionTag(), Items: AiFeatureCatalog.All()));
		Register("hub.catalog", LoadCachedCatalog);
		Register("hub.browserext", LoadCachedExtensions);
		_idle = new DispatcherTimer(DispatcherPriority.Background, _ui)
		{
			Interval = TimeSpan.FromSeconds(15L)
		};
		_idle.Tick += (object? _, EventArgs __) =>
		{
			UnloadIfIdle();
		};
		_idle.Start();
		if (!Enabled && File.Exists(RemoveMarker))
		{
			try
			{
				Directory.Delete(AiModelManifest.Root, recursive: true);
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
			{
				Diag.Silent("AiSearch.cleanup", ex);
			}
		}
		if (Enabled)
		{
			if (AiModelManifest.Installed())
			{
				SetState(AiSearchState.Ready);
			}
			else
			{
				Enabled = false;
			}
		}
		ApplyInstallerSeed();
	}

	internal static bool SeedWantsAi(string text)
	{
		return AppSettings.ParseConsentSeed(text) == "1";
	}

	private void ApplyInstallerSeed()
	{
		try
		{
			if (Enabled || File.Exists(SeedDoneMarker))
			{
				return;
			}
			string path = Path.Combine(AppContext.BaseDirectory, "ai.seed");
			if (!File.Exists(path) || !SeedWantsAi(File.ReadAllText(path)))
			{
				return;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AiSearch.seed", ex);
			return;
		}
		DispatcherTimer t = new DispatcherTimer(DispatcherPriority.Background, _ui)
		{
			Interval = TimeSpan.FromSeconds(10L)
		};
		t.Tick += async (object? _, EventArgs __) =>
		{
			t.Stop();
			if (!Enabled && !Busy)
			{
				bool flag = await TurnOnAsync(null, preConfirmed: true);
				if (flag || State != AiSearchState.Error)
				{
					try
					{
						Directory.CreateDirectory(AppPaths.Local);
						File.WriteAllText(SeedDoneMarker, flag ? "1" : "cancel");
					}
					catch (Exception ex2) when (ex2 is IOException || ex2 is UnauthorizedAccessException)
					{
						Diag.Silent("AiSearch.seedDone", ex2);
					}
				}
			}
		};
		t.Start();
	}

	private static string VersionTag()
	{
		return typeof(SemanticSearchService).Assembly.GetName().Version?.ToString() ?? "0";
	}

	private static (string, IReadOnlyList<SemanticItem>) LoadCachedCatalog()
	{
		SoftwareCatalog softwareCatalog = CachedCatalog();
		if (softwareCatalog == null)
		{
			return ("", Array.Empty<SemanticItem>());
		}
		return (softwareCatalog.Revision.ToString(), CatalogSemanticSource.Items(softwareCatalog));
	}

	private static (string, IReadOnlyList<SemanticItem>) LoadCachedExtensions()
	{
		SoftwareCatalog softwareCatalog = CachedCatalog();
		if (softwareCatalog == null)
		{
			return ("", Array.Empty<SemanticItem>());
		}
		return (softwareCatalog.Revision.ToString(), BrowserExtLogic.SemanticItems(softwareCatalog.BrowserExtensions, softwareCatalog.BrowserExtensionGroups));
	}

	public static SoftwareCatalog CachedCatalog()
	{
		try
		{
			string path = Path.Combine(AppPaths.Local, "software", "catalog.envelope");
			DateTime dateTime = (File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue);
			lock (CatGate)
			{
				if (_cat != null && dateTime == _catStamp)
				{
					return _cat;
				}
				_cat = SoftwareCenterService.LoadCachedCatalog()?.Trust?.Catalog;
				_catStamp = dateTime;
				return _cat;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AiSearch.catalog", ex);
			return null;
		}
	}

	public void Register(string sourceId, Func<(string Version, IReadOnlyList<SemanticItem> Items)> load)
	{
		if (string.IsNullOrEmpty(sourceId) || load == null)
		{
			return;
		}
		Source s;
		lock (_gate)
		{
			if (!_sources.TryGetValue(sourceId, out s))
			{
				Dictionary<string, Source> sources = _sources;
				Source source = new Source
				{
					Id = sourceId
				};
				Source value = source;
				s = source;
				sources[sourceId] = value;
			}
			s.Load = load;
			s.Generation++;
			s.Cache.Clear();
			s.CacheOrder.Clear();
		}
		if (IsReady)
		{
			Task.Run(() => BuildAsync(s, null, cacheOnly: true));
		}
	}

	public IReadOnlyList<string> Hits(string sourceId, string query, Action onReady)
	{
		return Result(sourceId, query, onReady)?.Hits;
	}

	public AiResult Result(string sourceId, string query, Action onReady)
	{
		if (!Enabled || !IsReady || !SemanticRank.WorthAsking(query))
		{
			return null;
		}
		string q = query.Trim();
		Source s;
		lock (_gate)
		{
			if (!_sources.TryGetValue(sourceId ?? "", out s))
			{
				return null;
			}
			if (s.Cache.TryGetValue(q, out var value))
			{
				return value;
			}
			if (s.Index == null || s.IndexGeneration != s.Generation)
			{
				if (onReady != null && !s.Waiters.Contains(onReady))
				{
					s.Waiters.Add(onReady);
				}
				if (!s.Queued)
				{
					s.Queued = true;
					Task.Run(() => BuildAsync(s, null));
				}
				return null;
			}
			s.PendingReady = onReady;
			if (s.Pending == q)
			{
				return null;
			}
			s.Pending = q;
		}
		Task.Run(() => QueryAsync(s, q));
		return null;
	}

	public AiResult ResultAll(string sourceId, IReadOnlyList<string> queries, Action onReady)
	{
		List<string> list = (queries ?? Array.Empty<string>()).Select((string x) => (x ?? "").Replace('\u001e', ' ').Trim()).Where(SemanticRank.WorthAsking).ToList();
		if (list.Count == 0)
		{
			return null;
		}
		return Result(sourceId, string.Join('\u001e'.ToString(), list), onReady);
	}

	private async Task QueryAsync(Source s, string q)
	{
		AiResult hits = null;
		await _work.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			SemanticIndex index;
			lock (_gate)
			{
				if (s.Pending != q)
				{
					return;
				}
				index = s.Index;
			}
			BgeM3Embedder bgeM3Embedder = EnsureModel();
			if (bgeM3Embedder == null || index == null)
			{
				return;
			}
			List<AiResult> list = new List<AiResult>();
			string[] array = q.Split('\u001e', StringSplitOptions.RemoveEmptyEntries);
			foreach (string text in array)
			{
				Dictionary<string, float> scores = SemanticRank.Scores(bgeM3Embedder.EmbedOne(text), index.Vectors);
				list.Add(new AiResult(SemanticRank.Hits(scores, FeatureRank.Threshold(s.Id)), scores));
			}
			hits = MultiIntent.Merge(list);
			_lastUse = DateTime.UtcNow;
		}
		catch (Exception ex)
		{
			Diag.Log("AiSearch", "Warn", "query", ex);
		}
		finally
		{
			_work.Release();
		}
		Action action = null;
		lock (_gate)
		{
			if (s.Pending == q)
			{
				s.Pending = null;
				action = s.PendingReady;
				s.PendingReady = null;
			}
			if (hits != null)
			{
				s.Cache[q] = hits;
				s.CacheOrder.Enqueue(q);
				while (s.CacheOrder.Count > 32)
				{
					s.Cache.Remove(s.CacheOrder.Dequeue());
				}
			}
		}
		if (hits != null && action != null)
		{
			Post(action);
		}
	}

	private BgeM3Embedder EnsureModel()
	{
		if (_emb != null)
		{
			return _emb;
		}
		if (!AiModelManifest.Installed())
		{
			return null;
		}
		_emb = new BgeM3Embedder(AiModelManifest.ModelDir);
		_lastUse = DateTime.UtcNow;
		return _emb;
	}

	private void ReleaseModel()
	{
		Task.Run(async () =>
		{
			await _work.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
			try
			{
				_emb?.Dispose();
				_emb = null;
			}
			catch (Exception ex)
			{
				Diag.Silent("AiSearch.release", ex);
			}
			finally
			{
				_work.Release();
			}
			GC.Collect();
		});
	}

	private void UnloadIfIdle()
	{
		if (_emb == null || DateTime.UtcNow - _lastUse < IdleUnload)
		{
			return;
		}
		Task.Run(() =>
		{
			if (_work.Wait(0))
			{
				try
				{
					_emb?.Dispose();
					_emb = null;
				}
				catch (Exception ex)
				{
					Diag.Silent("AiSearch.unload", ex);
				}
				finally
				{
					_work.Release();
				}
				GC.Collect();
			}
		});
	}

	private async Task BuildAsync(Source s, Action<double> progress, bool cacheOnly = false)
	{
		await _work.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
		Interlocked.Increment(ref _building);
		bool flag = progress == null && State == AiSearchState.Ready;
		List<Action> list = null;
		try
		{
			CancellationToken token = _cts.Token;
			long generation;
			Func<(string, IReadOnlyList<SemanticItem>)> load;
			lock (_gate)
			{
				generation = s.Generation;
				load = s.Load;
			}
			if (s.Index != null && s.IndexGeneration == generation)
			{
				return;
			}
			var (sourceVersion, readOnlyList) = load();
			if (readOnlyList == null || readOnlyList.Count == 0)
			{
				return;
			}
			string path = Path.Combine(AiModelManifest.Root, SemanticIndexFile.FileName(s.Id));
			SemanticIndex semanticIndex = s.Index;
			if (semanticIndex == null && File.Exists(path))
			{
				using FileStream s2 = File.OpenRead(path);
				semanticIndex = SemanticIndexFile.Read(s2, "bge-m3-int8@4de1325");
			}
			var (semanticIndex2, list2) = SemanticIndexFile.Plan(semanticIndex, SemanticItem.Expand(readOnlyList), "bge-m3-int8@4de1325", s.Id, sourceVersion, 1024);
			if ((list2.Count > 0) & cacheOnly)
			{
				return;
			}
			if (list2.Count > 0)
			{
				if (flag)
				{
					Progress = 0.0;
					SetState(AiSearchState.Indexing);
				}
				BgeM3Embedder bgeM3Embedder = EnsureModel() ?? throw new InvalidOperationException("model missing");
				try
				{
					for (int i = 0; i < list2.Count; i += 32)
					{
						token.ThrowIfCancellationRequested();
						List<SemanticItem> list3 = list2.Skip(i).Take(32).ToList();
						float[][] array = bgeM3Embedder.Embed(list3.Select((SemanticItem c) => c.Text).ToList(), 128, token);
						for (int num = 0; num < list3.Count; num++)
						{
							semanticIndex2.Items[list3[num].Key] = (SemanticIndexFile.Hash(list3[num].Text), array[num]);
						}
						double num2 = Math.Min(1.0, (double)(i + list3.Count) / (double)list2.Count);
						_lastUse = DateTime.UtcNow;
						if (progress != null)
						{
							progress(num2);
						}
						else if (flag)
						{
							Progress = num2;
							Post(() =>
							{
								Changed?.Invoke();
							});
						}
					}
				}
				finally
				{
					Directory.CreateDirectory(AiModelManifest.Root);
					using FileStream s3 = File.Create(path);
					SemanticIndexFile.Write(s3, semanticIndex2);
				}
			}
			lock (_gate)
			{
				if (s.Generation == generation)
				{
					s.Index = semanticIndex2;
					s.IndexGeneration = generation;
					s.Cache.Clear();
					s.CacheOrder.Clear();
				}
				list = s.Waiters.ToList();
				s.Waiters.Clear();
			}
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex2)
		{
			Diag.Log("AiSearch", "Warn", "index " + s.Id, ex2);
		}
		finally
		{
			lock (_gate)
			{
				s.Queued = false;
			}
			Interlocked.Decrement(ref _building);
			_work.Release();
			if (flag && State == AiSearchState.Indexing && _building == 0)
			{
				Progress = -1.0;
				SetState(AiSearchState.Ready);
			}
		}
		if (list == null)
		{
			return;
		}
		foreach (Action item in list)
		{
			Post(item);
		}
	}

	public async Task<bool> TurnOnAsync(Window owner, bool preConfirmed = false)
	{
		Initialize();
		if (Busy)
		{
			return false;
		}
		bool flag = !AiModelManifest.Installed();
		if (!preConfirmed && !AiSearchDialogs.ConfirmTurnOn(owner, flag))
		{
			return false;
		}
		Error = "";
		_cts = new CancellationTokenSource();
		CancellationToken ct = _cts.Token;
		Enabled = true;
		try
		{
			if (flag)
			{
				Progress = 0.0;
				SetState(AiSearchState.Downloading);
				if (owner != null)
				{
					Post(() =>
					{
						AiProgressWindow.ShowFor(owner);
					});
				}
				await Task.Run(() => AiDownloader.DownloadAllAsync((long done, long total) =>
				{
					Progress = ((total > 0) ? ((double)done / (double)total) : (-1.0));
					Post(() =>
					{
						Changed?.Invoke();
					});
				}, ct), ct);
			}
			try
			{
				File.Delete(RemoveMarker);
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
			{
			}
			Progress = 0.0;
			_initialBuild = true;
			SetState(AiSearchState.Indexing);
			if (owner != null)
			{
				Post(() =>
				{
					AiProgressWindow.ShowFor(owner);
				});
			}
			await _work.WaitAsync(ct);
			try
			{
				await Task.Run(() => EnsureModel() ?? throw new InvalidOperationException("model files missing"), ct);
			}
			finally
			{
				_work.Release();
			}
			List<Source> all;
			lock (_gate)
			{
				all = _sources.Values.ToList();
			}
			for (int i = 0; i < all.Count; i++)
			{
				int k = i;
				await Task.Run(() => BuildAsync(all[k], (double p) =>
				{
					Progress = ((double)k + p) / (double)all.Count;
					Post(() =>
					{
						Changed?.Invoke();
					});
				}), ct);
				ct.ThrowIfCancellationRequested();
			}
			_initialBuild = false;
			ReleaseModel();
			Progress = -1.0;
			SetState(AiSearchState.Ready);
			return true;
		}
		catch (OperationCanceledException)
		{
			_initialBuild = false;
			Enabled = false;
			Progress = -1.0;
			SetState(AiSearchState.Off);
			return false;
		}
		catch (Exception ex3)
		{
			_initialBuild = false;
			bool flag2 = ex3 is HttpRequestException || ex3 is IOException;
			Diag.Log("AiSearch", flag2 ? "Warn" : "Error", "turn on", ex3);
			Enabled = false;
			Progress = -1.0;
			SemanticSearchService semanticSearchService = this;
			string error;
			if (flag2)
			{
				error = L("Không tải được model AI (kiểm tra mạng rồi thử lại). Phần đã tải được giữ lại để tải tiếp.", "Could not download the AI model (check the connection and try again). The downloaded part is kept to resume.");
			}
			else if (ex3 is InvalidDataException)
			{
				error = L("Tệp model tải về không khớp mã kiểm tra SHA-256 nên đã bị xoá. Thử bật lại.", "The downloaded model file failed the SHA-256 check and was deleted. Try turning it on again.");
			}
			else
			{
				error = ((((ex3 as DllNotFoundException) ?? (ex3.InnerException as DllNotFoundException) ?? (ex3.InnerException?.InnerException as DllNotFoundException)) != null) ? L("Không nạp được bộ chạy AI (thiếu tệp DLL cạnh CA05). Cài lại CA05 rồi thử lại.", "Could not load the AI runtime (a DLL next to CA05 is missing). Reinstall CA05 and try again.") : L("Không bật được tìm kiếm AI. Chi tiết đã ghi vào nhật ký chẩn đoán.", "Could not turn on AI search. Details were written to the diagnostic log."));
			}
			semanticSearchService.Error = error;
			SetState(AiSearchState.Error);
			return false;
		}
	}

	public void Cancel()
	{
		try
		{
			_cts.Cancel();
		}
		catch (ObjectDisposedException)
		{
		}
	}

	public void TurnOff()
	{
		Cancel();
		Enabled = false;
		Task.Run(async () =>
		{
			await _work.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
			try
			{
				_emb?.Dispose();
				_emb = null;
			}
			catch (Exception ex)
			{
				Diag.Silent("AiSearch.off", ex);
			}
			finally
			{
				_work.Release();
			}
		});
		Error = "";
		Progress = -1.0;
		SetState(AiSearchState.Off);
	}

	public async Task<bool> RemoveAsync(Window owner)
	{
		long bytes = AiModelManifest.DiskBytes();
		if (!AiSearchDialogs.ConfirmRemove(owner, bytes))
		{
			return false;
		}
		Cancel();
		Enabled = false;
		await _work.WaitAsync();
		try
		{
			try
			{
				_emb?.Dispose();
			}
			catch (Exception ex)
			{
				Diag.Silent("AiSearch.remove", ex);
			}
			_emb = null;
			lock (_gate)
			{
				foreach (Source value in _sources.Values)
				{
					value.Index = null;
					value.IndexGeneration = -1L;
					value.Cache.Clear();
					value.CacheOrder.Clear();
				}
			}
			GC.Collect();
			GC.WaitForPendingFinalizers();
			await Task.Run(() =>
			{
				try
				{
					if (Directory.Exists(AiModelManifest.Root))
					{
						Directory.Delete(AiModelManifest.Root, recursive: true);
					}
				}
				catch (Exception ex2) when (ex2 is IOException || ex2 is UnauthorizedAccessException)
				{
					foreach (string item in Directory.EnumerateFiles(AiModelManifest.Root, "*", SearchOption.AllDirectories))
					{
						try
						{
							File.Delete(item);
						}
						catch (Exception ex3) when (ex3 is IOException || ex3 is UnauthorizedAccessException)
						{
						}
					}
					try
					{
						File.WriteAllText(RemoveMarker, "1");
					}
					catch (Exception ex4) when (ex4 is IOException || ex4 is UnauthorizedAccessException)
					{
					}
				}
			});
		}
		finally
		{
			_work.Release();
		}
		Error = "";
		Progress = -1.0;
		SetState(AiSearchState.Off);
		return true;
	}

	private void SetState(AiSearchState s)
	{
		State = s;
		Post(() =>
		{
			Changed?.Invoke();
		});
	}

	private void Post(Action a)
	{
		Dispatcher dispatcher = _ui ?? Application.Current?.Dispatcher;
		if (dispatcher == null)
		{
			try
			{
				a();
				return;
			}
			catch (Exception ex)
			{
				Diag.Silent("AiSearch.post", ex);
				return;
			}
		}
		dispatcher.BeginInvoke((Action)(() =>
		{
			try
			{
				a();
			}
			catch (Exception ex2)
			{
				Diag.Silent("AiSearch.cb", ex2);
			}
		}), DispatcherPriority.Background);
	}

	public string StatusText()
	{
		string text = ((Progress >= 0.0) ? $" {Math.Round(Progress * 100.0)}%" : "");
		return State switch
		{
			AiSearchState.Downloading => L("AI: đang tải" + text, "AI: downloading" + text), 
			AiSearchState.Indexing => L("AI: đang chuẩn bị" + text, "AI: preparing" + text), 
			AiSearchState.Ready => L("AI: Bật", "AI: On"), 
			AiSearchState.Error => L("AI: lỗi", "AI: error"), 
			_ => L("AI: Tắt", "AI: Off"), 
		};
	}
}
