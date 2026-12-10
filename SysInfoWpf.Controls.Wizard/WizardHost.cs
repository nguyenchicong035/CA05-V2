using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Ai;
using SysInfoWpf.Services.AiSearch;
using SysInfoWpf.Services.Wizard;

namespace SysInfoWpf.Controls.Wizard;

public sealed class WizardHost : UserControl
{
	public readonly IWizardFlow Flow;

	public readonly WizardState State = new WizardState();

	public readonly StepHeader Steps = new StepHeader
	{
		Visibility = Visibility.Collapsed
	};

	public readonly ChipBar Chips = new ChipBar();

	public readonly TextBox Search = new TextBox
	{
		Width = 240.0,
		Height = 34.0,
		VerticalContentAlignment = VerticalAlignment.Center,
		Padding = new Thickness(8.0, 0.0, 8.0, 0.0)
	};

	public readonly PickCardGrid Cards = new PickCardGrid();

	public readonly SelectionBar Bar = new SelectionBar();

	public readonly ReviewPage Review = new ReviewPage
	{
		Visibility = Visibility.Collapsed
	};

	public readonly ProgressPage Run = new ProgressPage
	{
		Visibility = Visibility.Collapsed
	};

	private readonly DockPanel _pick = new DockPanel();

	private readonly DispatcherTimer _searchTimer = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(250L)
	};

	private readonly Stopwatch _clock = new Stopwatch();

	private CancellationTokenSource _cts;

	private string _chip = "";

	private List<PickCardItem> _items = new List<PickCardItem>();

	public Action<string> Searching;

	public Func<string, IEnumerable<PickCardItem>, IEnumerable<PickCardItem>> Reorder;

	private readonly Grid _searchWrap = new Grid
	{
		Margin = new Thickness(12.0, 0.0, 0.0, 0.0),
		VerticalAlignment = VerticalAlignment.Center
	};

	private TextBlock _searchHint;

	private readonly StackPanel _searchRow = new StackPanel
	{
		Orientation = Orientation.Horizontal,
		VerticalAlignment = VerticalAlignment.Center
	};

	private string _aiSource;

	private Func<PickCardItem, string> _aiKey = (PickCardItem it) => it.Id;

	private Func<PickCardItem, SemanticItem> _aiDescribe;

	private string _aiVer;

	public Func<CancellationToken, Task<IDisposable>> RunGate;

	public string RunGateNote = "";

	private bool _stopping;

	public bool IsRunning => State.Running;

	public WizardStep Step => State.Step;

	public IReadOnlyList<PickCardItem> Items => _items;

	public string ChipKey => _chip;

	public (int Finished, int Total) RunCounts
	{
		get
		{
			(int, int, int, int) tuple = WizardLogic.Counts(State);
			return (Finished: tuple.Item3, Total: tuple.Item4);
		}
	}

	public event Action<PickCardItem> CardInvoked;

	public event Action RunFinished;

	public event Action<IReadOnlyList<PickCardItem>> BarPainted;

	public event Action<PickCardItem> ReviewItemRemoved;

	public WizardHost(IWizardFlow flow)
	{
		WizardHost wizardHost = this;
		Flow = flow ?? throw new ArgumentNullException("flow");
		Resources.MergedDictionaries.Add(WizardLook.Resources());
		State.Mode = (Cards.Mode = flow.Mode);
		Grid grid = new Grid
		{
			Margin = new Thickness(20.0, 10.0, 20.0, 6.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.Children.Add(Chips);
		Grid searchWrap = _searchWrap;
		_searchHint = WizardLook.Muted(new TextBlock
		{
			Text = WizardText.L("Tìm…", "Search…"),
			IsHitTestVisible = false,
			Margin = new Thickness(11.0, 0.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		});
		searchWrap.Children.Add(Search);
		searchWrap.Children.Add(_searchHint);
		AutomationProperties.SetName(Search, WizardText.L("Tìm", "Search"));
		_searchRow.Children.Add(searchWrap);
		Grid.SetColumn(_searchRow, 1);
		grid.Children.Add(_searchRow);
		Search.TextChanged += (object _, TextChangedEventArgs __) =>
		{
			wizardHost._searchHint.Visibility = ((wizardHost.Search.Text.Length != 0) ? Visibility.Collapsed : Visibility.Visible);
			wizardHost._searchTimer.Stop();
			wizardHost._searchTimer.Start();
		};
		Search.KeyDown += (object _, KeyEventArgs e) =>
		{
			if (e.Key == Key.Escape)
			{
				wizardHost.Search.Text = "";
			}
		};
		_searchTimer.Tick += (object? _, EventArgs __) =>
		{
			wizardHost._searchTimer.Stop();
			wizardHost.Refilter();
		};
		Chips.ChipChanged += (string k) =>
		{
			wizardHost._chip = k;
			wizardHost.Chips.SetChips(flow.Chips, wizardHost._chip);
			wizardHost.Refilter();
		};
		Cards.SelectionChanged += SyncSelection;
		Cards.CardInvoked += (PickCardItem it) =>
		{
			wizardHost.CardInvoked?.Invoke(it);
		};
		Cards.ClearSearchRequested += () =>
		{
			wizardHost.Search.Text = "";
			wizardHost.Search.Focus();
		};
		DockPanel.SetDock(grid, Dock.Top);
		_pick.Children.Add(grid);
		if (flow.Mode != PickMode.Action)
		{
			DockPanel.SetDock(Bar, Dock.Bottom);
			_pick.Children.Add(Bar);
		}
		_pick.Children.Add(Cards);
		Bar.Primary.Click += (object _, RoutedEventArgs __) =>
		{
			wizardHost.GoTo((!wizardHost.State.Running) ? WizardStep.Review : WizardStep.Run);
		};
		Steps.BackToFirst += () =>
		{
			wizardHost.GoTo(WizardStep.Pick);
		};
		Review.BackRequested += () =>
		{
			wizardHost.GoTo(WizardStep.Pick);
		};
		Review.StartRequested += () =>
		{
			wizardHost.StartAsync();
		};
		Review.AgreeChanged += () =>
		{
			wizardHost.State.Agreed = wizardHost.Review.Agree.IsChecked == true;
			wizardHost.Review.Paint(WizardLogic.CanStart(wizardHost.State) || !wizardHost.State.RequireAgree);
		};
		Review.ItemRemoved += (PickCardItem it) =>
		{
			it.Selected = false;
			wizardHost.Cards.RefreshCards();
			wizardHost.SyncSelection();
			wizardHost.ReviewItemRemoved?.Invoke(it);
			if (wizardHost.State.Step == WizardStep.Review)
			{
				wizardHost.FillReview();
			}
		};
		Run.StopRequested += StopAll;
		Run.RetryRequested += Retry;
		Run.DoneRequested += () =>
		{
			wizardHost.GoTo(WizardStep.Pick);
		};
		Grid grid2 = new Grid
		{
			RowDefinitions = 
			{
				new RowDefinition
				{
					Height = GridLength.Auto
				},
				new RowDefinition
				{
					Height = new GridLength(1.0, GridUnitType.Star)
				}
			},
			Children = { (UIElement)Steps }
		};
		FrameworkElement[] array = new FrameworkElement[3] { _pick, Review, Run };
		foreach (FrameworkElement element in array)
		{
			Grid.SetRow(element, 1);
			grid2.Children.Add(element);
		}
		Content = grid2;
		Chips.SetChips(flow.Chips, _chip);
		PaintBar();
	}

	public async Task LoadAsync(CancellationToken ct = default(CancellationToken))
	{
		Cards.ShowEmpty(empty: true, WizardText.Loading, showClear: false);
		HashSet<string> keep = new HashSet<string>(State.Selected, StringComparer.Ordinal);
		List<PickCardItem> list = (await Flow.LoadAsync(ct)).ToList();
		foreach (PickCardItem item in list)
		{
			item.Selected = item.Selected || keep.Contains(item.Id);
		}
		SetItems(list);
	}

	public void SetItems(IReadOnlyList<PickCardItem> items)
	{
		_items = (items ?? Array.Empty<PickCardItem>()).ToList();
		RegisterAiItems();
		Cards.SetItems(_items);
		Refilter();
		SyncSelection();
		if (State.Step == WizardStep.Review && State.Selected.Count == 0)
		{
			GoTo(WizardStep.Pick);
		}
	}

	public void SetSearch(string text)
	{
		if (!(Search.Text == (text ?? "")))
		{
			Search.Text = text ?? "";
			_searchTimer.Stop();
		}
	}

	public void Refilter()
	{
		string q = Search.Text.Trim();
		Searching?.Invoke(q);
		AiResult res = ((_aiSource != null && q.Length > 0) ? SemanticSearchService.Instance.Result(_aiSource, q, () =>
		{
			if (Search.Text.Trim() == q)
			{
				Refilter();
			}
		}) : null);
		if (res == null)
		{
			Cards.SetFilter((PickCardItem it) => Flow.Matches(it, _chip, q), q.Length > 0, (q.Length > 0) ? WizardText.NoResults(q) : WizardText.NoMatch, (Reorder == null || q.Length == 0) ? null : new Func<IEnumerable<PickCardItem>, IEnumerable<PickCardItem>>(Re));
			return;
		}
		IReadOnlyList<string> ai = res.Hits;
		Cards.SetFilter((PickCardItem it) => Flow.Matches(it, _chip, q) || (AiRank(it) != int.MaxValue && Flow.Matches(it, _chip, "")), searching: true, WizardText.NoResults(q), (IEnumerable<PickCardItem> list) =>
		{
			List<PickCardItem> source = list.ToList();
			List<PickCardItem> list2 = SemanticRank.OrderByRelevance(source.Where((PickCardItem it) => Flow.Matches(it, _chip, q)), (PickCardItem _) => 0, _aiKey, res.Scores);
			HashSet<PickCardItem> have = new HashSet<PickCardItem>(list2);
			return Re(list2.Concat(source.Where((PickCardItem it) => !have.Contains(it)).OrderBy(AiRank)));
		});
		int AiRank(PickCardItem it)
		{
			return SemanticRank.AiOrder(ai, _aiKey(it));
		}
		IEnumerable<PickCardItem> Re(IEnumerable<PickCardItem> list)
		{
			return Reorder?.Invoke(q, list) ?? list;
		}
	}

	public void EnableAi(string sourceId, Func<PickCardItem, SemanticItem> describe = null, Func<PickCardItem, string> key = null, bool chip = true)
	{
		bool flag = _aiSource == null;
		_aiSource = sourceId;
		_aiDescribe = describe;
		if (key != null)
		{
			_aiKey = key;
		}
		RegisterAiItems();
		if (!flag)
		{
			return;
		}
		if (chip)
		{
			AiSearchBox aiSearchBox = new AiSearchBox(Search, _searchHint, _searchWrap, new CornerRadius(5.0), default, Search);
			aiSearchBox.Button.HorizontalAlignment = HorizontalAlignment.Right;
			aiSearchBox.Button.Margin = new Thickness(0.0, 0.0, 5.0, 0.0);
			Search.Padding = new Thickness(Search.Padding.Left, 0.0, 62.0, 0.0);
			_searchWrap.Children.Add(aiSearchBox.Button);
		}
		AiSearchHook.Attach(this, () =>
		{
			if (Search.Text.Trim().Length > 0)
			{
				Refilter();
			}
		});
	}

	public static SemanticItem DefaultAiItem(PickCardItem it)
	{
		return new SemanticItem(it.Id, SemanticRank.Text(it.Title, it.Sub, it.Badge));
	}

	private void RegisterAiItems()
	{
		if (_aiSource == null || _aiDescribe == null || _items.Count == 0)
		{
			return;
		}
		List<SemanticItem> snap = (from x in _items.Select(_aiDescribe)
			where x != null
			select x).ToList();
		string ver = SemanticIndexFile.Hash(string.Join("\n", snap.Select((SemanticItem s) => s.Key + "\t" + string.Join("\t", s.Texts)))).ToString("x");
		if (!(ver == _aiVer))
		{
			_aiVer = ver;
			SemanticSearchService.Instance.Register(_aiSource, () => ((string Version, IReadOnlyList<SemanticItem> Items))(Version: ver, Items: snap));
		}
	}

	public void SyncPicked()
	{
		Cards.RefreshCards();
		SyncSelection();
		if (State.Step == WizardStep.Review && State.Selected.Count == 0)
		{
			GoTo(WizardStep.Pick);
		}
	}

	private void SyncSelection()
	{
		List<string> now = (from i in _items
			where i.Selected
			select i.Id).ToList();
		State.Selected.RemoveAll((string id) => !now.Contains(id));
		foreach (string item in now.Where((string id) => !State.Selected.Contains(id)))
		{
			State.Selected.Add(item);
		}
		PaintBar();
	}

	private List<PickCardItem> Picked()
	{
		Dictionary<string, PickCardItem> byId = _items.ToDictionary((PickCardItem i) => i.Id, StringComparer.Ordinal);
		return (from id in State.Selected.Where(byId.ContainsKey)
			select byId[id]).ToList();
	}

	private void PaintBar()
	{
		List<PickCardItem> list = Picked();
		Bar.Update(list.Count, list.Select((PickCardItem p) => p.Title), (list.Count == 0) ? Flow.PrimaryText(0) : WizardText.Continue, !State.Running || State.Step != WizardStep.Run);
		if (State.Running)
		{
			Bar.Primary.Content = WizardText.ViewProgress;
			Bar.Primary.ToolTip = WizardText.ViewProgressTip;
			Bar.Primary.IsEnabled = true;
		}
		BarPainted?.Invoke(list);
	}

	public void GoTo(WizardStep to)
	{
		to = WizardLogic.Go(State, to);
		if (to == WizardStep.Review)
		{
			FillReview();
		}
		_pick.Visibility = ((to != WizardStep.Pick) ? Visibility.Collapsed : Visibility.Visible);
		Review.Visibility = ((to != WizardStep.Review) ? Visibility.Collapsed : Visibility.Visible);
		Run.Visibility = ((to != WizardStep.Run) ? Visibility.Collapsed : Visibility.Visible);
		Steps.Visibility = ((to == WizardStep.Pick) ? Visibility.Collapsed : Visibility.Visible);
		Steps.Paint((int)to);
		PaintBar();
		Control focus = to switch
		{
			WizardStep.Run => (Control)(Run.Done.IsEnabled ? Run.Done : Run.Stop), 
			WizardStep.Review => Review.Agree.IsVisible ? ((ButtonBase)Review.Agree) : ((ButtonBase)Review.Primary), 
			_ => Bar.Primary, 
		};
		Dispatcher.BeginInvoke((Action)(() =>
		{
			if (focus.IsVisible && focus.IsEnabled)
			{
				focus.Focus();
			}
		}), DispatcherPriority.Loaded);
	}

	private void FillReview()
	{
		List<PickCardItem> list = Picked();
		if (list.Count == 0)
		{
			GoTo(WizardStep.Pick);
			return;
		}
		Review.OptionsHost.Content = null;
		Review.TermsHost.Content = null;
		Review.RequireAgree = true;
		Review.Agree.IsChecked = (State.Agreed = false);
		Flow.BuildReview(Review, list);
		State.RequireAgree = Review.RequireAgree;
		Review.SetPicked(list, Flow.PrimaryText(list.Count));
	}

	private async Task StartAsync()
	{
		State.Agreed = Review.Agree.IsChecked == true;
		if (!WizardLogic.CanStart(State))
		{
			return;
		}
		if (!(SynchronizationContext.Current is DispatcherSynchronizationContext))
		{
			SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher));
		}
		List<PickCardItem> picked = Picked();
		WizardLogic.Begin(State, picked.Select((PickCardItem p) => p.Id));
		Run.SetRows(picked);
		_cts = new CancellationTokenSource();
		_stopping = false;
		_clock.Restart();
		GoTo(WizardStep.Run);
		Run.Paint(State, _clock.Elapsed);
		Progress<WizardItemState> progress = new Progress<WizardItemState>((WizardItemState st) =>
		{
			WizardLogic.Report(State, st);
			Run.Paint(State, _clock.Elapsed, _stopping);
		});
		DispatcherTimer etaTick = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
		{
			Interval = TimeSpan.FromSeconds(1L)
		};
		etaTick.Tick += (object? _, EventArgs __) =>
		{
			if (State.Running && _clock.IsRunning)
			{
				Run.Paint(State, _clock.Elapsed, _stopping);
			}
		};
		etaTick.Start();
		bool cancelled = false;
		IDisposable gate = null;
		try
		{
			if (RunGate != null)
			{
				Run.WaitNote = RunGateNote;
				Run.Paint(State, _clock.Elapsed);
				gate = await RunGate(_cts.Token);
				Run.WaitNote = "";
				Run.Paint(State, _clock.Elapsed, _stopping);
			}
			await Flow.RunAsync(picked, progress, _cts.Token);
		}
		catch (OperationCanceledException)
		{
			cancelled = true;
		}
		catch (Exception ex2)
		{
			Diag.Log("WizardHost", "Error", "run", ex2);
		}
		finally
		{
			Run.WaitNote = "";
			gate?.Dispose();
			etaTick.Stop();
		}
		await Dispatcher.InvokeAsync(() =>
		{
		}, DispatcherPriority.Background);
		WizardLogic.End(cancelled: cancelled | _cts.IsCancellationRequested, s: State);
		_stopping = false;
		_clock.Stop();
		foreach (PickCardItem item in picked.Where((PickCardItem p) =>
		{
			bool flag = State.Items.TryGetValue(p.Id, out var value);
			if (flag)
			{
				WizardItemKind kind = value.Kind;
				bool flag2 = ((kind == WizardItemKind.Done || kind == WizardItemKind.Skipped) ? true : false);
				flag = flag2;
			}
			return flag;
		}))
		{
			item.Selected = false;
		}
		Cards.RefreshCards();
		SyncSelection();
		Run.Paint(State, _clock.Elapsed);
		if (Run.IsVisible)
		{
			(Run.Retry.IsVisible ? Run.Retry : Run.Done).Focus();
		}
		_cts.Dispose();
		_cts = null;
		RunFinished?.Invoke();
	}

	public void StopAll()
	{
		if (_cts != null && State.Running)
		{
			try
			{
				_cts.Cancel();
			}
			catch (ObjectDisposedException)
			{
				return;
			}
			_stopping = true;
			Run.Paint(State, _clock.Elapsed, stopping: true);
		}
	}

	public void SetWaitNote(string note)
	{
		Run.WaitNote = note ?? "";
		Run.Paint(State, _clock.Elapsed, _stopping);
	}

	private void Retry()
	{
		HashSet<string> hashSet = new HashSet<string>(WizardLogic.RetrySet(State), StringComparer.Ordinal);
		foreach (PickCardItem item in _items)
		{
			item.Selected = hashSet.Contains(item.Id);
		}
		Cards.RefreshCards();
		SyncSelection();
		GoTo(WizardStep.Review);
	}
}
