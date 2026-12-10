using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using SysInfoWpf.Services.Office;
using SysInfoWpf.Services.Phien5;

namespace SysInfoWpf.Services;

public sealed class OfficeDeployService : IOfficeDeployer, IOdtProvider
{
	private sealed class C2RScope : IDisposable
	{
		private int _done;

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _done, 1) == 0)
			{
				Interlocked.Decrement(ref _c2rOps);
			}
		}
	}

	private sealed class Run
	{
		private readonly IOfficeDetector _det;

		private readonly OfficeInstallRequest _req;

		private readonly IProgress<OfficeProgress> _progress;

		private readonly CancellationToken _ct;

		private readonly OfficeRunResult _res = new OfficeRunResult();

		private readonly StringBuilder _log = new StringBuilder();

		private readonly RealSymptomHost _host = new RealSymptomHost();

		private string _work;

		private string _cache;

		private string _dlDir;

		private string _odtDir;

		private string _marker;

		private FileStream _setupLock;

		private bool _timedOut;

		public Run(IOfficeDetector det, OfficeInstallRequest req, IProgress<OfficeProgress> progress, CancellationToken ct)
		{
			_det = det;
			_req = req;
			_progress = progress;
			_ct = ct;
		}

		private void Log(string line)
		{
			_log.Append(DateTime.Now.ToString("HH:mm:ss")).Append("  ").AppendLine(OfficeDeployLogic.ScrubLog(line));
		}

		private void Report(OfficeStage stage, string vi, string en, string tech = null, long? done = null, long? total = null, double? bps = null)
		{
			if (tech != null)
			{
				Log(tech);
			}
			try
			{
				_progress?.Report(new OfficeProgress
				{
					Stage = stage,
					DetailVi = vi,
					DetailEn = en,
					TechLine = ((tech == null) ? "" : OfficeDeployLogic.ScrubLog(tech)),
					BytesDone = done,
					BytesTotal = total,
					BytesPerSecond = bps
				});
			}
			catch (Exception ex)
			{
				Diag.Silent("OfficeDeploy.Report", ex);
			}
		}

		private OfficeRunResult Stop(OfficeErrorCode code, string vi, string en, string tech = null)
		{
			_res.Error = code;
			Report((code == OfficeErrorCode.Cancelled) ? OfficeStage.Cancelled : OfficeStage.Failed, vi, en, $"STOP {code}: {tech ?? en}");
			return _res;
		}

		private OfficeRunResult Cancelled()
		{
			if (_cache == null || !Directory.Exists(_cache) || DirSize(_cache) <= 0)
			{
				return Stop(OfficeErrorCode.Cancelled, "Đã hủy.", "Cancelled.");
			}
			return Stop(OfficeErrorCode.Cancelled, "Đã hủy. Phần đã tải còn ở " + _cache + "; lần sau ODT có thể dùng lại nếu tệp còn hợp lệ (không bảo đảm tải tiếp).", "Cancelled. Downloaded files remain in " + _cache + "; ODT may reuse them next time if still valid (resume is not guaranteed).");
		}

		public async Task<OfficeRunResult> ExecuteAsync()
		{
			try
			{
				return await ExecuteCoreAsync();
			}
			catch (OperationCanceledException) when (_ct.IsCancellationRequested)
			{
				return Cancelled();
			}
			catch (Exception ex2)
			{
				Diag.Silent("OfficeDeploy.Run", ex2);
				return Stop(OfficeErrorCode.Unknown, "Lỗi không mong đợi, xem nhật ký kỹ thuật.", "Unexpected error, see the technical log.", ex2.GetType().Name + ": " + ex2.Message);
			}
			finally
			{
				_setupLock?.Dispose();
				_setupLock = null;
				ReleaseDir(_dlDir);
				ReleaseDir(_odtDir);
				if (_marker != null)
				{
					TryDeleteFile(_marker);
				}
				_res.TechLog = _log.ToString();
			}
		}

		private async Task<OfficeRunResult> ExecuteCoreAsync()
		{
			Log($"CA05 Office deploy start, product={_req?.Product?.Key} id={_req?.Product?.ProductId} channel={_req?.Product?.Channel}");
			Report(OfficeStage.CheckSystem, "Đang kiểm tra máy…", "Checking this PC…");
			if (_req?.Product == null)
			{
				return Stop(OfficeErrorCode.InvalidConfig, "Chưa chọn sản phẩm Office.", "No Office product selected.");
			}
			if (!OfficeDeployLogic.TryNormalizeWorkDir(_req.WorkDir, out _work))
			{
				return Stop(OfficeErrorCode.InvalidConfig, "Thư mục làm việc không hợp lệ (cần thư mục trên ổ của máy, không phải gốc ổ).", "Invalid working folder (must be a folder on a local drive, not a drive root).", "WorkDir=" + _req.WorkDir);
			}
			if (HasReparsePointOnPath(_work))
			{
				return Stop(OfficeErrorCode.InvalidConfig, "Thư mục làm việc đi qua liên kết (junction / symlink), hãy chọn thư mục khác.", "The working folder goes through a link (junction / symlink), choose another folder.", "WorkDir reparse point: " + _work);
			}
			bool os64 = Environment.Is64BitOperatingSystem;
			InstalledOffice existing;
			try
			{
				existing = _det.Detect() ?? new InstalledOffice();
			}
			catch (Exception ex)
			{
				existing = new InstalledOffice
				{
					Error = ex.Message
				};
			}
			Log($"OS {Environment.OSVersion.Version} {(os64 ? "x64" : "x86")}, admin={ElevationService.IsElevated}, existing Office kind={existing.Kind} ver={existing.Version} ids=[{string.Join(",", existing.ProductReleaseIds)}] err={existing.Error}");
			string pathRoot = Path.GetPathRoot(Environment.SystemDirectory);
			OfficePreflightFacts facts = new OfficePreflightFacts
			{
				OsVersion = Environment.OSVersion.Version,
				IsAdmin = ElevationService.IsElevated,
				FreeBytesWorkDrive = FreeBytes(_work),
				FreeBytesSystemDrive = FreeBytes(pathRoot),
				SameDrive = string.Equals(Path.GetPathRoot(_work), pathRoot, StringComparison.OrdinalIgnoreCase),
				LanguageCount = Math.Max(1, _req.Languages.Count),
				NetworkUp = NetworkInterface.GetIsNetworkAvailable(),
				Existing = existing,
				UsesCache = (_req.DownloadOnly || _req.KeepCache),
				DownloadOnly = _req.DownloadOnly
			};
			string html = null;
			if (facts.NetworkUp)
			{
				Report(OfficeStage.CheckSystem, "Đang kiểm tra kết nối tới Microsoft…", "Checking connection to Microsoft…");
				(string Html, string Error) page = await FetchMicrosoftPageAsync("https://www.microsoft.com/en-us/download/details.aspx?id=49117");
				html = page.Html;
				bool flag = await ProbeAsync("https://officecdn.microsoft.com/");
				facts.MicrosoftReachable = (html != null) & flag;
				Log($"Download Center page: {((html != null) ? (html.Length + " chars") : page.Error)}; Office CDN reachable={flag}");
			}
			Log($"Free: work={Fmt(facts.FreeBytesWorkDrive)} system={Fmt(facts.FreeBytesSystemDrive)} sameDrive={facts.SameDrive}; " + (facts.UsesCache ? ("need cache≈" + Fmt(OfficeDeployLogic.CacheBytes(facts.LanguageCount)) + " (estimate)") : "no cache (direct from CDN)") + (facts.DownloadOnly ? ", download only (install checks skipped)" : (" + install " + Fmt(4294967296L) + " (Microsoft 365 requirement)")));
			_ct.ThrowIfCancellationRequested();
			OfficeErrorCode officeErrorCode = OfficeDeployLogic.Preflight(facts, out var vi, out var en);
			if (officeErrorCode != OfficeErrorCode.None)
			{
				return Stop(officeErrorCode, vi, en);
			}
			Report(OfficeStage.VerifyConfig, "Đang kiểm tra lựa chọn…", "Checking your selection…");
			OfficeErrorCode officeErrorCode2 = OfficeConfigXml.Validate(_req, os64, out var reason);
			if (officeErrorCode2 != OfficeErrorCode.None)
			{
				return Stop(officeErrorCode2, "Lựa chọn chưa hợp lệ.", "The selection is not valid.", "Validate: " + reason);
			}
			string arch = OfficeConfigXml.ResolveArch(_req.Arch, os64, existing);
			if (!_req.DownloadOnly && OfficeDeployLogic.ArchConflict(existing, arch))
			{
				string value = ((arch == "64") ? "32" : "64");
				return Stop(OfficeErrorCode.WrongArchitecture, $"Máy đang có Office {value}-bit; không cài chồng bản {arch}-bit được. Chọn kiến trúc Tự động (hoặc {value}-bit), hay tự gỡ Office cũ trước.", $"This PC has {value}-bit Office; {arch}-bit cannot be installed alongside it. Choose Automatic architecture (or {value}-bit), or uninstall the old Office first.", "arch conflict: existing platform=" + existing.Platform + ", requested=" + arch);
			}
			if (ElevationService.IsElevated && OfficeDeployLogic.IsInside(AppPaths.Common, _work))
			{
				AdminWorkDir.Ensure(_work);
			}
			Directory.CreateDirectory(_work);
			if (HasReparsePointOnPath(_work))
			{
				return Stop(OfficeErrorCode.InvalidConfig, "Thư mục làm việc đi qua liên kết (junction / symlink), hãy chọn thư mục khác.", "The working folder goes through a link (junction / symlink), choose another folder.");
			}
			string text = Path.Combine(_work, "qa98-office-inprogress.marker");
			if (File.Exists(text))
			{
				string text2 = SafeRead(text);
				Report(OfficeStage.CheckOffice, "Lần cài trước bị ngắt giữa chừng. CA05 chạy lại từ đầu; ODT sẽ tự kiểm phần đã tải / đã cài.", "The previous install was interrupted. CA05 starts over; ODT checks what was already downloaded / installed.", $"{OfficeErrorCode.InterruptedPreviously}: marker found ({text2.Trim()})");
			}
			File.WriteAllText(text, $"started {DateTime.Now:O} product={_req.Product.Key}");
			_marker = text;
			DateTime utcNow = DateTime.UtcNow;
			foreach (string item in SafeDirs(_work, "odt-*"))
			{
				if (OfficeDeployLogic.IsStaleOdtDir(item, SafeLastWriteUtc(item), utcNow, _activeDirs.Keys))
				{
					TryDeleteDir(item);
				}
			}
			string setup;
			try
			{
				setup = await AcquireOdtAsync(html);
			}
			catch (OfficeException ex2) when (ex2.Code == OfficeErrorCode.Cancelled)
			{
				return Cancelled();
			}
			catch (OfficeException ex3)
			{
				return Stop(ex3.Code, ex3.MessageVi, ex3.MessageEn, ex3.Tech);
			}
			_cache = Path.Combine(_work, "OfficeCache");
			Directory.CreateDirectory(_cache);
			if (!OfficeDeployLogic.IsInside(_work, _cache) || HasReparsePointOnPath(_cache))
			{
				return Stop(OfficeErrorCode.InvalidConfig, "Thư mục bộ cài không an toàn.", "The installer folder is not safe.", "cache=" + _cache);
			}
			bool direct = !_req.DownloadOnly && !_req.KeepCache;
			string text3;
			try
			{
				text3 = OfficeConfigXml.Build(_req, arch, _cache, direct);
			}
			catch (ArgumentException ex4)
			{
				return Stop(OfficeErrorCode.InvalidConfig, "Lựa chọn chưa hợp lệ.", "The selection is not valid.", "Build: " + ex4.Message);
			}
			string cfg = Path.Combine(_odtDir, "configuration.xml");
			File.WriteAllText(cfg, text3, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			Log("configuration.xml (arch " + arch + "):\n" + text3);
			if (direct)
			{
				Log("direct install from Microsoft CDN (no /download step)");
			}
			else
			{
				long num = DirSize(_cache);
				Report(OfficeStage.DownloadOffice, "Đang tải Office từ Microsoft…", "Downloading Office from Microsoft…", "setup.exe /download configuration.xml (cache already has " + Fmt(num) + ")", num);
				long lastBytes = num;
				Stopwatch lastAt = Stopwatch.StartNew();
				double? bps = null;
				int? num2 = await RunProcessAsync(setup, new string[2] { "/download", cfg }, _odtDir, DownloadTimeout, (TimeSpan _) =>
				{
					if (!(lastAt.Elapsed.TotalSeconds < 2.0))
					{
						long num4 = DirSize(_cache);
						double? num5 = OfficeDeployLogic.Speed(lastBytes, num4, lastAt.Elapsed.TotalSeconds);
						if (num5.HasValue)
						{
							bps = ((!bps.HasValue) ? num5 : (bps * 0.6 + num5 * 0.4));
						}
						lastBytes = num4;
						lastAt.Restart();
						Report(OfficeStage.DownloadOffice, "Đang tải Office từ Microsoft…", "Downloading Office from Microsoft…", null, num4, null, bps);
					}
				});
				if (_ct.IsCancellationRequested)
				{
					return Cancelled();
				}
				_res.ExitCode = num2;
				Log("/download exit=" + Fmt(num2) + ", cache=" + Fmt(DirSize(_cache)));
				if (_timedOut)
				{
					int value2 = (int)DownloadTimeout.TotalMinutes;
					_res.TimeoutVi = $"Tải Office quá {value2} phút nên CA05 đã dừng — kiểm tra mạng rồi bấm Thử lại";
					_res.TimeoutEn = $"Downloading Office took more than {value2} minutes, so CA05 stopped it — check the network, then press Retry";
					return Stop(OfficeErrorCode.DownloadInterrupted, _res.TimeoutVi + ".", _res.TimeoutEn + ".", "/download timeout");
				}
				if (!num2.HasValue)
				{
					return Stop(OfficeErrorCode.OdtFailed, "Không chạy được setup.exe.", "Could not run setup.exe.");
				}
				OfficeErrorCode officeErrorCode3 = OfficeDeployLogic.MapExitCode(num2.Value, configurePhase: false, out var _);
				if (officeErrorCode3 != OfficeErrorCode.None)
				{
					return Stop(officeErrorCode3, $"Tải Office không thành công (mã {num2}).", $"Downloading Office failed (code {num2}).");
				}
				_res.Downloaded = true;
			}
			if (_req.DownloadOnly)
			{
				try
				{
					File.Copy(setup, Path.Combine(_cache, "setup.exe"), overwrite: true);
					File.WriteAllText(Path.Combine(_cache, "configuration.xml"), OfficeConfigXml.Build(_req, arch, _cache, portable: true), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				}
				catch (Exception ex5) when ((ex5 is IOException || ex5 is UnauthorizedAccessException || ex5 is ArgumentException) ? true : false)
				{
					return Stop(OfficeErrorCode.InvalidConfig, "Không ghi được bộ cài offline vào thư mục làm việc.", "Could not write the offline installer to the working folder.", "offline: " + ex5.Message);
				}
				_res.OfflineFolder = _cache;
				Log("offline installer ready: " + _cache);
				Report(OfficeStage.Done, "Đã tải xong bộ cài Office offline vào " + _cache + ". Để cài (máy này hoặc máy khác): mở thư mục đó, chạy với quyền quản trị: setup.exe /configure configuration.xml", "The offline Office installer is ready in " + _cache + ". To install (this PC or another): open that folder and run as administrator: setup.exe /configure configuration.xml", "done, download only");
				return _res;
			}
			if (_ct.IsCancellationRequested)
			{
				return Cancelled();
			}
			OfficeStage runStage = (direct ? OfficeStage.DownloadOffice : OfficeStage.Install);
			if (direct)
			{
				Report(runStage, "Đang tải và cài Office từ Microsoft…", "Downloading and installing Office from Microsoft…", "setup.exe /configure configuration.xml (CDN)");
			}
			else
			{
				Report(OfficeStage.Install, "Đang cài Office…", "Installing Office…", "setup.exe /configure configuration.xml");
			}
			TimeSpan lastBeat = TimeSpan.Zero;
			bool cancelNoted = false;
			int? cExit = await RunProcessAsync(setup, new string[2] { "/configure", cfg }, _odtDir, ConfigureTimeout, (TimeSpan el) =>
			{
				if (_ct.IsCancellationRequested && !cancelNoted)
				{
					cancelNoted = true;
					Report(runStage, "Đã nhận lệnh hủy, nhưng Microsoft đang cài Office dở: CA05 chờ trình cài của Microsoft chạy xong để Office không bị hỏng.", "Cancel received, but Microsoft is in the middle of installing Office: CA05 waits for Microsoft's setup to finish so Office is not left broken.", "cancel requested during /configure: not stopping setup.exe, waiting for it to exit");
				}
				if (!(el - lastBeat < TimeSpan.FromSeconds(15L)))
				{
					lastBeat = el;
					int value4 = (int)el.TotalMinutes;
					int seconds = el.Seconds;
					Report(runStage, $"Đang cài Office… đã {value4} phút {seconds} giây", $"Installing Office… {value4} min {seconds} s elapsed");
				}
			}, killOnCancel: false, killOnTimeout: false);
			if (_ct.IsCancellationRequested)
			{
				Log("/configure finished after cancel request (exit=" + Fmt(cExit) + "); reporting the real result");
			}
			_res.ExitCode = cExit;
			Log("/configure exit=" + Fmt(cExit));
			if (_timedOut)
			{
				int value3 = (int)ConfigureTimeout.TotalMinutes;
				_res.TimeoutVi = $"Cài Office quá {value3} phút nên CA05 thôi chờ (trình cài của Microsoft có thể vẫn đang chạy) — chờ thêm rồi mở trang Office để kiểm tra";
				_res.TimeoutEn = $"Installing Office took more than {value3} minutes, so CA05 stopped waiting (Microsoft's setup may still be running) — wait, then open the Office page to check";
				return Stop(OfficeErrorCode.OdtFailed, _res.TimeoutVi + ".", _res.TimeoutEn + ".", "/configure timeout (setup.exe left running)");
			}
			if (!cExit.HasValue)
			{
				return Stop(OfficeErrorCode.OdtFailed, "Không chạy được setup.exe.", "Could not run setup.exe.");
			}
			OfficeErrorCode cErr = OfficeDeployLogic.MapExitCode(cExit.Value, configurePhase: true, out var reboot2);
			_res.RebootRequired = reboot2;
			if ((cErr != OfficeErrorCode.None) & direct)
			{
				bool netUp = NetworkInterface.GetIsNetworkAvailable();
				bool flag2 = netUp;
				if (flag2)
				{
					flag2 = await ProbeAsync("https://officecdn.microsoft.com/");
				}
				bool flag3 = flag2;
				OfficeErrorCode officeErrorCode4 = OfficeDeployLogic.DirectConfigureError(cErr, netUp, flag3);
				Log($"direct /configure failed: mapped={cErr} network={netUp} cdn={flag3} => {officeErrorCode4}");
				return (officeErrorCode4 == OfficeErrorCode.DownloadInterrupted) ? Stop(officeErrorCode4, $"Mất kết nối tới Microsoft trong lúc tải và cài Office (mã {cExit}).", $"The connection to Microsoft was lost while downloading and installing Office (code {cExit}).") : Stop(officeErrorCode4, $"Tải và cài Office không thành công (mã {cExit}).", $"Downloading and installing Office failed (code {cExit}).");
			}
			if (cErr != OfficeErrorCode.None)
			{
				return Stop(cErr, $"Cài Office không thành công (mã {cExit}).", $"Installing Office failed (code {cExit}).");
			}
			_res.Installed = true;
			if (direct)
			{
				_res.Downloaded = true;
			}
			Report(OfficeStage.Verify, "Đang kiểm tra lại các ứng dụng đã cài…", "Checking the installed apps…");
			string office16 = null;
			int num3 = 0;
			InstalledOffice installedOffice;
			while (true)
			{
				try
				{
					installedOffice = _det.Detect() ?? new InstalledOffice();
				}
				catch (Exception ex6)
				{
					installedOffice = new InstalledOffice
					{
						Error = ex6.Message
					};
				}
				office16 = Office16Dir();
				_res.MissingApps = OfficeDeployLogic.MissingApps(_req.Apps, (string exe) => office16 != null && File.Exists(Path.Combine(office16, exe)));
				_res.AppsVerified = OfficeDeployLogic.AppsVerified(installedOffice, _req.Product.ProductId, _res.MissingApps);
				if (_res.AppsVerified || num3 >= 18 || _ct.IsCancellationRequested)
				{
					break;
				}
				if (num3 == 0)
				{
					Log($"Verify not complete yet (missing=[{string.Join(",", _res.MissingApps)}] ids=[{string.Join(",", installedOffice.ProductReleaseIds)}]); re-reading for up to 90 s");
				}
				_ct.WaitHandle.WaitOne(5000);
				num3++;
			}
			bool flag4 = !_res.AppsVerified && _ct.IsCancellationRequested;
			try
			{
				_res.License = _det.ReadLicenseState();
			}
			catch (Exception ex7)
			{
				_res.License = OfficeLicenseState.Error;
				Log("license read: " + ex7.Message);
			}
			Log($"Verify: kind={installedOffice.Kind} ver={installedOffice.Version} ids=[{string.Join(",", installedOffice.ProductReleaseIds)}] office16={office16} missing=[{string.Join(",", _res.MissingApps)}] verified={_res.AppsVerified} license(per Microsoft)={_res.License} reboot={reboot2}");
			if (!_req.KeepCache)
			{
				TryDeleteDir(_cache);
				Log("cache deleted");
			}
			if (flag4)
			{
				_res.MissingApps = Array.Empty<OfficeApp>();
				return Stop(OfficeErrorCode.Cancelled, "Đã hủy lúc kiểm tra lại. Office đã cài xong nhưng CA05 chưa kiểm đủ các ứng dụng; mở lại trang Office để kiểm tra.", "Cancelled during the final check. Office is installed, but CA05 has not checked all apps yet; reopen the Office page to check.", "cancelled during verify");
			}
			if (!_res.AppsVerified & reboot2)
			{
				return Stop(OfficeErrorCode.RebootRequired, "Cần khởi động lại máy rồi kiểm tra lại ứng dụng Office.", "Restart the PC, then check the Office apps again.");
			}
			if (!_res.AppsVerified)
			{
				return Stop(OfficeErrorCode.AppsMissingAfterInstall, "Office đã chạy cài nhưng chưa thấy đủ ứng dụng đã chọn.", "Office setup finished but not all selected apps were found.");
			}
			if (reboot2)
			{
				Report(OfficeStage.Done, "Đã cài xong Office. Cần khởi động lại máy. Mở Word / Excel và đăng nhập tài khoản Microsoft của bạn để dùng.", "Office is installed. A restart is required. Open Word / Excel and sign in with your Microsoft account to use it.", "done, reboot required");
			}
			else
			{
				Report(OfficeStage.Done, "Đã cài xong Office. Mở Word / Excel và đăng nhập tài khoản Microsoft của bạn để dùng.", "Office is installed. Open Word / Excel and sign in with your Microsoft account to use it.", "done");
			}
			return _res;
		}

		private async Task<string> AcquireOdtAsync(string html)
		{
			Report(OfficeStage.DownloadOdt, "Đang tìm Office Deployment Tool trên trang Microsoft…", "Finding the Office Deployment Tool on Microsoft's site…");
			string odtUrl = OfficeDeployLogic.FindOdtUrl(html);
			if (odtUrl == null)
			{
				throw new OfficeException(OfficeErrorCode.OdtLinkNotFound, "Không tìm thấy link tải Office Deployment Tool trên trang chính thức của Microsoft.", "Could not find the Office Deployment Tool download link on Microsoft's official page.", "no officedeploymenttool_*.exe on https://www.microsoft.com/en-us/download/details.aspx?id=49117");
			}
			_dlDir = NewEmptyDir("odt-dl-");
			string odtExe = Path.Combine(_dlDir, Path.GetFileName(new Uri(odtUrl).AbsolutePath));
			Report(OfficeStage.DownloadOdt, "Đang tải Office Deployment Tool từ Microsoft…", "Downloading the Office Deployment Tool from Microsoft…", "GET " + odtUrl);
			DownloadResult downloadResult = await Task.Run(() => _host.Download(odtUrl, odtExe));
			if (_ct.IsCancellationRequested)
			{
				throw new OfficeException(OfficeErrorCode.Cancelled, "Đã hủy.", "Cancelled.");
			}
			if (!downloadResult.Ok || !File.Exists(odtExe))
			{
				throw new OfficeException(OfficeErrorCode.DownloadInterrupted, "Tải Office Deployment Tool không thành công.", "Downloading the Office Deployment Tool failed.", "download: " + downloadResult.Error + " final=" + downloadResult.FinalUrl);
			}
			Log($"ODT saved {new FileInfo(odtExe).Length} bytes, final URL {downloadResult.FinalUrl}");
			using FileStream odtLock = new FileStream(odtExe, FileMode.Open, FileAccess.Read, FileShare.Read);
			if (!CheckMicrosoftSigned(odtExe, out var subject))
			{
				odtLock.Dispose();
				TryDeleteFile(odtExe);
				throw new OfficeException(OfficeErrorCode.BadSignature, "Tệp Office Deployment Tool không có chữ ký hợp lệ của Microsoft, đã xóa.", "The Office Deployment Tool file has no valid Microsoft signature and was deleted.", "signer: " + subject);
			}
			Log("ODT signature OK: " + subject);
			_odtDir = NewEmptyDir("odt-");
			Report(OfficeStage.DownloadOdt, "Đang giải nén Office Deployment Tool…", "Extracting the Office Deployment Tool…", Path.GetFileName(odtExe) + " /extract:" + _odtDir + " /quiet");
			int? num = await RunProcessAsync(odtExe, new string[2]
			{
				"/extract:" + _odtDir,
				"/quiet"
			}, _dlDir, ExtractTimeout, null);
			if (_ct.IsCancellationRequested)
			{
				throw new OfficeException(OfficeErrorCode.Cancelled, "Đã hủy.", "Cancelled.");
			}
			string text = Path.Combine(_odtDir, "setup.exe");
			if (num != 0 || !File.Exists(text))
			{
				throw new OfficeException(OfficeErrorCode.BadFile, "Giải nén Office Deployment Tool không thành công.", "Extracting the Office Deployment Tool failed.", $"extract exit={Fmt(num)} setup.exe exists={File.Exists(text)}");
			}
			foreach (string item in Directory.EnumerateFileSystemEntries(_odtDir))
			{
				if (!string.Equals(item, text, StringComparison.OrdinalIgnoreCase))
				{
					if (Directory.Exists(item))
					{
						TryDeleteDir(item);
					}
					else
					{
						TryDeleteFile(item);
					}
				}
			}
			_setupLock?.Dispose();
			_setupLock = new FileStream(text, FileMode.Open, FileAccess.Read, FileShare.Read);
			if (!CheckMicrosoftSigned(text, out var subject2))
			{
				_setupLock.Dispose();
				_setupLock = null;
				TryDeleteFile(text);
				throw new OfficeException(OfficeErrorCode.BadSignature, "setup.exe giải nén ra không có chữ ký hợp lệ của Microsoft, đã xóa.", "The extracted setup.exe has no valid Microsoft signature and was deleted.", "signer: " + subject2);
			}
			Log("setup.exe signature OK (" + FileVersionInfo.GetVersionInfo(text).FileVersion + "): " + subject2);
			odtLock.Dispose();
			ReleaseDir(_dlDir);
			_dlDir = null;
			return text;
		}

		public async Task<string> EnsureOdtAsync()
		{
			_ = 1;
			try
			{
				if (!OfficeDeployLogic.TryNormalizeWorkDir(_req.WorkDir, out _work))
				{
					throw new OfficeException(OfficeErrorCode.InvalidConfig, "Thư mục làm việc không hợp lệ (cần thư mục trên ổ của máy, không phải gốc ổ).", "Invalid working folder (must be a folder on a local drive, not a drive root).", "WorkDir=" + _req.WorkDir);
				}
				Directory.CreateDirectory(_work);
				if (HasReparsePointOnPath(_work))
				{
					throw new OfficeException(OfficeErrorCode.InvalidConfig, "Thư mục làm việc đi qua liên kết (junction / symlink), hãy chọn thư mục khác.", "The working folder goes through a link (junction / symlink), choose another folder.", "WorkDir reparse point: " + _work);
				}
				if (ElevationService.IsElevated && !AdminWorkDir.TrustedChain(_work))
				{
					string text = AdminWorkDir.Under("office-odt");
					if (!AdminWorkDir.Ensure(text))
					{
						throw new OfficeException(OfficeErrorCode.InvalidConfig, "Không tạo được thư mục an toàn cho Office Deployment Tool.", "Could not create a safe folder for the Office Deployment Tool.", "office-odt not admin-only");
					}
					_work = text;
				}
				if (!NetworkInterface.GetIsNetworkAvailable())
				{
					throw new OfficeException(OfficeErrorCode.NoInternet, "Máy chưa kết nối mạng.", "This PC is not connected to a network.");
				}
				Report(OfficeStage.DownloadOdt, "Đang kiểm tra kết nối tới Microsoft…", "Checking connection to Microsoft…");
				(string, string) tuple = await FetchMicrosoftPageAsync("https://www.microsoft.com/en-us/download/details.aspx?id=49117");
				Log("Download Center page: " + ((tuple.Item1 != null) ? (tuple.Item1.Length + " chars") : tuple.Item2));
				if (tuple.Item1 == null)
				{
					throw new OfficeException(OfficeErrorCode.MicrosoftUnreachable, "Không truy cập được máy chủ Microsoft.", "Microsoft servers cannot be reached.", tuple.Item2);
				}
				string result = await AcquireOdtAsync(tuple.Item1);
				_activeDirs.TryRemove(_odtDir, out var _);
				_odtDir = null;
				_setupLock?.Dispose();
				_setupLock = null;
				return result;
			}
			catch (OperationCanceledException) when (_ct.IsCancellationRequested)
			{
				throw new OfficeException(OfficeErrorCode.Cancelled, "Đã hủy.", "Cancelled.");
			}
			catch (OfficeException ex2)
			{
				Log($"STOP {ex2.Code}: {ex2.Tech ?? ex2.MessageEn}");
				throw;
			}
			catch (Exception ex3) when (!(ex3 is OfficeException))
			{
				Diag.Silent("OfficeDeploy.EnsureOdt", ex3);
				throw new OfficeException(OfficeErrorCode.Unknown, "Lỗi không mong đợi khi lấy Office Deployment Tool.", "Unexpected error while getting the Office Deployment Tool.", ex3.GetType().Name + ": " + ex3.Message);
			}
			finally
			{
				_setupLock?.Dispose();
				_setupLock = null;
				ReleaseDir(_dlDir);
				ReleaseDir(_odtDir);
			}
		}

		private static void ReleaseDir(string dir)
		{
			if (!string.IsNullOrEmpty(dir))
			{
				TryDeleteDir(dir);
				_activeDirs.TryRemove(dir, out var _);
			}
		}

		private string NewEmptyDir(string prefix)
		{
			string text = Path.Combine(_work, prefix + Guid.NewGuid().ToString("N").Substring(0, 12));
			if (!OfficeDeployLogic.IsInside(_work, text) || Directory.Exists(text) || File.Exists(text))
			{
				throw new IOException("temp dir collision: " + text);
			}
			_activeDirs[text] = 0;
			if (!AdminWorkDir.CreateFresh(text))
			{
				throw new IOException("temp dir not admin-only: " + text);
			}
			if (HasReparsePointOnPath(text) || Directory.EnumerateFileSystemEntries(text).Any())
			{
				throw new IOException("temp dir not clean: " + text);
			}
			return text;
		}

		private bool CheckMicrosoftSigned(string path, out string subject)
		{
			SignatureInfo signatureInfo = _host.Signature(path);
			subject = signatureInfo.Subject;
			if (signatureInfo.Trusted)
			{
				return SymptomEngine.IsMicrosoftSubject(signatureInfo.Subject);
			}
			return false;
		}

		private async Task<int?> RunProcessAsync(string exe, IEnumerable<string> args, string cwd, TimeSpan? timeout, Action<TimeSpan> tick, bool killOnCancel = true, bool killOnTimeout = true)
		{
			_timedOut = false;
			ProcessStartInfo processStartInfo = new ProcessStartInfo(exe)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				WorkingDirectory = cwd
			};
			foreach (string arg in args)
			{
				processStartInfo.ArgumentList.Add(arg);
			}
			Process p;
			try
			{
				p = Process.Start(processStartInfo);
			}
			catch (Win32Exception ex)
			{
				Log($"start {Path.GetFileName(exe)} failed: {ex.NativeErrorCode} {ex.Message}");
				return null;
			}
			using (p)
			{
				Stopwatch sw = Stopwatch.StartNew();
				while (!p.HasExited)
				{
					bool flag = killOnCancel && _ct.IsCancellationRequested;
					if (!flag)
					{
						if (timeout.HasValue)
						{
							TimeSpan valueOrDefault = timeout.GetValueOrDefault();
							if (sw.Elapsed > valueOrDefault)
							{
								goto IL_0183;
							}
						}
						try
						{
							tick?.Invoke(sw.Elapsed);
						}
						catch (Exception ex2)
						{
							Diag.Silent("OfficeDeploy.tick", ex2);
						}
						if (killOnCancel)
						{
							try
							{
								await Task.Delay(1000, _ct);
							}
							catch (OperationCanceledException)
							{
							}
						}
						else
						{
							await Task.Delay(1000);
						}
						continue;
					}
					goto IL_0183;
					IL_0183:
					if (!flag)
					{
						_timedOut = true;
						if (!killOnTimeout)
						{
							Log($"timeout waiting for {Path.GetFileName(exe)} pid={p.Id}: no longer waiting, process left running");
							return null;
						}
					}
					Log($"stopping {Path.GetFileName(exe)} pid={p.Id} and its child processes ({(flag ? "cancel" : "timeout")})");
					try
					{
						p.Kill(entireProcessTree: true);
						p.WaitForExit(15000);
					}
					catch (Exception ex4)
					{
						Log("kill: " + ex4.Message);
					}
					return null;
				}
				p.WaitForExit();
				return p.ExitCode;
			}
		}
	}

	private readonly IOfficeDetector _detector;

	private static readonly TimeSpan ExtractTimeout = TimeSpan.FromMinutes(3L);

	internal static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(60L);

	internal static readonly TimeSpan ConfigureTimeout = TimeSpan.FromMinutes(90L);

	private static int _deploying;

	private static int _c2rOps;

	private static readonly ConcurrentDictionary<string, byte> _activeDirs = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);

	public static bool IsRunning => Volatile.Read(in _deploying) != 0;

	public static bool IsOfficeBusy
	{
		get
		{
			if (!IsRunning)
			{
				return Volatile.Read(in _c2rOps) > 0;
			}
			return true;
		}
	}

	public OfficeDeployService(IOfficeDetector detector)
	{
		_detector = detector;
	}

	public static bool TryBeginC2ROperation(out IDisposable scope)
	{
		Interlocked.Increment(ref _c2rOps);
		if (IsRunning)
		{
			Interlocked.Decrement(ref _c2rOps);
			scope = null;
			return false;
		}
		scope = new C2RScope();
		return true;
	}

	private static bool TryEnterDeploy()
	{
		if (Interlocked.CompareExchange(ref _deploying, 1, 0) != 0)
		{
			return false;
		}
		if (Volatile.Read(in _c2rOps) > 0)
		{
			Volatile.Write(ref _deploying, 0);
			return false;
		}
		return true;
	}

	private static OfficeRunResult BusyResult(IProgress<OfficeProgress> progress)
	{
		var (detailVi, detailEn) = OfficeDeployLogic.BusyText;
		try
		{
			progress?.Report(new OfficeProgress
			{
				Stage = OfficeStage.Failed,
				DetailVi = detailVi,
				DetailEn = detailEn,
				TechLine = "CA05-OFFICE-BUSY"
			});
		}
		catch (Exception ex)
		{
			Diag.Silent("OfficeDeploy.Busy", ex);
		}
		return new OfficeRunResult
		{
			Error = OfficeErrorCode.Unknown,
			TechLog = "CA05-OFFICE-BUSY: another Office deployment / Click-to-Run operation is running in this process"
		};
	}

	public Task<OfficeRunResult> RunAsync(OfficeInstallRequest request, IProgress<OfficeProgress> progress, CancellationToken ct)
	{
		if (!TryEnterDeploy())
		{
			return Task.FromResult(BusyResult(progress));
		}
		return Task.Run(async () =>
		{
			try
			{
				return await new Run(_detector, request, progress, ct).ExecuteAsync();
			}
			finally
			{
				Volatile.Write(ref _deploying, 0);
			}
		}, CancellationToken.None);
	}

	public Task<string> EnsureOdtAsync(string workDir, IProgress<OfficeProgress> progress, CancellationToken ct)
	{
		return Task.Run(() => new Run(_detector, new OfficeInstallRequest
		{
			WorkDir = workDir
		}, progress, ct).EnsureOdtAsync(), CancellationToken.None);
	}

	private static async Task<(string Html, string Error)> FetchMicrosoftPageAsync(string url)
	{
		_ = 1;
		try
		{
			using HttpClient http = new HttpClient(new HttpClientHandler
			{
				AllowAutoRedirect = false
			})
			{
				Timeout = TimeSpan.FromSeconds(30L)
			};
			http.DefaultRequestHeaders.UserAgent.ParseAdd("CA05-Lapcheck");
			string cur = url;
			for (int hop = 0; hop < 6; hop++)
			{
				if (!OfficeDeployLogic.IsMicrosoftHttps(cur))
				{
					return (Html: null, Error: "redirect off Microsoft: " + cur);
				}
				using HttpResponseMessage resp = await http.GetAsync(cur, HttpCompletionOption.ResponseHeadersRead);
				int statusCode = (int)resp.StatusCode;
				if (statusCode >= 300 && statusCode < 400 && resp.Headers.Location != null)
				{
					cur = new Uri(new Uri(cur), resp.Headers.Location).AbsoluteUri;
					continue;
				}
				if (!resp.IsSuccessStatusCode)
				{
					return (Html: null, Error: "HTTP " + statusCode);
				}
				if (resp.Content.Headers.ContentLength > 8000000)
				{
					return (Html: null, Error: "page too large");
				}
				string text = await resp.Content.ReadAsStringAsync();
				return (text.Length > 8000000) ? (Html: null, Error: "page too large") : (Html: text, Error: "");
			}
			return (Html: null, Error: "too many redirects");
		}
		catch (Exception ex)
		{
			return (Html: null, Error: ex.GetType().Name + ": " + ex.Message);
		}
	}

	private static async Task<bool> ProbeAsync(string url)
	{
		try
		{
			using HttpClient http = new HttpClient(new HttpClientHandler
			{
				AllowAutoRedirect = false
			})
			{
				Timeout = TimeSpan.FromSeconds(15L)
			};
			using (await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
			{
				return true;
			}
		}
		catch
		{
			return false;
		}
	}

	internal static string Office16Dir()
	{
		List<string> list = new List<string>();
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Office\\ClickToRun\\Configuration");
			if (registryKey2?.GetValue("InstallationPath") is string { Length: >0 } text)
			{
				list.Add(text);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("OfficeDeploy.Office16Dir", ex);
		}
		list.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft Office"));
		list.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft Office"));
		return list.Select((string r) => Path.Combine(r, "root", "Office16")).FirstOrDefault(Directory.Exists);
	}

	private static long? FreeBytes(string path)
	{
		try
		{
			DriveInfo driveInfo = new DriveInfo(Path.GetPathRoot(path));
			return driveInfo.IsReady ? new long?(driveInfo.AvailableFreeSpace) : ((long?)null);
		}
		catch
		{
			return null;
		}
	}

	private static bool HasReparsePointOnPath(string dir)
	{
		try
		{
			DirectoryInfo directoryInfo = new DirectoryInfo(dir);
			while (directoryInfo != null && directoryInfo.Parent != null)
			{
				if (directoryInfo.Exists && (directoryInfo.Attributes & FileAttributes.ReparsePoint) != 0)
				{
					return true;
				}
				directoryInfo = directoryInfo.Parent;
			}
			return false;
		}
		catch
		{
			return true;
		}
	}

	private static long DirSize(string dir)
	{
		long num = 0L;
		try
		{
			EnumerationOptions enumerationOptions = new EnumerationOptions
			{
				RecurseSubdirectories = true,
				IgnoreInaccessible = true,
				AttributesToSkip = FileAttributes.ReparsePoint
			};
			foreach (FileInfo item in new DirectoryInfo(dir).EnumerateFiles("*", enumerationOptions))
			{
				try
				{
					num += item.Length;
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
		return num;
	}

	private static IEnumerable<string> SafeDirs(string dir, string pattern)
	{
		try
		{
			return Directory.GetDirectories(dir, pattern, SearchOption.TopDirectoryOnly);
		}
		catch
		{
			return Array.Empty<string>();
		}
	}

	private static string SafeRead(string path)
	{
		try
		{
			return File.ReadAllText(path);
		}
		catch
		{
			return "";
		}
	}

	private static DateTime SafeLastWriteUtc(string dir)
	{
		try
		{
			return Directory.GetLastWriteTimeUtc(dir);
		}
		catch
		{
			return DateTime.UtcNow;
		}
	}

	private static void TryDeleteFile(string path)
	{
		if (string.IsNullOrEmpty(path))
		{
			return;
		}
		try
		{
			File.Delete(path);
		}
		catch (Exception ex)
		{
			Diag.Silent("OfficeDeploy.DeleteFile", ex);
		}
	}

	private static void TryDeleteDir(string dir)
	{
		if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
		{
			return;
		}
		try
		{
			DirectoryInfo directoryInfo = new DirectoryInfo(dir);
			if ((directoryInfo.Attributes & FileAttributes.ReparsePoint) != 0)
			{
				directoryInfo.Delete(recursive: false);
			}
			else
			{
				directoryInfo.Delete(recursive: true);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("OfficeDeploy.DeleteDir", ex);
		}
	}

	private static string Fmt(long? bytes)
	{
		if (bytes.HasValue)
		{
			long valueOrDefault = bytes.GetValueOrDefault();
			return ((double)valueOrDefault / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
		}
		return "?";
	}

	private static string Fmt(int? code)
	{
		return code?.ToString() ?? "none";
	}
}
