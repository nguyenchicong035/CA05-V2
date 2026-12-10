using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Management;
using System.Net.Http;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services;

public static class DellCommandMonitorService
{
	public sealed class Result
	{
		public bool Ok;

		public string Message = "";
	}

	private static readonly object Gate = new object();

	private static Task _detect;

	private static volatile bool _known;

	private static volatile bool _isDell;

	private static volatile bool _present;

	private static string _mfg = "";

	private static int _installing;

	public static bool Known => _known;

	public static bool IsDell => _isDell;

	public static bool Present => _present;

	public static bool ForcedMissing => DellCommandMonitorLogic.IsForcedMissing(Environment.GetEnvironmentVariable("CA05_FORCE_DCM_MISSING"));

	public static bool Installing => Volatile.Read(in _installing) != 0;

	public static string NoticeText => L("Quạt: cần Dell Command | Monitor (phần mềm miễn phí của Dell) để đọc tốc độ quạt.", "Fan: Dell Command | Monitor (free Dell software) is needed to read fan speed.");

	public static string InstallButtonText => L("Cài đặt", "Install");

	public static string ConfirmText => L($"Cài Dell Command | Monitor {"10.13.2.56"} để đọc tốc độ quạt?\n\n• Tải từ máy chủ của Dell: dl.dell.com (khoảng {19} MB).\n" + "• Áp dụng điều khoản giấy phép của Dell.\n• Windows có thể hỏi quyền quản trị (Administrator).\n• Tệp được kiểm tra SHA-256 và chữ ký số của Dell Technologies Inc. trước khi chạy; sai thì xoá, không cài.", $"Install Dell Command | Monitor {"10.13.2.56"} to read fan speed?\n\n• Downloaded from Dell's server: dl.dell.com (about {19} MB).\n" + "• Dell's license terms apply.\n• Windows may ask for administrator rights.\n• The file's SHA-256 and Dell Technologies Inc. digital signature are checked before it runs; if either fails, it is deleted and not installed.");

	public static string ConfirmTitle => L("Cài Dell Command | Monitor", "Install Dell Command | Monitor");

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static void EnsureDetected()
	{
		lock (Gate)
		{
			if (_detect == null)
			{
				_detect = Task.Run((Action)Detect);
			}
		}
	}

	public static void Invalidate()
	{
		lock (Gate)
		{
			_detect = null;
			_known = false;
		}
	}

	private static void Detect()
	{
		try
		{
			_mfg = Wmi.First("Win32_ComputerSystem", "root\\cimv2", null, "Fan", "Manufacturer")?.S("Manufacturer") ?? "";
			_isDell = DellCommandMonitorLogic.IsDellManufacturer(_mfg);
			_present = _isDell && ProbePresent();
		}
		catch (Exception ex)
		{
			Diag.Silent("DellCommandMonitor.Detect", ex);
		}
		finally
		{
			_known = true;
		}
	}

	private static bool ProbePresent()
	{
		try
		{
			ManagementScope managementScope = new ManagementScope("root\\dcim\\sysman");
			managementScope.Connect();
			using ManagementClass managementClass = new ManagementClass(managementScope, new ManagementPath("DCIM_NumericSensor"), null);
			managementClass.Get();
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("DellCommandMonitor.Probe", ex);
			return false;
		}
	}

	public static bool ShouldOffer(bool hasFanFromOtherSource)
	{
		EnsureDetected();
		if (!_known)
		{
			return false;
		}
		return DellCommandMonitorLogic.ShouldOfferInstall(_mfg, _present, ForcedMissing, hasFanFromOtherSource);
	}

	public static bool HasFanFromOtherSource(SensorReading[] snap)
	{
		if (snap == null)
		{
			return false;
		}
		foreach (SensorReading sensorReading in snap)
		{
			if (sensorReading != null && sensorReading.Kind == SensorKind.Fan && sensorReading.Value > 0.0 && !LaptopFanService.IsGpuFan(sensorReading) && !string.Equals(sensorReading.Hardware, "Dell Command | Monitor", StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		return false;
	}

	public static async Task<Result> InstallAsync(IProgress<string> progress, CancellationToken ct = default(CancellationToken))
	{
		if (Interlocked.Exchange(ref _installing, 1) != 0)
		{
			return new Result
			{
				Message = L("Đang cài, vui lòng chờ.", "Installation already in progress.")
			};
		}
		string dir = Path.Combine(AppPaths.Temp, "dcm-" + Guid.NewGuid().ToString("N").Substring(0, 12));
		string file = Path.Combine(dir, "Dell-Command-Monitor_5JH88_WIN64_10.13.2.56_A00.EXE");
		string log = Path.Combine(dir, "dcm_install.log");
		bool keepDir = false;
		try
		{
			Directory.CreateDirectory(dir);
			progress?.Report(L("Đang tải Dell Command | Monitor từ dl.dell.com...", "Downloading Dell Command | Monitor from dl.dell.com..."));
			using (HttpClient http = new HttpClient
			{
				Timeout = TimeSpan.FromMinutes(10L)
			})
			{
				http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
				using HttpResponseMessage resp = await http.GetAsync("https://dl.dell.com/FOLDER14907089M/1/Dell-Command-Monitor_5JH88_WIN64_10.13.2.56_A00.EXE", HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(continueOnCapturedContext: false);
				if (!resp.IsSuccessStatusCode)
				{
					return new Result
					{
						Message = L($"Tải về lỗi: máy chủ trả mã {(int)resp.StatusCode}.", $"Download failed: server returned {(int)resp.StatusCode}.")
					};
				}
				long total = resp.Content.Headers.ContentLength ?? (-1);
				using Stream src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
				using FileStream dst = File.Create(file);
				byte[] buf = new byte[81920];
				long got = 0L;
				int lastPct = -1;
				while (true)
				{
					int num;
					int n = (num = await src.ReadAsync(buf, 0, buf.Length, ct).ConfigureAwait(continueOnCapturedContext: false));
					if (num <= 0)
					{
						break;
					}
					await dst.WriteAsync(buf, 0, n, ct).ConfigureAwait(continueOnCapturedContext: false);
					got += n;
					if (total > 0)
					{
						int num2 = (int)(got * 100 / total);
						if (num2 != lastPct && num2 % 5 == 0)
						{
							lastPct = num2;
							string value = ((double)got / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture);
							progress?.Report(L($"Đang tải: {num2} % ({value} MB)", $"Downloading: {num2} % ({value} MB)"));
						}
					}
				}
			}
			progress?.Report(L("Đang kiểm tra SHA-256 và chữ ký số của Dell...", "Checking SHA-256 and Dell's digital signature..."));
			if (!DellCommandMonitorLogic.Sha256Matches(file, "1C55923ABF532905011894A454DEBC6BF000C16881C47F760965E42C239F7DDB"))
			{
				return new Result
				{
					Message = L("Từ chối cài: SHA-256 của tệp tải về không khớp. Đã xoá tệp.", "Install refused: the downloaded file's SHA-256 does not match. The file was deleted.")
				};
			}
			if (!IsDellSigned(file))
			{
				return new Result
				{
					Message = L("Từ chối cài: chữ ký số không hợp lệ hoặc không phải của Dell Technologies Inc. Đã xoá tệp.", "Install refused: the digital signature is invalid or not from Dell Technologies Inc. The file was deleted.")
				};
			}
			progress?.Report(L("Đang cài Dell Command | Monitor (có thể mất vài phút)...", "Installing Dell Command | Monitor (this may take a few minutes)..."));
			ProcessStartInfo processStartInfo = new ProcessStartInfo(file, "/s /l=\"" + log + "\"")
			{
				UseShellExecute = true,
				WorkingDirectory = dir
			};
			if (!Native.IsAdmin())
			{
				processStartInfo.Verb = "runas";
			}
			int exitCode;
			try
			{
				using Process p = Process.Start(processStartInfo);
				if (p == null)
				{
					return new Result
					{
						Message = L("Không chạy được trình cài.", "Could not start the installer.")
					};
				}
				using (CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
				{
					cts.CancelAfter(TimeSpan.FromMinutes(15L));
					try
					{
						await p.WaitForExitAsync(cts.Token).ConfigureAwait(continueOnCapturedContext: false);
					}
					catch (OperationCanceledException)
					{
						keepDir = true;
						return new Result
						{
							Message = L("Trình cài chạy quá 15 phút, đã thôi chờ.", "The installer ran longer than 15 minutes; stopped waiting.")
						};
					}
				}
				exitCode = p.ExitCode;
			}
			catch (Win32Exception ex2) when (ex2.NativeErrorCode == 1223)
			{
				return new Result
				{
					Message = L("Đã huỷ: không cấp quyền quản trị.", "Cancelled: administrator rights were not granted.")
				};
			}
			if (!DellCommandMonitorLogic.IsInstallerSuccess(exitCode))
			{
				keepDir = true;
				Diag.Log("DellCommandMonitor", "Warn", "Trình cài DCM thoát mã " + exitCode + ", nhật ký trình cài: " + log);
				return new Result
				{
					Message = L($"Cài không thành công (mã {exitCode}).", $"Installation failed (code {exitCode}).")
				};
			}
			Invalidate();
			EnsureDetected();
			try
			{
				App.Sensors?.ResetDellFanProbe();
			}
			catch (Exception ex3)
			{
				Diag.Silent("DellCommandMonitor.Reprobe", ex3);
			}
			string text = ((exitCode == 0) ? "" : L(" Có thể cần khởi động lại máy.", " A restart may be required."));
			return new Result
			{
				Ok = true,
				Message = L("Đã cài Dell Command | Monitor. Đang đọc lại tốc độ quạt...", "Dell Command | Monitor installed. Reading fan speed again...") + text
			};
		}
		catch (OperationCanceledException)
		{
			return new Result
			{
				Message = L("Đã huỷ.", "Cancelled.")
			};
		}
		catch (Exception ex5)
		{
			Diag.Log("DellCommandMonitor", "Warn", "Cài DCM lỗi: " + Diag.Reason(ex5), ex5);
			return new Result
			{
				Message = L("Cài lỗi: ", "Installation error: ") + Diag.UserReason(ex5)
			};
		}
		finally
		{
			try
			{
				if (!keepDir && Directory.Exists(dir))
				{
					Directory.Delete(dir, recursive: true);
				}
			}
			catch (Exception ex6)
			{
				Diag.Silent("DellCommandMonitor.Cleanup", ex6);
			}
			try
			{
				if (keepDir && File.Exists(file))
				{
					File.Delete(file);
				}
			}
			catch (Exception ex7)
			{
				Diag.Silent("DellCommandMonitor.Cleanup", ex7);
			}
			Volatile.Write(ref _installing, 0);
		}
	}

	private static bool IsDellSigned(string path)
	{
		try
		{
			if (!UpdateSignature.IsTrustedFile(path))
			{
				return false;
			}
			using X509Certificate x509Certificate = X509Certificate.CreateFromSignedFile(path);
			return DellCommandMonitorLogic.IsSignedBy(x509Certificate.Subject, "Dell Technologies Inc.");
		}
		catch (Exception)
		{
			return false;
		}
	}
}
