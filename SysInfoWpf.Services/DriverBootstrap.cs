using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services;

public static class DriverBootstrap
{
	private struct WintrustFileInfo
	{
		public uint cbStruct;

		public nint pcwszFilePath;

		public nint hFile;

		public nint pgKnownSubject;
	}

	private struct WintrustData
	{
		public uint cbStruct;

		public nint pPolicyCallbackData;

		public nint pSIPClientData;

		public uint dwUIChoice;

		public uint fdwRevocationChecks;

		public uint dwUnionChoice;

		public nint pFile;

		public uint dwStateAction;

		public nint hWVTStateData;

		public nint pwszURLReference;

		public uint dwProvFlags;

		public uint dwUIContext;

		public nint pSignatureSettings;
	}

	public const string InstallerName = "PawnIO_setup.exe";

	private const int InstallTimeoutMs = 45000;

	private static readonly object L = new object();

	private static bool _attempted;

	private static string _lastResult = "";

	public const string EmbeddedInstallerResource = "SysInfoWpf.Drivers.PawnIO_setup.exe";

	public const string DriverName = "PawnIO";

	public const string DriverFileName = "PawnIO.sys";

	private const int ScTimeoutMs = 20000;

	private const int ErrServiceDoesNotExist = 1060;

	private const int ErrServiceNotActive = 1062;

	private const int ErrServiceAlreadyRunning = 1056;

	private const int ErrServiceExists = 1073;

	public const string MsgLhmOk = "Đã nạp thành công cảm biến CPU (Nhiệt độ trực tiếp)";

	private static readonly SemaphoreSlim AutoFixGate = new SemaphoreSlim(1, 1);

	private static bool _serviceStartedByApp;

	private static readonly Guid WintrustActionGenericVerifyV2 = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

	private const string TrustedPawnIoInstallerSha256 = "1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032";

	private static readonly string[] TrustedPawnIoDriverSha256 = Array.Empty<string>();

	public static string LastResult
	{
		get
		{
			lock (L)
			{
				return _lastResult;
			}
		}
	}

	public static bool HasEmbeddedInstaller
	{
		get
		{
			try
			{
				return typeof(DriverBootstrap).Assembly.GetManifestResourceInfo("SysInfoWpf.Drivers.PawnIO_setup.exe") != null;
			}
			catch (Exception ex)
			{
				Diag.Silent("DriverBootstrap.HasEmbeddedInstaller", ex);
				return false;
			}
		}
	}

	public static bool ServiceStartedByApp
	{
		get
		{
			lock (L)
			{
				return _serviceStartedByApp;
			}
		}
	}

	private static void SetResult(string s)
	{
		lock (L)
		{
			_lastResult = s ?? "";
		}
	}

	private static string ExeDir()
	{
		try
		{
			string processPath = Environment.ProcessPath;
			if (!string.IsNullOrEmpty(processPath))
			{
				return Path.GetDirectoryName(processPath);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("DriverBootstrap.ExeDir", ex);
		}
		return AppContext.BaseDirectory;
	}

	public static string FindInstaller()
	{
		try
		{
			string text = ExeDir();
			string[] array = new string[4]
			{
				Path.Combine(text ?? "", "Drivers", "PawnIO_setup.exe"),
				Path.Combine(text ?? "", "PawnIO_setup.exe"),
				Path.Combine(AppContext.BaseDirectory ?? "", "Drivers", "PawnIO_setup.exe"),
				Path.Combine(AppContext.BaseDirectory ?? "", "PawnIO_setup.exe")
			};
			foreach (string text2 in array)
			{
				if (File.Exists(text2))
				{
					Unblock(text2);
					return text2;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("DriverBootstrap.FindInstaller", ex);
		}
		return ExtractEmbeddedInstaller();
	}

	private static string ExtractDir()
	{
		return SecureDirs.Ensure("Drivers");
	}

	private static string ExtractEmbeddedInstaller()
	{
		try
		{
			using Stream stream = typeof(DriverBootstrap).Assembly.GetManifestResourceStream("SysInfoWpf.Drivers.PawnIO_setup.exe");
			if (stream == null)
			{
				return null;
			}
			byte[] array;
			using (MemoryStream memoryStream = new MemoryStream())
			{
				stream.CopyTo(memoryStream);
				array = memoryStream.ToArray();
			}
			if (array.Length < 4096)
			{
				return null;
			}
			string text = ExtractDir();
			if (text == null)
			{
				return null;
			}
			string text2 = Path.Combine(text, "PawnIO_setup.exe");
			bool flag = false;
			if (File.Exists(text2) && new FileInfo(text2).Length == array.Length)
			{
				flag = SameBytes(text2, array);
			}
			if (!flag)
			{
				string text3 = text2 + ".tmp";
				File.WriteAllBytes(text3, array);
				if (File.Exists(text2))
				{
					File.Delete(text2);
				}
				File.Move(text3, text2);
				Diag.Log("Driver", "Info", "Đã giải nén bộ cài driver nhúng sẵn ra " + text2);
			}
			Unblock(text2);
			return text2;
		}
		catch (Exception ex)
		{
			Diag.Log("Driver", "Warn", "Không giải nén được PawnIO_setup.exe nhúng sẵn: " + Diag.Reason(ex), ex);
			return null;
		}
	}

	private static bool SameBytes(string path, byte[] data)
	{
		try
		{
			byte[] array = File.ReadAllBytes(path);
			if (array.Length != data.Length)
			{
				return false;
			}
			for (int i = 0; i < array.Length; i++)
			{
				if (array[i] != data[i])
				{
					return false;
				}
			}
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("DriverBootstrap.SameBytes", ex);
			return false;
		}
	}

	private static void Unblock(string path)
	{
		try
		{
			string path2 = path + ":Zone.Identifier";
			if (File.Exists(path2))
			{
				File.Delete(path2);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("DriverBootstrap.Unblock", ex);
		}
	}

	public static bool EnsureInstalled()
	{
		lock (L)
		{
			if (_attempted)
			{
				return Native.IsPawnIoInstalled();
			}
			_attempted = true;
		}
		try
		{
			if (RuntimeInformation.OSArchitecture == Architecture.Arm64)
			{
				SetResult("Windows ARM64: dùng kênh cảm biến Windows Native / ACPI (driver PawnIO chỉ hỗ trợ nhân x64).");
				Diag.Log("Driver", "Info", SetAndGet());
				return false;
			}
			if (Native.IsPawnIoInstalled())
			{
				string text = (Native.IsAdmin() ? EnsureServiceRunning() : "");
				SetResult("Driver PawnIO đã có sẵn trên máy." + ((text.Length > 0) ? (" " + text) : ""));
				if (text.Length > 0)
				{
					Diag.Log("Driver", "Info", SetAndGet());
				}
				return true;
			}
			string text2 = FindInstaller();
			if (text2 == null)
			{
				if (Native.IsAdmin() && FindDriverFile() != null)
				{
					string text3 = RepairDriverService();
					SetResult((text3.Length > 0) ? text3 : "Không dựng được dịch vụ PawnIO từ PawnIO.sys.");
					Diag.Log("Driver", Native.IsPawnIoInstalled() ? "Info" : "Warn", SetAndGet());
					return Native.IsPawnIoInstalled();
				}
				SetResult("Máy chưa có driver PawnIO, không thấy PawnIO_setup.exe trong thư mục Drivers cạnh file .exe và bản build này không nhúng sẵn bộ cài.");
				Diag.Log("Driver", "Warn", SetAndGet());
				return false;
			}
			if (!Native.IsAdmin())
			{
				SetResult("Chưa cài driver PawnIO vì app không chạy bằng quyền Administrator.");
				Diag.Log("Driver", "Warn", SetAndGet());
				return false;
			}
			using (new FileStream(text2, FileMode.Open, FileAccess.Read, FileShare.Read))
			{
				if (!IsBundledInstallerHash(text2))
				{
					SetResult("Không cài driver: bộ cài PawnIO không khớp bản tin cậy đã đóng gói. Hãy sử dụng bộ cài từ CA05 chính thức.");
					Diag.Log("Driver", "Warn", SetAndGet());
					return false;
				}
				if (!IsSignatureValid(text2, out var why))
				{
					SetResult("Không cài driver vì PawnIO_setup.exe không có chữ ký số hợp lệ (" + why + ").");
					Diag.Log("Driver", "Warn", SetAndGet());
					return false;
				}
				Diag.Log("Driver", "Info", "Cài ngầm driver cảm biến: " + text2 + " -install -silent");
				int exitCode;
				using (Process process = Process.Start(new ProcessStartInfo
				{
					FileName = text2,
					Arguments = "-install -silent",
					UseShellExecute = false,
					CreateNoWindow = true,
					WindowStyle = ProcessWindowStyle.Hidden,
					WorkingDirectory = Environment.SystemDirectory
				}))
				{
					if (process == null)
					{
						SetResult("Không chạy được PawnIO_setup.exe.");
						Diag.Log("Driver", "Warn", SetAndGet());
						return false;
					}
					if (!process.WaitForExit(45000))
					{
						try
						{
							process.Kill();
						}
						catch (Exception ex)
						{
							Diag.Silent("DriverBootstrap.Kill", ex);
						}
						SetResult("PawnIO_setup.exe chạy quá " + 45 + " giây nên đã bị dừng.");
						Diag.Log("Driver", "Warn", SetAndGet());
						return false;
					}
					exitCode = process.ExitCode;
				}
				for (int i = 0; i < 20; i++)
				{
					if (Native.IsPawnIoInstalled())
					{
						break;
					}
					Thread.Sleep(250);
				}
				if (Native.IsPawnIoInstalled())
				{
					string text4 = EnsureServiceRunning();
					SetResult("Đã cài driver PawnIO (mã thoát " + exitCode + ")." + ((text4.Length > 0) ? (" " + text4) : ""));
					Diag.Log("Driver", "Info", SetAndGet());
					return true;
				}
				SetResult("PawnIO_setup.exe thoát với mã " + exitCode + " nhưng driver chưa đăng ký (có thể diệt virus / chính sách máy chặn).");
				Diag.Log("Driver", "Warn", SetAndGet());
				return false;
			}
		}
		catch (Exception ex2)
		{
			SetResult("Cài driver lỗi: " + Diag.Reason(ex2));
			Diag.Log("Driver", "Warn", LastResult, ex2);
			return false;
		}
	}

	private static string SetAndGet()
	{
		return LastResult;
	}

	public static bool NeedsAutoFix(SensorService sensors)
	{
		try
		{
			return sensors != null && sensors.EngineReady && !sensors.HasCpuTemperatureSensor;
		}
		catch (Exception ex)
		{
			Diag.Silent("DriverBootstrap.NeedsAutoFix", ex);
			return false;
		}
	}

	public static async Task<(bool Success, string Message)> AutoFixAndReloadSensorsAsync()
	{
		if (!(await AutoFixGate.WaitAsync(0).ConfigureAwait(continueOnCapturedContext: false)))
		{
			return (Success: false, Message: "Đang có một lần sửa lỗi khác chạy, vui lòng đợi.");
		}
		try
		{
			if (!Native.IsAdmin())
			{
				SetResult("Cần chạy ứng dụng bằng quyền Administrator để cài / nạp driver cảm biến.");
				return (Success: false, Message: "Cần chạy ứng dụng bằng quyền Administrator để cài / nạp driver cảm biến.");
			}
			string driverNote = await Task.Run(() => RepairDriverService()).ConfigureAwait(continueOnCapturedContext: false);
			Diag.Log("Driver", "Info", "AutoFix - dịch vụ PawnIO: " + driverNote);
			bool hasCpu = false;
			try
			{
				hasCpu = await App.Sensors.ReloadSensorsAsync().ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception ex)
			{
				Diag.Log("Driver", "Warn", "Hot-reload cảm biến lỗi: " + Diag.Reason(ex), ex);
			}
			if (hasCpu)
			{
				SetResult("AutoFix: Đã nạp thành công cảm biến CPU (Nhiệt độ trực tiếp). " + driverNote);
				return (Success: true, Message: "Đã nạp thành công cảm biến CPU (Nhiệt độ trực tiếp)");
			}
			bool hvci = Native.IsMemoryIntegrityOn();
			string wmiSrc = "";
			if (await Task.Run(() =>
			{
				bool result = CpuThermal.ForceUserModeProbe(out var source);
				wmiSrc = source;
				return result;
			}).ConfigureAwait(continueOnCapturedContext: false))
			{
				App.Sensors.NotifySensorStateChanged();
				string text = "Đã đọc nhiệt độ CPU qua " + wmiSrc + " (không cần driver Ring-0)" + (hvci ? " vì Memory integrity đang cô lập driver MSR." : ".");
				SetResult("AutoFix: " + text + " " + driverNote);
				return (Success: true, Message: text);
			}
			string text2 = "Chưa nạp được cảm biến CPU. " + driverNote + (hvci ? " Memory integrity (HVCI) đang bật nên driver MSR bị cô lập, và máy cũng không công bố nhiệt độ CPU qua Dell WMI / ACPI." : " Dell WMI / ACPI cũng chưa trả nhiệt độ CPU.");
			SetResult("AutoFix: " + text2);
			return (Success: false, Message: text2);
		}
		catch (Exception ex2)
		{
			string text3 = "Tự sửa lỗi cảm biến bị lỗi: " + Diag.Reason(ex2);
			SetResult(text3);
			Diag.Log("Driver", "Warn", text3, ex2);
			return (Success: false, Message: text3);
		}
		finally
		{
			AutoFixGate.Release();
		}
	}

	private static string RepairDriverService()
	{
		StringBuilder stringBuilder = new StringBuilder();
		bool flag = ScServiceExists();
		if (!flag)
		{
			string text = FindDriverFile();
			if (text != null)
			{
				byte[] array = ReadTrustedDriverBytes(text);
				if (array == null)
				{
					stringBuilder.Append("PawnIO.sys cạnh app không khớp bản tin cậy đã đóng gói nên không dùng. ");
				}
				else
				{
					string text2 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "PawnIO.sys");
					try
					{
						File.WriteAllBytes(text2, array);
						if (!IsSignatureValid(text2, out var why))
						{
							try
							{
								File.Delete(text2);
							}
							catch (Exception ex)
							{
								Diag.Silent("DriverBootstrap.DeleteUntrustedSys", ex);
							}
							stringBuilder.Append("PawnIO.sys không có chữ ký số hợp lệ (" + why + ") nên không dùng. ");
						}
						else
						{
							(int, string) tuple = RunSc("create PawnIO type= kernel start= auto binPath= \"" + text2 + "\"");
							if (tuple.Item1 == 0 || tuple.Item1 == 1073)
							{
								stringBuilder.Append("Đã tạo dịch vụ PawnIO từ PawnIO.sys. ");
								flag = true;
							}
							else
							{
								stringBuilder.Append("sc create lỗi " + tuple.Item1 + ". ");
							}
						}
					}
					catch (Exception ex2)
					{
						stringBuilder.Append("Không chép được PawnIO.sys vào System32\\drivers (" + Diag.Reason(ex2) + "). ");
					}
				}
			}
			if (!flag)
			{
				if (FindInstaller() != null)
				{
					lock (L)
					{
						_attempted = false;
					}
					bool flag2 = EnsureInstalled();
					stringBuilder.Append(flag2 ? "Đã cài driver bằng PawnIO_setup.exe. " : (LastResult + " "));
					flag = flag2 || ScServiceExists();
				}
				else if (text == null)
				{
					stringBuilder.Append("Không thấy PawnIO.sys lẫn PawnIO_setup.exe trong thư mục Drivers cạnh file .exe. ");
				}
			}
		}
		if (!flag)
		{
			return stringBuilder.ToString().Trim();
		}
		(int, string) tuple2 = RunSc("stop PawnIO");
		if (tuple2.Item1 == 0)
		{
			WaitServiceState("STOPPED", 6000);
		}
		else if (tuple2.Item1 != 1062)
		{
			stringBuilder.Append("sc stop mã " + tuple2.Item1 + ". ");
		}
		(int, string) tuple3 = RunSc("start PawnIO");
		if (tuple3.Item1 == 0 || tuple3.Item1 == 1056)
		{
			WaitServiceState("RUNNING", 6000);
			stringBuilder.Append("Dịch vụ PawnIO đang chạy. ");
		}
		else if (tuple3.Item1 == 577 || tuple3.Item1 == 1275 || tuple3.Item1 == 1450)
		{
			stringBuilder.Append("Windows từ chối nạp driver (mã " + tuple3.Item1 + ": chữ ký / Memory integrity / danh sách chặn). ");
		}
		else
		{
			stringBuilder.Append("sc start PawnIO mã " + tuple3.Item1 + ". ");
		}
		return stringBuilder.ToString().Trim();
	}

	private static string FindDriverFile()
	{
		try
		{
			string text = ExeDir();
			string[] array = new string[3]
			{
				Path.Combine(text ?? "", "Drivers", "PawnIO.sys"),
				Path.Combine(text ?? "", "PawnIO.sys"),
				Path.Combine(AppContext.BaseDirectory ?? "", "Drivers", "PawnIO.sys")
			};
			foreach (string text2 in array)
			{
				if (File.Exists(text2))
				{
					return text2;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("DriverBootstrap.FindDriverFile", ex);
		}
		return null;
	}

	public static bool IsServiceRunning()
	{
		(int, string) tuple = RunSc("query PawnIO");
		if (tuple.Item1 == 0)
		{
			return tuple.Item2.IndexOf("RUNNING", StringComparison.OrdinalIgnoreCase) >= 0;
		}
		return false;
	}

	public static string EnsureServiceRunning()
	{
		try
		{
			(int, string) tuple = RunSc("query PawnIO");
			if (tuple.Item1 == 1060 || tuple.Item1 < 0)
			{
				return "";
			}
			if (tuple.Item2.IndexOf("RUNNING", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return "";
			}
			(int, string) tuple2 = RunSc("start PawnIO");
			if (tuple2.Item1 == 0 || tuple2.Item1 == 1056)
			{
				WaitServiceState("RUNNING", 6000);
				lock (L)
				{
					_serviceStartedByApp = true;
				}
				return "Đã tự khởi động dịch vụ PawnIO (đang Stopped).";
			}
			if (tuple2.Item1 == 577 || tuple2.Item1 == 1275 || tuple2.Item1 == 1450)
			{
				return "Windows từ chối nạp driver PawnIO (mã " + tuple2.Item1 + ": chữ ký / Memory integrity / danh sách chặn).";
			}
			return "sc start PawnIO mã " + tuple2.Item1 + ".";
		}
		catch (Exception ex)
		{
			Diag.Silent("DriverBootstrap.EnsureServiceRunning", ex);
			return "";
		}
	}

	private static bool ScServiceExists()
	{
		(int, string) tuple = RunSc("query PawnIO");
		if (tuple.Item1 != 1060)
		{
			return tuple.Item1 >= 0;
		}
		return false;
	}

	private static void WaitServiceState(string state, int timeoutMs)
	{
		long num = Environment.TickCount64 + timeoutMs;
		while (Environment.TickCount64 < num && RunSc("query PawnIO").Output.IndexOf(state, StringComparison.OrdinalIgnoreCase) < 0)
		{
			Thread.Sleep(250);
		}
	}

	private static (int Code, string Output) RunSc(string args)
	{
		try
		{
			string fileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "sc.exe");
			using Process process = Process.Start(new ProcessStartInfo
			{
				FileName = fileName,
				Arguments = args,
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				StandardOutputEncoding = Encoding.UTF8
			});
			if (process == null)
			{
				return (Code: -1, Output: "");
			}
			Task<string> task = process.StandardOutput.ReadToEndAsync();
			Task<string> task2 = process.StandardError.ReadToEndAsync();
			if (!process.WaitForExit(20000))
			{
				try
				{
					process.Kill(entireProcessTree: true);
				}
				catch (Exception ex)
				{
					Diag.Silent("DriverBootstrap.RunSc.Kill", ex);
				}
				return (Code: -1, Output: "sc.exe quá thời gian chờ");
			}
			Task.WaitAll(new Task[2] { task, task2 }, 3000);
			string item = (task.IsCompletedSuccessfully ? task.Result : "") + (task2.IsCompletedSuccessfully ? task2.Result : "");
			Diag.Log("Driver", "Info", "sc " + args + " -> " + process.ExitCode);
			return (Code: process.ExitCode, Output: item);
		}
		catch (Exception ex2)
		{
			Diag.Log("Driver", "Warn", "Không chạy được sc " + args + ": " + Diag.Reason(ex2), ex2);
			return (Code: -1, Output: "");
		}
	}

	public static string DescribeNativeReason()
	{
		try
		{
			if (!Native.IsPawnIoInstalled())
			{
				string lastResult = LastResult;
				return "Driver cảm biến PawnIO chưa được cài nên không đọc được nhiệt độ CPU, công suất, điện áp. " + ((lastResult.Length > 0) ? (lastResult + " ") : "") + (HasEmbeddedInstaller ? "Cách xử lý: mở app bằng quyền Administrator (chuột phải > Run as administrator) - app tự cài driver nhúng sẵn; hoặc bấm nút ⚡ Tự động sửa lỗi trong Stress Test." : "Cách xử lý: chép PawnIO_setup.exe (tải từ github.com/namazso/PawnIO.Setup/releases) vào thư mục Drivers cạnh file .exe rồi mở lại app.");
			}
			return "Driver PawnIO đã cài nhưng chưa nạp được cảm biến CPU. Hãy khởi động lại máy một lần; nếu vẫn vậy, kiểm tra diệt virus có đang chặn không" + (Native.IsMemoryIntegrityOn() ? " (máy đang bật Memory integrity - PawnIO hỗ trợ, nhưng driver cũ như WinRing0 thì bị chặn)." : ".");
		}
		catch (Exception ex)
		{
			Diag.Silent("DriverBootstrap.DescribeNativeReason", ex);
			return "Không đọc được cảm biến CPU qua driver.";
		}
	}

	[DllImport("wintrust.dll", ExactSpelling = true)]
	private static extern int WinVerifyTrust(nint hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid pgActionID, nint pWVTData);

	private static bool IsBundledInstallerHash(string path)
	{
		try
		{
			using FileStream inputStream = File.OpenRead(path);
			using SHA256 sHA = SHA256.Create();
			return string.Equals(Convert.ToHexString(sHA.ComputeHash(inputStream)), "1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032", StringComparison.OrdinalIgnoreCase);
		}
		catch (Exception ex)
		{
			Diag.Silent("Driver.Hash", ex);
			return false;
		}
	}

	private static byte[] ReadTrustedDriverBytes(string path)
	{
		if (TrustedPawnIoDriverSha256.Length == 0)
		{
			return null;
		}
		try
		{
			byte[] array = File.ReadAllBytes(path);
			string a = Convert.ToHexString(SHA256.HashData(array));
			string[] trustedPawnIoDriverSha = TrustedPawnIoDriverSha256;
			foreach (string b in trustedPawnIoDriverSha)
			{
				if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
				{
					return array;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Driver.SysHash", ex);
		}
		return null;
	}

	private static bool IsSignatureValid(string path, out string why)
	{
		why = "";
		nint num = IntPtr.Zero;
		nint num2 = IntPtr.Zero;
		nint num3 = IntPtr.Zero;
		try
		{
			num = Marshal.StringToHGlobalUni(path);
			WintrustFileInfo structure = new WintrustFileInfo
			{
				cbStruct = (uint)Marshal.SizeOf(typeof(WintrustFileInfo)),
				pcwszFilePath = num
			};
			num2 = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WintrustFileInfo)));
			Marshal.StructureToPtr(structure, num2, fDeleteOld: false);
			WintrustData structure2 = new WintrustData
			{
				cbStruct = (uint)Marshal.SizeOf(typeof(WintrustData)),
				dwUIChoice = 2u,
				fdwRevocationChecks = 0u,
				dwUnionChoice = 1u,
				pFile = num2,
				dwStateAction = 0u,
				dwProvFlags = 4112u
			};
			num3 = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WintrustData)));
			Marshal.StructureToPtr(structure2, num3, fDeleteOld: false);
			int num4 = WinVerifyTrust(new IntPtr(-1), WintrustActionGenericVerifyV2, num3);
			if (num4 == 0)
			{
				return true;
			}
			why = "WinVerifyTrust 0x" + num4.ToString("X8");
			return false;
		}
		catch (Exception ex)
		{
			why = Diag.Reason(ex);
			return false;
		}
		finally
		{
			if (num3 != IntPtr.Zero)
			{
				Marshal.FreeHGlobal(num3);
			}
			if (num2 != IntPtr.Zero)
			{
				Marshal.FreeHGlobal(num2);
			}
			if (num != IntPtr.Zero)
			{
				Marshal.FreeHGlobal(num);
			}
		}
	}
}
