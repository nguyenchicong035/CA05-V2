using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SysInfoWpf.Services.AutoUpdate;
using SysInfoWpf.Services.Phien5;
using SysInfoWpf.Services.SoftwareCenter;
using SysInfoWpf.Services.SoftwareCenter.History;
using SysInfoWpf.Services.SoftwareCenter.Install;

namespace SysInfoWpf.Services;

internal static class AutoUpdateRunner
{
	private sealed class Ctx
	{
		public SessionSummary Sum;

		public readonly List<PendingUpdate> PendingAdd = new List<PendingUpdate>();

		public readonly List<string> PendingRemove = new List<string>();

		public readonly List<Candidate> ToInstall = new List<Candidate>();

		public bool Finished;
	}

	private sealed class Candidate
	{
		public CatalogApp App;

		public SoftwarePackage Package;

		public string Key = "";

		public string Installed = "";

		public string Name = "";

		public string NameVi = "";

		public string NameEn = "";

		public string Target = "";
	}

	public const string Arg = "--auto-update";

	private const string MutexName = "Local\\CA05.HNQA.AutoUpdate";

	private static readonly TimeSpan Budget = TimeSpan.FromMinutes(110L);

	private static readonly TimeSpan ItemReserve = TimeSpan.FromMinutes(10L);

	private static readonly object JobGate = new object();

	private static (string Vi, string En) Bi(string vi, string en)
	{
		return (Vi: vi, En: en);
	}

	public static Task<int> RunAsync(string[] args)
	{
		return Task.Run(() =>
		{
			DateTime processStartUtc;
			try
			{
				using Process process = Process.GetCurrentProcess();
				processStartUtc = process.StartTime.ToUniversalTime();
			}
			catch (Exception)
			{
				processStartUtc = DateTime.UtcNow;
			}
			using Mutex mutex = new Mutex(initiallyOwned: false, "Local\\CA05.HNQA.AutoUpdate");
			bool flag;
			try
			{
				flag = mutex.WaitOne(0);
			}
			catch (AbandonedMutexException)
			{
				flag = true;
			}
			if (flag)
			{
				Ctx ctx = new Ctx();
				try
				{
					return RunCoreAsync(ctx, processStartUtc).GetAwaiter().GetResult();
				}
				catch (Exception ex3)
				{
					Diag.Log("AutoUpdate", "Error", "phien nen loi", ex3);
					if (ctx.Sum != null && !ctx.Finished)
					{
						try
						{
							(ctx.Sum.ErrorVi, ctx.Sum.ErrorEn) = Bi("Phiên nền dừng vì lỗi bất ngờ (chi tiết trong nhật ký chẩn đoán).", "The background run stopped on an unexpected error (details in the diagnostic log).");
							AddNotRun(ctx, Bi("phiên nền dừng vì lỗi", "the run stopped on an error"));
							Finish(ctx, 1, crashed: true);
						}
						catch (Exception ex4)
						{
							Diag.Log("AutoUpdate", "Error", "ghi phien loi", ex4);
						}
					}
					return 1;
				}
				finally
				{
					try
					{
						mutex.ReleaseMutex();
					}
					catch
					{
					}
				}
			}
			Diag.Log("AutoUpdate", "Info", "da co phien nen khac dang chay => thoat");
			return 0;
		});
	}

	private static async Task<int> RunCoreAsync(Ctx ctx, DateTime processStartUtc)
	{
		AutoUpdateStore store = AutoUpdateService.LoadStore();
		if (!store.Settings.Enabled)
		{
			Diag.Log("AutoUpdate", "Info", "tinh nang dang tat => thoat");
			return 0;
		}
		SessionSummary sum = (ctx.Sum = new SessionSummary
		{
			StartedUtc = DateTime.UtcNow
		});
		List<PendingUpdate> pendingAdd = ctx.PendingAdd;
		List<string> pendingRemove = ctx.PendingRemove;
		Diag.Log("AutoUpdate", "Info", "bat dau phien nen");
		(bool, int?) tuple = AutoUpdateService.ReadBattery();
		GateResult gate = AutoUpdateSession.Check(new GateInput
		{
			ManualSessionRunning = ManualRunning(),
			PendingReboot = PendingRebootReader.Read(),
			OnBattery = tuple.Item1,
			BatteryPercent = tuple.Item2,
			Metered = AutoUpdateService.IsMetered(),
			AllowOnBattery = store.Settings.AllowOnBattery
		});
		sum.Gate = gate.Mode;
		sum.GateVi = gate.Vi;
		sum.GateEn = gate.En;
		if (gate.Mode == GateMode.Defer)
		{
			Diag.Log("AutoUpdate", "Info", "hoan phien: " + gate.En);
			return Finish(ctx);
		}
		CatalogLoadResult catalogLoadResult = await SoftwareCenterService.LoadCatalogAsync().ConfigureAwait(continueOnCapturedContext: false);
		if (catalogLoadResult == null || catalogLoadResult.Trust?.Ok != true)
		{
			(sum.ErrorVi, sum.ErrorEn) = Bi("Không nạp được danh mục phần mềm đã ký (cần mạng hoặc bản lưu còn hạn).", "Could not load the signed software catalog (needs internet or a valid saved copy).");
			Diag.Log("AutoUpdate", "Warn", "khong nap duoc danh muc: " + (catalogLoadResult?.Trust?.Error).ToString() + " " + catalogLoadResult?.OnlineError);
			return Finish(ctx, 2);
		}
		SoftwareCatalog catalog = catalogLoadResult.Trust.Catalog;
		bool hasWinget = AppCenterService.IsAvailable(out var _);
		SoftwareInstallService installer = new SoftwareInstallService();
		IReadOnlyList<CatalogApp> apps = AppCatalog.FromSignedCatalog(catalog, SoftwareCenterService.MachineArch, typeof(AutoUpdateRunner).Assembly.GetName().Version.ToString(), Environment.OSVersion.Version.Build, installer, hasWinget);
		IReadOnlyCollection<CatalogApp> apps2 = apps;
		HashSet<CatalogApp> broken = LinkHealthService.HiddenApps(apps2, await LinkHealthService.RefreshAsync());
		if (broken.Count > 0)
		{
			apps = apps.Where((CatalogApp item) => !broken.Contains(item)).ToList();
		}
		Dictionary<string, SoftwareCategory> dictionary = (from c in catalog.Categories
			group c by c.Slug).ToDictionary((IGrouping<string, SoftwareCategory> g) => g.Key, (IGrouping<string, SoftwareCategory> g) => g.First());
		Dictionary<string, WingetRow> installed = (hasWinget ? AppCatalog.IndexInstalled(AppCenterService.Installed().Rows) : new Dictionary<string, WingetRow>(StringComparer.OrdinalIgnoreCase));
		Dictionary<string, WingetPin> dictionary2 = (hasWinget ? AutoUpdatePolicy.IndexPins(AutoUpdateService.PinList().Pins) : new Dictionary<string, WingetPin>(StringComparer.OrdinalIgnoreCase));
		SoftwareDetectService detector = new SoftwareDetectService();
		long num = ApiSigner.UnixNow();
		bool flag = gate.Mode == GateMode.ScanOnly;
		List<string> list = null;
		List<Candidate> toInstall = ctx.ToInstall;
		foreach (CatalogApp a in apps)
		{
			if (a.ApprovedVersion.Length == 0 || num >= a.ExpiresAt)
			{
				continue;
			}
			bool flag2 = a.DirectVersion != null;
			if (!flag2 && (!hasWinget || a.Id.Length == 0))
			{
				continue;
			}
			string text = InstalledVersion(a, installed, detector);
			if (text.Length == 0)
			{
				continue;
			}
			SoftwarePackage softwarePackage = HubListLogic.PackageFor(a, catalog);
			string key = AutoUpdatePolicy.KeyOf(a.Id, softwarePackage?.Slug);
			if (key.Length == 0)
			{
				continue;
			}
			int? num2 = SoftwareDetectLogic.CompareVersions(text, a.ApprovedVersion);
			bool flag3 = num2.HasValue && num2.GetValueOrDefault() < 0;
			PinKind pinKind = ((!flag2 && dictionary2.TryGetValue(a.Id, out var value)) ? value.Kind : PinKind.None);
			bool pinOwnedByQa = store.OwnedPins.TryGetValue(a.Id ?? "", out var value2) && value2 == pinKind;
			AppPolicy appPolicy = AutoUpdatePolicy.Effective(store.Policies.TryGetValue(key, out var value3) ? new AppPolicy?(value3) : ((AppPolicy?)null), AutoUpdatePolicy.DefaultFor(softwarePackage, dictionary.GetValueOrDefault(a.CategoryKey), a.Interactive), pinKind, pinOwnedByQa);
			string text2 = (string.IsNullOrEmpty(a.Name) ? key : a.Name);
			string text3 = (string.IsNullOrEmpty(a.NameVi) ? text2 : a.NameVi);
			string name = (LanguageManager.IsEnglish ? text2 : text3);
			if (!flag3 || appPolicy == AppPolicy.Never)
			{
				pendingRemove.Add(key);
				continue;
			}
			bool appRunning = false;
			if (appPolicy == AppPolicy.Auto && !a.Interactive && !flag)
			{
				if (list == null)
				{
					list = AutoUpdateService.RunningProcessPaths();
				}
				DetectRule detectRule = a.Detection?.Detect;
				string text4 = detectRule?.DisplayName;
				appRunning = AutoUpdatePolicy.IsAppRunning(AutoUpdateService.InstallDirs((text4 != null && text4.Length > 0) ? text4 : a.Name, detectRule?.Publisher ?? ""), list);
			}
			Candidate candidate = new Candidate
			{
				App = a,
				Package = softwarePackage,
				Key = key,
				Installed = text,
				Name = name,
				NameVi = text3,
				NameEn = text2
			};
			switch (AutoUpdatePolicy.Decide(appPolicy, flag3, a.Interactive, flag, appRunning))
			{
			case AppDecision.Install:
				toInstall.Add(candidate);
				break;
			case AppDecision.Pending:
			{
				bool flag4 = !store.Pending.Any((PendingUpdate p) => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase) && p.ToVersion == a.ApprovedVersion);
				pendingAdd.Add(new PendingUpdate
				{
					Key = key,
					Name = name,
					NameVi = text3,
					NameEn = text2,
					FromVersion = text,
					ToVersion = a.ApprovedVersion
				});
				if (flag4)
				{
					AddItem(sum, candidate, ItemOutcome.PendingApproval);
				}
				break;
			}
			case AppDecision.SkipRunning:
				AddItem(sum, candidate, ItemOutcome.SkippedRunning);
				break;
			case AppDecision.SkipScanOnly:
				AddItem(sum, candidate, ItemOutcome.SkippedScanOnly);
				break;
			case AppDecision.SkipInteractive:
				AddItem(sum, candidate, ItemOutcome.SkippedInteractive);
				break;
			}
		}
		Diag.Log("AutoUpdate", "Info", $"quet xong: {toInstall.Count} cap nhat tu dong, {pendingAdd.Count} cho duyet, scanOnly={flag}");
		if (toInstall.Count > 0)
		{
			RestoreOutcome? restoreOutcome = AutoUpdateSession.Plan(store.Settings.RestoreMode, toInstall.Count, AutoUpdateService.SystemProtectionOn());
			if (!restoreOutcome.HasValue)
			{
				List<RestorePointInfo> list2 = AutoUpdateService.ListRestorePoints();
				bool value4 = AutoUpdateService.CreateRestorePoint("CA05 - " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " (auto update)");
				List<RestorePointInfo> list3 = AutoUpdateService.ListRestorePoints();
				sum.Restore = AutoUpdateSession.Verify(list2, list3, DateTime.UtcNow);
				Diag.Log("AutoUpdate", "Info", $"diem khoi phuc: goi={value4} truoc={list2.Count} sau={list3.Count} => {sum.Restore}");
			}
			else
			{
				sum.Restore = restoreOutcome.Value;
			}
			(sum.RestoreVi, sum.RestoreEn) = AutoUpdateSession.RestoreText(sum.Restore);
		}
		bool hasValue = store.Settings.ConsentUtc.HasValue;
		CancellationToken none = CancellationToken.None;
		foreach (Candidate item in toInstall)
		{
			if (!AutoUpdateSession.CanStartItem(processStartUtc, DateTime.UtcNow, Budget, ItemReserve))
			{
				Diag.Log("AutoUpdate", "Warn", "het thoi gian phien => dung cac muc con lai");
				AddNotRun(ctx, Bi("hết thời gian của phiên nền", "the background run time limit was reached"));
				break;
			}
			if (ManualRunning())
			{
				Diag.Log("AutoUpdate", "Info", "nguoi dung vua bat dau cai tay => dung phien nen");
				AddNotRun(ctx, Bi("bạn đang cài phần mềm trong CA05", "you are installing software in CA05"));
				break;
			}
			ItemOutcome itemOutcome;
			using (InstallLock installLock = InstallLock.TryAcquire())
			{
				if (installLock == null)
				{
					Diag.Log("AutoUpdate", "Info", "dang co trinh cai khac => bo qua " + item.Key);
					AddItem(sum, item, ItemOutcome.SkippedBusy);
					continue;
				}
				try
				{
					itemOutcome = UpdateOne(item, installer, detector, hasValue, none).GetAwaiter().GetResult();
				}
				catch (Exception ex)
				{
					Diag.Log("AutoUpdate", "Error", "cap nhat " + item.Key, ex);
					itemOutcome = ItemOutcome.Failed;
				}
			}
			AddItem(sum, item, itemOutcome);
			if ((uint)itemOutcome <= 1u)
			{
				pendingRemove.Add(item.Key);
			}
		}
		return Finish(ctx);
	}

	private static void AddItem(SessionSummary sum, Candidate c, ItemOutcome o, (string Vi, string En)? reason = null)
	{
		var (text, text2) = AutoUpdateSession.ItemText(o);
		if (reason.HasValue)
		{
			(string, string) valueOrDefault = reason.GetValueOrDefault();
			if (valueOrDefault.Item1.Length > 0)
			{
				text = text + " (" + valueOrDefault.Item1 + ")";
				text2 = text2 + " (" + valueOrDefault.Item2 + ")";
			}
		}
		sum.Items.Add(new SessionItem
		{
			Key = c.Key,
			Name = c.Name,
			NameVi = c.NameVi,
			NameEn = c.NameEn,
			ToVersion = ((c.Target.Length > 0) ? c.Target : c.App.ApprovedVersion),
			Outcome = o,
			MessageVi = text,
			MessageEn = text2
		});
	}

	private static void AddNotRun(Ctx ctx, (string Vi, string En) reason)
	{
		if (ctx.Sum == null)
		{
			return;
		}
		HashSet<string> hashSet = new HashSet<string>(ctx.Sum.Items.Select((SessionItem i) => i.Key), StringComparer.OrdinalIgnoreCase);
		foreach (Candidate item in ctx.ToInstall)
		{
			if (hashSet.Add(item.Key))
			{
				AddItem(ctx.Sum, item, ItemOutcome.NotRun, reason);
			}
		}
	}

	private static string InstalledVersion(CatalogApp a, Dictionary<string, WingetRow> installed, SoftwareDetectService detector)
	{
		if (a.Id.Length > 0 && installed.TryGetValue(a.Id, out var value))
		{
			if (value.Version.Length <= 0)
			{
				return "?";
			}
			return value.Version;
		}
		try
		{
			return (a.Detection == null) ? "" : (detector.Detect(null, a.Detection)?.InstalledVersion ?? "");
		}
		catch (Exception ex)
		{
			Diag.Silent("AutoUpdate.Detect", ex);
			return "";
		}
	}

	private static void SaveJob(InstallJob j)
	{
		lock (JobGate)
		{
			InstallJobStore.Update(InstallJobStore.DefaultPath, (InstallJobStore s) =>
			{
				s.Upsert(j);
			});
		}
	}

	private static async Task<ItemOutcome> UpdateOne(Candidate c, ISoftwareInstaller installer, SoftwareDetectService detector, bool consent, CancellationToken ct)
	{
		CatalogApp a = c.App;
		InstallJob job = new InstallJob
		{
			Slug = (c.Package?.Slug ?? ""),
			WingetId = (a.Id ?? ""),
			Name = c.Name,
			Action = "upgrade",
			TargetVersion = a.ApprovedVersion,
			FromVersion = InstallHistoryLogic.KnownVersion(c.Installed),
			Source = "auto",
			State = JobState.PreCheck,
			Pid = Environment.ProcessId,
			HeartbeatUtc = DateTime.UtcNow
		};
		SaveJob(job);
		using Timer beat = new Timer((object? _) =>
		{
			lock (job)
			{
				job.HeartbeatUtc = DateTime.UtcNow;
				SaveJob(job);
			}
		}, null, TimeSpan.FromSeconds(10L), TimeSpan.FromSeconds(10L));
		ItemOutcome outcome = ItemOutcome.Failed;
		string code = "";
		AppCenterService.VersionFallback fallback = null;
		SoftwarePackage directPkg = a.DirectPackage;
		SoftwareVersion directVer = a.DirectVersion;
		WingetRouteDecision wingetRouteDecision = ((directVer != null) ? null : (await AppCenterService.PinnedRouteAsync(a.ApprovedWingetPackage, a.ApprovedWinget, upgrade: true, ct).ConfigureAwait(continueOnCapturedContext: false)));
		WingetRouteDecision route = wingetRouteDecision;
		if (route != null && route.Kind == WingetRouteKind.DirectPinned)
		{
			directPkg = route.Package;
			directVer = route.Pinned;
		}
		int num;
		if (directVer == null)
		{
			num = ((route == null || route.Kind != WingetRouteKind.Blocked) ? 1 : 0);
		}
		else
		{
			num = 0;
		}
		bool flag = (byte)num != 0;
		if (route != null && route.Kind == WingetRouteKind.Blocked)
		{
			code = "pinned:" + route.Code;
			Diag.Log("AutoUpdate", "Warn", "winget-pinned " + c.Key + " blocked: " + route.Code);
		}
		if (directVer != null)
		{
			lock (job)
			{
				job.State = JobState.Downloading;
			}
			SoftwareInstallRequest request = new SoftwareInstallRequest
			{
				Package = directPkg,
				Version = directVer,
				WorkDir = Path.Combine(SoftwareCenterService.WorkRoot, Guid.NewGuid().ToString("N").Substring(0, 12)),
				PortableRoot = SoftwareCenterService.PortableRoot,
				UserConsented = true,
				AcceptedTermsInApp = consent
			};
			Progress<SoftwareInstallProgress> progress = new Progress<SoftwareInstallProgress>((SoftwareInstallProgress p) =>
			{
				lock (job)
				{
					InstallJob installJob2 = job;
					JobState state2;
					switch (p.Stage)
					{
					case SoftwareInstallStage.Downloading:
						state2 = JobState.Downloading;
						break;
					case SoftwareInstallStage.Verifying:
						state2 = JobState.VerifyingFile;
						break;
					case SoftwareInstallStage.WaitingForUser:
					case SoftwareInstallStage.Installing:
						state2 = JobState.Installing;
						break;
					case SoftwareInstallStage.VerifyingInstall:
						state2 = JobState.VerifyingInstalled;
						break;
					default:
						state2 = job.State;
						break;
					}
					installJob2.State = state2;
				}
			});
			SoftwareInstallResult softwareInstallResult = await installer.InstallAsync(request, progress, ct).ConfigureAwait(continueOnCapturedContext: false);
			code = softwareInstallResult?.ExitCode?.ToString() ?? softwareInstallResult?.Error.ToString() ?? "";
			if (SoftwareInstallQueue.Classify(softwareInstallResult, cancelledByUs: false) == QueueState.Done)
			{
				detector.Invalidate();
				string a2 = detector.Detect(null, directVer)?.InstalledVersion ?? "";
				int num3;
				if (softwareInstallResult.InstalledPath.Length <= 0 && !softwareInstallResult.RebootRequired)
				{
					int? num2 = SoftwareDetectLogic.CompareVersions(a2, a.ApprovedVersion);
					num3 = ((num2.HasValue && num2.GetValueOrDefault() >= 0) ? 1 : 0);
				}
				else
				{
					num3 = 1;
				}
				bool flag2 = (byte)num3 != 0;
				if (!flag2)
				{
					if (route != null && route.Kind == WingetRouteKind.DirectPinned && !string.IsNullOrEmpty(a.Id) && !ct.IsCancellationRequested)
					{
						flag2 = WingetLogic.VerifyInstalled(a.Id, a.ApprovedVersion, AppCenterService.InstalledOne(a.Id).Rows) == WingetVerify.Verified;
					}
				}
				outcome = ((!flag2) ? ItemOutcome.Unverified : (softwareInstallResult.RebootRequired ? ItemOutcome.UpdatedNeedsReboot : ItemOutcome.Updated));
			}
			else
			{
				outcome = ItemOutcome.Failed;
			}
			if (outcome == ItemOutcome.Failed)
			{
				Diag.Log("AutoUpdate", "Warn", "direct " + c.Key + " " + (softwareInstallResult?.Error).ToString() + ": " + softwareInstallResult?.TechLog);
			}
			flag = WingetRoute.FallBackToWinget(route, softwareInstallResult?.Error);
		}
		if (flag)
		{
			lock (job)
			{
				job.State = JobState.Installing;
			}
			(ProcResult Result, WingetVerify Verify, AppCenterService.VersionFallback Fallback) tuple = AppCenterService.AutoActEx(WingetAction.Upgrade, a.Id, (WingetProgress p) =>
			{
				lock (job)
				{
					InstallJob installJob2 = job;
					JobState state2 = ((p.Phase == WingetPhase.Downloading) ? JobState.Downloading : ((p.Phase == WingetPhase.Installing) ? JobState.Installing : job.State));
					installJob2.State = state2;
				}
			}, a.ApprovedVersion, a.ApprovedArchitecture, interactive: false, consent, force: false, "", a.ApprovedScope, ct, a.Store);
			ProcResult item = tuple.Result;
			WingetVerify item2 = tuple.Verify;
			AppCenterService.VersionFallback item3 = tuple.Fallback;
			code = ((item.Started && !item.TimedOut) ? ("0x" + item.ExitCode.ToString("X8")) : "");
			int exitCode = item.ExitCode;
			bool flag3 = ((exitCode == -1978334975 || exitCode == -1978334973 || exitCode == -1978334959) ? true : false);
			ItemOutcome itemOutcome = ((!flag3) ? (HubListLogic.ClassifyWinget(item.TimedOut, item.ExitCode, item2 == WingetVerify.Verified) switch
			{
				WingetOutcome.Done => HubListLogic.IsRebootExit(item.ExitCode) ? ItemOutcome.UpdatedNeedsReboot : ItemOutcome.Updated, 
				WingetOutcome.Unverified => ItemOutcome.Unverified, 
				_ => ItemOutcome.Failed, 
			}) : ItemOutcome.SkippedRunning);
			outcome = itemOutcome;
			if (outcome != ItemOutcome.Updated)
			{
				Diag.Log("AutoUpdate", "Warn", "winget " + a.Id + " exit " + code + ": " + WingetLogic.Tail(item.Out + "\n" + item.Err));
			}
			flag3 = (uint)outcome <= 1u;
			fallback = (flag3 ? item3 : null);
		}
		beat.Change(-1, -1);
		var (text, text2) = AutoUpdateSession.ItemText(outcome);
		if (fallback != null)
		{
			text = text + " · " + fallback.Note.Vi;
			text2 = text2 + " · " + fallback.Note.En;
			lock (job)
			{
				if (fallback.Installed.Length > 0)
				{
					job.TargetVersion = (c.Target = fallback.Installed);
				}
			}
		}
		lock (job)
		{
			InstallJob installJob = job;
			JobState state;
			switch (outcome)
			{
			case ItemOutcome.Updated:
			case ItemOutcome.UpdatedNeedsReboot:
				state = JobState.Done;
				break;
			case ItemOutcome.Unverified:
				state = JobState.Unverified;
				break;
			case ItemOutcome.SkippedRunning:
				state = JobState.Cancelled;
				break;
			default:
				state = JobState.Failed;
				break;
			}
			installJob.State = state;
			job.PendingReboot = outcome == ItemOutcome.UpdatedNeedsReboot;
			job.ErrorCode = code;
			job.Pid = 0;
			job.Percent = null;
			job.MessageVi = text;
			job.MessageEn = text2;
			SaveJob(job);
			return outcome;
		}
	}

	private static int Finish(Ctx ctx, int code = 0, bool crashed = false)
	{
		ctx.Finished = true;
		SessionSummary sum = ctx.Sum;
		sum.FinishedUtc = DateTime.UtcNow;
		if (!AutoUpdateService.TryUpdate((AutoUpdateStore s) =>
		{
			foreach (string item in ctx.PendingRemove)
			{
				s.RemovePending(item);
			}
			foreach (PendingUpdate item2 in ctx.PendingAdd)
			{
				s.AddPending(item2);
			}
			s.LastRun = sum;
		}).Ok)
		{
			Diag.Log("AutoUpdate", "Warn", "khong luu duoc tong ket phien vao auto_update.json");
		}
		Diag.Log("AutoUpdate", "Info", $"ket thuc phien: gate={sum.Gate} cap nhat={sum.Count(ItemOutcome.Updated) + sum.Count(ItemOutcome.UpdatedNeedsReboot)} loi={sum.Count(ItemOutcome.Failed)} chua xac minh={sum.Count(ItemOutcome.Unverified)} chua chay={sum.Count(ItemOutcome.NotRun)} diem khoi phuc={sum.Restore} code={code}");
		bool isEnglish = LanguageManager.IsEnglish;
		(string, string, string, string)? tuple = AutoUpdateSession.Toast(sum);
		if (tuple.HasValue)
		{
			(string, string, string, string) valueOrDefault = tuple.GetValueOrDefault();
			string title;
			if (!isEnglish)
			{
				(title, _, _, _) = valueOrDefault;
			}
			else
			{
				title = valueOrDefault.Item3;
			}
			AutoUpdateService.ShowToast(title, isEnglish ? valueOrDefault.Item4 : valueOrDefault.Item2);
		}
		else if (crashed)
		{
			(string, string) tuple3 = Bi("CA05: tự cập nhật nền bị dừng", "CA05 background updates stopped");
			string title2;
			if (!isEnglish)
			{
				(title2, _) = tuple3;
			}
			else
			{
				title2 = tuple3.Item2;
			}
			AutoUpdateService.ShowToast(title2, isEnglish ? sum.ErrorEn : sum.ErrorVi);
		}
		return code;
	}

	private static bool ManualRunning()
	{
		return AutoUpdateSession.ManualSessionRunning(InstallJobStore.Load(InstallJobStore.DefaultPath), PidAlive, DateTime.UtcNow, Environment.ProcessId);
	}

	private static bool PidAlive(int pid)
	{
		try
		{
			using Process process = Process.GetProcessById(pid);
			return !process.HasExited;
		}
		catch (Exception)
		{
			return false;
		}
	}
}
