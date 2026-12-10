using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using SysInfoWpf.Models.RamDeepTest;
using SysInfoWpf.Services;
using SysInfoWpf.Services.RamDeepTest;

namespace SysInfoWpf.ViewModels;

public sealed class RamDeepTestViewModel : INotifyPropertyChanged
{
	private readonly RamDeepSessionStore _store = new RamDeepSessionStore();

	private readonly RamDeepReportImporter _importer;

	private RamDeepPreset _selectedPreset;

	private string _smbiosInfo = "";

	private string _autoProfileText = "";

	private bool _autoProfileApplied;

	private string _statusText = "Sẵn sàng.";

	private string _uefiEngineText = "Chưa có engine UEFI.";

	private bool _canReboot;

	private string _rebootReason = "";

	private RamDeepRun _selectedRun;

	public ObservableCollection<RamDeepPreset> Presets { get; }

	public RamDeepPreset SelectedPreset
	{
		get
		{
			return _selectedPreset;
		}
		set
		{
			if (Set(ref _selectedPreset, value, "SelectedPreset"))
			{
				OnChanged("SelectedPresetDescription");
				OnChanged("SelectedPresetPhases");
			}
		}
	}

	public string SelectedPresetDescription
	{
		get
		{
			if (SelectedPreset == null)
			{
				return "";
			}
			return SelectedPreset.DescriptionVi + "\nĐiều kiện hoàn tất: " + SelectedPreset.CompletionCriteria + (string.IsNullOrEmpty(SelectedPreset.SamplingNote) ? "" : ("\nGhi chú lấy mẫu: " + SelectedPreset.SamplingNote));
		}
	}

	public List<string> SelectedPresetPhases
	{
		get
		{
			if (SelectedPreset == null)
			{
				return new List<string>();
			}
			return SelectedPreset.Phases.Select((RamDeepPhaseSpec p) => "• " + p.NameVi + " — " + p.FaultModel + " (" + p.SweepKind.ToString() + ")").ToList();
		}
	}

	public string SmbiosInfo
	{
		get
		{
			return _smbiosInfo;
		}
		set
		{
			Set(ref _smbiosInfo, value, "SmbiosInfo");
		}
	}

	public string AutoProfileText
	{
		get
		{
			return _autoProfileText;
		}
		set
		{
			Set(ref _autoProfileText, value, "AutoProfileText");
		}
	}

	public RamAutoProfile.Result AutoProfile { get; private set; }

	public string StatusText
	{
		get
		{
			return _statusText;
		}
		set
		{
			Set(ref _statusText, value, "StatusText");
		}
	}

	public string UefiEngineText
	{
		get
		{
			return _uefiEngineText;
		}
		set
		{
			Set(ref _uefiEngineText, value, "UefiEngineText");
		}
	}

	public bool CanReboot
	{
		get
		{
			return _canReboot;
		}
		set
		{
			Set(ref _canReboot, value, "CanReboot");
		}
	}

	public string RebootReason
	{
		get
		{
			return _rebootReason;
		}
		set
		{
			Set(ref _rebootReason, value, "RebootReason");
		}
	}

	public ObservableCollection<RamDeepPreflightItem> PreflightItems { get; } = new ObservableCollection<RamDeepPreflightItem>();

	public ObservableCollection<RamDeepRun> History { get; } = new ObservableCollection<RamDeepRun>();

	public ObservableCollection<RamDeepErrorRecord> Errors { get; } = new ObservableCollection<RamDeepErrorRecord>();

	public RamDeepRun SelectedRun
	{
		get
		{
			return _selectedRun;
		}
		set
		{
			if (!Set(ref _selectedRun, value, "SelectedRun"))
			{
				return;
			}
			Errors.Clear();
			if (value != null)
			{
				foreach (RamDeepErrorRecord item in value.Errors.Take(200))
				{
					Errors.Add(item);
				}
			}
			OnChanged("SelectedRunDetail");
		}
	}

	public string SelectedRunDetail
	{
		get
		{
			if (SelectedRun != null)
			{
				return "Phiên " + SelectedRun.SessionUuid + " · Preset " + SelectedRun.Preset + " · Trạng thái " + SelectedRun.State.ToString() + " · Kết quả " + SelectedRun.Result.ToString() + " · Lỗi: " + SelectedRun.ErrorCount + ((SelectedRun.DroppedErrorCount > 0) ? (" (bỏ " + SelectedRun.DroppedErrorCount + " do giới hạn log)") : "") + (SelectedRun.IsTruncated ? " · Bị cắt ngắn" : "") + (SelectedRun.IsPartial ? " · Chưa hoàn tất" : "");
			}
			return "Chưa chọn phiên nào. Lịch sử trống là bình thường nếu bạn chưa chạy test nào.";
		}
	}

	public event PropertyChangedEventHandler PropertyChanged;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private void OnChanged([CallerMemberName] string name = null)
	{
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
	}

	private bool Set<T>(ref T field, T value, [CallerMemberName] string name = null)
	{
		if (EqualityComparer<T>.Default.Equals(field, value))
		{
			return false;
		}
		field = value;
		OnChanged(name);
		return true;
	}

	public RamDeepTestViewModel()
	{
		_importer = new RamDeepReportImporter(_store);
		Presets = new ObservableCollection<RamDeepPreset>(RamDeepPreset.BuiltIns());
		SelectedPreset = Presets.FirstOrDefault();
		RefreshSystemInfo();
		RefreshHistory();
	}

	public void RefreshSystemInfo()
	{
		RamDeepArtifactService.ArtifactStatus artifactStatus = RamDeepArtifactService.Status();
		UefiEngineText = (artifactStatus.Available ? ("Engine UEFI: sẵn sàng (" + artifactStatus.Version + ").") : ("Engine UEFI: CHƯA CÓ — " + artifactStatus.Reason + " Nút 'Khởi động lại để test' luôn bị khóa."));
		RefreshSmbiosAndAutoProfile();
	}

	public void RefreshSmbiosAndAutoProfile()
	{
		try
		{
			RamSmBios.RamSystemInfo ramSystemInfo = RamSmBiosWindows.ReadSystemInfo();
			SmbiosInfo = BuildSmbiosText(ramSystemInfo);
			RamAutoProfile.Result profile = RamAutoProfile.Select(ramSystemInfo, Environment.ProcessorCount);
			AutoProfile = profile;
			AutoProfileText = profile.Reason + "\nKhối cấp phát: " + FormatBytes(profile.ChunkSizeBytes) + " · Luồng: " + profile.ThreadCount + " · Headroom: giữ lại max(" + FormatBytes(profile.HeadroomMinBytes) + ", " + (profile.HeadroomFraction * 100.0).ToString("0") + "% RAM)." + ((profile.Notes.Count > 0) ? ("\n" + string.Join("\n", profile.Notes)) : "");
			if (!_autoProfileApplied)
			{
				_autoProfileApplied = true;
				RamDeepPreset ramDeepPreset = Presets.FirstOrDefault((RamDeepPreset p) => p.Id == profile.LevelId);
				if (ramDeepPreset != null)
				{
					SelectedPreset = ramDeepPreset;
				}
			}
		}
		catch (Exception ex)
		{
			SmbiosInfo = L("Không đọc được thông tin SMBIOS: ", "Could not read SMBIOS information: ") + Diag.UserReason(ex);
			AutoProfile = RamAutoProfile.Select(null, Environment.ProcessorCount);
			AutoProfileText = AutoProfile.Reason;
		}
	}

	private static string BuildSmbiosText(RamSmBios.RamSystemInfo sys)
	{
		if (sys == null)
		{
			return "Không đọc được thông tin RAM (SMBIOS/WMI).";
		}
		if (sys.Modules.Count == 0)
		{
			return "Không đọc được thông tin RAM: " + ((sys.Error.Length > 0) ? sys.Error : "không có module nào.");
		}
		StringBuilder stringBuilder = new StringBuilder();
		foreach (RamSmBios.RamModuleInfo module in sys.Modules)
		{
			stringBuilder.AppendLine("• " + module.Line());
		}
		stringBuilder.AppendLine("Tổng: " + FormatBytes(sys.TotalBytes) + " · Kênh: " + sys.ChannelText() + " · ECC: " + ((sys.EccKind.Length > 0) ? sys.EccKind : "không rõ") + " · Nguồn: " + sys.Source + ".");
		if (sys.IsDdr5Family())
		{
			stringBuilder.AppendLine("DDR5 có ECC trên chip (on-die ECC) — một số lỗi bit có thể bị che, test này vẫn phát hiện lỗi lớn hơn.");
		}
		return stringBuilder.ToString().TrimEnd();
	}

	public void RefreshHistory()
	{
		History.Clear();
		foreach (RamDeepRun item in _store.ListRuns())
		{
			History.Add(item);
		}
		if (History.Count > 0 && SelectedRun == null)
		{
			SelectedRun = History[0];
		}
	}

	public void LoadSession(string sessionId)
	{
		if (!Guid.TryParse(sessionId, out var _))
		{
			StatusText = "Session ID không hợp lệ: " + sessionId;
			return;
		}
		RamDeepRun ramDeepRun = _store.LoadRun(sessionId);
		if (ramDeepRun == null)
		{
			StatusText = "Không thấy phiên " + sessionId + " trong kho.";
			return;
		}
		RefreshHistory();
		SelectedRun = History.FirstOrDefault((RamDeepRun r) => r.SessionUuid == sessionId) ?? ramDeepRun;
		StatusText = "Đã mở phiên " + sessionId + " (trạng thái " + ramDeepRun.State.ToString() + ").";
	}

	private static string FormatBytes(long b)
	{
		if (b <= 0)
		{
			return "Unknown";
		}
		string[] array = new string[5] { "B", "KB", "MB", "GB", "TB" };
		double num = b;
		int num2 = 0;
		while (num >= 1024.0 && num2 < array.Length - 1)
		{
			num /= 1024.0;
			num2++;
		}
		return num.ToString("F1") + " " + array[num2];
	}

	public void RunPreflight()
	{
		List<RamDeepPreflightItem> list = RamDeepPreflightService.RunAll();
		PreflightItems.Clear();
		foreach (RamDeepPreflightItem item3 in list)
		{
			PreflightItems.Add(item3);
		}
		(bool CanReboot, string Reason) tuple = RamDeepBootService.EvaluateRebootReadiness(list);
		bool item = tuple.CanReboot;
		string item2 = tuple.Reason;
		CanReboot = item;
		RebootReason = (item ? "Sẵn sàng khởi động lại để test." : ("Chưa sẵn sàng khởi động lại: " + item2));
		StatusText = "Đã kiểm tra sẵn sàng: " + Enumerable.Count(list, (RamDeepPreflightItem i) => i.Status == RamDeepPreflightStatus.Pass) + "/" + list.Count + " mục đạt.";
	}

	public void PrepareUsb()
	{
		RamDeepPreset ramDeepPreset = SelectedPreset ?? Presets.First();
		RamDeepManifest ramDeepManifest = new RamDeepManifest
		{
			SessionUuid = Guid.NewGuid().ToString(),
			EngineVersion = "RamLabCore/1.0",
			Preset = ramDeepPreset.Id,
			Seed = ramDeepPreset.Seed,
			PassBudget = ramDeepPreset.PassBudget,
			TimeBudgetMinutes = ramDeepPreset.TimeBudgetMinutes,
			WorkerPolicy = "single-worker mặc định; multi-worker cho pha sustained/handoff",
			CachePolicy = "Cached (mặc định)",
			StopPolicy = ramDeepPreset.StopMode.ToString(),
			ReportLocation = RamDeepSessionStore.DefaultRoot,
			BootTargetIdentity = "USB FAT32 (người dùng tự chọn thiết bị, CA05 không tự ghi/format USB)"
		};
		foreach (RamDeepPhaseSpec phase in ramDeepPreset.Phases)
		{
			ramDeepManifest.Algorithms.Add(new RamDeepAlgorithmRef
			{
				Id = phase.AlgorithmId,
				Version = "1.0"
			});
		}
		string text = RamDeepArtifactService.StageUsbFiles(ramDeepManifest);
		_store.SaveRun(new RamDeepRun
		{
			SessionUuid = ramDeepManifest.SessionUuid,
			State = RamDeepSessionState.Prepared,
			Preset = ramDeepPreset.Id,
			Seed = ramDeepPreset.Seed,
			CreatedUtc = DateTime.UtcNow,
			Notes = new List<string> { "Đã chuẩn bị USB (chỉ stage manifest, chưa ghi thiết bị)." }
		});
		RefreshHistory();
		StatusText = "Đã chuẩn bị file cho USB tại: " + text + ". Engine UEFI chưa có nên chưa có BOOTX64.EFI — hãy copy thư mục này sang USB FAT32 khi có EFI thật. CA05 không tự format USB.";
	}

	public void RequestReboot()
	{
		if (!CanReboot)
		{
			StatusText = "Không thể khởi động lại để test: " + RebootReason;
			return;
		}
		try
		{
			RamDeepBootService.RequestReboot();
		}
		catch (Exception ex)
		{
			StatusText = Diag.UserReason(ex);
		}
	}

	public string SaveTurboResult(RamTurboEngine.Result res, string presetId, DateTime startedUtc)
	{
		if (res == null)
		{
			return "";
		}
		string sessionId = Guid.NewGuid().ToString();
		RamDeepResultState ramDeepResultState = ((res.State == "Errors") ? RamDeepResultState.ErrorsDetected : ((!(res.State == "NoErrors")) ? ((res.State == "Cancelled") ? RamDeepResultState.Incomplete : RamDeepResultState.ExecutionFailed) : RamDeepResultState.NoErrorsDetected));
		RamDeepCoverage ramDeepCoverage = new RamDeepCoverage
		{
			InstalledBytes = res.InstalledBytes,
			UsableBytes = res.AvailableBytes,
			AllocatedBytes = res.TestedBytes,
			VerifiedBytes = ((res.CompletedCycles > 0) ? res.TestedBytes : 0),
			ExcludedBytes = Math.Max(0L, res.InstalledBytes - res.TestedBytes),
			SweepKind = RamDeepSweepKind.FullSweep.ToString()
		};
		ramDeepCoverage.ExcludedReasons.Add("RAM Windows + ứng dụng đang dùng và phần chừa lại cho hệ thống không được test trong lượt này.");
		RamTurboEngine.TestId[] defaultTests = RamTurboEngine.DefaultTests;
		foreach (RamTurboEngine.TestId t in defaultTests)
		{
			ramDeepCoverage.PatternCoverage.Add(RamTurboEngine.TestName(t));
		}
		List<RamDeepErrorRecord> list = res.ErrorList.Select((RamTurboEngine.ErrorEntry e) => new RamDeepErrorRecord
		{
			SessionId = sessionId,
			RunId = sessionId,
			UtcTimestamp = e.Utc,
			EngineVersion = "RamTurbo/2.1",
			Algorithm = RamTurboEngine.TestName(e.Test),
			AlgorithmVersion = "2.1",
			Phase = e.Phase,
			Pass = e.Cycle,
			Worker = e.Worker,
			ByteOffset = e.ByteOffset,
			VirtualAddress = "VA+0x" + e.ByteOffset.ToString("X"),
			Expected = e.Expected,
			Actual = e.Actual,
			XorMask = e.Xor,
			Popcount = e.BitsFlipped,
			WordWidthBits = 64,
			BitIndices = (from b in Enumerable.Range(0, 64)
				where ((e.Xor >> b) & 1) != 0
				select b).ToArray(),
			CachePolicy = (res.NonTemporal ? "NonTemporal" : "Cached")
		}).ToList();
		RamDeepReport ramDeepReport = new RamDeepReport
		{
			SessionUuid = sessionId,
			EngineVersion = "RamTurbo/2.1",
			Preset = presetId,
			Result = ramDeepResultState,
			StartedUtc = startedUtc,
			FinishedUtc = DateTime.UtcNow,
			ElapsedSeconds = res.ElapsedSeconds,
			Coverage = ramDeepCoverage,
			Timeline = res.Timeline,
			Errors = list,
			DroppedErrorCount = res.DroppedErrors,
			IsPartial = (ramDeepResultState == RamDeepResultState.Incomplete)
		};
		ramDeepReport.Hardware["installed_bytes"] = res.InstalledBytes.ToString();
		ramDeepReport.Hardware["backend"] = res.Backend;
		ramDeepReport.Hardware["workers"] = res.Workers.ToString();
		ramDeepReport.Hardware["locked"] = (res.Locked ? "yes" : "no");
		ramDeepReport.Hardware["large_pages"] = (res.LargePages ? "yes" : "no");
		ramDeepReport.Hardware["throughput_gbs"] = res.AvgThroughputGBs.ToString("0.0", CultureInfo.InvariantCulture);
		ramDeepReport.Hardware["cycles"] = res.CompletedCycles.ToString();
		ramDeepReport.Limitations.Add("Test trong Windows chỉ kiểm tra vùng RAM Windows cấp cho tiến trình — không phải toàn bộ RAM lắp máy, không biết địa chỉ vật lý.");
		ramDeepReport.Limitations.Add("Không phát hiện lỗi trong một phiên không chứng minh RAM hoàn toàn không lỗi.");
		ramDeepReport.Limitations.Add("Lỗi có thể do RAM, memory controller, XMP/EXPO/ép xung, nhiệt hoặc bo mạch — thử tắt XMP rồi thử từng thanh trước khi kết luận.");
		ramDeepReport.VerificationSteps.Add("Chạy lại với XMP/EXPO tắt (JEDEC).");
		ramDeepReport.VerificationSteps.Add("Thử từng thanh / từng khe.");
		_store.SaveReport(ramDeepReport);
		_store.SaveRun(new RamDeepRun
		{
			SessionUuid = sessionId,
			State = ((ramDeepResultState == RamDeepResultState.ExecutionFailed) ? RamDeepSessionState.Failed : RamDeepSessionState.Completed),
			Result = ramDeepResultState,
			Preset = presetId,
			CreatedUtc = startedUtc,
			ErrorCount = res.Errors,
			DroppedErrorCount = res.DroppedErrors,
			Coverage = ramDeepCoverage,
			IsPartial = ramDeepReport.IsPartial,
			Errors = list.Take(200).ToList(),
			Notes = new List<string> { "RamTurboEngine · " + res.Workers + " luồng · " + res.CompletedCycles + " chu kỳ · " + res.Backend }
		});
		string text = Path.Combine(_store.Root, sessionId + ".html");
		try
		{
			RamLabCore.RamLabReportWriter.WriteHtml(ramDeepReport, text);
		}
		catch (Exception)
		{
			text = "";
		}
		RefreshHistory();
		SelectedRun = History.FirstOrDefault((RamDeepRun r) => r.SessionUuid == sessionId) ?? SelectedRun;
		StatusText = "Đã lưu kết quả " + presetId + ": " + ramDeepResultState.ToString() + ".";
		return text;
	}

	public void ImportReport(string path)
	{
		if (!string.IsNullOrWhiteSpace(path))
		{
			RamDeepSessionStore.ImportResult importResult = _importer.ImportFile(path);
			StatusText = importResult.Message;
			if (importResult.Status == RamDeepSessionStore.ImportStatus.Imported || importResult.Status == RamDeepSessionStore.ImportStatus.Duplicate)
			{
				RefreshHistory();
			}
		}
	}
}
