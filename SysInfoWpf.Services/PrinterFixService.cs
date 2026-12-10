using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Printing;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using SysInfoWpf.Services.Printers;
using SysInfoWpf.Services.SoftwareCenter;
using SysInfoWpf.Services.SoftwareCenter.Install;

namespace SysInfoWpf.Services;

public static class PrinterFixService
{
	public sealed class CaptFixResult
	{
		public List<string> Fixed = new List<string>();

		public List<string> NotFixed = new List<string>();

		public List<string> Manual = new List<string>();

		public bool NeedSpoolerRestart;

		public bool Found;

		public string UsbPortListBackup;

		public List<(string Name, string Driver, string OldPort)> PortChanges = new List<(string, string, string)>();
	}

	public sealed class PrinterQueueInfo
	{
		public string Name;

		public bool IsDefault;

		public string DriverName = "";

		public string PortName = "";

		public int QueueStatusFlags;

		public bool WorkOffline;

		public bool IsPaused;

		public bool IsVirtual;

		public bool IsNetwork;

		public bool IsLocal;

		public List<PrinterJobInfo> Jobs = new List<PrinterJobInfo>();
	}

	public sealed class PrinterJobInfo
	{
		public int Id;

		public string DocumentName = "";

		public int StatusFlags;

		public DateTime Submitted;

		public double AgeMinutes;
	}

	public sealed class PrinterPortInfo
	{
		public string Name = "";

		public bool IsWsd;

		public string HostAddress = "";

		public int PortNumber;

		public int Protocol;

		public bool SnmpEnabled;

		public bool Found;
	}

	public sealed class SpoolerInfo
	{
		public bool Running;

		public string StartType = "";

		public int SpoolFileCount = -1;
	}

	public sealed class PrinterDriverInfo
	{
		public string Name = "";

		public string Environment = "";

		public string Version = "";

		public bool InUse;
	}

	public sealed class PrinterEventEntry
	{
		public DateTime Time;

		public string Source = "";

		public int EventId;

		public string MessageVn = "";

		public string RawMessage = "";
	}

	public sealed class PrinterDiagnosis
	{
		public PrinterQueueInfo Queue;

		public List<PrinterFixCore.PrinterIssue> Issues = new List<PrinterFixCore.PrinterIssue>();

		public SpoolerInfo Spooler;

		public PrinterPortInfo Port;

		public PrinterDiscovery.DiscoveryResult Discovery;

		public bool NoDefaultPrinterAnywhere;
	}

	private sealed class WmiPrinterRow
	{
		public bool IsDefault;

		public string DriverName = "";

		public string PortName = "";

		public bool WorkOffline;

		public bool IsNetwork;

		public bool IsLocal;

		public int PrinterState;
	}

	public sealed class DiagnoseShared
	{
		public List<PrinterQueueInfo> Queues;

		public SpoolerInfo Spooler;

		public Tuple<bool?, bool?> Firewall;
	}

	public sealed class NetInstallRequest
	{
		public string Ip = "";

		public string Manufacturer = "";

		public string Model = "";

		public bool Raw9100;

		public bool Ipp631;

		public bool Lpd515;

		public bool Wsd;

		public string IppPath = "/ipp/print";

		public string QueueName = "";

		public PrinterNetScanLogic.DriverPlan Plan;

		public IProgress<string> Progress;

		public CancellationToken Cancel;
	}

	public sealed class NetInstallResult
	{
		public bool Ok;

		public bool NeedVendorDriver;

		public bool WuBlocked;

		public bool ViaWsd;

		public bool Canceled;

		public string QueueName = "";

		public string DriverUsed = "";

		public string Message = "";
	}

	public sealed class CrashAnalysis
	{
		public List<PrinterSpoolerLogic.Crash> Crashes = new List<PrinterSpoolerLogic.Crash>();

		public PrinterSpoolerLogic.Component Culprit;

		public List<PrinterSpoolerLogic.Component> ThirdParty = new List<PrinterSpoolerLogic.Component>();

		public string Report = "";

		public bool CanIsolate
		{
			get
			{
				if (Culprit != null && !Culprit.BuiltIn)
				{
					if (Culprit.Kind != PrinterSpoolerLogic.PartKind.PrintProcessor)
					{
						return Culprit.Kind == PrinterSpoolerLogic.PartKind.PortMonitor;
					}
					return true;
				}
				return false;
			}
		}
	}

	public sealed class DriverInstallResult
	{
		public PrinterDriverError Error = PrinterDriverError.InstallFailed;

		public bool FromMirror;

		public bool Downloaded;

		public bool RebootNeeded;

		public int ExitCode;

		public bool VerifyFailed;

		public bool ViaWindowsUpdate;

		public string Message = "";

		public bool Ok => Error == PrinterDriverError.None;
	}

	private sealed class PackageStep
	{
		public int Code;

		public string InfDir;

		public PrinterDriverError Err;
	}

	private const string UsbPrintIfaceKey = "SYSTEM\\CurrentControlSet\\Control\\DeviceClasses\\{28d78fad-5a12-11d1-ae5b-0000f803a8c2}";

	private const string UsbPortListKey = "SYSTEM\\CurrentControlSet\\Control\\Print\\Monitors\\USB Monitor\\Usbportlist";

	private const string AutoRediscoverTaskName = "CA05 Rediscover Printers";

	private const string DefaultModeKey = "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Windows";

	private static readonly object _userSidLock = new object();

	private static bool _userSidRead;

	private static string _userSid;

	private const string CsrServersKey = "SYSTEM\\CurrentControlSet\\Control\\Print\\Providers\\Client Side Rendering Print Provider\\Servers";

	private const string PrinterPolicyKey = "SOFTWARE\\Policies\\Microsoft\\Windows NT\\Printers";

	private const string IsolationPolicyValue = "PrintDriverIsolationExecutionPolicy";

	private const string TcpPortsKey = "SYSTEM\\CurrentControlSet\\Control\\Print\\Monitors\\Standard TCP/IP Port\\Ports";

	public static readonly TimeSpan WsdPairTimeout = TimeSpan.FromMinutes(4L);

	private const string WksParams = "SYSTEM\\CurrentControlSet\\Services\\LanmanWorkstation\\Parameters";

	private const string WksPolicy = "SOFTWARE\\Policies\\Microsoft\\Windows\\LanmanWorkstation";

	private const string LsaKey = "SYSTEM\\CurrentControlSet\\Control\\Lsa";

	private const string PoliciesSystemKey = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System";

	private const string GuestBackupKey = "SOFTWARE\\HNQA\\CA05\\GuestShareBackup";

	public static readonly (string Key, string Name, int Value)[] GuestShareItems = new (string, string, int)[3]
	{
		("SYSTEM\\CurrentControlSet\\Services\\LanmanWorkstation\\Parameters", "AllowInsecureGuestAuth", 1),
		("SOFTWARE\\Policies\\Microsoft\\Windows\\LanmanWorkstation", "AllowInsecureGuestAuth", 1),
		("SYSTEM\\CurrentControlSet\\Services\\LanmanWorkstation\\Parameters", "RequireSecuritySignature", 0)
	};

	public static readonly string[] ScannerDependencyServices = new string[3] { "RpcSs", "PlugPlay", "ShellHWDetection" };

	private const string PrintRoot = "SYSTEM\\CurrentControlSet\\Control\\Print";

	private const string EnvX64 = "SYSTEM\\CurrentControlSet\\Control\\Print\\Environments\\Windows x64";

	private const string IsolateBackupKey = "SOFTWARE\\HNQA\\CA05\\PrinterIsolateBackup";

	private static readonly HttpClient DriverHttp = NewDriverHttp();

	private static readonly SemaphoreSlim InstallGate = new SemaphoreSlim(1, 1);

	private static readonly TimeSpan SilentTimeout = TimeSpan.FromMinutes(15L);

	private static readonly TimeSpan InteractiveTimeout = TimeSpan.FromMinutes(20L);

	private const string PnpUtilPath = "$pn = Join-Path $env:SystemRoot 'Sysnative\\pnputil.exe'; if (-not (Test-Path $pn)) { $pn = Join-Path $env:SystemRoot 'System32\\pnputil.exe' }\n";

	public static string FixAllUndoFile => Path.Combine(BackupDir, "printer_fixall_undo.tsv");

	public static string PrinterBackupDir => BackupDir;

	private static string PrintBrmPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "spool", "tools", "PrintBrm.exe");

	private static string BackupDir => AdminBackupStore.Ensure("Printers");

	private static string Msiexec => Path.Combine(Environment.SystemDirectory, "msiexec.exe");

	public static event Action<string, int, bool> ServiceWaitTick;

	private static string CL(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static List<PrinterFixCore.UsbPrintPort> GetUsbPrintPorts()
	{
		List<PrinterFixCore.UsbPrintPort> list = new List<PrinterFixCore.UsbPrintPort>();
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\DeviceClasses\\{28d78fad-5a12-11d1-ae5b-0000f803a8c2}");
			if (registryKey == null)
			{
				return list;
			}
			string[] subKeyNames = registryKey.GetSubKeyNames();
			foreach (string name in subKeyNames)
			{
				try
				{
					using RegistryKey registryKey2 = registryKey.OpenSubKey(name);
					using RegistryKey registryKey3 = registryKey2?.OpenSubKey("#");
					if (registryKey3 == null)
					{
						continue;
					}
					string text = null;
					using (RegistryKey registryKey4 = registryKey3.OpenSubKey("Device Parameters"))
					{
						text = registryKey4?.GetValue("Port Name") as string;
					}
					if (!string.IsNullOrWhiteSpace(text))
					{
						bool present = false;
						using (RegistryKey registryKey5 = registryKey3.OpenSubKey("Control"))
						{
							present = registryKey5?.GetValue("Linked") is int num && num != 0;
						}
						list.Add(new PrinterFixCore.UsbPrintPort
						{
							PortName = text.Trim(),
							DeviceId = ((registryKey2.GetValue("DeviceInstance") as string) ?? "").Trim(),
							Present = present
						});
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("PrinterFix.UsbPort", ex);
				}
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("PrinterFix.UsbPorts", ex2);
		}
		return list;
	}

	public static async Task<CaptFixResult> FixCanonCaptAsync(IEnumerable<PrinterQueueInfo> queues)
	{
		List<PrinterQueueInfo> list = (queues ?? Enumerable.Empty<PrinterQueueInfo>()).ToList();
		CaptFixResult r = new CaptFixResult();
		List<PrinterFixCore.UsbPrintPort> source = await Task.Run((Func<List<PrinterFixCore.UsbPrintPort>>)GetUsbPrintPorts);
		List<PrinterQueueInfo> capt = list.Where((PrinterQueueInfo printerQueueInfo) => !printerQueueInfo.IsVirtual && !printerQueueInfo.IsNetwork && PrinterFixCore.IsCanonCaptPrinter(printerQueueInfo.Name, printerQueueInfo.DriverName) && (string.IsNullOrWhiteSpace(printerQueueInfo.PortName) || printerQueueInfo.PortName.StartsWith("USB", StringComparison.OrdinalIgnoreCase))).ToList();
		HashSet<string> usedByOthers = new HashSet<string>(from printerQueueInfo in list
			where !capt.Contains(printerQueueInfo)
			select (printerQueueInfo.PortName ?? "").Trim(), StringComparer.OrdinalIgnoreCase);
		List<PrinterFixCore.UsbPrintPort> freePorts = source.Where((PrinterFixCore.UsbPrintPort p) => !usedByOthers.Contains(p.PortName)).ToList();
		bool flag = freePorts.Any((PrinterFixCore.UsbPrintPort p) => p.Present && p.IsCanon);
		if (capt.Count == 0)
		{
			if (flag)
			{
				r.Found = true;
				r.Manual.Add(CL("Máy in Canon đang cắm USB nhưng chưa cài driver CAPT — tải driver “CAPT Printer Driver” đúng mã máy (VD LBP2900) trên canon.com rồi cài, sau đó bấm Tự động sửa hết lỗi lại.", "A Canon printer is plugged in over USB but the CAPT driver is not installed — download the “CAPT Printer Driver” for your model (e.g. LBP2900) from canon.com, install it, then click Auto-fix everything again."));
			}
			return r;
		}
		r.Found = true;
		List<Tuple<PrinterQueueInfo, string>> todo = new List<Tuple<PrinterQueueInfo, string>>();
		foreach (PrinterQueueInfo q in capt)
		{
			string want = PrinterFixCore.PickCaptPort(q.PortName, freePorts);
			if (want == null)
			{
				r.Manual.Add(CL(q.Name + " — không thấy máy Canon nào đang cắm USB: cắm cáp USB trực tiếp vào laptop (không qua hub), bật máy in rồi bấm Tự động sửa hết lỗi lại.", q.Name + " — no Canon printer is plugged in over USB: connect the USB cable directly to the laptop (no hub), power on the printer, then click Auto-fix everything again."));
				continue;
			}
			if (!string.Equals(want, (q.PortName ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
			{
				todo.Add(Tuple.Create(q, want));
				continue;
			}
			try
			{
				if (await Task.Run(() => SetPortAndBidi(q.Name, want)) != null)
				{
					r.NeedSpoolerRestart = true;
					r.Fixed.Add(CL(q.Name + " (Canon CAPT) — tắt giao tiếp 2 chiều (sửa lỗi Communication error)", q.Name + " (Canon CAPT) — bidirectional support off (fixes Communication error)"));
				}
			}
			catch (Exception ex)
			{
				r.NotFixed.Add(q.Name + " (Canon CAPT): " + Diag.Reason(ex));
			}
		}
		if (todo.Count == 0)
		{
			return r;
		}
		Tuple<bool, string> tuple = await ResetUsbPortListAsync(r);
		if (tuple != null)
		{
			(tuple.Item1 ? r.Fixed : r.NotFixed).Add(tuple.Item2);
		}
		foreach (Tuple<PrinterQueueInfo, string> item in todo)
		{
			PrinterQueueInfo q2 = item.Item1;
			string want2 = item.Item2;
			if (q2.Jobs.Count == 0)
			{
				Tuple<bool, string> tuple2 = await RecreateQueueAsync(q2, want2);
				if (tuple2.Item1)
				{
					r.PortChanges.Add((q2.Name, q2.DriverName, (q2.PortName ?? "").Trim()));
					await Task.Run(() => SetPortAndBidi(q2.Name, want2));
					r.Fixed.Add(CL(q2.Name + " (Canon CAPT) — xóa hàng đợi cũ, tạo lại trên cổng " + want2 + " (cổng máy in đang cắm), tắt giao tiếp 2 chiều", q2.Name + " (Canon CAPT) — removed the old queue, re-created it on " + want2 + " (the port the printer is plugged into), bidirectional support off"));
					r.NeedSpoolerRestart = true;
					continue;
				}
				r.NotFixed.Add(CL(q2.Name + " (Canon CAPT) — không tạo lại được hàng đợi: " + tuple2.Item2, q2.Name + " (Canon CAPT) — could not re-create the queue: " + tuple2.Item2));
			}
			try
			{
				string text = await Task.Run(() => SetPortAndBidi(q2.Name, want2));
				if (text != null)
				{
					r.NeedSpoolerRestart = true;
					if (!string.Equals(text, want2, StringComparison.OrdinalIgnoreCase))
					{
						r.PortChanges.Add((q2.Name, q2.DriverName, text));
					}
					if (!string.Equals(text, want2, StringComparison.OrdinalIgnoreCase))
					{
						r.Fixed.Add(CL($"{q2.Name} (Canon CAPT) — đổi cổng {((text.Length > 0) ? text : "?")} → {want2} (cổng máy in đang cắm), tắt giao tiếp 2 chiều", $"{q2.Name} (Canon CAPT) — port {((text.Length > 0) ? text : "?")} → {want2} (the port the printer is plugged into), bidirectional support off"));
					}
					else
					{
						r.Fixed.Add(CL(q2.Name + " (Canon CAPT) — tắt giao tiếp 2 chiều (sửa lỗi Communication error)", q2.Name + " (Canon CAPT) — bidirectional support off (fixes Communication error)"));
					}
				}
			}
			catch (Exception ex2)
			{
				r.NotFixed.Add(CL($"{q2.Name} (Canon CAPT) — không đổi được cổng sang {want2}: {Diag.Reason(ex2)}", $"{q2.Name} (Canon CAPT) — could not switch the port to {want2}: {Diag.Reason(ex2)}"));
			}
		}
		return r;
	}

	private static string SetPortAndBidi(string name, string want)
	{
		using (ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT * FROM Win32_Printer WHERE Name = '" + name.Replace("\\", "\\\\").Replace("'", "\\'") + "'"))
		{
			using ManagementObjectCollection.ManagementObjectEnumerator managementObjectEnumerator = managementObjectSearcher.Get().GetEnumerator();
			if (managementObjectEnumerator.MoveNext())
			{
				ManagementObject managementObject = (ManagementObject)managementObjectEnumerator.Current;
				using (managementObject)
				{
					bool flag = false;
					string text = ((managementObject["PortName"] as string) ?? "").Trim();
					if (!string.Equals(text, want, StringComparison.OrdinalIgnoreCase))
					{
						managementObject["PortName"] = want;
						flag = true;
					}
					object obj = managementObject["EnableBIDI"];
					bool flag2 = default;
					int num;
					if (obj is bool)
					{
						flag2 = (bool)obj;
						num = 1;
					}
					else
					{
						num = 0;
					}
					if (((uint)num & (flag2 ? 1u : 0u)) != 0)
					{
						managementObject["EnableBIDI"] = false;
						flag = true;
					}
					if (!flag)
					{
						return null;
					}
					managementObject.Put();
					return text;
				}
			}
		}
		return null;
	}

	private static async Task<Tuple<bool, string>> ResetUsbPortListAsync(CaptFixResult result)
	{
		bool flag;
		using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Print\\Monitors\\USB Monitor\\Usbportlist"))
		{
			flag = registryKey != null;
		}
		if (!flag)
		{
			return null;
		}
		string file;
		try
		{
			string backupDir = BackupDir;
			file = Path.Combine(backupDir, "Usbportlist_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".reg");
		}
		catch (Exception ex)
		{
			return Tuple.Create(item1: false, CL("Không sao lưu được Usbportlist — bỏ qua bước xóa: ", "Could not back up Usbportlist — skipped deleting it: ") + Diag.Reason(ex));
		}
		if ((await RunCmdAsync("reg export \"HKLM\\SYSTEM\\CurrentControlSet\\Control\\Print\\Monitors\\USB Monitor\\Usbportlist\" \"" + file + "\" /y", 30000)).Item1 != 0)
		{
			return Tuple.Create(item1: false, CL("Không sao lưu được Usbportlist — bỏ qua bước xóa", "Could not back up Usbportlist — skipped deleting it"));
		}
		Tuple<bool, string> tuple = await Task.Run((Func<Tuple<bool, string>>)StopSpoolerOrRecover);
		if (!tuple.Item1)
		{
			return tuple;
		}
		Tuple<int, string, string> d = await RunCmdAsync("reg delete \"HKLM\\SYSTEM\\CurrentControlSet\\Control\\Print\\Monitors\\USB Monitor\\Usbportlist\" /f", 30000);
		if (d.Item1 == 0)
		{
			result.UsbPortListBackup = file;
		}
		Tuple<bool, string> tuple2 = await StartSpoolerAsync();
		if (!tuple2.Item1)
		{
			return Tuple.Create(item1: false, CL("Spooler không chạy lại được sau khi dọn Usbportlist: ", "Spooler did not restart after clearing Usbportlist: ") + tuple2.Item2 + CL(" — khôi phục: nhấp đúp file " + file, " — to restore: double-click " + file));
		}
		await Task.Delay(1500);
		return (d.Item1 == 0) ? Tuple.Create(item1: true, CL("Xóa danh sách cổng USB cũ (USB Monitor\\Usbportlist) — Windows dựng lại từ máy in đang cắm. Sao lưu: " + file, "Cleared the old USB port list (USB Monitor\\Usbportlist) — Windows rebuilds it from the plugged-in printers. Backup: " + file)) : Tuple.Create(item1: false, CL("Không xóa được USB Monitor\\Usbportlist: ", "Could not delete USB Monitor\\Usbportlist: ") + Tail(d.Item2 + " " + d.Item3, 200));
	}

	private static async Task<Tuple<bool, string>> RecreateQueueAsync(PrinterQueueInfo q, string port)
	{
		Tuple<int, string, string> tuple = await RunPsAsync("$p = Get-Printer -Name " + Q(q.Name) + "; $sh = $p.Shared; $sn = $p.ShareName; $old = $p.PortName\n$w = 0; while (-not (Get-PrinterPort -Name " + Q(port) + " -ErrorAction SilentlyContinue) -and $w -lt 10) { Start-Sleep 1; $w++ }\nif (-not (Get-PrinterPort -Name " + Q(port) + " -ErrorAction SilentlyContinue)) { throw 'CA05_PORT_MISSING' }\nRemove-Printer -Name " + Q(q.Name) + "\ntry { Add-Printer -Name " + Q(q.Name) + " -DriverName " + Q(q.DriverName) + " -PortName " + Q(port) + " }\ncatch { Add-Printer -Name " + Q(q.Name) + " -DriverName " + Q(q.DriverName) + " -PortName $old -ErrorAction SilentlyContinue; throw }\nif ($sh) { Set-Printer -Name " + Q(q.Name) + " -Shared $true -ShareName $sn }\n'ok'", 120000);
		if (tuple.Item1 != 0)
		{
			return Tuple.Create(item1: false, (tuple.Item2 + tuple.Item3).Contains("CA05_PORT_MISSING") ? CL("Windows chưa tạo lại cổng " + port + " — rút cáp USB máy in 10 giây, cắm lại rồi bấm sửa lần nữa (hàng đợi cũ vẫn giữ nguyên)", "Windows has not re-created port " + port + " — unplug the printer USB cable for 10 seconds, plug it back in and run the fix again (the old queue is kept)") : Tail((tuple.Item3.Length > 0) ? tuple.Item3 : tuple.Item2, 300));
		}
		if (q.IsDefault)
		{
			await SetDefaultPrinterAsync(q.Name);
		}
		return Tuple.Create(item1: true, "");
	}

	public static async Task<Tuple<bool, string>> RestoreQueuePortAsync(string name, string driver, string oldPort)
	{
		if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(oldPort))
		{
			return Tuple.Create(item1: false, CL("Thiếu tên máy in / cổng cũ.", "Missing printer name / old port."));
		}
		Tuple<int, string, string> tuple = await RunPsAsync("if (-not (Get-PrinterPort -Name " + Q(oldPort) + " -ErrorAction SilentlyContinue)) { throw 'CA05_PORT_MISSING' }\nif (Get-Printer -Name " + Q(name) + " -ErrorAction SilentlyContinue) { Set-Printer -Name " + Q(name) + " -PortName " + Q(oldPort) + " }\nelse { Add-Printer -Name " + Q(name) + " -DriverName " + Q(driver) + " -PortName " + Q(oldPort) + " }\n'ok'", 120000);
		if (tuple.Item1 == 0)
		{
			return Tuple.Create(item1: true, CL("“" + name + "” → cổng " + oldPort, "“" + name + "” → port " + oldPort));
		}
		return Tuple.Create(item1: false, (tuple.Item2 + tuple.Item3).Contains("CA05_PORT_MISSING") ? CL($"“{name}”: cổng cũ {oldPort} không còn — giữ cổng hiện tại", $"“{name}”: old port {oldPort} no longer exists — current port kept") : ("“" + name + "”: " + Tail((tuple.Item3.Length > 0) ? tuple.Item3 : tuple.Item2, 200)));
	}

	public static async Task<List<PrinterQueueInfo>> GetQueuesAsync()
	{
		return await Task.Run(() =>
		{
			Dictionary<string, WmiPrinterRow> wmiPrinters = GetWmiPrinters();
			List<PrinterQueueInfo> list = new List<PrinterQueueInfo>();
			try
			{
				foreach (PrintQueue printQueue in new LocalPrintServer().GetPrintQueues(new EnumeratedPrintQueueTypes[2]
				{
					EnumeratedPrintQueueTypes.Local,
					EnumeratedPrintQueueTypes.Connections
				}))
				{
					try
					{
						PrinterQueueInfo printerQueueInfo = new PrinterQueueInfo
						{
							Name = printQueue.Name
						};
						try
						{
							printerQueueInfo.QueueStatusFlags = (int)printQueue.QueueStatus;
						}
						catch
						{
						}
						try
						{
							printerQueueInfo.IsPaused = printQueue.IsPaused;
						}
						catch
						{
						}
						try
						{
							printerQueueInfo.IsVirtual = PrinterFixCore.IsVirtualPrinter(printQueue.Name);
						}
						catch
						{
						}
						try
						{
							foreach (PrintSystemJobInfo item in printQueue.GetPrintJobInfoCollection())
							{
								try
								{
									PrinterJobInfo printerJobInfo = new PrinterJobInfo
									{
										Id = item.JobIdentifier,
										DocumentName = (item.JobName ?? ""),
										StatusFlags = (int)item.JobStatus,
										Submitted = item.TimeJobSubmitted
									};
									printerJobInfo.AgeMinutes = Math.Max(0.0, (DateTime.Now - printerJobInfo.Submitted).TotalMinutes);
									printerQueueInfo.Jobs.Add(printerJobInfo);
								}
								catch
								{
								}
							}
						}
						catch
						{
						}
						if (wmiPrinters.TryGetValue(printQueue.Name, out var value))
						{
							printerQueueInfo.IsDefault = value.IsDefault;
							printerQueueInfo.DriverName = value.DriverName;
							printerQueueInfo.PortName = value.PortName;
							printerQueueInfo.WorkOffline = value.WorkOffline;
							printerQueueInfo.IsNetwork = value.IsNetwork;
							printerQueueInfo.IsLocal = value.IsLocal;
							try
							{
								printerQueueInfo.IsVirtual = PrinterFixCore.IsVirtualPrinter(printQueue.Name, value.DriverName, value.PortName);
							}
							catch
							{
							}
						}
						list.Add(printerQueueInfo);
					}
					catch
					{
					}
					finally
					{
						try
						{
							printQueue.Dispose();
						}
						catch
						{
						}
					}
				}
			}
			catch
			{
			}
			foreach (KeyValuePair<string, WmiPrinterRow> kv in wmiPrinters)
			{
				if (!list.Any((PrinterQueueInfo r) => string.Equals(r.Name, kv.Key, StringComparison.OrdinalIgnoreCase)))
				{
					list.Add(new PrinterQueueInfo
					{
						Name = kv.Key,
						IsDefault = kv.Value.IsDefault,
						DriverName = kv.Value.DriverName,
						PortName = kv.Value.PortName,
						WorkOffline = kv.Value.WorkOffline,
						IsNetwork = kv.Value.IsNetwork,
						IsLocal = kv.Value.IsLocal,
						IsVirtual = PrinterFixCore.IsVirtualPrinter(kv.Key, kv.Value.DriverName, kv.Value.PortName),
						QueueStatusFlags = kv.Value.PrinterState
					});
				}
			}
			return list.OrderBy((PrinterQueueInfo q) => q.Name).ToList();
		});
	}

	private static Dictionary<string, WmiPrinterRow> GetWmiPrinters()
	{
		Dictionary<string, WmiPrinterRow> dictionary = new Dictionary<string, WmiPrinterRow>(StringComparer.OrdinalIgnoreCase);
		try
		{
			using ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT Name, Default, DriverName, PortName, PrinterState, WorkOffline, Local, Network FROM Win32_Printer");
			using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
			bool flag = default;
			bool flag2 = default;
			bool flag3 = default;
			bool flag4 = default;
			foreach (ManagementObject item in managementObjectCollection)
			{
				try
				{
					string text = (item["Name"] as string) ?? "";
					if (!string.IsNullOrWhiteSpace(text))
					{
						WmiPrinterRow wmiPrinterRow = new WmiPrinterRow();
						object obj = item["Default"];
						int num;
						if (obj is bool)
						{
							flag = (bool)obj;
							num = 1;
						}
						else
						{
							num = 0;
						}
						wmiPrinterRow.IsDefault = (byte)((uint)num & (flag ? 1u : 0u)) != 0;
						wmiPrinterRow.DriverName = (item["DriverName"] as string) ?? "";
						wmiPrinterRow.PortName = (item["PortName"] as string) ?? "";
						obj = item["WorkOffline"];
						int num2;
						if (obj is bool)
						{
							flag2 = (bool)obj;
							num2 = 1;
						}
						else
						{
							num2 = 0;
						}
						wmiPrinterRow.WorkOffline = (byte)((uint)num2 & (flag2 ? 1u : 0u)) != 0;
						obj = item["Network"];
						int num3;
						if (obj is bool)
						{
							flag3 = (bool)obj;
							num3 = 1;
						}
						else
						{
							num3 = 0;
						}
						wmiPrinterRow.IsNetwork = (byte)((uint)num3 & (flag3 ? 1u : 0u)) != 0;
						obj = item["Local"];
						int num4;
						if (obj is bool)
						{
							flag4 = (bool)obj;
							num4 = 1;
						}
						else
						{
							num4 = 0;
						}
						wmiPrinterRow.IsLocal = (byte)((uint)num4 & (flag4 ? 1u : 0u)) != 0;
						wmiPrinterRow.PrinterState = Convert.ToInt32(item["PrinterState"] ?? ((object)0));
						dictionary[text] = wmiPrinterRow;
					}
				}
				catch
				{
				}
				finally
				{
					item.Dispose();
				}
			}
		}
		catch
		{
		}
		return dictionary;
	}

	public static SpoolerInfo GetSpoolerInfo()
	{
		SpoolerInfo spoolerInfo = new SpoolerInfo();
		Tuple<bool, string> serviceState = GetServiceState("Spooler");
		spoolerInfo.Running = serviceState.Item1;
		spoolerInfo.StartType = serviceState.Item2;
		try
		{
			string spoolDirectory = GetSpoolDirectory();
			spoolerInfo.SpoolFileCount = (Directory.Exists(spoolDirectory) ? Directory.GetFiles(spoolDirectory).Count(IsSpoolJobFile) : 0);
		}
		catch
		{
			spoolerInfo.SpoolFileCount = -1;
		}
		return spoolerInfo;
	}

	private static string GetSpoolDirectory()
	{
		string result = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "spool", "PRINTERS");
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Print\\Printers");
			string text = Convert.ToString(registryKey?.GetValue("DefaultSpoolDirectory")) ?? "";
			if (!string.IsNullOrWhiteSpace(text))
			{
				result = Environment.ExpandEnvironmentVariables(text);
			}
		}
		catch
		{
		}
		return result;
	}

	public static PrinterPortInfo GetPortInfo(string portName)
	{
		PrinterPortInfo printerPortInfo = new PrinterPortInfo
		{
			Name = (portName ?? ""),
			IsWsd = PrinterFixCore.IsWsdPort(portName)
		};
		if (printerPortInfo.IsWsd)
		{
			return printerPortInfo;
		}
		try
		{
			using ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT Name, HostAddress, PortNumber, Protocol, SNMPEnabled FROM Win32_TCPIPPrinterPort");
			using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
			bool flag = default;
			foreach (ManagementObject item in managementObjectCollection)
			{
				try
				{
					if (!string.Equals((item["Name"] as string) ?? "", portName, StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}
					printerPortInfo.Found = true;
					printerPortInfo.HostAddress = (item["HostAddress"] as string) ?? "";
					printerPortInfo.PortNumber = Convert.ToInt32(item["PortNumber"] ?? ((object)9100));
					printerPortInfo.Protocol = Convert.ToInt32(item["Protocol"] ?? ((object)1));
					object obj = item["SNMPEnabled"];
					int num;
					if (obj is bool)
					{
						flag = (bool)obj;
						num = 1;
					}
					else
					{
						num = 0;
					}
					printerPortInfo.SnmpEnabled = (byte)((uint)num & (flag ? 1u : 0u)) != 0;
					break;
				}
				catch
				{
				}
				finally
				{
					item.Dispose();
				}
			}
		}
		catch
		{
		}
		return printerPortInfo;
	}

	public static bool IsDriverInstalled(string driverName)
	{
		if (string.IsNullOrWhiteSpace(driverName))
		{
			return false;
		}
		try
		{
			using ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT Name FROM Win32_PrinterDriver");
			using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
			foreach (ManagementObject item in managementObjectCollection)
			{
				try
				{
					string text = (item["Name"] as string) ?? "";
					if (string.Equals(text.Split(',')[0].Trim(), driverName, StringComparison.OrdinalIgnoreCase) || string.Equals(text, driverName, StringComparison.OrdinalIgnoreCase))
					{
						return true;
					}
				}
				catch
				{
				}
				finally
				{
					item.Dispose();
				}
			}
		}
		catch
		{
		}
		return false;
	}

	public static async Task<bool?> IsPrinterReachableAsync(string host, int portNumber)
	{
		if (string.IsNullOrWhiteSpace(host))
		{
			return null;
		}
		return await Task.Run(() =>
		{
			try
			{
				bool flag = false;
				bool flag2 = false;
				try
				{
					using Ping ping = new Ping();
					PingReply pingReply = ping.Send(host, 2000);
					flag = pingReply != null && pingReply.Status == IPStatus.Success;
				}
				catch
				{
				}
				if (!flag && portNumber > 0)
				{
					try
					{
						using TcpClient tcpClient = new TcpClient();
						IAsyncResult asyncResult = tcpClient.BeginConnect(host, portNumber, null, null);
						flag2 = asyncResult.AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(3L));
						if (flag2)
						{
							try
							{
								tcpClient.EndConnect(asyncResult);
							}
							catch
							{
								flag2 = false;
							}
						}
					}
					catch
					{
					}
				}
				return flag | flag2;
			}
			catch
			{
				return (bool?)null;
			}
		});
	}

	public static async Task<DiagnoseShared> ReadDiagnoseSharedAsync()
	{
		List<PrinterQueueInfo> queues = await GetQueuesAsync().ConfigureAwait(continueOnCapturedContext: false);
		return await Task.Run(() => new DiagnoseShared
		{
			Queues = queues,
			Spooler = GetSpoolerInfo(),
			Firewall = (queues.Any((PrinterQueueInfo q) => q.IsNetwork) ? GetFirewallGroupState() : null)
		}).ConfigureAwait(continueOnCapturedContext: false);
	}

	public static async Task<PrinterDiagnosis> DiagnoseAsync(string queueName, int spoolerRestartFailures, DiagnoseShared shared = null)
	{
		List<PrinterQueueInfo> list = shared?.Queues;
		if (list == null)
		{
			list = await GetQueuesAsync().ConfigureAwait(continueOnCapturedContext: false);
		}
		List<PrinterQueueInfo> queues = list;
		PrinterDiagnosis printerDiagnosis = new PrinterDiagnosis();
		PrinterDiagnosis printerDiagnosis2 = printerDiagnosis;
		SpoolerInfo spoolerInfo = shared?.Spooler;
		if (spoolerInfo == null)
		{
			spoolerInfo = await Task.Run((Func<SpoolerInfo>)GetSpoolerInfo).ConfigureAwait(continueOnCapturedContext: false);
		}
		printerDiagnosis2.Spooler = spoolerInfo;
		PrinterDiagnosis diag = printerDiagnosis;
		diag.Queue = queues.FirstOrDefault((PrinterQueueInfo printerQueueInfo) => string.Equals(printerQueueInfo.Name, queueName, StringComparison.OrdinalIgnoreCase)) ?? queues.FirstOrDefault((PrinterQueueInfo printerQueueInfo) => printerQueueInfo.IsDefault) ?? queues.FirstOrDefault();
		diag.NoDefaultPrinterAnywhere = queues.Count > 0 && !queues.Any((PrinterQueueInfo printerQueueInfo) => printerQueueInfo.IsDefault);
		if (diag.Queue == null)
		{
			return diag;
		}
		PrinterQueueInfo q = diag.Queue;
		diag.Port = GetPortInfo(q.PortName);
		bool? flag = null;
		if (diag.Port != null && !diag.Port.IsWsd && !string.IsNullOrWhiteSpace(diag.Port.HostAddress))
		{
			flag = await IsPrinterReachableAsync(diag.Port.HostAddress, (diag.Port.PortNumber > 0) ? diag.Port.PortNumber : 9100).ConfigureAwait(continueOnCapturedContext: false);
		}
		int num = 0;
		List<string> list2 = new List<string>();
		foreach (PrinterJobInfo job in q.Jobs)
		{
			if (PrinterFixCore.IsStuckJob(job.StatusFlags, job.AgeMinutes))
			{
				num++;
				if (!string.IsNullOrWhiteSpace(job.DocumentName))
				{
					list2.Add(job.DocumentName);
				}
			}
		}
		PrinterFixCore.QueueInput q2 = new PrinterFixCore.QueueInput
		{
			PrinterState = q.QueueStatusFlags,
			WorkOffline = q.WorkOffline,
			IsPaused = q.IsPaused,
			JobCount = q.Jobs.Count,
			StuckJobCount = num,
			StuckJobNames = list2,
			SpoolerRunning = diag.Spooler.Running,
			SpoolerStartType = diag.Spooler.StartType,
			SpoolerRestartFailures = spoolerRestartFailures,
			DriverInstalled = IsDriverInstalled(q.DriverName),
			DriverName = q.DriverName,
			PortName = q.PortName,
			PortIsWsd = (diag.Port?.IsWsd ?? false),
			PortSnmpEnabled = (diag.Port?.SnmpEnabled ?? false),
			PrinterReachable = flag,
			IsDefault = q.IsDefault,
			IsVirtual = q.IsVirtual,
			IsNetwork = q.IsNetwork,
			HasPhysicalPrinter = queues.Any((PrinterQueueInfo x) => !x.IsVirtual)
		};
		diag.Issues = PrinterFixCore.AnalyzeQueue(q2);
		if (diag.NoDefaultPrinterAnywhere)
		{
			diag.Issues.Add(new PrinterFixCore.PrinterIssue
			{
				Kind = PrinterFixCore.IssueKind.NoDefaultPrinter,
				Title = L("Chưa có máy in mặc định", "No default printer"),
				Detail = L("Không máy in nào đang là mặc định — Windows không biết in vào đâu khi bấm In.", "No printer is set as default — Windows does not know where to print when you click Print."),
				Fixable = false,
				ManualAction = L("Chọn 1 máy in vật lý trong danh sách rồi bấm “Đặt làm máy in mặc định”. Sau đó bấm “Kiểm tra lại”.", "Pick a physical printer in the list and click “Set as default printer”. Then click “Check again”.")
			});
		}
		if (q.IsNetwork)
		{
			printerDiagnosis = diag;
			printerDiagnosis.Discovery = await GetDiscoveryDiagnosisAsync(q, diag.Port, flag, shared?.Firewall).ConfigureAwait(continueOnCapturedContext: false);
		}
		return diag;
	}

	private static ManagementBaseObject InvokeChangeStartModeAutomatic(ManagementObject mo)
	{
		return InvokeChangeStartMode(mo, "Automatic");
	}

	private static ManagementBaseObject InvokeChangeStartMode(ManagementObject mo, string mode)
	{
		ManagementBaseObject methodParameters = mo.GetMethodParameters("ChangeStartMode");
		methodParameters["StartMode"] = mode;
		return mo.InvokeMethod("ChangeStartMode", methodParameters, null);
	}

	private static PrintQueue OpenQueue(string name)
	{
		return new LocalPrintServer().GetPrintQueue(name);
	}

	public static async Task<Tuple<bool, string>> ResumeQueueAsync(string name)
	{
		return await Task.Run(() =>
		{
			try
			{
				using PrintQueue printQueue = OpenQueue(name);
				printQueue.Resume();
				printQueue.Refresh();
				return Tuple.Create(!printQueue.IsPaused, printQueue.IsPaused ? L("Vẫn còn Paused sau khi Resume.", "Still Paused after Resume.") : L("Đã bỏ tạm dừng hàng đợi.", "Queue resumed."));
			}
			catch (Exception ex)
			{
				return Tuple.Create(item1: false, L("Lỗi Resume hàng đợi: ", "Queue resume failed: ") + ex.Message);
			}
		});
	}

	public static Tuple<bool, string> TrySetWorkOnline(string name)
	{
		bool flag = false;
		bool flag2 = false;
		bool flag3 = false;
		string text = "";
		try
		{
			using ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT * FROM Win32_Printer WHERE Name='" + Wql(name) + "'");
			using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
			using ManagementObjectCollection.ManagementObjectEnumerator managementObjectEnumerator = managementObjectCollection.GetEnumerator();
			if (managementObjectEnumerator.MoveNext())
			{
				ManagementObject managementObject = (ManagementObject)managementObjectEnumerator.Current;
				using (managementObject)
				{
					flag3 = true;
					object obj = managementObject["WorkOffline"];
					if (obj is bool && !(bool)obj)
					{
						flag = true;
					}
					else
					{
						managementObject["WorkOffline"] = false;
						managementObject.Put();
						flag = true;
					}
				}
			}
		}
		catch (Exception ex)
		{
			text = ex.Message;
		}
		bool flag4 = TryClearWorkOfflineRegistry(name);
		try
		{
			using ManagementObjectSearcher managementObjectSearcher2 = Wmi.Searcher("SELECT WorkOffline FROM Win32_Printer WHERE Name='" + Wql(name) + "'");
			using ManagementObjectCollection managementObjectCollection2 = managementObjectSearcher2.Get();
			using ManagementObjectCollection.ManagementObjectEnumerator managementObjectEnumerator = managementObjectCollection2.GetEnumerator();
			if (managementObjectEnumerator.MoveNext())
			{
				ManagementObject managementObject2 = (ManagementObject)managementObjectEnumerator.Current;
				using (managementObject2)
				{
					object obj = managementObject2["WorkOffline"];
					bool flag5 = default;
					int num;
					if (obj is bool)
					{
						flag5 = (bool)obj;
						num = 1;
					}
					else
					{
						num = 0;
					}
					flag2 = ((uint)num & (flag5 ? 1u : 0u)) == 0;
				}
			}
		}
		catch (Exception ex2)
		{
			if (text.Length == 0)
			{
				text = ex2.Message;
			}
		}
		if (!flag3)
		{
			return Tuple.Create(item1: false, L("Không tìm thấy máy in “" + name + "”.", "Printer “" + name + "” not found."));
		}
		if (flag2)
		{
			return Tuple.Create(item1: true, L("đã bỏ chế độ Offline (đọc lại: Online)", "Offline mode cleared (read back: Online)"));
		}
		return Tuple.Create(item1: false, flag4 ? L("vẫn còn Offline sau khi đổi — đã đặt PrinterOnLine=1, có tác dụng sau khi khởi động lại Spooler", "still Offline after the change — PrinterOnLine=1 set, takes effect after the Spooler restarts") : (L("không bỏ được chế độ Offline", "could not clear Offline mode") + ((flag || text.Length == 0) ? "" : (": " + text))));
	}

	private static bool TryClearWorkOfflineRegistry(string name)
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentConfig.OpenSubKey("System\\CurrentControlSet\\Control\\Print\\Printers\\" + name, writable: true);
			if (registryKey == null)
			{
				return false;
			}
			registryKey.SetValue("PrinterOnLine", 1, RegistryValueKind.DWord);
			return true;
		}
		catch
		{
			return false;
		}
	}

	public static Tuple<bool, string> GetServiceState(string name)
	{
		(string, string) tuple = ReadService(name);
		return Tuple.Create(PrinterServiceControl.IsRunning(tuple.Item1), tuple.Item2);
	}

	public static string GetServiceRunState(string name)
	{
		return ReadService(name).State;
	}

	private static (string State, string StartMode) ReadService(string name)
	{
		try
		{
			using (ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT State, StartMode FROM Win32_Service WHERE Name='" + Wql(name) + "'"))
			{
				using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
				using ManagementObjectCollection.ManagementObjectEnumerator managementObjectEnumerator = managementObjectCollection.GetEnumerator();
				if (managementObjectEnumerator.MoveNext())
				{
					ManagementObject managementObject = (ManagementObject)managementObjectEnumerator.Current;
					try
					{
						string text = ((managementObject["State"] as string) ?? "").Trim();
						string text2 = ((managementObject["StartMode"] as string) ?? "").Trim();
						return (State: (text.Length > 0) ? text : "Unknown", StartMode: (text2.Length > 0) ? text2 : "Unknown");
					}
					finally
					{
						managementObject.Dispose();
					}
				}
			}
			return (State: "NotFound", StartMode: "NotFound");
		}
		catch (Exception ex)
		{
			return (State: "Unknown", StartMode: "Unknown (" + ex.Message + ")");
		}
	}

	private static uint InvokeServiceMethod(string name, string method)
	{
		using (ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT * FROM Win32_Service WHERE Name='" + Wql(name) + "'"))
		{
			using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
			using ManagementObjectCollection.ManagementObjectEnumerator managementObjectEnumerator = managementObjectCollection.GetEnumerator();
			if (managementObjectEnumerator.MoveNext())
			{
				ManagementObject managementObject = (ManagementObject)managementObjectEnumerator.Current;
				try
				{
					ManagementBaseObject managementBaseObject = managementObject.InvokeMethod(method, null, null);
					return (managementBaseObject != null && managementBaseObject["ReturnValue"] != null) ? Convert.ToUInt32(managementBaseObject["ReturnValue"]) : 999u;
				}
				finally
				{
					managementObject.Dispose();
				}
			}
		}
		return 999u;
	}

	private static PrinterServiceControl.Ops WmiOps(string name)
	{
		return new PrinterServiceControl.Ops
		{
			ReadState = () => GetServiceRunState(name),
			InvokeStop = () => InvokeServiceMethod(name, "StopService"),
			InvokeStart = () => InvokeServiceMethod(name, "StartService"),
			Tick = (int sec, bool stopping) =>
			{
				try
				{
					ServiceWaitTick?.Invoke(name, sec, stopping);
				}
				catch
				{
				}
			}
		};
	}

	public static Tuple<bool, string> StartServiceWait(string name, int timeoutSeconds = 30)
	{
		return PrinterServiceControl.Start(name, WmiOps(name), timeoutSeconds);
	}

	public static Tuple<bool, string> StopServiceWait(string name, int timeoutSeconds = 30)
	{
		return PrinterServiceControl.Stop(name, WmiOps(name), timeoutSeconds);
	}

	public static Tuple<bool, string> RestartServiceWait(string name)
	{
		return PrinterServiceControl.Restart(name, WmiOps(name));
	}

	private static Tuple<bool, string> StopSpoolerOrRecover()
	{
		return PrinterServiceControl.StopOrRecover("Spooler", WmiOps("Spooler"));
	}

	public static async Task<Tuple<bool, string>> StartSpoolerAsync()
	{
		return await Task.Run(() => StartServiceWait("Spooler"));
	}

	public static async Task<Tuple<bool, string>> SetSpoolerAutomaticAsync()
	{
		return await Task.Run(() =>
		{
			try
			{
				using (ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT * FROM Win32_Service WHERE Name='Spooler'"))
				{
					using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
					using ManagementObjectCollection.ManagementObjectEnumerator managementObjectEnumerator = managementObjectCollection.GetEnumerator();
					if (managementObjectEnumerator.MoveNext())
					{
						ManagementObject managementObject = (ManagementObject)managementObjectEnumerator.Current;
						try
						{
							ManagementBaseObject managementBaseObject = InvokeChangeStartModeAutomatic(managementObject);
							uint num = ((managementBaseObject != null && managementBaseObject["ReturnValue"] != null) ? Convert.ToUInt32(managementBaseObject["ReturnValue"]) : 999u);
							return Tuple.Create(num == 0, (num == 0) ? L("Đã đặt Spooler StartType = Automatic.", "Spooler StartType set to Automatic.") : L($"Không đặt được StartType (ReturnValue={num}).", $"Could not set StartType (ReturnValue={num})."));
						}
						finally
						{
							managementObject.Dispose();
						}
					}
				}
				return Tuple.Create(item1: false, L("Không tìm thấy dịch vụ Spooler.", "Spooler service not found."));
			}
			catch (Exception ex)
			{
				return Tuple.Create(item1: false, L("Lỗi đặt StartType: ", "Could not set StartType: ") + ex.Message);
			}
		});
	}

	public static async Task<Tuple<bool, string>> RestartSpoolerAsync()
	{
		return await Task.Run(() => RestartServiceWait("Spooler"));
	}

	public static async Task<Tuple<bool, string>> CancelJobAsync(string queueName, int jobId)
	{
		return await Task.Run(() =>
		{
			try
			{
				using (PrintQueue printQueue = OpenQueue(queueName))
				{
					foreach (PrintSystemJobInfo item in printQueue.GetPrintJobInfoCollection())
					{
						try
						{
							if (item.JobIdentifier == jobId)
							{
								item.Cancel();
								return Tuple.Create(item1: true, L($"Đã hủy job #{jobId} ({item.JobName}).", $"Cancelled job #{jobId} ({item.JobName})."));
							}
						}
						catch
						{
						}
					}
				}
				return Tuple.Create(item1: false, L($"Không tìm thấy job #{jobId} (có thể đã biến mất).", $"Job #{jobId} not found (it may be gone)."));
			}
			catch (Exception ex)
			{
				return Tuple.Create(item1: false, L("Lỗi hủy job: ", "Could not cancel the job: ") + ex.Message);
			}
		});
	}

	public static async Task<Tuple<bool, string>> PurgeQueueAsync(string queueName)
	{
		return await Task.Run(() =>
		{
			try
			{
				using PrintQueue printQueue = OpenQueue(queueName);
				int value = 0;
				try
				{
					value = printQueue.NumberOfJobs;
				}
				catch
				{
				}
				printQueue.Purge();
				return Tuple.Create(item1: true, L($"Đã xóa toàn bộ hàng đợi ({value} job).", $"Cleared the whole queue ({value} jobs)."));
			}
			catch (Exception ex)
			{
				return Tuple.Create(item1: false, L("Lỗi xóa hàng đợi: ", "Could not clear the queue: ") + ex.Message);
			}
		});
	}

	public static async Task<Tuple<bool, string>> ClearSpoolFolderAsync()
	{
		return await Task.Run(() =>
		{
			int num = 0;
			List<string> list = new List<string>();
			bool flag = false;
			Tuple<bool, string> tuple = null;
			try
			{
				Tuple<bool, string> tuple2 = StopServiceWait("Spooler");
				flag = true;
				if (!tuple2.Item1)
				{
					return tuple2;
				}
				string spoolDirectory = GetSpoolDirectory();
				if (!PrinterSpoolerLogic.SpoolDirLooksValid(spoolDirectory))
				{
					throw new InvalidOperationException(L("Thư mục spool không hợp lệ; chưa xóa tệp nào.", "Invalid spool folder; no files deleted."));
				}
				spoolDirectory = Path.GetFullPath(spoolDirectory);
				if (!PrinterSpoolerLogic.SpoolDirLooksValid(spoolDirectory) || (Directory.Exists(spoolDirectory) && (File.GetAttributes(spoolDirectory) & FileAttributes.ReparsePoint) != 0))
				{
					throw new InvalidOperationException(L("Thư mục spool không hợp lệ; chưa xóa tệp nào.", "Invalid spool folder; no files deleted."));
				}
				if (Directory.Exists(spoolDirectory))
				{
					foreach (string item in Directory.GetFiles(spoolDirectory).Where(IsSpoolJobFile))
					{
						try
						{
							File.Delete(item);
							num++;
						}
						catch (Exception ex)
						{
							list.Add(Path.GetFileName(item) + ": " + ex.Message);
						}
					}
					foreach (string remaining in Directory.GetFiles(spoolDirectory).Where(IsSpoolJobFile))
					{
						if (!list.Any((string f) => f.StartsWith(Path.GetFileName(remaining) + ":", StringComparison.OrdinalIgnoreCase)))
						{
							list.Add(Path.GetFileName(remaining));
						}
					}
				}
			}
			catch (Exception ex2)
			{
				return Tuple.Create(item1: false, L("Lỗi dọn thư mục spool: ", "Spool cleanup failed: ") + ex2.Message);
			}
			finally
			{
				if (flag)
				{
					try
					{
						tuple = StartServiceWait("Spooler");
					}
					catch
					{
					}
				}
			}
			if (tuple == null || !tuple.Item1)
			{
				list.Add(tuple?.Item2 ?? L("Không xác nhận được Spooler đã chạy lại.", "Could not confirm the Spooler restarted."));
			}
			return (list.Count > 0) ? Tuple.Create(item1: false, L($"Đã xóa {num} tệp spool; chưa hoàn tất:\n", $"Deleted {num} spool files; incomplete:\n") + string.Join("\n", list)) : Tuple.Create(item1: true, L($"Đã xóa {num} tệp spool và chạy lại Spooler.", $"Deleted {num} spool files and restarted the Spooler."));
		});
	}

	private static bool IsSpoolJobFile(string path)
	{
		if (!string.Equals(Path.GetExtension(path), ".SPL", StringComparison.OrdinalIgnoreCase))
		{
			return string.Equals(Path.GetExtension(path), ".SHD", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static async Task<Tuple<bool, string>> SetSnmpOffAsync(string portName)
	{
		return await Task.Run(() =>
		{
			try
			{
				using (ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT * FROM Win32_TCPIPPrinterPort WHERE Name='" + Wql(portName) + "'"))
				{
					using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
					using ManagementObjectCollection.ManagementObjectEnumerator managementObjectEnumerator = managementObjectCollection.GetEnumerator();
					if (managementObjectEnumerator.MoveNext())
					{
						ManagementObject managementObject = (ManagementObject)managementObjectEnumerator.Current;
						try
						{
							managementObject["SNMPEnabled"] = false;
							managementObject.Put();
							return Tuple.Create(item1: true, L("Đã tắt SNMP trên cổng " + portName + " (sửa false-offline).", "Turned off SNMP on port " + portName + " (fixes false offline)."));
						}
						finally
						{
							managementObject.Dispose();
						}
					}
				}
				return Tuple.Create(item1: false, L("Không tìm thấy cổng " + portName + ".", "Port " + portName + " not found."));
			}
			catch (Exception ex)
			{
				return Tuple.Create(item1: false, L("Lỗi tắt SNMP: ", "Could not turn off SNMP: ") + ex.Message);
			}
		});
	}

	public static async Task<Tuple<bool, string>> SetDefaultPrinterAsync(string name)
	{
		return await Task.Run(() =>
		{
			try
			{
				using (ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT * FROM Win32_Printer WHERE Name='" + Wql(name) + "'"))
				{
					using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
					using ManagementObjectCollection.ManagementObjectEnumerator managementObjectEnumerator = managementObjectCollection.GetEnumerator();
					if (managementObjectEnumerator.MoveNext())
					{
						ManagementObject managementObject = (ManagementObject)managementObjectEnumerator.Current;
						try
						{
							ManagementBaseObject managementBaseObject = managementObject.InvokeMethod("SetDefaultPrinter", null, null);
							uint num = ((managementBaseObject != null && managementBaseObject["ReturnValue"] != null) ? Convert.ToUInt32(managementBaseObject["ReturnValue"]) : 999u);
							return Tuple.Create(num == 0, (num == 0) ? L("Đã đặt “" + name + "” làm máy in mặc định.", "Set “" + name + "” as the default printer.") : L($"Không đặt được mặc định (ReturnValue={num}).", $"Could not set the default (ReturnValue={num})."));
						}
						finally
						{
							managementObject.Dispose();
						}
					}
				}
				return Tuple.Create(item1: false, L("Không tìm thấy máy in “" + name + "”.", "Printer “" + name + "” not found."));
			}
			catch (Exception ex)
			{
				return Tuple.Create(item1: false, L("Lỗi đặt mặc định: ", "Could not set the default: ") + ex.Message);
			}
		});
	}

	public static bool SetLegacyDefaultPrinterMode()
	{
		try
		{
			using RegistryKey registryKey = OpenUserSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Windows", create: true);
			if (registryKey == null)
			{
				return false;
			}
			registryKey.SetValue("LegacyDefaultPrinterMode", 1, RegistryValueKind.DWord);
			return true;
		}
		catch
		{
			return false;
		}
	}

	public static async Task<Tuple<bool, string>> PrintTestPageAsync(string name)
	{
		return await Task.Run(() =>
		{
			try
			{
				using (ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT * FROM Win32_Printer WHERE Name='" + Wql(name) + "'"))
				{
					using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
					using ManagementObjectCollection.ManagementObjectEnumerator managementObjectEnumerator = managementObjectCollection.GetEnumerator();
					if (managementObjectEnumerator.MoveNext())
					{
						ManagementObject managementObject = (ManagementObject)managementObjectEnumerator.Current;
						try
						{
							ManagementBaseObject managementBaseObject = managementObject.InvokeMethod("PrintTestPage", null, null);
							uint num = ((managementBaseObject != null && managementBaseObject["ReturnValue"] != null) ? Convert.ToUInt32(managementBaseObject["ReturnValue"]) : 999u);
							return Tuple.Create(num == 0, (num == 0) ? L("Đã gửi lệnh in trang test của Windows tới “" + name + "”.", "Sent the Windows test page to “" + name + "”.") : L($"Không in được trang test (ReturnValue={num}).", $"Could not print the test page (ReturnValue={num})."));
						}
						finally
						{
							managementObject.Dispose();
						}
					}
				}
				return Tuple.Create(item1: false, L("Không tìm thấy máy in “" + name + "”.", "Printer “" + name + "” not found."));
			}
			catch (Exception ex)
			{
				return Tuple.Create(item1: false, L("Lỗi in trang test: ", "Test page failed: ") + ex.Message);
			}
		});
	}

	public static async Task<(PrinterSpoolerLogic.InfSignature State, string Signer)> CheckInfSignatureAsync(string infPath)
	{
		try
		{
			string text = PrinterSpoolerLogic.CatalogFileFromInf(File.ReadAllText(infPath));
			if (text == null)
			{
				return (State: PrinterSpoolerLogic.InfSignature.NoCatalog, Signer: "");
			}
			string text2 = Path.Combine(Path.GetDirectoryName(infPath) ?? "", text);
			if (!File.Exists(text2))
			{
				return (State: PrinterSpoolerLogic.InfSignature.NoCatalog, Signer: "");
			}
			Tuple<int, string, string> tuple = await RunPsAsync("$s = Get-AuthenticodeSignature -LiteralPath " + PsQ(text2) + "; Write-Output ('ST:' + $s.Status); if ($s.SignerCertificate) { Write-Output ('BY:' + $s.SignerCertificate.GetNameInfo('SimpleName', $false)) }", 30000);
			string status = "";
			string item = "";
			string[] array = (tuple.Item2 ?? "").Split('\n');
			for (int i = 0; i < array.Length; i++)
			{
				string text3 = array[i].Trim();
				if (text3.StartsWith("ST:"))
				{
					status = text3.Substring(3);
				}
				else if (text3.StartsWith("BY:"))
				{
					item = text3.Substring(3);
				}
			}
			return (State: PrinterSpoolerLogic.ClassifySignature(status), Signer: item);
		}
		catch (Exception ex)
		{
			Diag.Silent("Printer.InfSignature", ex);
			return (State: PrinterSpoolerLogic.InfSignature.Unknown, Signer: "");
		}
	}

	public static async Task<Tuple<bool, string>> InstallDriverFromInfAsync(string infPath)
	{
		return await Task.Run(() =>
		{
			try
			{
				if (!string.IsNullOrWhiteSpace(infPath) && File.Exists(infPath))
				{
					using Process process = Process.Start(new ProcessStartInfo(SysExe("pnputil.exe"), "/add-driver \"" + infPath + "\" /install")
					{
						UseShellExecute = false,
						CreateNoWindow = true,
						RedirectStandardOutput = true,
						RedirectStandardError = true,
						StandardOutputEncoding = Encoding.UTF8,
						StandardErrorEncoding = Encoding.UTF8
					});
					if (process == null)
					{
						return Tuple.Create(item1: false, L("Không chạy được pnputil.", "Could not run pnputil."));
					}
					string text = (ProcUtil.Read(process, 120000, out var stderr) + "\n" + stderr).Trim();
					if (text.Length > 1500)
					{
						text = text.Substring(text.Length - 1500);
					}
					if (process.ExitCode != 0)
					{
						return Tuple.Create(item1: false, L($"pnputil thất bại (mã {process.ExitCode}):", $"pnputil failed (code {process.ExitCode}):") + "\n" + text);
					}
					string fileName = Path.GetFileName(infPath);
					return Tuple.Create(item1: true, L("pnputil đã cài driver từ “" + fileName + "”. Hãy khởi động lại spooler / máy in rồi bấm “Kiểm tra lại”.", "pnputil installed the driver from “" + fileName + "”. Restart the spooler / printer, then click “Check again”.") + "\n" + text);
				}
				return Tuple.Create(item1: false, L("File INF không tồn tại: ", "INF file not found: ") + infPath);
			}
			catch (Exception ex)
			{
				return Tuple.Create(item1: false, L("Lỗi cài driver: ", "Driver install failed: ") + ex.Message);
			}
		});
	}

	public static async Task<Tuple<bool, string>> GetInkLevelsAsync(PrinterPortInfo port)
	{
		return await Task.Run(() =>
		{
			try
			{
				if (port == null)
				{
					return Tuple.Create(item1: false, L("Máy in không báo mức mực (không có thông tin cổng).", "The printer does not report ink levels (no port information)."));
				}
				if (port.IsWsd)
				{
					return Tuple.Create(item1: false, L("Máy in WSD — không có IP để hỏi mức mực qua SNMP. Chuyển sang cổng TCP/IP rồi thử lại.", "WSD printer — no IP to query ink levels over SNMP. Switch to a TCP/IP port and try again."));
				}
				if (string.IsNullOrWhiteSpace(port.HostAddress))
				{
					return Tuple.Create(item1: false, L("Máy in USB/cổng cục bộ — không đọc được mức mực qua API chuẩn của Windows. Xem màn hình máy in / phần mềm của hãng.", "USB / local-port printer — ink levels cannot be read through standard Windows APIs. Check the printer display / vendor software."));
				}
				if (!SnmpClient.TryGetSupplyLevels(port.HostAddress, 3000, out var levels, out var error))
				{
					return Tuple.Create(item1: false, L("Máy in không báo mức mực. ", "The printer does not report ink levels. ") + error);
				}
				StringBuilder stringBuilder = new StringBuilder();
				stringBuilder.Append(L("Mức mực/toner (qua SNMP, " + port.HostAddress + "):", "Ink/toner levels (via SNMP, " + port.HostAddress + "):"));
				foreach (SnmpClient.SupplyLevel item in levels)
				{
					string value = (string.IsNullOrWhiteSpace(item.Description) ? L($"Hộp mực #{item.Index}", $"Cartridge #{item.Index}") : item.Description);
					stringBuilder.Append("\n• ").Append(value).Append(": ");
					stringBuilder.Append(item.LevelPercent.HasValue ? ("~" + item.LevelPercent.Value + "%") : L("không rõ (" + item.RawDetail + ")", "unknown (" + item.RawDetail + ")"));
				}
				return Tuple.Create(item1: true, stringBuilder.ToString());
			}
			catch (Exception ex)
			{
				return Tuple.Create(item1: false, L("Lỗi đọc mức mực: ", "Could not read ink levels: ") + ex.Message);
			}
		});
	}

	public static async Task<List<PrinterEventEntry>> GetRecentErrorHistoryAsync(int maxPerLog = 10)
	{
		return await Task.Run(() =>
		{
			List<PrinterEventEntry> list = new List<PrinterEventEntry>();
			list.AddRange(ReadEventLog("Microsoft-Windows-PrintService/Admin", maxPerLog, null));
			list.AddRange(ReadEventLog("System", maxPerLog, new int[4] { 7000, 7009, 7031, 7032 }));
			return list.OrderByDescending((PrinterEventEntry e) => e.Time).Take(maxPerLog * 2).ToList();
		});
	}

	private static List<PrinterEventEntry> ReadEventLog(string logName, int max, int[] eventIds)
	{
		List<PrinterEventEntry> list = new List<PrinterEventEntry>();
		try
		{
			string query = ((eventIds != null && eventIds.Length != 0) ? ("*[System[(" + string.Join(" or ", eventIds.Select((int id) => "EventID=" + id)) + ")]]") : "*[System/Level<=2]");
			using EventLogReader eventLogReader = new EventLogReader(new EventLogQuery(logName, PathType.LogName, query)
			{
				ReverseDirection = true
			});
			int num = 0;
			EventRecord eventRecord;
			while (num < max && (eventRecord = eventLogReader.ReadEvent()) != null)
			{
				try
				{
					string text = "";
					try
					{
						text = eventRecord.FormatDescription() ?? "";
					}
					catch
					{
					}
					list.Add(new PrinterEventEntry
					{
						Time = (eventRecord.TimeCreated ?? DateTime.MinValue),
						Source = (logName.Contains("PrintService") ? "PrintService/Admin" : "System (SCM)"),
						EventId = eventRecord.Id,
						MessageVn = PrinterFixCore.EventIdHint(eventRecord.Id, logName),
						RawMessage = ((text.Length > 300) ? (text.Substring(0, 300) + "…") : text)
					});
					num++;
				}
				catch
				{
				}
				finally
				{
					eventRecord.Dispose();
				}
			}
		}
		catch (Exception ex)
		{
			list.Add(new PrinterEventEntry
			{
				Time = DateTime.Now,
				Source = logName,
				EventId = 0,
				MessageVn = L("Không đọc được nhật ký “" + logName + "” (cần quyền admin?): ", "Could not read log “" + logName + "” (admin rights needed?): ") + ex.Message,
				RawMessage = ""
			});
		}
		return list;
	}

	public static async Task<List<PrinterDriverInfo>> GetUnusedPrinterDriversAsync()
	{
		return await Task.Run(() =>
		{
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			try
			{
				using ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT DriverName FROM Win32_Printer");
				using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
				foreach (ManagementObject item in managementObjectCollection)
				{
					try
					{
						string text = (item["DriverName"] as string) ?? "";
						if (!string.IsNullOrWhiteSpace(text))
						{
							hashSet.Add(text.Trim());
						}
					}
					catch
					{
					}
					finally
					{
						item.Dispose();
					}
				}
			}
			catch
			{
			}
			List<PrinterDriverInfo> list = new List<PrinterDriverInfo>();
			try
			{
				using ManagementObjectSearcher managementObjectSearcher2 = Wmi.Searcher("SELECT Name FROM Win32_PrinterDriver");
				using ManagementObjectCollection managementObjectCollection2 = managementObjectSearcher2.Get();
				foreach (ManagementObject item2 in managementObjectCollection2)
				{
					try
					{
						string text2 = (item2["Name"] as string) ?? "";
						if (!string.IsNullOrWhiteSpace(text2))
						{
							string[] array = text2.Split(',');
							string baseName = array[0].Trim();
							string environment = ((array.Length > 1) ? array[1].Trim() : "");
							string version = ((array.Length > 2) ? array[2].Trim() : "");
							if (!string.IsNullOrWhiteSpace(baseName))
							{
								bool inUse = hashSet.Contains(baseName);
								if (!list.Any((PrinterDriverInfo r) => string.Equals(r.Name, baseName, StringComparison.OrdinalIgnoreCase)))
								{
									list.Add(new PrinterDriverInfo
									{
										Name = baseName,
										Environment = environment,
										Version = version,
										InUse = inUse
									});
								}
							}
						}
					}
					catch
					{
					}
					finally
					{
						item2.Dispose();
					}
				}
			}
			catch
			{
			}
			return (from r in list
				where !r.InUse
				orderby r.Name
				select r).ToList();
		});
	}

	public static async Task<Tuple<bool, string>> RemovePrinterDriverAsync(string driverName)
	{
		return await Task.Run(() =>
		{
			try
			{
				if (string.IsNullOrWhiteSpace(driverName))
				{
					return Tuple.Create(item1: false, L("Tên driver trống.", "Driver name is empty."));
				}
				HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
				using (ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT DriverName FROM Win32_Printer"))
				{
					using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
					foreach (ManagementObject item in managementObjectCollection)
					{
						try
						{
							string text = (item["DriverName"] as string) ?? "";
							if (!string.IsNullOrWhiteSpace(text))
							{
								hashSet.Add(text.Trim());
							}
						}
						catch
						{
						}
						finally
						{
							item.Dispose();
						}
					}
				}
				if (!hashSet.Contains(driverName.Trim()))
				{
					using ManagementObjectSearcher managementObjectSearcher2 = Wmi.Searcher("SELECT * FROM Win32_PrinterDriver WHERE Name LIKE '" + Wql(driverName) + "%'");
					using ManagementObjectCollection managementObjectCollection2 = managementObjectSearcher2.Get();
					bool flag = false;
					foreach (ManagementObject item2 in managementObjectCollection2)
					{
						try
						{
							if (string.Equals(((item2["Name"] as string) ?? "").Split(',')[0].Trim(), driverName.Trim(), StringComparison.OrdinalIgnoreCase))
							{
								flag = true;
								item2.Delete();
							}
						}
						finally
						{
							item2.Dispose();
						}
					}
					if (!flag)
					{
						return Tuple.Create(item1: false, L("Không tìm thấy driver “" + driverName + "” trong Win32_PrinterDriver.", "Driver “" + driverName + "” not found in Win32_PrinterDriver."));
					}
					return Tuple.Create(item1: true, L("Đã gỡ driver “" + driverName + "” (driver không máy in nào dùng).", "Removed driver “" + driverName + "” (no printer used it)."));
				}
				return Tuple.Create(item1: false, L("KHÔNG gỡ driver “" + driverName + "” — đang có máy in dùng driver này.", "Driver “" + driverName + "” NOT removed — a printer uses it."));
			}
			catch (Exception ex)
			{
				return Tuple.Create(item1: false, L("Lỗi gỡ driver: ", "Could not remove the driver: ") + ex.Message);
			}
		});
	}

	public static async Task<PrinterDiscovery.DiscoveryResult> GetDiscoveryDiagnosisAsync(PrinterQueueInfo queue, PrinterPortInfo port, bool? reachable, Tuple<bool?, bool?> firewall = null)
	{
		return await Task.Run(() =>
		{
			PrinterDiscovery.DiscoveryInput discoveryInput = new PrinterDiscovery.DiscoveryInput
			{
				QueueName = (queue?.Name ?? ""),
				IsNetwork = (queue?.IsNetwork ?? false),
				PortName = (queue?.PortName ?? ""),
				PortIsWsd = (port?.IsWsd ?? false),
				PortStoredAddress = (port?.HostAddress ?? ""),
				StoredAddressReachable = reachable,
				InRegistry = IsPrinterInRegistry(queue?.Name),
				ListedInSystem = (queue != null)
			};
			PrinterQueueInfo printerQueueInfo = queue;
			discoveryInput.IsOffline = (printerQueueInfo != null && printerQueueInfo.WorkOffline) || (queue != null && (queue.QueueStatusFlags & 0x80) != 0);
			PrinterDiscovery.DiscoveryInput discoveryInput2 = discoveryInput;
			string[] discoveryServiceNames = PrinterDiscovery.DiscoveryServiceNames;
			foreach (string text in discoveryServiceNames)
			{
				PrinterDiscovery.DiscoveryServiceState discoveryServiceState = new PrinterDiscovery.DiscoveryServiceState
				{
					ServiceName = text,
					DisplayName = PrinterDiscovery.DiscoveryServiceDisplayName(text)
				};
				Tuple<bool, string> serviceState = GetServiceState(text);
				discoveryServiceState.Running = serviceState.Item1;
				discoveryServiceState.StartType = serviceState.Item2;
				discoveryInput2.Services.Add(discoveryServiceState);
			}
			Tuple<bool?, bool?> tuple = firewall ?? GetFirewallGroupState();
			discoveryInput2.NetworkDiscoveryOn = tuple.Item1;
			discoveryInput2.FilePrinterSharingOn = tuple.Item2;
			return PrinterDiscovery.Evaluate(discoveryInput2);
		});
	}

	private static bool IsPrinterInRegistry(string name)
	{
		if (string.IsNullOrWhiteSpace(name))
		{
			return false;
		}
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Print\\Printers", writable: false);
			if (registryKey == null)
			{
				return false;
			}
			string[] subKeyNames = registryKey.GetSubKeyNames();
			for (int i = 0; i < subKeyNames.Length; i++)
			{
				if (string.Equals(subKeyNames[i], name, StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
			}
		}
		catch
		{
		}
		return false;
	}

	internal static Tuple<bool?, bool?> GetFirewallGroupState()
	{
		try
		{
			using Process process = Process.Start(new ProcessStartInfo(SysExe("WindowsPowerShell\\v1.0\\powershell.exe"), "-NoProfile -NonInteractive -Command \"(Get-NetFirewallRule -Group '@FirewallAPI.dll,-32752' -ErrorAction SilentlyContinue | Where-Object {$_.Enabled -eq 'True'} | Measure-Object).Count; (Get-NetFirewallRule -Group '@FirewallAPI.dll,-28502' -ErrorAction SilentlyContinue | Where-Object {$_.Enabled -eq 'True'} | Measure-Object).Count\"")
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				StandardOutputEncoding = Encoding.UTF8,
				StandardErrorEncoding = Encoding.UTF8
			});
			if (process == null)
			{
				return Tuple.Create<bool?, bool?>(null, null);
			}
			string[] array = ProcUtil.Read(process, 30000, out var _).Split(new char[2] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
			if (array.Length < 2)
			{
				return Tuple.Create<bool?, bool?>(null, null);
			}
			bool? item = (int.TryParse(array[0].Trim(), out var result) ? new bool?(result > 0) : ((bool?)null));
			bool? item2 = (int.TryParse(array[1].Trim(), out var result2) ? new bool?(result2 > 0) : ((bool?)null));
			return Tuple.Create(item, item2);
		}
		catch
		{
			return Tuple.Create<bool?, bool?>(null, null);
		}
	}

	public static async Task<List<string>> FixDiscoveryServicesAsync()
	{
		return await Task.Run(() =>
		{
			List<string> list = new List<string>();
			string[] discoveryServiceNames = PrinterDiscovery.DiscoveryServiceNames;
			foreach (string text in discoveryServiceNames)
			{
				try
				{
					string value = PrinterDiscovery.DiscoveryServiceDisplayName(text);
					string text2 = PrinterFixAllPlan.DiscoveryTargetMode(text, GetServiceState(text).Item2);
					bool flag = text2 == null;
					bool flag2 = false;
					if (text2 != null)
					{
						try
						{
							using ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT * FROM Win32_Service WHERE Name='" + Wql(text) + "'");
							using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
							foreach (ManagementObject item in managementObjectCollection)
							{
								try
								{
									ManagementBaseObject managementBaseObject = InvokeChangeStartMode(item, text2);
									flag = ((managementBaseObject != null && managementBaseObject["ReturnValue"] != null) ? Convert.ToUInt32(managementBaseObject["ReturnValue"]) : 999) == 0;
								}
								finally
								{
									item.Dispose();
								}
							}
						}
						catch
						{
						}
					}
					try
					{
						flag2 = StartServiceWait(text, 20).Item1;
					}
					catch
					{
					}
					string value2 = ((text2 == null) ? L("giữ kiểu khởi động", "startup type kept") : (flag ? text2 : L("không đặt được " + text2, "could not set " + text2)));
					string value3 = (flag2 ? L("đang chạy", "running") : L("chưa chạy được", "not running"));
					list.Add(((flag & flag2) ? "✓ " : "✗ ") + $"{value} ({text}): {value2} · {value3}");
				}
				catch (Exception ex)
				{
					list.Add("✗ " + text + ": " + ex.Message);
				}
			}
			return list;
		});
	}

	public static async Task<Tuple<bool, string, List<PrinterQueueInfo>>> RediscoverPrintersAsync()
	{
		Tuple<bool, string> spool = await RestartSpoolerAsync();
		List<string> svcResults = await FixDiscoveryServicesAsync();
		List<PrinterQueueInfo> list = await GetQueuesAsync();
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append(spool.Item1 ? ("✓ " + spool.Item2) : ("✗ " + spool.Item2));
		foreach (string item in svcResults)
		{
			stringBuilder.Append("\n").Append(item);
		}
		string value = ((list.Count == 0) ? L("(không có)", "(none)") : string.Join(", ", list.Select((PrinterQueueInfo q) => q.Name)));
		stringBuilder.Append("\n").Append(L($"→ Liệt kê lại: thấy {list.Count} máy in: {value}", $"→ Re-listed: found {list.Count} printers: {value}"));
		return Tuple.Create(spool.Item1, stringBuilder.ToString(), list);
	}

	public static async Task<Tuple<bool, string>> SwitchToTcpIpPortAsync(string queueName, string newAddress)
	{
		return await Task.Run(async () =>
		{
			try
			{
				if (string.IsNullOrWhiteSpace(queueName))
				{
					return Tuple.Create(item1: false, L("Chưa chọn máy in.", "No printer selected."));
				}
				if (string.IsNullOrWhiteSpace(newAddress))
				{
					return Tuple.Create(item1: false, L("Chưa nhập IP hiện tại của máy in (xem trên màn hình máy in / router).", "Enter the printer's current IP (see the printer display / router)."));
				}
				newAddress = newAddress.Trim();
				if (await IsPrinterReachableAsync(newAddress, 9100) != true)
				{
					return Tuple.Create(item1: false, L("IP " + newAddress + " hiện không tới được (ping/TCP thất bại) — kiểm tra lại IP trên màn hình máy in / router, hoặc máy in chưa bật/cùng mạng. Chưa đổi cổng.", "IP " + newAddress + " is not reachable (ping/TCP failed) — check the IP on the printer display / router, or the printer is off / on another network. Port not changed."));
				}
				using (ManagementClass managementClass = new ManagementClass("Win32_TCPIPPrinterPort"))
				{
					bool flag = false;
					using (ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT Name FROM Win32_TCPIPPrinterPort WHERE Name='" + Wql(newAddress) + "'"))
					{
						using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
						using ManagementObjectCollection.ManagementObjectEnumerator managementObjectEnumerator = managementObjectCollection.GetEnumerator();
						if (managementObjectEnumerator.MoveNext())
						{
							ManagementObject managementObject = (ManagementObject)managementObjectEnumerator.Current;
							flag = true;
							managementObject.Dispose();
						}
					}
					if (!flag)
					{
						using ManagementObject managementObject2 = managementClass.CreateInstance();
						managementObject2["Name"] = newAddress;
						managementObject2["HostAddress"] = newAddress;
						managementObject2["PortNumber"] = 9100;
						managementObject2["Protocol"] = 1;
						managementObject2["SNMPEnabled"] = true;
						managementObject2.Put();
					}
				}
				using (ManagementObjectSearcher managementObjectSearcher2 = Wmi.Searcher("SELECT * FROM Win32_Printer WHERE Name='" + Wql(queueName) + "'"))
				{
					using ManagementObjectCollection managementObjectCollection2 = managementObjectSearcher2.Get();
					using ManagementObjectCollection.ManagementObjectEnumerator managementObjectEnumerator = managementObjectCollection2.GetEnumerator();
					if (managementObjectEnumerator.MoveNext())
					{
						ManagementObject managementObject3 = (ManagementObject)managementObjectEnumerator.Current;
						try
						{
							string value = (managementObject3["PortName"] as string) ?? "";
							managementObject3["PortName"] = newAddress;
							managementObject3.Put();
							return Tuple.Create(item1: true, L($"Đã chuyển “{queueName}” từ cổng {value} sang cổng TCP/IP {newAddress} (cổng cũ vẫn giữ, không xóa máy in).\n⚠ Hãy đặt IP tĩnh / đặt trước IP (DHCP reservation) cho máy in trên router, không thì IP đổi lại sẽ mất tiếp.", $"Moved “{queueName}” from port {value} to TCP/IP port {newAddress} (old port kept, printer not removed).\n⚠ Give the printer a static IP / DHCP reservation on the router, or it will be lost again when the IP changes."));
						}
						finally
						{
							managementObject3.Dispose();
						}
					}
				}
				return Tuple.Create(item1: false, L("Không tìm thấy máy in “" + queueName + "”.", "Printer “" + queueName + "” not found."));
			}
			catch (Exception ex)
			{
				return Tuple.Create(item1: false, L("Lỗi chuyển cổng: ", "Could not switch the port: ") + ex.Message);
			}
		});
	}

	public static bool GetAutoRediscoverEnabled()
	{
		try
		{
			using Process process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), "/Query /TN \"CA05 Rediscover Printers\"")
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			});
			if (process == null)
			{
				return false;
			}
			ProcUtil.Read(process, 10000, out var _);
			return process.ExitCode == 0;
		}
		catch
		{
			return false;
		}
	}

	public static Tuple<bool, string> SetAutoRediscoverEnabled(bool enable)
	{
		try
		{
			string arguments;
			if (enable)
			{
				string text = "";
				try
				{
					text = Process.GetCurrentProcess().MainModule?.FileName ?? "";
				}
				catch
				{
				}
				if (string.IsNullOrWhiteSpace(text) || !File.Exists(text))
				{
					return Tuple.Create(item1: false, L("Không xác định được đường dẫn CA05.exe để tạo tác vụ.", "Could not determine the CA05.exe path to create the task."));
				}
				if (!UpdateService.IsTrustedContainer(Path.GetDirectoryName(text)))
				{
					return Tuple.Create(item1: false, L("CA05 đang chạy từ thư mục mà tài khoản thường sửa được — cài CA05 vào Program Files rồi bật lại tuỳ chọn này.", "CA05 is running from a folder that standard accounts can modify — install CA05 to Program Files, then turn this option on again."));
				}
				string text2 = "\\\"" + text + "\\\" --fix-printers";
				arguments = "/Create /TN \"CA05 Rediscover Printers\" /TR \"" + text2 + "\" /SC ONLOGON /RL HIGHEST /F";
			}
			else
			{
				arguments = "/Delete /TN \"CA05 Rediscover Printers\" /F";
			}
			using Process process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), arguments)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			});
			if (process == null)
			{
				return Tuple.Create(item1: false, L("Không chạy được schtasks.", "Could not run schtasks."));
			}
			string text3 = ProcUtil.Read(process, 15000, out var stderr);
			if (process.ExitCode != 0)
			{
				return Tuple.Create(item1: false, L($"schtasks thất bại (mã {process.ExitCode}): ", $"schtasks failed (code {process.ExitCode}): ") + (text3 + stderr).Trim());
			}
			return Tuple.Create(item1: true, enable ? L("Đã BẬT “Tự tìm lại máy in khi khởi động” (tác vụ chạy khi đăng nhập). Bỏ tick để tắt bất cứ lúc nào.", "Turned ON “Rediscover printers at startup” (task runs at sign-in). Untick to turn it off any time.") : L("Đã TẮT “Tự tìm lại máy in khi khởi động”.", "Turned OFF “Rediscover printers at startup”."));
		}
		catch (Exception ex)
		{
			return Tuple.Create(item1: false, L("Lỗi tác vụ: ", "Task error: ") + ex.Message);
		}
	}

	public static bool OpenWindowsTroubleshooter()
	{
		try
		{
			Process.Start(new ProcessStartInfo("ms-settings:troubleshoot")
			{
				UseShellExecute = true
			});
			return true;
		}
		catch
		{
			return false;
		}
	}

	public static async Task<string> RunDeepRepairAsync()
	{
		return (await SystemRepairService.RunWindowsRepairAsync()).Item2 + Environment.NewLine + L("Bấm “Kiểm tra lại” để chẩn đoán lại máy in.", "Click “Check again” to re-diagnose the printer.");
	}

	public static async Task<Tuple<bool, string>> EnableFirewallSharingAsync()
	{
		StringBuilder sb = new StringBuilder();
		Tuple<bool, string> fw = await Task.Run(() =>
		{
			RunServiceAutomatic("MpsSvc");
			return StartServiceWait("MpsSvc");
		});
		sb.Append(fw.Item1 ? L("✓ Windows Firewall đang chạy", "✓ Windows Firewall is running") : ("✗ Windows Firewall: " + fw.Item2));
		Tuple<int, string, string> tuple = await RunPsAsync("$r = @(Get-NetFirewallRule -Group '@FirewallAPI.dll,-28502','@FirewallAPI.dll,-32752' | Where-Object { $_.Profile.ToString() -match 'Private|Domain|Any' }); $on = 0; if ($r.Count -gt 0) { $r | Enable-NetFirewallRule; $on = @(Get-NetFirewallRule -Name ($r | ForEach-Object { $_.Name }) -ErrorAction SilentlyContinue | Where-Object { $_.Enabled -eq 'True' }).Count }; 'CA05FW:' + $on + '/' + $r.Count", 60000);
		Match match = Regex.Match(tuple.Item2 ?? "", "CA05FW:(\\d+)/(\\d+)");
		int num = (match.Success ? int.Parse(match.Groups[1].Value) : (-1));
		int num2 = (match.Success ? int.Parse(match.Groups[2].Value) : (-1));
		bool flag = tuple.Item1 == 0 && num2 > 0 && num == num2;
		StringBuilder stringBuilder = sb.Append("\n");
		string? value;
		if (flag)
		{
			value = L($"✓ Đã mở {num} luật tường lửa (hồ sơ Riêng tư / Miền): Chia sẻ tệp & máy in + Tìm thiết bị mạng", $"✓ Enabled {num} firewall rules (Private / Domain profiles): File and Printer Sharing + Network Discovery");
		}
		else if (num2 != 0)
		{
			value = (match.Success ? L($"✗ Mới bật được {num}/{num2} luật tường lửa chia sẻ (hồ sơ Riêng tư / Miền)", $"✗ Only {num}/{num2} sharing firewall rules enabled (Private / Domain profiles)") : (L("✗ Không mở được luật tường lửa: ", "✗ Could not enable the firewall rules: ") + Tail((tuple.Item3.Length > 0) ? tuple.Item3 : tuple.Item2, 200)));
		}
		else
		{
			value = L("✗ Không thấy luật tường lửa Chia sẻ tệp & máy in / Tìm thiết bị mạng cho hồ sơ Riêng tư / Miền", "✗ No File and Printer Sharing / Network Discovery firewall rules found for the Private / Domain profiles");
		}
		stringBuilder.Append(value);
		return Tuple.Create(fw.Item1 & flag, sb.ToString());
	}

	public static async Task<Tuple<bool, string>> EnableNetworkSharingServicesAsync()
	{
		StringBuilder sb = new StringBuilder();
		bool all = true;
		string[] array = new string[2] { "LanmanWorkstation", "LanmanServer" };
		foreach (string svc in array)
		{
			Tuple<bool, string> tuple = await Task.Run(() =>
			{
				RunServiceAutomatic(svc);
				return StartServiceWait(svc);
			});
			all &= tuple.Item1;
			sb.Append((sb.Length > 0) ? "\n" : "").Append(tuple.Item1 ? L("✓ " + svc + " đang chạy", "✓ " + svc + " is running") : ("✗ " + svc + ": " + tuple.Item2));
		}
		foreach (string item in await FixDiscoveryServicesAsync())
		{
			sb.Append("\n").Append(item);
		}
		return Tuple.Create(all, sb.ToString());
	}

	public static Tuple<bool, string> CopyMscmsToDriverFolders()
	{
		try
		{
			string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.System);
			string text = Path.Combine(folderPath, "mscms.dll");
			if (!File.Exists(text))
			{
				return Tuple.Create(item1: false, L("Không thấy ", "Not found: ") + text);
			}
			StringBuilder stringBuilder = new StringBuilder();
			string[] array = new string[2] { "x64", "W32X86" };
			foreach (string text2 in array)
			{
				InlineArray5<string> buffer = default;
				buffer[0] = folderPath;
				buffer[1] = "spool";
				buffer[2] = "drivers";
				buffer[3] = text2;
				buffer[4] = "3";
				string text3 = Path.Combine(buffer);
				if (Directory.Exists(text3))
				{
					string text4 = Path.Combine(text3, "mscms.dll");
					if (File.Exists(text4))
					{
						stringBuilder.Append((stringBuilder.Length > 0) ? "\n" : "").Append(L("• " + text2 + ": đã có mscms.dll", "• " + text2 + ": mscms.dll already present"));
						continue;
					}
					File.Copy(text, text4, overwrite: false);
					stringBuilder.Append((stringBuilder.Length > 0) ? "\n" : "").Append(L("✓ " + text2 + ": đã bổ sung mscms.dll", "✓ " + text2 + ": added mscms.dll"));
				}
			}
			return Tuple.Create(item1: true, (stringBuilder.Length > 0) ? stringBuilder.ToString() : L("Không có thư mục driver in để bổ sung.", "No printer driver folder to update."));
		}
		catch (Exception ex)
		{
			return Tuple.Create(item1: false, L("Không chép được mscms.dll: ", "Could not copy mscms.dll: ") + ex.Message);
		}
	}

	public static async Task<Tuple<bool, string>> EnablePrintFeaturesAsync()
	{
		StringBuilder sb = new StringBuilder();
		bool all = true;
		string[] array = new string[2] { "Printing-Foundation-InternetPrinting-Client", "Printing-Foundation-LPRPortMonitor" };
		foreach (string f in array)
		{
			Tuple<int, string, string> tuple = await RunCmdAsync("dism /Online /Enable-Feature /FeatureName:" + f + " /NoRestart /Quiet", 300000);
			bool flag = tuple.Item1 == 0 || tuple.Item1 == 3010;
			all &= flag;
			StringBuilder stringBuilder = sb.Append((sb.Length > 0) ? "\n" : "");
			string value;
			if (flag)
			{
				value = ((tuple.Item1 == 3010) ? L("✓ Đã bật " + f + " (cần khởi động lại)", "✓ Enabled " + f + " (restart needed)") : L("✓ Đã bật " + f, "✓ Enabled " + f));
			}
			else
			{
				value = L($"✗ {f}: mã {tuple.Item1}", $"✗ {f}: code {tuple.Item1}");
			}
			stringBuilder.Append(value);
		}
		return Tuple.Create(all, sb.ToString());
	}

	public static async Task<Tuple<bool, string>> BringAllPrintersOnlineAsync()
	{
		List<PrinterQueueInfo> source = await GetQueuesAsync();
		StringBuilder sb = new StringBuilder();
		int n = 0;
		foreach (PrinterQueueInfo q in source.Where((PrinterQueueInfo x) => x.WorkOffline))
		{
			Tuple<bool, string> tuple = await Task.Run(() => TrySetWorkOnline(q.Name));
			if (tuple.Item1)
			{
				n++;
			}
			sb.Append((sb.Length > 0) ? "\n" : "").Append((tuple.Item1 ? "✓ " : "✗ ") + q.Name + ": " + tuple.Item2);
			if (!string.IsNullOrEmpty(q.PortName) && q.IsNetwork)
			{
				Tuple<bool, string> tuple2 = await SetSnmpOffAsync(q.PortName);
				sb.Append("\n  " + (tuple2.Item1 ? "✓ " : "• ") + tuple2.Item2);
			}
		}
		return Tuple.Create(item1: true, (n == 0 && sb.Length == 0) ? L("Không có máy in nào đang để chế độ Offline.", "No printer is set to Offline mode.") : sb.ToString());
	}

	public static string SafeShareName(string printerName)
	{
		string text = (printerName ?? "").Normalize(NormalizationForm.FormD);
		StringBuilder stringBuilder = new StringBuilder();
		string text2 = text;
		foreach (char c in text2)
		{
			if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
			{
				continue;
			}
			char c2 = c switch
			{
				'Đ' => 'D', 
				'đ' => 'd', 
				_ => c, 
			};
			if (!char.IsLetterOrDigit(c2))
			{
				switch (c2)
				{
				case '-':
				case '_':
					break;
				case ' ':
					if (stringBuilder.Length > 0 && stringBuilder[stringBuilder.Length - 1] != '_')
					{
						stringBuilder.Append('_');
					}
					continue;
				default:
					continue;
				}
			}
			stringBuilder.Append(c2);
		}
		string text3 = stringBuilder.ToString().Trim('_');
		if (text3.Length > 80)
		{
			text3 = text3.Substring(0, 80);
		}
		if (text3.Length != 0)
		{
			return text3;
		}
		return "Printer";
	}

	public static async Task<Tuple<bool, string>> SharePrinterAsync(string printerName)
	{
		if (string.IsNullOrWhiteSpace(printerName))
		{
			return Tuple.Create(item1: false, L("Chưa chọn máy in.", "No printer selected."));
		}
		string share = SafeShareName(printerName);
		Tuple<int, string, string> tuple = await RunPsAsync("Set-Printer -Name " + Q(printerName) + " -Shared $true -ShareName " + Q(share) + " -ErrorAction Stop; 'ok'", 60000);
		if (tuple.Item1 != 0)
		{
			return Tuple.Create(item1: false, L("Không chia sẻ được “" + printerName + "”: ", "Could not share “" + printerName + "”: ") + Tail((tuple.Item3.Length > 0) ? tuple.Item3 : tuple.Item2, 300));
		}
		Tuple<bool, string> tuple2 = await EnableFirewallSharingAsync();
		string text = "\\\\" + Environment.MachineName + "\\" + share;
		return Tuple.Create(item1: true, L("✓ Đã chia sẻ “" + printerName + "” với tên " + text, "✓ Shared “" + printerName + "” as " + text) + "\n" + tuple2.Item2 + "\n" + L("Máy khác trong mạng LAN kết nối bằng: " + text, "Other PCs on the LAN connect with: " + text));
	}

	public static async Task<Tuple<bool, string>> ConnectSharedPrinterAsync(string unc)
	{
		string u = (unc ?? "").Trim().Replace('/', '\\');
		if (!Regex.IsMatch(u, "^\\\\\\\\[^\\\\\\s]+\\\\[^\\\\]+$"))
		{
			return Tuple.Create(item1: false, L("Đường dẫn chưa đúng. Ví dụ: \\\\MAY-CHU\\Canon_LBP2900 hoặc \\\\192.168.1.10\\Canon_LBP2900", "Invalid path. Example: \\\\SERVER\\Canon_LBP2900 or \\\\192.168.1.10\\Canon_LBP2900"));
		}
		Tuple<int, string, string> tuple = await RunPsAsync("Add-Printer -ConnectionName " + Q(u) + " -ErrorAction Stop; 'ok'", 120000);
		if (tuple.Item1 == 0)
		{
			return Tuple.Create(item1: true, L("✓ Đã thêm máy in " + u + ". Mở Cài đặt máy in để đặt làm mặc định nếu cần.", "✓ Added printer " + u + ". Open printer Settings to make it the default if needed."));
		}
		string text = Tail((tuple.Item3.Length > 0) ? tuple.Item3 : tuple.Item2, 400);
		Match match = Regex.Match(text, "0x[0-9a-fA-F]{8}");
		return Tuple.Create(item1: false, L("✗ Không kết nối được " + u + ": ", "✗ Could not connect " + u + ": ") + text + "\n" + (match.Success ? L("→ Bấm nút mã lỗi " + match.Value + " ở mục “Sửa theo mã lỗi” để sửa.", "→ Click the " + match.Value + " error-code button under “Fix by error code”.") : L("→ Kiểm tra máy chủ đang bật, cùng mạng, và đã chia sẻ máy in.", "→ Check the server is on, on the same network, and sharing the printer.")));
	}

	public static async Task<Tuple<bool, string>> SaveServerCredentialAsync(string server, string user, string password)
	{
		string s = (server ?? "").Trim().TrimStart('\\');
		if (s.Length == 0 || string.IsNullOrWhiteSpace(user))
		{
			return Tuple.Create(item1: false, L("Nhập tên / IP máy chủ và tên đăng nhập.", "Enter the server name / IP and the user name."));
		}
		return await Task.Run(() =>
		{
			try
			{
				using Process process = Process.Start(new ProcessStartInfo(SysExe("cmdkey.exe"))
				{
					UseShellExecute = false,
					CreateNoWindow = true,
					RedirectStandardOutput = true,
					RedirectStandardError = true,
					ArgumentList = 
					{
						"/add:" + s,
						"/user:" + user.Trim(),
						"/pass:" + password
					}
				});
				string text = ProcUtil.Read(process, 20000, out var stderr);
				return (process.ExitCode == 0) ? Tuple.Create(item1: true, L($"✓ Đã lưu tài khoản cho \\\\{s} ({user.Trim()}). Thử kết nối lại máy in.", $"✓ Saved the account for \\\\{s} ({user.Trim()}). Try connecting the printer again.")) : Tuple.Create(item1: false, L("✗ Không lưu được tài khoản: ", "✗ Could not save the account: ") + Tail((stderr.Length > 0) ? stderr : text, 200));
			}
			catch (Exception ex)
			{
				return Tuple.Create(item1: false, L("✗ Không lưu được tài khoản: ", "✗ Could not save the account: ") + ex.Message);
			}
		});
	}

	public static async Task<Tuple<bool, string>> DeleteServerCredentialAsync(string server)
	{
		string s = (server ?? "").Trim().TrimStart('\\');
		if (s.Length == 0)
		{
			return Tuple.Create(item1: false, L("Nhập tên / IP máy chủ cần xóa tài khoản.", "Enter the server name / IP whose account to delete."));
		}
		return await Task.Run(() =>
		{
			try
			{
				using Process process = Process.Start(new ProcessStartInfo(SysExe("cmdkey.exe"))
				{
					UseShellExecute = false,
					CreateNoWindow = true,
					RedirectStandardOutput = true,
					RedirectStandardError = true,
					ArgumentList = { "/delete:" + s }
				});
				ProcUtil.Read(process, 20000, out var _);
				return (process.ExitCode == 0) ? Tuple.Create(item1: true, L("✓ Đã xóa tài khoản đã lưu của \\\\" + s + ".", "✓ Deleted the saved account for \\\\" + s + ".")) : Tuple.Create(item1: false, L("Không có tài khoản đã lưu cho \\\\" + s + ".", "No saved account for \\\\" + s + "."));
			}
			catch (Exception ex)
			{
				return Tuple.Create(item1: false, "✗ " + ex.Message);
			}
		});
	}

	internal static string Wql(string s)
	{
		return (s ?? "").Replace("\\", "\\\\").Replace("'", "\\'");
	}

	private static Task<Tuple<int, string, string>> RunPsAsync(string script, int timeoutMs)
	{
		string text = Convert.ToBase64String(Encoding.Unicode.GetBytes("$ErrorActionPreference='Stop'; " + script));
		return RunCmdAsync("powershell -NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + text, timeoutMs);
	}

	private static void RunServiceAutomatic(string name)
	{
		try
		{
			using ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT * FROM Win32_Service WHERE Name='" + Wql(name) + "'");
			using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
			foreach (ManagementObject item in managementObjectCollection)
			{
				try
				{
					InvokeChangeStartModeAutomatic(item);
				}
				finally
				{
					item.Dispose();
				}
			}
		}
		catch
		{
		}
	}

	private static string SysExe(string rel)
	{
		return Path.Combine(Environment.SystemDirectory, rel);
	}

	private static async Task<Tuple<int, string, string>> RunCmdAsync(string command, int timeoutMs)
	{
		return await Task.Run(() =>
		{
			try
			{
				using Process process = Process.Start(new ProcessStartInfo(SysExe("cmd.exe"), "/c chcp 65001 >nul & " + command)
				{
					UseShellExecute = false,
					CreateNoWindow = true,
					WorkingDirectory = Environment.SystemDirectory,
					RedirectStandardOutput = true,
					RedirectStandardError = true,
					StandardOutputEncoding = Encoding.UTF8,
					StandardErrorEncoding = Encoding.UTF8
				});
				if (process == null)
				{
					return Tuple.Create(-1, "", L("Không chạy được cmd.exe", "Could not run cmd.exe"));
				}
				string text = ProcUtil.Read(process, timeoutMs, out var stderr);
				return Tuple.Create(process.ExitCode, text ?? "", stderr ?? "");
			}
			catch (Exception ex)
			{
				return Tuple.Create(-3, "", ex.Message);
			}
		});
	}

	private static string Tail(string s, int max)
	{
		s = (s ?? "").Trim();
		if (s.Length > max)
		{
			return "…" + s.Substring(s.Length - max);
		}
		return s;
	}

	public static string OtherInteractiveUserSid()
	{
		lock (_userSidLock)
		{
			if (_userSidRead)
			{
				return _userSid;
			}
			_userSidRead = true;
			try
			{
				string currentSid = WindowsIdentity.GetCurrent().User?.Value;
				int sessionId = Process.GetCurrentProcess().SessionId;
				string text = null;
				using (ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("SELECT Handle, SessionId FROM Win32_Process WHERE Name='explorer.exe'"))
				{
					using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
					foreach (ManagementObject item in managementObjectCollection)
					{
						using (item)
						{
							if (text == null && Convert.ToInt32(item["SessionId"] ?? ((object)(-1))) == sessionId)
							{
								text = item.InvokeMethod("GetOwnerSid", null, null)?["Sid"] as string;
							}
						}
					}
				}
				string text2 = PrinterFixAllPlan.PickUserHiveSid(currentSid, text);
				if (text2 != null)
				{
					using RegistryKey registryKey = Registry.Users.OpenSubKey(text2);
					if (registryKey == null)
					{
						text2 = null;
					}
				}
				_userSid = text2;
			}
			catch (Exception ex)
			{
				Diag.Silent("Printer.UserSid", ex);
			}
			return _userSid;
		}
	}

	private static RegistryKey OpenUserSubKey(string path, bool create)
	{
		string text = OtherInteractiveUserSid();
		if (text == null)
		{
			if (!create)
			{
				return Registry.CurrentUser.OpenSubKey(path);
			}
			return Registry.CurrentUser.CreateSubKey(path);
		}
		if (!create)
		{
			return Registry.Users.OpenSubKey(text + "\\" + path);
		}
		return Registry.Users.CreateSubKey(text + "\\" + path);
	}

	public static string UserHiveNote()
	{
		string text = OtherInteractiveUserSid();
		if (text != null)
		{
			return L("CA05 đang chạy bằng tài khoản admin khác với người đang đăng nhập — cài đặt máy in mặc định được ghi vào hồ sơ người đang đăng nhập (" + text + "); kết nối máy in chia sẻ “ma” không được dọn (Windows liệt kê theo tài khoản admin).", "CA05 is running under a different admin account than the signed-in user — the default printer setting is written to the signed-in user's profile (" + text + "); ghost shared-printer connections are not cleaned (Windows lists them for the admin account).");
		}
		return null;
	}

	public static int? GetLegacyDefaultPrinterMode()
	{
		try
		{
			using RegistryKey registryKey = OpenUserSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Windows", create: false);
			return (registryKey?.GetValue("LegacyDefaultPrinterMode") is int value) ? new int?(value) : ((int?)null);
		}
		catch
		{
			return null;
		}
	}

	public static bool RestoreLegacyDefaultPrinterMode(string old)
	{
		try
		{
			using (RegistryKey registryKey = OpenUserSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Windows", create: true))
			{
				if (int.TryParse(old, out var result))
				{
					registryKey.SetValue("LegacyDefaultPrinterMode", result, RegistryValueKind.DWord);
				}
				else
				{
					registryKey.DeleteValue("LegacyDefaultPrinterMode", throwOnMissingValue: false);
				}
			}
			return true;
		}
		catch
		{
			return false;
		}
	}

	public static bool UsesPrinterSharing()
	{
		try
		{
			using (RegistryKey registryKey = OpenUserSubKey("Printers\\Connections", create: false))
			{
				if (registryKey != null && registryKey.SubKeyCount > 0)
				{
					return true;
				}
			}
			using RegistryKey registryKey2 = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Print\\Printers");
			string[] array = registryKey2?.GetSubKeyNames() ?? new string[0];
			foreach (string name in array)
			{
				using RegistryKey registryKey3 = registryKey2.OpenSubKey(name);
				if (registryKey3?.GetValue("Attributes") is int num && (num & 8) != 0)
				{
					return true;
				}
			}
		}
		catch
		{
		}
		return false;
	}

	public static bool MscmsMissing()
	{
		try
		{
			InlineArray5<string> buffer = default;
			buffer[0] = Environment.GetFolderPath(Environment.SpecialFolder.System);
			buffer[1] = "spool";
			buffer[2] = "drivers";
			buffer[3] = "x64";
			buffer[4] = "3";
			string text = Path.Combine(buffer);
			return Directory.Exists(text) && !File.Exists(Path.Combine(text, "mscms.dll"));
		}
		catch
		{
			return false;
		}
	}

	public static int LanServicesDown()
	{
		return new string[3] { "LanmanWorkstation", "LanmanServer", "MpsSvc" }.Count((string n) =>
		{
			Tuple<bool, string> serviceState = GetServiceState(n);
			return !serviceState.Item1 || string.Equals(serviceState.Item2, "Disabled", StringComparison.OrdinalIgnoreCase);
		});
	}

	public static bool FirewallSharingOff()
	{
		return GetFirewallGroupState().Item2 == false;
	}

	public static bool GuestSmbNeeded()
	{
		if (Environment.OSVersion.Version.Build < 26100)
		{
			return false;
		}
		try
		{
			(string, string, int)[] guestShareItems = GuestShareItems;
			for (int i = 0; i < guestShareItems.Length; i++)
			{
				var (name, name2, num) = guestShareItems[i];
				using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey(name);
				if (!(registryKey?.GetValue(name2) is int num2) || num2 != num)
				{
					return true;
				}
			}
			return false;
		}
		catch
		{
			return false;
		}
	}

	public static int CsrServerCount()
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Print\\Providers\\Client Side Rendering Print Provider\\Servers");
			return registryKey?.SubKeyCount ?? 0;
		}
		catch
		{
			return 0;
		}
	}

	public static async Task<Tuple<bool, string, string>> ClearCsrCacheAsync()
	{
		int n = CsrServerCount();
		if (n == 0)
		{
			return Tuple.Create<bool, string, string>(item1: true, L("Không có cache máy in chia sẻ.", "No shared-printer cache."), null);
		}
		Directory.CreateDirectory(BackupDir);
		string file = Path.Combine(BackupDir, "PrinterCsr_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".reg");
		Tuple<int, string, string> tuple = await RunCmdAsync("reg export \"HKLM\\SYSTEM\\CurrentControlSet\\Control\\Print\\Providers\\Client Side Rendering Print Provider\\Servers\" \"" + file + "\" /y", 30000);
		if (tuple.Item1 != 0)
		{
			return Tuple.Create<bool, string, string>(item1: false, L("Không sao lưu được nên không xóa cache. ", "Backup failed, so the cache was not cleared. ") + Tail(tuple.Item3, 200), null);
		}
		await Task.Run(() => StopServiceWait("Spooler"));
		try
		{
			using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Print\\Providers\\Client Side Rendering Print Provider\\Servers", writable: true))
			{
				string[] array = registryKey?.GetSubKeyNames() ?? new string[0];
				foreach (string subkey in array)
				{
					registryKey.DeleteSubKeyTree(subkey, throwOnMissingSubKey: false);
				}
			}
			return Tuple.Create(item1: true, L($"Đã xóa cache {n} máy chủ in chia sẻ (đã sao lưu).", $"Cleared the cache of {n} shared print servers (backed up)."), file);
		}
		catch (Exception ex)
		{
			return Tuple.Create(item1: false, L("Không xóa được cache: ", "Could not clear the cache: ") + ex.Message, file);
		}
	}

	public static int? GetDriverIsolationPolicy()
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Policies\\Microsoft\\Windows NT\\Printers");
			return (registryKey?.GetValue("PrintDriverIsolationExecutionPolicy") is int value) ? new int?(value) : ((int?)null);
		}
		catch
		{
			return null;
		}
	}

	public static Tuple<bool, string, string> ClearDriverIsolationPolicy()
	{
		int? driverIsolationPolicy = GetDriverIsolationPolicy();
		if (!driverIsolationPolicy.HasValue)
		{
			return Tuple.Create<bool, string, string>(item1: true, L("Chính sách cô lập driver đã ở mặc định.", "Driver isolation policy is already at the default."), null);
		}
		try
		{
			using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Policies\\Microsoft\\Windows NT\\Printers", writable: true))
			{
				registryKey?.DeleteValue("PrintDriverIsolationExecutionPolicy", throwOnMissingValue: false);
			}
			return Tuple.Create(item1: true, L($"Đã bỏ {"PrintDriverIsolationExecutionPolicy"} = {driverIsolationPolicy} — driver in lại chạy cô lập theo mặc định.", $"Removed {"PrintDriverIsolationExecutionPolicy"} = {driverIsolationPolicy} — printer drivers run isolated again by default."), driverIsolationPolicy.ToString());
		}
		catch (Exception ex)
		{
			return Tuple.Create<bool, string, string>(item1: false, L("Không đổi được chính sách cô lập driver: ", "Could not change the driver isolation policy: ") + ex.Message, null);
		}
	}

	public static bool RestoreDriverIsolationPolicy(string old)
	{
		if (!int.TryParse(old, out var result))
		{
			return false;
		}
		try
		{
			using (RegistryKey registryKey = Registry.LocalMachine.CreateSubKey("SOFTWARE\\Policies\\Microsoft\\Windows NT\\Printers"))
			{
				registryKey.SetValue("PrintDriverIsolationExecutionPolicy", result, RegistryValueKind.DWord);
			}
			return true;
		}
		catch
		{
			return false;
		}
	}

	public static List<string> GetGhostTcpPorts()
	{
		try
		{
			List<string> list = new List<string>();
			using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Print\\Printers"))
			{
				string[] array = registryKey?.GetSubKeyNames() ?? new string[0];
				foreach (string name in array)
				{
					using RegistryKey registryKey2 = registryKey.OpenSubKey(name);
					list.Add(Convert.ToString(registryKey2?.GetValue("Port")) ?? "");
				}
			}
			using RegistryKey registryKey3 = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Print\\Monitors\\Standard TCP/IP Port\\Ports");
			return PrinterFixAllPlan.GhostPorts(registryKey3?.GetSubKeyNames() ?? new string[0], list);
		}
		catch
		{
			return new List<string>();
		}
	}

	public static async Task<Tuple<bool, string, string>> RemoveGhostTcpPortsAsync()
	{
		List<string> ghosts = GetGhostTcpPorts();
		if (ghosts.Count == 0)
		{
			return Tuple.Create<bool, string, string>(item1: true, L("Không có cổng thừa.", "No leftover ports."), null);
		}
		Directory.CreateDirectory(BackupDir);
		string file = Path.Combine(BackupDir, "PrinterPorts_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".reg");
		Tuple<int, string, string> tuple = await RunCmdAsync("reg export \"HKLM\\SYSTEM\\CurrentControlSet\\Control\\Print\\Monitors\\Standard TCP/IP Port\\Ports\" \"" + file + "\" /y", 30000);
		if (tuple.Item1 != 0)
		{
			return Tuple.Create<bool, string, string>(item1: false, L("Không sao lưu được nên không xóa cổng nào. ", "Backup failed, so no port was deleted. ") + Tail(tuple.Item3, 200), null);
		}
		StringBuilder sb = new StringBuilder();
		bool ok = true;
		foreach (string g in ghosts)
		{
			Tuple<int, string, string> tuple2 = await RunPsAsync("Remove-PrinterPort -Name " + PsQ(g), 60000);
			ok &= tuple2.Item1 == 0;
			sb.AppendLine((tuple2.Item1 == 0) ? L("Đã xóa cổng " + g, "Deleted port " + g) : (L("Không xóa được cổng " + g + ": ", "Could not delete port " + g + ": ") + Tail(tuple2.Item3, 160)));
		}
		return Tuple.Create(ok, sb.ToString().TrimEnd(), file);
	}

	public static async Task<bool> SetServiceStartModeAsync(string name, string wmiStartMode)
	{
		string text = PrinterFixAllPlan.ScStartArg(wmiStartMode);
		if (text == null || string.IsNullOrWhiteSpace(name) || name.IndexOfAny(new char[4] { ' ', '"', '&', '|' }) >= 0)
		{
			return false;
		}
		return (await RunCmdAsync("sc config " + name + " start= " + text, 30000)).Item1 == 0;
	}

	public static async Task<bool> ImportBackupRegAsync(string file)
	{
		try
		{
			string fullPath = Path.GetFullPath(file ?? "");
			if (!AdminBackupStore.IsTrustedFile("Printers", fullPath))
			{
				return false;
			}
			return (await RunCmdAsync("reg import \"" + fullPath + "\"", 30000)).Item1 == 0;
		}
		catch
		{
			return false;
		}
	}

	private static int? RegInt(string subKey, string name)
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.OpenSubKey(subKey);
			object obj = registryKey2?.GetValue(name);
			if (obj == null)
			{
				return null;
			}
			if (obj is int value)
			{
				return value;
			}
			int result;
			return int.TryParse(Convert.ToString(obj, CultureInfo.InvariantCulture), out result) ? new int?(result) : ((int?)null);
		}
		catch
		{
			return null;
		}
	}

	public static string GetWuDriverBlockReason()
	{
		return PrinterNetScanLogic.WuDriverBlockReason(RegInt("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "ExcludeWUDriversInQualityUpdate"), RegInt("SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "ExcludeWUDriversInQualityUpdate"), RegInt("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\DriverSearching", "SearchOrderConfig"), RegInt("SOFTWARE\\Policies\\Microsoft\\Windows\\DriverSearching", "SearchOrderConfig"), RegInt("SOFTWARE\\Policies\\Microsoft\\Windows\\DriverSearching", "DontSearchWindowsUpdate"));
	}

	private static string PsQ(string s)
	{
		StringBuilder stringBuilder = new StringBuilder("'");
		string text = s ?? "";
		foreach (char c in text)
		{
			if (!char.IsControl(c))
			{
				if (c == '\'' || c == '‘' || c == '’' || c == '‚' || c == '‛')
				{
					stringBuilder.Append(c).Append(c);
				}
				else
				{
					stringBuilder.Append(c);
				}
			}
		}
		return stringBuilder.Append('\'').ToString();
	}

	public static async Task<List<PrinterNetScanLogic.ExistingQueue>> GetExistingQueuesForNetScanAsync()
	{
		return await Task.Run(() =>
		{
			Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			List<PrinterNetScanLogic.ExistingQueue> list = new List<PrinterNetScanLogic.ExistingQueue>();
			try
			{
				using ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT Name, HostAddress FROM Win32_TCPIPPrinterPort");
				using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
				foreach (ManagementObject item in managementObjectCollection)
				{
					using (item)
					{
						string text = (item["Name"] as string) ?? "";
						if (text.Length > 0)
						{
							dictionary[text] = (item["HostAddress"] as string) ?? "";
						}
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Log("PrinterNet", "Warn", "Không đọc được cổng TCP/IP: " + Diag.Reason(ex));
			}
			try
			{
				using ManagementObjectSearcher managementObjectSearcher2 = Wmi.Searcher("SELECT Name, PortName, DriverName FROM Win32_Printer");
				using ManagementObjectCollection managementObjectCollection2 = managementObjectSearcher2.Get();
				foreach (ManagementObject item2 in managementObjectCollection2)
				{
					using (item2)
					{
						string text2 = (item2["PortName"] as string) ?? "";
						list.Add(new PrinterNetScanLogic.ExistingQueue
						{
							Name = ((item2["Name"] as string) ?? ""),
							PortName = text2,
							PortHost = (dictionary.TryGetValue(text2, out var value) ? value : ""),
							DriverName = ((item2["DriverName"] as string) ?? ""),
							IsWsd = PrinterFixCore.IsWsdPort(text2)
						});
					}
				}
			}
			catch (Exception ex2)
			{
				Diag.Log("PrinterNet", "Warn", "Không đọc được danh sách máy in: " + Diag.Reason(ex2));
			}
			return list;
		});
	}

	public static async Task<List<string>> GetInstalledPrinterDriverNamesAsync()
	{
		return await Task.Run(() =>
		{
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			try
			{
				using ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT Name FROM Win32_PrinterDriver");
				using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
				foreach (ManagementObject item in managementObjectCollection)
				{
					using (item)
					{
						string text = ((item["Name"] as string) ?? "").Split(',')[0].Trim();
						if (text.Length > 0)
						{
							hashSet.Add(text);
						}
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Log("PrinterNet", "Warn", "Không đọc được driver máy in: " + Diag.Reason(ex));
			}
			return hashSet.ToList();
		});
	}

	public static async Task<NetInstallResult> InstallNetworkPrinterAsync(NetInstallRequest r)
	{
		NetInstallResult res = new NetInstallResult
		{
			QueueName = (r?.QueueName ?? "")
		};
		if (r == null || !PrinterNetScanLogic.IsValidIPv4(r.Ip))
		{
			res.Message = L("IP không hợp lệ.", "Invalid IP.");
			return res;
		}
		if (string.IsNullOrWhiteSpace(r.QueueName))
		{
			res.Message = L("Thiếu tên máy in.", "Printer name missing.");
			return res;
		}
		PrinterNetScanLogic.DriverPlan plan = r.Plan ?? PrinterNetScanLogic.PlanDriver(r.Manufacturer, r.Model, r.Raw9100, r.Ipp631, r.Lpd515, null);
		PrinterNetScanLogic.NetPrinterProtocol proto = PrinterNetScanLogic.ChooseProtocol(r.Raw9100, r.Ipp631, r.Lpd515);
		Diag.Log("PrinterNet", "Info", "Cài máy in " + r.Ip + " “" + r.QueueName + "” — " + PrinterNetScanLogic.ProtocolLabel(proto) + " · " + plan.Label);
		try
		{
			string driver = null;
			if (proto == PrinterNetScanLogic.NetPrinterProtocol.Raw || proto == PrinterNetScanLogic.NetPrinterProtocol.Lpr)
			{
				if (plan.InstalledMatches != null && plan.InstalledMatches.Count > 0)
				{
					driver = plan.InstalledMatches[0];
				}
				if (driver == null && plan.TryNames != null && plan.TryNames.Count > 0)
				{
					string text = (from l in ((await RunPsAsync("$names = @(" + string.Join(",", plan.TryNames.Select(PsQ)) + ")\nforeach ($n in $names) { try { Add-PrinterDriver -Name $n -ErrorAction Stop; Write-Output ('OK:' + $n); break } catch { } }\nWrite-Output 'END'", 240000)).Item2 ?? "").Split('\n')
						select l.Trim()).FirstOrDefault((string l) => l.StartsWith("OK:", StringComparison.Ordinal));
					if (text != null)
					{
						driver = text.Substring(3).Trim();
					}
					Diag.Log("PrinterNet", "Info", "Tìm driver kho Windows cho " + r.Ip + ": " + (driver ?? ("không có (" + string.Join(" | ", plan.TryNames) + ")")));
				}
				if (driver != null)
				{
					string port = PrinterNetScanLogic.TcpPortName(r.Ip);
					string text2 = ((proto == PrinterNetScanLogic.NetPrinterProtocol.Raw) ? ("Add-PrinterPort -Name $p -PrinterHostAddress " + PsQ(r.Ip) + " -PortNumber " + 9100) : ("Add-PrinterPort -Name $p -LprHostAddress " + PsQ(r.Ip) + " -LprQueueName " + PsQ("lp") + " -LprByteCounting"));
					Tuple<int, string, string> tuple = await RunPsAsync("$p = " + PsQ(port) + "\nif (-not (Get-PrinterPort -Name $p -ErrorAction SilentlyContinue)) { " + text2 + " }\nif (Get-Printer -Name " + PsQ(r.QueueName) + " -ErrorAction SilentlyContinue) { throw '" + L("Tên máy in đã tồn tại", "Printer name already exists") + "' }\nAdd-Printer -Name " + PsQ(r.QueueName) + " -DriverName " + PsQ(driver) + " -PortName $p\n'ok'", 120000);
					if (tuple.Item1 == 0)
					{
						res.Ok = true;
						res.DriverUsed = driver;
						string value = PrinterNetScanLogic.ProtocolLabel(proto);
						res.Message = L($"Đã cài qua cổng {port} ({value}), driver “{driver}”.", $"Installed on port {port} ({value}), driver “{driver}”.");
						Diag.Log("PrinterNet", "Info", "Cài xong " + r.QueueName + ": " + res.Message);
						return res;
					}
					res.Message = L("Add-Printer lỗi: ", "Add-Printer failed: ") + Tail((tuple.Item3.Length > 0) ? tuple.Item3 : tuple.Item2, 300);
					Diag.Log("PrinterNet", "Warn", "Cài " + r.QueueName + " lỗi: " + res.Message);
					if (!r.Ipp631)
					{
						return res;
					}
				}
			}
			if (r.Ipp631)
			{
				string port = PrinterNetScanLogic.IppUrl(r.Ip, r.IppPath);
				Tuple<int, string, string> tuple2 = await RunPsAsync("if (-not (Get-Command Add-Printer).Parameters.ContainsKey('IppURL')) { Write-Output 'NOIPP'; exit 0 }\nif (Get-Printer -Name " + PsQ(r.QueueName) + " -ErrorAction SilentlyContinue) { throw '" + L("Tên máy in đã tồn tại", "Printer name already exists") + "' }\nAdd-Printer -Name " + PsQ(r.QueueName) + " -IppURL " + PsQ(port) + "\n'ok'", 180000);
				if (tuple2.Item1 == 0 && (tuple2.Item2 ?? "").Contains("NOIPP"))
				{
					res.Message = ((res.Message.Length > 0) ? (res.Message + " · ") : "") + L("Windows này chưa hỗ trợ cài IPP tự động (cần Windows 10 21H2+ / Windows 11) — cần driver của hãng.", "This Windows cannot install IPP printers automatically (needs Windows 10 21H2+ / Windows 11) — a vendor driver is needed.");
					res.NeedVendorDriver = true;
					return res;
				}
				if (tuple2.Item1 == 0)
				{
					res.Ok = true;
					res.DriverUsed = "Microsoft IPP Class Driver";
					res.Message = L($"Đã cài qua IPP {port} (driver {"Microsoft IPP Class Driver"}).", $"Installed over IPP {port} (driver {"Microsoft IPP Class Driver"}).");
					Diag.Log("PrinterNet", "Info", "Cài xong " + r.QueueName + ": " + res.Message);
					return res;
				}
				res.Message = ((res.Message.Length > 0) ? (res.Message + " · ") : "") + L("Cài IPP lỗi: ", "IPP install failed: ") + Tail((tuple2.Item3.Length > 0) ? tuple2.Item3 : tuple2.Item2, 300);
				Diag.Log("PrinterNet", "Warn", "Cài IPP " + r.QueueName + " lỗi: " + res.Message);
				return res;
			}
			string mm = (r.Manufacturer + " " + r.Model).Trim();
			string vendorHint = " " + L("Tải driver trên trang hãng (nút “Tìm driver”), cài xong bấm Cài lại.", "Download the driver from the vendor site (“Find driver” button), install it, then click Install again.");
			string wuDriverBlockReason = GetWuDriverBlockReason();
			if (wuDriverBlockReason.Length > 0)
			{
				res.NeedVendorDriver = true;
				res.WuBlocked = true;
				res.Message = L("Không có driver cho " + mm + " trong kho Windows, máy in không hỗ trợ IPP. ", "No driver for " + mm + " in the Windows store and the printer does not support IPP. ") + "Đang bật chặn driver từ Windows Update trong CA05 — tạm mở để cài máy in?" + L(" (" + wuDriverBlockReason + ") — mở trang “Chặn driver tự cập nhật” → “\ud83d\udd13 BỎ CHẶN”, bấm Cài lại, cài xong bật chặn lại. Hoặc cài driver của hãng.", " (" + wuDriverBlockReason + ") — open the “Block driver auto-update” page → “\ud83d\udd13 UNBLOCK”, click Install again, then block again. Or install the vendor driver.");
				Diag.Log("PrinterNet", "Info", "Bỏ qua ghép WSD cho " + r.Ip + ": Windows Update đang bị chặn tải driver (" + wuDriverBlockReason + ").");
				return res;
			}
			r.Progress?.Report(L("Ghép qua Windows (tự tải driver từ Windows Update)…", "Pairing through Windows (driver downloads from Windows Update)…"));
			PrinterWsdPairing.Result w = await Task.Run(() => PrinterWsdPairing.PairAndWaitAsync(r.Ip, WsdPairTimeout, r.Progress, (string m) =>
			{
				Diag.Log("PrinterNet", "Info", "[WSD " + r.Ip + "] " + m);
			}, r.Cancel)).ConfigureAwait(continueOnCapturedContext: false);
			Diag.Log("PrinterNet", "Info", "Ghép WSD " + r.Ip + " (thấy WSD khi quét: " + r.Wsd + "): ok=" + w.Ok + " endpoint=" + w.EndpointFound + " pair=" + w.PairStatus + " noDriver=" + w.NoDriver + " timeout=" + w.TimedOut + " queue=" + w.QueueName + " driver=" + w.DriverName + " · " + w.TotalSeconds.ToString("0") + " s");
			if (w.Ok)
			{
				res.Ok = true;
				res.ViaWsd = true;
				res.DriverUsed = w.DriverName;
				res.QueueName = w.QueueName;
				if (!w.AlreadyInstalled && !string.Equals(w.QueueName, r.QueueName, StringComparison.OrdinalIgnoreCase))
				{
					Tuple<int, string, string> tuple3 = await RunPsAsync("if (Get-Printer -Name " + PsQ(r.QueueName) + " -ErrorAction SilentlyContinue) { 'TAKEN'; exit 0 }\nRename-Printer -Name " + PsQ(w.QueueName) + " -NewName " + PsQ(r.QueueName) + "\n'RENAMED'", 60000).ConfigureAwait(continueOnCapturedContext: false);
					if (tuple3.Item1 == 0 && (tuple3.Item2 ?? "").Contains("RENAMED"))
					{
						res.QueueName = r.QueueName;
					}
					else
					{
						Diag.Log("PrinterNet", "Info", "Giữ tên Windows đặt “" + w.QueueName + "”: " + Tail((tuple3.Item3.Length > 0) ? tuple3.Item3 : tuple3.Item2, 200));
					}
				}
				string value2 = w.TotalSeconds.ToString("0");
				res.Message = (w.AlreadyInstalled ? w.Message : L($"Đã ghép qua Windows (WSD), Windows tự tải driver “{w.DriverName}” từ Windows Update — cổng {w.PortName}, {value2} s.", $"Paired through Windows (WSD); Windows downloaded driver “{w.DriverName}” from Windows Update — port {w.PortName}, {value2} s.")) + ((res.QueueName != w.QueueName) ? (" " + L("Tên: “" + res.QueueName + "”.", "Name: “" + res.QueueName + "”.")) : "");
				return res;
			}
			if (w.Canceled)
			{
				res.Canceled = true;
				res.Message = L("Đã hủy khi đang ghép WSD — đã gỡ ghép, không để lại cổng / thiết bị.", "Cancelled during WSD pairing — unpaired, no port / device left behind.");
				return res;
			}
			res.NeedVendorDriver = true;
			if (!w.EndpointFound)
			{
				res.Message = L($"Cần driver của hãng cho {mm} — Windows không có sẵn driver, máy in không hỗ trợ IPP và không ghép được qua WSD ({w.Message}).", $"Vendor driver needed for {mm} — Windows has no built-in driver, the printer does not support IPP and could not be paired over WSD ({w.Message}).") + vendorHint;
			}
			else
			{
				res.Message = L($"Cần driver của hãng cho {mm} — đã thử ghép qua Windows (WSD, {w.PairStatus}): {w.Message} Đã gỡ ghép, không để lại cổng / thiết bị.", $"Vendor driver needed for {mm} — tried pairing through Windows (WSD, {w.PairStatus}): {w.Message} Unpaired, no port / device left behind.") + vendorHint;
			}
			Diag.Log("PrinterNet", "Info", "Không có driver cho " + r.Ip + " (" + mm + "): " + res.Message);
			return res;
		}
		catch (Exception ex)
		{
			res.Message = L("Lỗi: ", "Error: ") + ex.Message;
			Diag.Log("PrinterNet", "Warn", "Cài máy in " + r.Ip + " lỗi: " + Diag.Reason(ex), ex);
			return res;
		}
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static string Q(string s)
	{
		return PsQuoting.Quote(s);
	}

	public static async Task<Tuple<bool, string>> RemovePrinterAsync(string name)
	{
		if (string.IsNullOrWhiteSpace(name))
		{
			return Tuple.Create(item1: false, L("Chưa chọn máy in.", "No printer selected."));
		}
		Tuple<int, string, string> tuple = await RunPsAsync("Remove-Printer -Name " + Q(name) + "; 'ok'", 60000);
		return (tuple.Item1 == 0) ? Tuple.Create(item1: true, L("✓ Đã gỡ máy in “" + name + "”. Driver vẫn giữ lại để cài lại nhanh.", "✓ Removed printer “" + name + "”. The driver is kept for a quick reinstall.")) : Tuple.Create(item1: false, L("✗ Không gỡ được “" + name + "”: ", "✗ Could not remove “" + name + "”: ") + Tail((tuple.Item3.Length > 0) ? tuple.Item3 : tuple.Item2, 300));
	}

	public static async Task<Tuple<bool, string>> AddLocalPortAsync(string portName, string printerName)
	{
		string p = (portName ?? "").Trim();
		if (p.Length == 0)
		{
			return Tuple.Create(item1: false, L("Nhập tên cổng.", "Enter a port name."));
		}
		Tuple<int, string, string> tuple = await RunPsAsync("if (-not (Get-PrinterPort -Name " + Q(p) + " -ErrorAction SilentlyContinue)) { Add-PrinterPort -Name " + Q(p) + " }; " + (string.IsNullOrWhiteSpace(printerName) ? "" : ("Set-Printer -Name " + Q(printerName) + " -PortName " + Q(p) + "; ")) + "'ok'", 60000);
		if (tuple.Item1 != 0)
		{
			return Tuple.Create(item1: false, L("✗ Không thêm được cổng: ", "✗ Could not add the port: ") + Tail((tuple.Item3.Length > 0) ? tuple.Item3 : tuple.Item2, 300));
		}
		return Tuple.Create(item1: true, string.IsNullOrWhiteSpace(printerName) ? L("✓ Đã thêm cổng cục bộ “" + p + "”.", "✓ Added local port “" + p + "”.") : L($"✓ Đã thêm cổng cục bộ “{p}” và gán cho “{printerName}”.", $"✓ Added local port “{p}” and assigned it to “{printerName}”."));
	}

	public static async Task<Tuple<bool, string>> InstallPrintToPdfAsync()
	{
		StringBuilder sb = new StringBuilder();
		Tuple<int, string, string> tuple = await RunCmdAsync("dism /Online /Enable-Feature /FeatureName:Printing-PrintToPDFServices-Features /All /NoRestart /Quiet", 300000);
		bool featOk = tuple.Item1 == 0 || tuple.Item1 == 3010;
		sb.Append(featOk ? L("✓ Đã bật thành phần Microsoft Print to PDF", "✓ Microsoft Print to PDF feature enabled") : (L("✗ Không bật được thành phần Print to PDF: mã ", "✗ Could not enable the Print to PDF feature: code ") + tuple.Item1));
		Tuple<int, string, string> tuple2 = await RunPsAsync("if (-not (Get-Printer -Name 'Microsoft Print to PDF' -ErrorAction SilentlyContinue)) { Add-Printer -Name 'Microsoft Print to PDF' -DriverName 'Microsoft Print To PDF' -PortName 'PORTPROMPT:'; 'added' } else { 'exists' }", 120000);
		bool flag = tuple2.Item1 == 0;
		StringBuilder stringBuilder = sb.Append("\n");
		string? value;
		if (flag)
		{
			value = (tuple2.Item2.Contains("added") ? L("✓ Đã tạo lại máy in “Microsoft Print to PDF”", "✓ Re-created the “Microsoft Print to PDF” printer") : L("✓ Máy in “Microsoft Print to PDF” đã có sẵn", "✓ “Microsoft Print to PDF” printer already exists"));
		}
		else
		{
			value = L("✗ Không tạo được máy in PDF: ", "✗ Could not create the PDF printer: ") + Tail((tuple2.Item3.Length > 0) ? tuple2.Item3 : tuple2.Item2, 300);
		}
		stringBuilder.Append(value);
		return Tuple.Create(featOk & flag, sb.ToString());
	}

	public static async Task<Tuple<bool, string>> BackupPrintersAsync(string file)
	{
		if (!File.Exists(PrintBrmPath))
		{
			return Tuple.Create(item1: false, L("Windows này không có PrintBrm.exe (bản Home / rút gọn).", "This Windows has no PrintBrm.exe (Home / trimmed edition)."));
		}
		try
		{
			if (File.Exists(file))
			{
				File.Delete(file);
			}
		}
		catch (Exception ex)
		{
			return Tuple.Create(item1: false, "✗ " + ex.Message);
		}
		Tuple<int, string, string> tuple = await RunCmdAsync("\"" + PrintBrmPath + "\" -B -F \"" + file + "\"", 900000);
		bool num = tuple.Item1 == 0 && File.Exists(file);
		return Tuple.Create(num, num ? L("✓ Đã sao lưu máy in + driver vào:\n" + file, "✓ Printers + drivers backed up to:\n" + file) : (L("✗ Sao lưu lỗi: ", "✗ Backup failed: ") + Tail(tuple.Item2 + "\n" + tuple.Item3, 400)));
	}

	public static async Task<Tuple<bool, string>> RestorePrintersAsync(string file)
	{
		if (!File.Exists(PrintBrmPath))
		{
			return Tuple.Create(item1: false, L("Windows này không có PrintBrm.exe (bản Home / rút gọn).", "This Windows has no PrintBrm.exe (Home / trimmed edition)."));
		}
		if (!File.Exists(file))
		{
			return Tuple.Create(item1: false, L("Không thấy file sao lưu.", "Backup file not found."));
		}
		Tuple<int, string, string> tuple = await RunCmdAsync("\"" + PrintBrmPath + "\" -R -F \"" + file + "\" -O FORCE", 900000);
		return (tuple.Item1 == 0) ? Tuple.Create(item1: true, L("✓ Đã khôi phục máy in + driver từ file sao lưu.", "✓ Printers + drivers restored from the backup file.")) : Tuple.Create(item1: false, L("✗ Khôi phục lỗi: ", "✗ Restore failed: ") + Tail(tuple.Item2 + "\n" + tuple.Item3, 400));
	}

	public static async Task<List<string>> GetRemovableUnusedDriversAsync()
	{
		return PrinterFixAllPlan.RemovableDrivers((await GetUnusedPrinterDriversAsync()).Select((PrinterDriverInfo d) => d.Name));
	}

	public static async Task<Tuple<bool, string>> FixDriverInstallAsync(IEnumerable<string> approvedDrivers)
	{
		HashSet<string> approved = new HashSet<string>(approvedDrivers ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
		StringBuilder sb = new StringBuilder();
		List<bool> steps = new List<bool>();
		await SetSpoolerAutomaticAsync();
		Tuple<bool, string> tuple = await RestartSpoolerAsync();
		steps.Add(tuple.Item1);
		sb.AppendLine((tuple.Item1 ? "✓ " : "✗ ") + L("Print Spooler: ", "Print Spooler: ") + tuple.Item2);
		Add(await EnablePrintFeaturesAsync());
		Add(await Task.Run((Func<Tuple<bool, string>>)CopyMscmsToDriverFolders));
		string wuDriverBlockReason = GetWuDriverBlockReason();
		if (!string.IsNullOrWhiteSpace(wuDriverBlockReason))
		{
			sb.AppendLine("• " + wuDriverBlockReason);
		}
		List<PrinterDriverInfo> unused = (await GetUnusedPrinterDriversAsync()).Where((PrinterDriverInfo printerDriverInfo) => PrinterFixAllPlan.IsRemovableDriver(printerDriverInfo.Name) && approved.Contains(printerDriverInfo.Name)).ToList();
		int removed = 0;
		List<string> failedNames = new List<string>();
		foreach (PrinterDriverInfo d in unused)
		{
			if ((await RemovePrinterDriverAsync(d.Name)).Item1)
			{
				removed++;
			}
			else
			{
				failedNames.Add(d.Name);
			}
		}
		if (unused.Count == 0)
		{
			sb.AppendLine(L("• Không gỡ driver nào (không có driver thừa được phép gỡ)", "• No driver removed (no removable leftover drivers)"));
		}
		else
		{
			steps.Add(removed == unused.Count);
			string text;
			if (removed == unused.Count)
			{
				text = "✓ ";
			}
			else
			{
				text = ((removed == 0) ? "✗ " : "⚠ ");
			}
			sb.AppendLine(text + L($"Đã gỡ {removed}/{unused.Count} driver máy in không còn dùng", $"Removed {removed}/{unused.Count} unused printer drivers"));
			foreach (string item in failedNames)
			{
				sb.AppendLine(L("  ✗ Không gỡ được: " + item, "  ✗ Could not remove: " + item));
			}
			int num = Enumerable.Count(await GetUnusedPrinterDriversAsync(), (PrinterDriverInfo printerDriverInfo) => approved.Contains(printerDriverInfo.Name));
			if (num > 0)
			{
				sb.AppendLine(L($"  • Quét lại: còn {num} driver không dùng", $"  • Rescan: {num} unused drivers remain"));
			}
		}
		PrinterSpoolerLogic.StepsOutcome stepsOutcome = PrinterSpoolerLogic.CombineSteps(steps);
		sb.Insert(0, stepsOutcome switch
		{
			PrinterSpoolerLogic.StepsOutcome.Partial => L("⚠ Chỉ hoàn tất một phần — xem các bước ✗ bên dưới.", "⚠ Only partly completed — see the ✗ steps below."), 
			PrinterSpoolerLogic.StepsOutcome.Success => L("✓ Hoàn tất mọi bước.", "✓ All steps completed."), 
			_ => L("✗ Không bước nào thành công.", "✗ No step succeeded."), 
		} + Environment.NewLine);
		sb.Append(L("\nTiếp theo: chạy lại bộ cài driver bằng quyền Administrator (chuột phải → Run as administrator), driver đúng 64-bit.", "\nNext: run the driver installer again as Administrator (right-click → Run as administrator), using the 64-bit driver."));
		return Tuple.Create(stepsOutcome == PrinterSpoolerLogic.StepsOutcome.Success, sb.ToString());
		void Add(Tuple<bool, string> r)
		{
			steps.Add(r.Item1);
			if (!string.IsNullOrWhiteSpace(r.Item2))
			{
				sb.AppendLine(r.Item2);
			}
		}
	}

	public static async Task<Tuple<bool, string>> RestoreSpoolerDefaultsAsync()
	{
		StringBuilder sb = new StringBuilder();
		bool ok = true;
		string[] array = new string[2] { "sc.exe config Spooler start= auto type= own depend= RPCSS/http binPath= \"%SystemRoot%\\System32\\spoolsv.exe\"", "sc.exe failure Spooler reset= 86400 actions= restart/5000/restart/5000/restart/5000" };
		for (int i = 0; i < array.Length; i++)
		{
			Tuple<int, string, string> tuple = await RunCmdAsync(array[i], 30000);
			ok &= tuple.Item1 == 0;
			if (tuple.Item1 != 0)
			{
				sb.AppendLine("✗ " + Tail(tuple.Item2 + " " + tuple.Item3, 200));
			}
		}
		sb.AppendLine(ok ? L("✓ Spooler: tự chạy cùng Windows, phụ thuộc RPCSS + http, tự khởi động lại khi lỗi", "✓ Spooler: automatic start, depends on RPCSS + http, restarts on failure") : L("✗ Chưa đặt lại được đầy đủ cấu hình Spooler", "✗ Could not fully reset the Spooler configuration"));
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Print\\Monitors");
			string[] have = registryKey?.GetSubKeyNames() ?? new string[0];
			List<string> list = new string[4] { "Local Port", "Standard TCP/IP Port", "USB Monitor", "WSD Port" }.Where((string m) => !have.Contains(m, StringComparer.OrdinalIgnoreCase)).ToList();
			sb.AppendLine((list.Count == 0) ? L("✓ Đủ 4 bộ quản lý cổng gốc (Local, TCP/IP, USB, WSD)", "✓ All 4 built-in port monitors present (Local, TCP/IP, USB, WSD)") : (L("✗ Thiếu bộ quản lý cổng: ", "✗ Missing port monitors: ") + string.Join(", ", list) + L(" → chạy “Sửa sâu (DISM + SFC)”.", " → run “Deep repair (DISM + SFC)”.")));
		}
		catch (Exception ex)
		{
			sb.AppendLine("• " + ex.Message);
		}
		Tuple<bool, string> tuple2 = await RestartSpoolerAsync();
		sb.Append((tuple2.Item1 ? "✓ " : "✗ ") + L("Khởi động lại Spooler: ", "Restart Spooler: ") + tuple2.Item2);
		return Tuple.Create(ok && tuple2.Item1, sb.ToString());
	}

	public static async Task<Tuple<bool, string>> CreateShareUserAsync(string user, string password)
	{
		string u = (user ?? "").Trim();
		if (!Regex.IsMatch(u, "^[A-Za-z0-9._-]{1,20}$"))
		{
			return Tuple.Create(item1: false, L("Tên tài khoản chỉ gồm chữ không dấu, số, . _ - (tối đa 20 ký tự).", "User name: letters, digits, . _ - only (max 20 characters)."));
		}
		if (string.IsNullOrEmpty(password))
		{
			return Tuple.Create(item1: false, L("Phải đặt mật khẩu — Windows không cho kết nối chia sẻ bằng tài khoản không mật khẩu.", "Set a password — Windows does not allow sharing with a blank-password account."));
		}
		return await Task.Run(() =>
		{
			try
			{
				string s = "$ErrorActionPreference='Stop'; $p = ConvertTo-SecureString $env:CA05_PW -AsPlainText -Force; if (Get-LocalUser -Name " + Q(u) + " -ErrorAction SilentlyContinue) { Set-LocalUser -Name " + Q(u) + " -Password $p -PasswordNeverExpires $true; 'updated' } else { New-LocalUser -Name " + Q(u) + " -Password $p -PasswordNeverExpires -AccountNeverExpires -Description 'CA05 - chia se may in' | Out-Null; 'created' }; Add-LocalGroupMember -SID 'S-1-5-32-545' -Member " + Q(u) + " -ErrorAction SilentlyContinue";
				ProcessStartInfo processStartInfo = new ProcessStartInfo(SysExe("WindowsPowerShell\\v1.0\\powershell.exe"), "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(s)));
				processStartInfo.UseShellExecute = false;
				processStartInfo.CreateNoWindow = true;
				processStartInfo.RedirectStandardOutput = true;
				processStartInfo.RedirectStandardError = true;
				processStartInfo.Environment["CA05_PW"] = password;
				using Process process = Process.Start(processStartInfo);
				string text = ProcUtil.Read(process, 60000, out var stderr);
				if (process.ExitCode != 0)
				{
					return Tuple.Create(item1: false, L("✗ Không tạo được tài khoản: ", "✗ Could not create the account: ") + Tail((stderr.Length > 0) ? stderr : text, 300));
				}
				bool flag = text.Contains("updated");
				return Tuple.Create(item1: true, (flag ? L("✓ Đã đổi mật khẩu tài khoản “" + u + "”.", "✓ Password changed for “" + u + "”.") : L("✓ Đã tạo tài khoản “" + u + "”.", "✓ Created account “" + u + "”.")) + L($"\nTrên máy khác: tab “Tài khoản máy chủ” → máy chủ = {Environment.MachineName}, tài khoản = {Environment.MachineName}\\{u}.", $"\nOn the other PC: “Server account” tab → server = {Environment.MachineName}, user = {Environment.MachineName}\\{u}."));
			}
			catch (Exception ex)
			{
				return Tuple.Create(item1: false, "✗ " + ex.Message);
			}
		});
	}

	public static async Task<string> ListSavedCredentialsAsync()
	{
		List<string> list = (from x in ((await RunCmdAsync("cmdkey /list", 20000)).Item2 ?? "").Split('\n')
			select x.Trim() into x
			where x.Length > 0 && x.Contains(':') && !x.StartsWith("Currently", StringComparison.OrdinalIgnoreCase)
			select x).ToList();
		return (list.Count == 0) ? L("Chưa có tài khoản máy chủ nào được lưu.", "No saved server accounts.") : string.Join("\n", list);
	}

	public static Tuple<bool, string> SetGuestShareAccess(bool allow)
	{
		StringBuilder stringBuilder = new StringBuilder();
		(string, string, int)[] guestShareItems = GuestShareItems;
		try
		{
			if (allow)
			{
				using (RegistryKey registryKey = Registry.LocalMachine.CreateSubKey("SOFTWARE\\HNQA\\CA05\\GuestShareBackup"))
				{
					(string, string, int)[] array = guestShareItems;
					for (int i = 0; i < array.Length; i++)
					{
						var (text, text2, num) = array[i];
						using RegistryKey registryKey2 = Registry.LocalMachine.CreateSubKey(text);
						string name = text.Replace('\\', '|') + "|" + text2;
						object value = registryKey2.GetValue(text2);
						if (registryKey.GetValue(name) == null)
						{
							registryKey.SetValue(name, (value == null) ? "<none>" : Convert.ToString(value));
						}
						registryKey2.SetValue(text2, num, RegistryValueKind.DWord);
						stringBuilder.AppendLine("✓ " + text2 + " = " + num);
					}
				}
				stringBuilder.Append(L("Đã cho phép truy cập chia sẻ không mật khẩu. Khởi động lại máy rồi mở lại \\\\tên-máy.", "Guest share access allowed. Restart, then open \\\\machine-name again."));
			}
			else
			{
				using (RegistryKey registryKey3 = Registry.LocalMachine.OpenSubKey("SOFTWARE\\HNQA\\CA05\\GuestShareBackup", writable: true))
				{
					if (registryKey3 == null || registryKey3.ValueCount == 0)
					{
						return Tuple.Create(item1: false, L("Chưa có bản lưu để hoàn tác.", "Nothing to undo."));
					}
					string[] valueNames = registryKey3.GetValueNames();
					foreach (string text3 in valueNames)
					{
						string[] array2 = text3.Split('|');
						string text4 = array2[^1];
						string subkey = string.Join("\\", array2.Take(array2.Length - 1));
						string text5 = Convert.ToString(registryKey3.GetValue(text3));
						using (RegistryKey registryKey4 = Registry.LocalMachine.CreateSubKey(subkey))
						{
							int result;
							if (text5 == "<none>")
							{
								registryKey4.DeleteValue(text4, throwOnMissingValue: false);
							}
							else if (int.TryParse(text5, out result))
							{
								registryKey4.SetValue(text4, result, RegistryValueKind.DWord);
							}
						}
						stringBuilder.AppendLine("✓ " + text4 + " → " + ((text5 == "<none>") ? L("như mặc định", "default") : text5));
					}
				}
				Registry.LocalMachine.DeleteSubKeyTree("SOFTWARE\\HNQA\\CA05\\GuestShareBackup", throwOnMissingSubKey: false);
				stringBuilder.Append(L("Đã trả về như trước. Khởi động lại máy để áp dụng.", "Restored. Restart to apply."));
			}
			return Tuple.Create(item1: true, stringBuilder.ToString());
		}
		catch (Exception ex)
		{
			return Tuple.Create(item1: false, stringBuilder?.ToString() + "✗ " + ex.Message);
		}
	}

	public static string WindowsVersionText()
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion");
			string text = Convert.ToString(registryKey?.GetValue("DisplayVersion") ?? registryKey?.GetValue("ReleaseId") ?? "");
			string text2 = Convert.ToString(registryKey?.GetValue("CurrentBuild") ?? "");
			int.TryParse(text2, out var result);
			return ((result >= 22000) ? "Windows 11" : "Windows 10") + ((text.Length > 0) ? (" " + text) : "") + " · build " + text2;
		}
		catch
		{
			return "Windows";
		}
	}

	private static PrinterFixAllPlan.ScanService ReadScanService(string name)
	{
		Tuple<bool, string> serviceState = GetServiceState(name);
		return new PrinterFixAllPlan.ScanService
		{
			Name = name,
			Running = serviceState.Item1,
			StartMode = serviceState.Item2
		};
	}

	public static void ReadScannerServices(PrinterFixAllPlan.ScannerFacts f)
	{
		f.Wia = ReadScanService("stisvc");
		f.Dependencies = ScannerDependencyServices.Select(ReadScanService).ToList();
	}

	public static async Task<List<PrinterFixAllPlan.ScanDevice>> GetDisconnectedNetworkScannersAsync()
	{
		Tuple<int, string, string> tuple = await RunPsAsync("Get-PnpDevice -Class Image -ErrorAction SilentlyContinue | ForEach-Object { $_.InstanceId + \"`t\" + $_.FriendlyName + \"`t\" + $_.Status }", 60000);
		return (tuple.Item1 == 0) ? PrinterFixAllPlan.ParseDisconnectedNetworkScanners(tuple.Item2) : new List<PrinterFixAllPlan.ScanDevice>();
	}

	private static async Task<Tuple<bool, string>> PnpUtilDeviceAsync(string verb, string instanceId)
	{
		if (!ElevationService.IsElevated)
		{
			return Tuple.Create(item1: false, L("Cần quyền Administrator.", "Administrator rights required."));
		}
		if (string.IsNullOrWhiteSpace(instanceId) || instanceId.IndexOfAny(new char[5] { '"', '\'', '`', '\r', '\n' }) >= 0)
		{
			return Tuple.Create(item1: false, L("Mã thiết bị không hợp lệ.", "Invalid device ID."));
		}
		string text = (await RunPsAsync("$pn = Join-Path $env:SystemRoot 'Sysnative\\pnputil.exe'; if (-not (Test-Path $pn)) { $pn = Join-Path $env:SystemRoot 'System32\\pnputil.exe' }\n$o = & $pn " + verb + " " + PsQ(instanceId) + " 2>&1 | Out-String; Write-Output $o; Write-Output ('EXIT:' + $LASTEXITCODE)", 120000).ConfigureAwait(continueOnCapturedContext: false)).Item2 ?? "";
		int num = (int.TryParse((from l in text.Split('\n')
			select l.Trim()).LastOrDefault((string l) => l.StartsWith("EXIT:", StringComparison.Ordinal))?.Substring(5), out var result) ? result : (-1));
		Diag.Log("Printer", "Info", $"pnputil {verb} {instanceId}: exit {num} " + Tail(text, 300));
		return Tuple.Create(num == 0 || num == 3010, (num == 3010) ? L("Cần khởi động lại máy.", "A restart is needed.") : L($"mã {num}", $"code {num}"));
	}

	public static async Task<Tuple<bool, string>> EnablePnpDeviceAsync(string instanceId)
	{
		Tuple<bool, string> tuple = await PnpUtilDeviceAsync("/enable-device", instanceId);
		return Tuple.Create(tuple.Item1, tuple.Item1 ? L("Đã bật lại thiết bị.", "Enabled the device.") : L("Không bật được thiết bị (" + tuple.Item2 + ").", "Could not enable the device (" + tuple.Item2 + ")."));
	}

	public static async Task<Tuple<bool, string>> RestartPnpDeviceAsync(string instanceId)
	{
		Tuple<bool, string> tuple = await PnpUtilDeviceAsync("/restart-device", instanceId);
		return Tuple.Create(tuple.Item1, tuple.Item1 ? L("Đã khởi động lại thiết bị.", "Restarted the device.") : L("Không khởi động lại được thiết bị (" + tuple.Item2 + ").", "Could not restart the device (" + tuple.Item2 + ")."));
	}

	public static Task<List<PrinterSpoolerLogic.Crash>> GetSpoolerCrashesAsync(int days = 60)
	{
		return Task.Run(() =>
		{
			List<PrinterSpoolerLogic.Crash> list = new List<PrinterSpoolerLogic.Crash>();
			try
			{
				using EventLogReader eventLogReader = new EventLogReader(new EventLogQuery("Application", PathType.LogName, "*[System[Provider[@Name='Application Error'] and (EventID=1000) and TimeCreated[timediff(@SystemTime) <= " + (long)TimeSpan.FromDays(days).TotalMilliseconds + "]]]")
				{
					ReverseDirection = true
				});
				EventRecord eventRecord = eventLogReader.ReadEvent();
				while (eventRecord != null && list.Count < 200)
				{
					using (eventRecord)
					{
						List<string> data = eventRecord.Properties.Select((EventProperty p) => Convert.ToString(p.Value) ?? "").ToList();
						PrinterSpoolerLogic.Crash crash = PrinterSpoolerLogic.ParseAppError(eventRecord.TimeCreated ?? DateTime.MinValue, data);
						if (crash != null)
						{
							list.Add(crash);
						}
					}
					eventRecord = eventLogReader.ReadEvent();
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("Printer.Crashes", ex);
			}
			return list;
		});
	}

	public static List<PrinterSpoolerLogic.Component> GetPrintComponents()
	{
		List<PrinterSpoolerLogic.Component> list = new List<PrinterSpoolerLogic.Component>();
		try
		{
			string[] array;
			using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Print\\Environments\\Windows x64\\Print Processors"))
			{
				array = registryKey?.GetSubKeyNames() ?? new string[0];
				foreach (string name in array)
				{
					using RegistryKey registryKey2 = registryKey.OpenSubKey(name);
					list.Add(new PrinterSpoolerLogic.Component
					{
						Kind = PrinterSpoolerLogic.PartKind.PrintProcessor,
						Name = name,
						Dll = Path.GetFileName(Convert.ToString(registryKey2?.GetValue("Driver")) ?? ""),
						BuiltIn = PrinterSpoolerLogic.IsBuiltInProcessor(name)
					});
				}
			}
			using (RegistryKey registryKey3 = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Print\\Monitors"))
			{
				array = registryKey3?.GetSubKeyNames() ?? new string[0];
				foreach (string name2 in array)
				{
					using RegistryKey registryKey4 = registryKey3.OpenSubKey(name2);
					string fileName = Path.GetFileName(Convert.ToString(registryKey4?.GetValue("Driver")) ?? "");
					if (fileName.Length != 0)
					{
						list.Add(new PrinterSpoolerLogic.Component
						{
							Kind = PrinterSpoolerLogic.PartKind.PortMonitor,
							Name = name2,
							Dll = fileName,
							BuiltIn = (PrinterSpoolerLogic.IsBuiltInMonitorDll(fileName) || IsMicrosoftDll(fileName))
						});
					}
				}
			}
			array = new string[2] { "Version-3", "Version-4" };
			foreach (string text in array)
			{
				using RegistryKey registryKey5 = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Print\\Environments\\Windows x64\\Drivers\\" + text);
				string[] array2 = registryKey5?.GetSubKeyNames() ?? new string[0];
				foreach (string text2 in array2)
				{
					using RegistryKey registryKey6 = registryKey5.OpenSubKey(text2);
					List<string> list2 = new List<string>
					{
						Convert.ToString(registryKey6?.GetValue("Driver")),
						Convert.ToString(registryKey6?.GetValue("Configuration File")),
						Convert.ToString(registryKey6?.GetValue("Data File"))
					};
					if (registryKey6?.GetValue("Dependent Files") is string[] collection)
					{
						list2.AddRange(collection);
					}
					foreach (string item in list2.Where((string x) => !string.IsNullOrWhiteSpace(x) && x.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).Select(Path.GetFileName).Distinct(StringComparer.OrdinalIgnoreCase))
					{
						list.Add(new PrinterSpoolerLogic.Component
						{
							Kind = PrinterSpoolerLogic.PartKind.Driver,
							Name = text2,
							Dll = item,
							BuiltIn = text2.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase)
						});
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Printer.Components", ex);
		}
		return list;
	}

	private static bool IsMicrosoftDll(string dll)
	{
		try
		{
			string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), dll);
			if (!File.Exists(text))
			{
				return false;
			}
			return (FileVersionInfo.GetVersionInfo(text).CompanyName ?? "").StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase);
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static async Task<CrashAnalysis> AnalyzeSpoolerCrashesAsync()
	{
		CrashAnalysis crashAnalysis = new CrashAnalysis();
		CrashAnalysis crashAnalysis2 = crashAnalysis;
		crashAnalysis2.Crashes = await GetSpoolerCrashesAsync();
		CrashAnalysis a = crashAnalysis;
		List<PrinterSpoolerLogic.Component> list = await Task.Run((Func<List<PrinterSpoolerLogic.Component>>)GetPrintComponents);
		a.ThirdParty = list.Where((PrinterSpoolerLogic.Component c) => !c.BuiltIn && c.Kind != PrinterSpoolerLogic.PartKind.Driver).ToList();
		StringBuilder stringBuilder = new StringBuilder(L("=== VÌ SAO PRINT SPOOLER TỰ TẮT ===\n", "=== WHY THE PRINT SPOOLER KEEPS STOPPING ===\n"));
		if (a.Crashes.Count == 0)
		{
			stringBuilder.AppendLine(L("✓ 60 ngày qua Spooler không bị sập (không có Event 1000 của spoolsv.exe).", "✓ No Spooler crashes in the last 60 days (no Event 1000 for spoolsv.exe)."));
		}
		else
		{
			stringBuilder.AppendLine(L($"⚠ Spooler đã sập {a.Crashes.Count} lần (gần nhất {a.Crashes[0].When:dd/MM/yyyy HH:mm}).", $"⚠ The Spooler crashed {a.Crashes.Count} times (latest {a.Crashes[0].When:dd/MM/yyyy HH:mm})."));
			foreach (IGrouping<string, PrinterSpoolerLogic.Crash> item in (from g in a.Crashes.GroupBy((PrinterSpoolerLogic.Crash c) => c.Module, StringComparer.OrdinalIgnoreCase)
				orderby g.Count() descending
				select g).Take(5))
			{
				stringBuilder.AppendLine(L($"  • {item.Key}: {item.Count()} lần", $"  • {item.Key}: {item.Count()} times"));
			}
			string text = PrinterSpoolerLogic.TopCulprit(a.Crashes);
			a.Culprit = PrinterSpoolerLogic.Classify(text, list);
			switch (a.Culprit.Kind)
			{
			case PrinterSpoolerLogic.PartKind.PrintProcessor:
				stringBuilder.AppendLine(L($"→ Thủ phạm: print processor “{a.Culprit.Name}” ({text}) của hãng thứ ba. Cách sửa: đưa các máy in đang dùng nó về winprint của Windows.", $"→ Culprit: third-party print processor “{a.Culprit.Name}” ({text}). Fix: switch the printers using it to Windows' winprint."));
				break;
			case PrinterSpoolerLogic.PartKind.PortMonitor:
				stringBuilder.AppendLine(a.Culprit.BuiltIn ? L("→ Lỗi trong bộ quản lý cổng của Windows (" + text + ") - thường do driver / cổng hỏng: chạy “Sửa sâu (DISM + SFC)”.", "→ Fault in a Windows port monitor (" + text + ") - usually a broken driver / port: run “Deep repair (DISM + SFC)”.") : L($"→ Thủ phạm: bộ quản lý cổng “{a.Culprit.Name}” ({text}) của hãng thứ ba. Cách sửa: tạm gỡ nó (có bản sao lưu để trả lại).", $"→ Culprit: third-party port monitor “{a.Culprit.Name}” ({text}). Fix: remove it temporarily (backed up so it can be restored)."));
				break;
			case PrinterSpoolerLogic.PartKind.Driver:
				stringBuilder.AppendLine(L($"→ Thủ phạm: driver máy in “{a.Culprit.Name}” ({text}). Cách sửa: gỡ máy in dùng driver này, gỡ driver rồi cài bản mới nhất của hãng (64-bit, cho đúng Windows).", $"→ Culprit: printer driver “{a.Culprit.Name}” ({text}). Fix: remove the printers using it, remove the driver, then install the vendor's latest 64-bit driver."));
				break;
			case PrinterSpoolerLogic.PartKind.Windows:
				stringBuilder.AppendLine(L("→ Lỗi báo trong DLL của Windows (" + text + "): thường do 1 driver / thành phần in khác làm hỏng bộ nhớ. Thử cô lập các thành phần của hãng thứ ba bên dưới, hoặc “Sửa sâu (DISM + SFC)”.", "→ The fault is reported in a Windows DLL (" + text + "): usually another driver / print component corrupted memory. Try isolating the third-party components below, or “Deep repair (DISM + SFC)”."));
				break;
			default:
				stringBuilder.AppendLine(L("→ DLL gây sập: " + text + " (không thuộc thành phần in đã đăng ký - có thể là phần mềm diệt virus / tiện ích của hãng chèn vào Spooler).", "→ Crashing DLL: " + text + " (not a registered print component - possibly an antivirus / vendor utility injected into the Spooler)."));
				break;
			}
		}
		stringBuilder.AppendLine((a.ThirdParty.Count == 0) ? L("✓ Không có print processor / bộ quản lý cổng của hãng thứ ba.", "✓ No third-party print processors / port monitors.") : L("Thành phần của hãng thứ ba đang nạp vào Spooler:", "Third-party components loaded into the Spooler:"));
		foreach (PrinterSpoolerLogic.Component item2 in a.ThirdParty)
		{
			stringBuilder.AppendLine("  • " + ((item2.Kind == PrinterSpoolerLogic.PartKind.PrintProcessor) ? "Print processor" : L("Bộ quản lý cổng", "Port monitor")) + ": " + item2.Name + " (" + item2.Dll + ")");
		}
		a.Report = stringBuilder.ToString().TrimEnd();
		return a;
	}

	public static async Task<Tuple<bool, string>> IsolateComponentAsync(PrinterSpoolerLogic.Component c)
	{
		if (c == null || c.BuiltIn)
		{
			return Tuple.Create(item1: false, L("Không cô lập thành phần của Windows.", "Windows components are never isolated."));
		}
		StringBuilder sb = new StringBuilder();
		bool ok = true;
		if (c.Kind == PrinterSpoolerLogic.PartKind.PrintProcessor)
		{
			List<(string, string, string)> list = new List<(string, string, string)>();
			using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Print\\Printers"))
			{
				string[] array = registryKey?.GetSubKeyNames() ?? new string[0];
				foreach (string text in array)
				{
					using RegistryKey registryKey2 = registryKey.OpenSubKey(text);
					string text2 = Convert.ToString(registryKey2?.GetValue("Print Processor")) ?? "";
					if (string.Equals(text2, c.Name, StringComparison.OrdinalIgnoreCase))
					{
						list.Add((text, text2, Convert.ToString(registryKey2?.GetValue("Datatype")) ?? ""));
					}
				}
			}
			if (list.Count == 0)
			{
				return Tuple.Create(item1: false, L("Không máy in nào đang dùng print processor “" + c.Name + "”.", "No printer uses print processor “" + c.Name + "”."));
			}
			List<(string Printer, string Proc, string Type)> failed = new List<(string, string, string)>();
			using (RegistryKey b = Registry.LocalMachine.CreateSubKey("SOFTWARE\\HNQA\\CA05\\PrinterIsolateBackup\\Processors"))
			{
				foreach (var u in list)
				{
					if (b.GetValue(u.Item1) == null)
					{
						b.SetValue(u.Item1, u.Item2 + "|" + u.Item3, RegistryValueKind.String);
					}
					if ((await RunPsAsync("Set-Printer -Name " + Q(u.Item1) + " -PrintProcessor 'winprint' -Datatype 'RAW'; 'ok'", 60000)).Item1 == 0)
					{
						sb.AppendLine(L($"✓ “{u.Item1}”: {u.Item2} → winprint (RAW)", $"✓ “{u.Item1}”: {u.Item2} → winprint (RAW)"));
					}
					else
					{
						failed.Add(u);
					}
				}
			}
			if (failed.Count > 0)
			{
				Tuple<bool, string> tuple = await Task.Run((Func<Tuple<bool, string>>)StopSpoolerOrRecover);
				if (!tuple.Item1)
				{
					return tuple;
				}
				foreach (var item in failed)
				{
					try
					{
						using (RegistryKey registryKey3 = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Print\\Printers\\" + item.Printer, writable: true))
						{
							if (registryKey3 == null)
							{
								throw new InvalidOperationException(L("không còn trong registry", "no longer in the registry"));
							}
							registryKey3.SetValue("Print Processor", "winprint", RegistryValueKind.String);
							registryKey3.SetValue("Datatype", "RAW", RegistryValueKind.String);
						}
						sb.AppendLine(L($"✓ “{item.Printer}”: {item.Proc} → winprint (RAW) - sửa trực tiếp vì print processor cũ đã hỏng", $"✓ “{item.Printer}”: {item.Proc} → winprint (RAW) - edited directly because the old print processor is broken"));
					}
					catch (Exception ex)
					{
						ok = false;
						sb.AppendLine(L("✗ “" + item.Printer + "”: ", "✗ “" + item.Printer + "”: ") + ex.Message);
					}
				}
			}
		}
		else
		{
			if (c.Kind != PrinterSpoolerLogic.PartKind.PortMonitor)
			{
				return Tuple.Create(item1: false, L("Chỉ cô lập được print processor / bộ quản lý cổng. Driver: gỡ máy in + driver rồi cài bản mới của hãng.", "Only print processors / port monitors can be isolated. Drivers: remove the printers + driver, then install the vendor's new one."));
			}
			Directory.CreateDirectory(BackupDir);
			string file = Path.Combine(BackupDir, string.Concat(new string[5]
			{
				"PrintMonitor_",
				string.Concat(c.Name.Split(Path.GetInvalidFileNameChars())),
				"_",
				DateTime.Now.ToString("yyyyMMdd_HHmmss"),
				".reg"
			}));
			Tuple<int, string, string> tuple2 = await RunCmdAsync("reg export \"HKLM\\SYSTEM\\CurrentControlSet\\Control\\Print\\Monitors\\" + c.Name + "\" \"" + file + "\" /y", 30000);
			if (tuple2.Item1 != 0 || !File.Exists(file))
			{
				return Tuple.Create(item1: false, L("✗ Không sao lưu được bộ quản lý cổng - KHÔNG gỡ. ", "✗ Could not back up the port monitor - NOT removed. ") + Tail(tuple2.Item3, 200));
			}
			using (RegistryKey registryKey4 = Registry.LocalMachine.CreateSubKey("SOFTWARE\\HNQA\\CA05\\PrinterIsolateBackup\\Monitors"))
			{
				registryKey4.SetValue(c.Name, file, RegistryValueKind.String);
			}
			Tuple<bool, string> tuple3 = await Task.Run((Func<Tuple<bool, string>>)StopSpoolerOrRecover);
			if (!tuple3.Item1)
			{
				return tuple3;
			}
			try
			{
				Registry.LocalMachine.DeleteSubKeyTree("SYSTEM\\CurrentControlSet\\Control\\Print\\Monitors\\" + c.Name, throwOnMissingSubKey: false);
				sb.AppendLine(L($"✓ Đã tạm gỡ bộ quản lý cổng “{c.Name}” (sao lưu: {file})", $"✓ Temporarily removed port monitor “{c.Name}” (backup: {file})"));
			}
			catch (Exception ex2)
			{
				ok = false;
				sb.AppendLine("✗ " + ex2.Message);
			}
			if (!tuple3.Item1)
			{
				sb.AppendLine(L("⚠ Spooler chưa dừng hẳn: ", "⚠ The Spooler did not stop cleanly: ") + tuple3.Item2);
			}
		}
		Tuple<bool, string> tuple4 = await RestartSpoolerAsync();
		ok &= tuple4.Item1;
		sb.AppendLine((tuple4.Item1 ? "✓ " : "✗ ") + L("Khởi động lại Spooler: ", "Restart Spooler: ") + tuple4.Item2);
		sb.Append(L("Bấm “Hoàn tác cô lập Spooler” để trả lại như cũ.", "Click “Undo Spooler isolation” to put it back."));
		return Tuple.Create(ok, sb.ToString());
	}

	public static async Task<Tuple<bool, string>> RevertIsolationAsync()
	{
		StringBuilder sb = new StringBuilder();
		bool ok = true;
		bool any = false;
		using (RegistryKey b = Registry.LocalMachine.OpenSubKey("SOFTWARE\\HNQA\\CA05\\PrinterIsolateBackup\\Monitors"))
		{
			if (b != null && b.ValueCount > 0)
			{
				any = true;
				Tuple<bool, string> tuple = await Task.Run((Func<Tuple<bool, string>>)StopSpoolerOrRecover);
				if (!tuple.Item1)
				{
					return tuple;
				}
				string[] valueNames = b.GetValueNames();
				foreach (string name in valueNames)
				{
					string text = Convert.ToString(b.GetValue(name)) ?? "";
					Tuple<int, string, string> tuple2;
					if (!File.Exists(text))
					{
						tuple2 = Tuple.Create(1, "", L("thiếu tệp sao lưu " + text, "backup file missing " + text));
					}
					else
					{
						Tuple<int, string, string> tuple3 = (AdminBackupStore.IsTrustedFile("Printers", text) ? (await RunCmdAsync("reg import \"" + text + "\"", 30000)) : Tuple.Create(1, "", L("tệp sao lưu nằm ngoài thư mục an toàn, không tự nhập: " + text, "backup file is outside the protected folder, not imported automatically: " + text)));
						tuple2 = tuple3;
					}
					Tuple<int, string, string> tuple4 = tuple2;
					ok &= tuple4.Item1 == 0;
					sb.AppendLine((tuple4.Item1 == 0) ? L("✓ Trả lại bộ quản lý cổng “" + name + "”", "✓ Restored port monitor “" + name + "”") : ("✗ " + name + ": " + Tail(tuple4.Item3, 200)));
				}
			}
		}
		using (RegistryKey b = Registry.LocalMachine.OpenSubKey("SOFTWARE\\HNQA\\CA05\\PrinterIsolateBackup\\Processors"))
		{
			if (b != null && b.ValueCount > 0)
			{
				any = true;
				Tuple<bool, string> tuple5 = await Task.Run((Func<Tuple<bool, string>>)StopSpoolerOrRecover);
				if (!tuple5.Item1)
				{
					return tuple5;
				}
				string[] valueNames2 = b.GetValueNames();
				foreach (string text2 in valueNames2)
				{
					string[] array = (Convert.ToString(b.GetValue(text2)) ?? "").Split('|');
					try
					{
						using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Print\\Printers\\" + text2, writable: true))
						{
							if (registryKey == null)
							{
								throw new InvalidOperationException(L("máy in không còn", "printer no longer exists"));
							}
							registryKey.SetValue("Print Processor", array[0], RegistryValueKind.String);
							if (array.Length > 1 && array[1].Length > 0)
							{
								registryKey.SetValue("Datatype", array[1], RegistryValueKind.String);
							}
						}
						sb.AppendLine(L("✓ “" + text2 + "”: trả về " + array[0], "✓ “" + text2 + "”: restored " + array[0]));
					}
					catch (Exception ex)
					{
						ok = false;
						sb.AppendLine("✗ " + text2 + ": " + ex.Message);
					}
				}
			}
		}
		if (!any)
		{
			return Tuple.Create(item1: false, L("Chưa có gì để hoàn tác (chưa từng cô lập thành phần nào).", "Nothing to undo (no component was isolated)."));
		}
		Tuple<bool, string> tuple6 = await RestartSpoolerAsync();
		sb.Append((tuple6.Item1 ? "✓ " : "✗ ") + L("Khởi động lại Spooler: ", "Restart Spooler: ") + tuple6.Item2);
		return Tuple.Create(ok && tuple6.Item1, sb.ToString());
	}

	public static bool SpoolFolderOk()
	{
		try
		{
			string text;
			using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Print\\Printers"))
			{
				text = Environment.ExpandEnvironmentVariables(Convert.ToString(registryKey?.GetValue("DefaultSpoolDirectory")) ?? "");
			}
			if (text.Length == 0)
			{
				return true;
			}
			return PrinterSpoolerLogic.SpoolDirLooksValid(text) && Directory.Exists(text);
		}
		catch (Exception)
		{
			return true;
		}
	}

	public static async Task<Tuple<bool, string>> FixSpoolFolderAsync()
	{
		StringBuilder sb = new StringBuilder();
		string def = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "spool", "PRINTERS");
		string cur;
		using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Print\\Printers"))
		{
			cur = Environment.ExpandEnvironmentVariables(Convert.ToString(registryKey?.GetValue("DefaultSpoolDirectory")) ?? "");
		}
		bool flag = PrinterSpoolerLogic.SpoolDirLooksValid(cur) && Directory.Exists(Path.GetPathRoot(cur) ?? "");
		string dir = (flag ? cur : def);
		if (!flag)
		{
			Tuple<bool, string> tuple = await Task.Run((Func<Tuple<bool, string>>)StopSpoolerOrRecover);
			if (!tuple.Item1)
			{
				return tuple;
			}
			using (RegistryKey registryKey2 = Registry.LocalMachine.CreateSubKey("SYSTEM\\CurrentControlSet\\Control\\Print\\Printers"))
			{
				if (cur.Length > 0)
				{
					using RegistryKey registryKey3 = Registry.LocalMachine.CreateSubKey("SOFTWARE\\HNQA\\CA05\\PrinterIsolateBackup");
					if (registryKey3.GetValue("DefaultSpoolDirectory") == null)
					{
						registryKey3.SetValue("DefaultSpoolDirectory", cur);
					}
				}
				registryKey2.SetValue("DefaultSpoolDirectory", def, RegistryValueKind.String);
			}
			sb.AppendLine(L("✓ Thư mục spool sai (“" + ((cur.Length > 0) ? cur : "trống") + "”) → đặt lại mặc định " + def, "✓ Invalid spool folder (“" + ((cur.Length > 0) ? cur : "empty") + "”) → reset to default " + def));
		}
		else
		{
			sb.AppendLine(L("✓ Thư mục spool: " + dir, "✓ Spool folder: " + dir));
		}
		try
		{
			Directory.CreateDirectory(dir);
		}
		catch (Exception ex)
		{
			sb.AppendLine("✗ " + ex.Message);
		}
		Tuple<int, string, string> tuple2 = await RunCmdAsync("icacls \"" + dir + "\" /grant *S-1-5-18:(OI)(CI)F *S-1-5-32-544:(OI)(CI)F /C /Q", 60000);
		sb.AppendLine((tuple2.Item1 == 0) ? L("✓ Quyền thư mục spool: SYSTEM + Administrators toàn quyền", "✓ Spool folder permissions: SYSTEM + Administrators full control") : (L("✗ Không đặt được quyền: ", "✗ Could not set permissions: ") + Tail(tuple2.Item2 + " " + tuple2.Item3, 200)));
		bool writable = false;
		try
		{
			string path = Path.Combine(dir, "qa98_test_" + Guid.NewGuid().ToString("N") + ".tmp");
			File.WriteAllText(path, "x");
			File.Delete(path);
			writable = true;
		}
		catch (Exception ex2)
		{
			sb.AppendLine(L("✗ Ghi thử vào thư mục spool lỗi: ", "✗ Test write to the spool folder failed: ") + ex2.Message);
		}
		if (writable)
		{
			sb.AppendLine(L("✓ Ghi thử vào thư mục spool: được", "✓ Test write to the spool folder: OK"));
		}
		Tuple<bool, string> tuple3 = await RestartSpoolerAsync();
		sb.Append((tuple3.Item1 ? "✓ " : "✗ ") + L("Khởi động lại Spooler: ", "Restart Spooler: ") + tuple3.Item2);
		return Tuple.Create(writable && tuple3.Item1, sb.ToString());
	}

	public static async Task<Tuple<bool, string, List<string>>> CleanGhostConnectionsAsync(bool apply)
	{
		if (OtherInteractiveUserSid() != null)
		{
			return Tuple.Create(item1: true, L("• Không kiểm tra máy in chia sẻ “ma”: CA05 đang chạy bằng tài khoản admin khác với người đang đăng nhập.", "• Ghost shared printers not checked: CA05 is running under a different admin account than the signed-in user."), new List<string>());
		}
		List<string> keys = new List<string>();
		using (RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Printers\\Connections"))
		{
			keys.AddRange(registryKey?.GetSubKeyNames() ?? new string[0]);
		}
		if (keys.Count == 0)
		{
			return Tuple.Create(item1: true, L("✓ Không có kết nối máy in chia sẻ nào.", "✓ No shared-printer connections."), new List<string>());
		}
		Tuple<int, string, string> tuple = await RunPsAsync("Get-Printer | ForEach-Object { $_.Name }", 60000);
		if (tuple.Item1 != 0)
		{
			return Tuple.Create(item1: false, L("✗ Không đọc được danh sách máy in của Windows - không dọn gì. ", "✗ Could not read Windows' printer list - nothing removed. ") + Tail(tuple.Item3, 200), new List<string>());
		}
		List<string> listedPrinterNames = (from x in tuple.Item2.Split(new char[2] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
			select x.Trim()).ToList();
		List<string> ghosts = PrinterSpoolerLogic.GhostConnections(keys, listedPrinterNames);
		if (ghosts.Count == 0)
		{
			return Tuple.Create(item1: true, L($"✓ {keys.Count} kết nối máy in chia sẻ đều hợp lệ - không có máy in “ma”.", $"✓ All {keys.Count} shared-printer connections are valid - no ghost printers."), ghosts);
		}
		StringBuilder sb = new StringBuilder(L($"Máy in chia sẻ “ma” (còn trong registry, Windows không liệt kê): {ghosts.Count}\n", $"Ghost shared printers (in the registry, not listed by Windows): {ghosts.Count}\n"));
		foreach (string item in ghosts)
		{
			sb.AppendLine("  • " + PrinterSpoolerLogic.ConnectionToUnc(item));
		}
		if (!apply)
		{
			return Tuple.Create(item1: true, sb.ToString().TrimEnd(), ghosts);
		}
		Directory.CreateDirectory(BackupDir);
		string file = Path.Combine(BackupDir, "PrinterConnections_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".reg");
		Tuple<int, string, string> tuple2 = await RunCmdAsync("reg export \"HKCU\\Printers\\Connections\" \"" + file + "\" /y", 30000);
		if (tuple2.Item1 != 0)
		{
			return Tuple.Create(item1: false, L("✗ Không sao lưu được - KHÔNG xóa. ", "✗ Backup failed - nothing removed. ") + Tail(tuple2.Item3, 200), ghosts);
		}
		bool ok = true;
		foreach (string item2 in ghosts)
		{
			try
			{
				Registry.CurrentUser.DeleteSubKeyTree("Printers\\Connections\\" + item2, throwOnMissingSubKey: false);
				sb.AppendLine(L("✓ Đã gỡ ", "✓ Removed ") + PrinterSpoolerLogic.ConnectionToUnc(item2));
			}
			catch (Exception ex)
			{
				ok = false;
				sb.AppendLine("✗ " + PrinterSpoolerLogic.ConnectionToUnc(item2) + ": " + ex.Message);
			}
		}
		Tuple<bool, string> tuple3 = await RestartSpoolerAsync();
		sb.AppendLine((tuple3.Item1 ? "✓ " : "✗ ") + L("Khởi động lại Spooler: ", "Restart Spooler: ") + tuple3.Item2);
		sb.Append(L("Sao lưu (nhấp đúp để trả lại): ", "Backup (double-click to restore): ") + file);
		return Tuple.Create(ok, sb.ToString(), ghosts);
	}

	public static async Task<Tuple<bool, string>> EnablePrintLoggingAsync()
	{
		StringBuilder sb = new StringBuilder();
		Tuple<int, string, string> w = await RunCmdAsync("wevtutil sl Microsoft-Windows-PrintService/Operational /e:true", 30000);
		sb.AppendLine((w.Item1 == 0) ? L("✓ Đã bật nhật ký PrintService/Operational - mục “Xem lỗi gần đây” sẽ có lịch sử in từ giờ", "✓ Enabled the PrintService/Operational log - “Recent errors” will have print history from now on") : (L("✗ Không bật được nhật ký in: ", "✗ Could not enable the print log: ") + Tail(w.Item2 + " " + w.Item3, 200)));
		Tuple<int, string, string> sc = await RunCmdAsync("sc.exe config PrintNotify start= demand", 30000);
		Tuple<bool, string> tuple = await Task.Run(() => StartServiceWait("PrintNotify", 15));
		sb.Append((sc.Item1 == 0 && tuple.Item1) ? L("✓ Dịch vụ PrintNotify: chạy khi cần (mặc định của Windows), đang chạy", "✓ PrintNotify service: manual start (Windows default), running") : (L("✗ PrintNotify: ", "✗ PrintNotify: ") + (tuple.Item1 ? Tail(sc.Item2 + " " + sc.Item3, 200) : tuple.Item2)));
		return Tuple.Create(w.Item1 == 0 && sc.Item1 == 0 && tuple.Item1, sb.ToString());
	}

	private static HttpClient NewDriverHttp()
	{
		HttpClient httpClient = new HttpClient(new SocketsHttpHandler
		{
			AllowAutoRedirect = false,
			AutomaticDecompression = DecompressionMethods.None,
			ConnectTimeout = TimeSpan.FromSeconds(30L)
		}, disposeHandler: true);
		httpClient.Timeout = TimeSpan.FromMinutes(30L);
		httpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "CA05-Installer/1");
		return httpClient;
	}

	public static async Task<DriverInstallResult> InstallDeviceAsync(PrinterDriver d, DetectedPrinter target, IProgress<string> progress, CancellationToken ct)
	{
		DriverInstallResult driverInstallResult = ((d == null) ? null : (await InstallPrinterDriverAsync(d, target, progress, ct).ConfigureAwait(continueOnCapturedContext: false)));
		DriverInstallResult res = driverInstallResult;
		if (ct.IsCancellationRequested || !PrinterDriverAutoPlan.ShouldTryWu(target, d != null, res?.Error ?? PrinterDriverError.Unsupported, res?.VerifyFailed ?? false))
		{
			return res ?? new DriverInstallResult
			{
				Error = PrinterDriverError.Unsupported,
				Message = L("Danh mục chưa có driver cho thiết bị này.", "The catalog has no driver for this device.")
			};
		}
		if (res != null)
		{
			progress?.Report(L("Driver danh mục không cài được — thử Windows Update…", "The catalog driver could not be installed — trying Windows Update…"));
		}
		PrinterWuDriverService.WuResult wuResult = await PrinterWuDriverService.TryInstallAsync(target, progress, ct).ConfigureAwait(continueOnCapturedContext: false);
		string text = wuResult.Message + (wuResult.RebootNeeded ? (" " + L("Cần khởi động lại máy.", "Restart required.")) : "");
		if (wuResult.Ok)
		{
			return new DriverInstallResult
			{
				Error = PrinterDriverError.None,
				ViaWindowsUpdate = true,
				RebootNeeded = wuResult.RebootNeeded,
				Downloaded = (res?.Downloaded ?? false),
				Message = text
			};
		}
		if (res == null)
		{
			return new DriverInstallResult
			{
				Error = (ct.IsCancellationRequested ? PrinterDriverError.Cancelled : PrinterDriverError.InstallFailed),
				ViaWindowsUpdate = true,
				Message = text
			};
		}
		res.Message = res.Message + " " + L("Windows Update: ", "Windows Update: ") + text;
		return res;
	}

	public static async Task<DriverInstallResult> InstallPrinterDriverAsync(PrinterDriver d, DetectedPrinter target, IProgress<string> progress, CancellationToken ct)
	{
		DriverInstallResult res = null;
		bool scanner = PrinterDriverAutoPlan.ForScanner(d, target);
		try
		{
			if (d != null && ElevationService.IsElevated && !scanner)
			{
				await PrepareDriverInstallAsync(progress, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			res = await InstallOnceAsync(d, target, progress, ct).ConfigureAwait(continueOnCapturedContext: false);
			PrinterDriverCatalog.RetryKind retry = ((!res.VerifyFailed) ? PrinterDriverCatalog.RetryAfter(res.Error, res.ExitCode, PrinterDriverCatalogService.Fixes) : PrinterDriverCatalog.RetryKind.None);
			if (scanner && retry == PrinterDriverCatalog.RetryKind.RepairThenRetry)
			{
				retry = PrinterDriverCatalog.RetryKind.Retry;
			}
			if (retry == PrinterDriverCatalog.RetryKind.None || ct.IsCancellationRequested)
			{
				if (res.Error == PrinterDriverError.InstallFailed && PrinterDriverCatalog.IsSignatureBlockExit(res.ExitCode))
				{
					DriverInstallResult driverInstallResult = res;
					driverInstallResult.Message = driverInstallResult.Message + " " + GetWuDriverBlockReason();
				}
				return res;
			}
			string first = res.Message;
			switch (retry)
			{
			case PrinterDriverCatalog.RetryKind.RepairThenRetry:
				progress?.Report(L("Cài lỗi — đang tự sửa (Print Spooler, thành phần in của Windows, mscms.dll, driver cũ cùng tên bị xung đột) rồi cài lại…", "Install failed — repairing (Print Spooler, Windows print components, mscms.dll, conflicting old driver of the same name), then retrying…"));
				await FixDriverInstallAsync(d.InfDriverNames).ConfigureAwait(continueOnCapturedContext: false);
				break;
			case PrinterDriverCatalog.RetryKind.WaitMsiThenRetry:
				progress?.Report(L("Windows Installer đang bận — chờ bản cài khác xong rồi cài lại…", "Windows Installer is busy — waiting for the other install, then retrying…"));
				await WaitMsiIdleAsync(TimeSpan.FromMinutes(10L), ct).ConfigureAwait(continueOnCapturedContext: false);
				break;
			default:
				if (res.Error == PrinterDriverError.Network)
				{
					progress?.Report(L("Lỗi mạng — đang thử tải lại…", "Network error — retrying the download…"));
				}
				else
				{
					progress?.Report(L("Cài lỗi — đang thử cài lại…", "Install failed — retrying…"));
				}
				break;
			}
			bool downloadedBefore = res.Downloaded;
			res = await InstallOnceAsync(d, target, progress, ct).ConfigureAwait(continueOnCapturedContext: false);
			res.Downloaded |= downloadedBefore;
			if (res.Ok)
			{
				DriverInstallResult driverInstallResult2 = res;
				driverInstallResult2.Message = driverInstallResult2.Message + " " + L("(đã tự sửa lỗi rồi cài lại)", "(repaired automatically, then retried)");
			}
			else if (res.Error != PrinterDriverError.Cancelled)
			{
				string wuDriverBlockReason = GetWuDriverBlockReason();
				res.Message = ((retry == PrinterDriverCatalog.RetryKind.RepairThenRetry) ? L($"Không cài được {d.Title}: {res.Message} Đã tự sửa Spooler / thành phần in / mscms.dll / driver cũ xung đột và cài lại 1 lần nhưng vẫn lỗi (lần đầu: {first}).", $"Could not install {d.Title}: {res.Message} Repaired Spooler / print components / mscms.dll / conflicting old driver and retried once, still failing (first try: {first}).") : L($"Không cài được {d.Title}: {res.Message} Đã thử lại 1 lần nhưng vẫn lỗi (lần đầu: {first}).", $"Could not install {d.Title}: {res.Message} Retried once, still failing (first try: {first}).")) + (string.IsNullOrWhiteSpace(wuDriverBlockReason) ? "" : (" " + wuDriverBlockReason)) + (WindowsInstallEnvironment.RebootPendingNow() ? (" " + L("Máy đang chờ khởi động lại — cần khởi động lại trước khi cài.", "This PC has a pending restart — restart before installing.")) : "") + " " + L("Thử: khởi động lại máy rồi bấm cài lại, hoặc chạy Máy in › Sửa tất cả.", "Try: restart the PC and install again, or run Printers › Fix all.");
			}
			return res;
		}
		finally
		{
			if (d != null && res != null && res.Error != PrinterDriverError.Cancelled && res.Error != PrinterDriverError.NotElevated)
			{
				AppTelemetryService.TrackPrinterDriver(d.Id, res.Downloaded, res.FromMirror, res.Ok);
			}
		}
	}

	private static async Task PrepareDriverInstallAsync(IProgress<string> progress, CancellationToken ct)
	{
		progress?.Report(L("Đang chuẩn bị (Print Spooler, mscms.dll)…", "Preparing (Print Spooler, mscms.dll)…"));
		await SetSpoolerAutomaticAsync().ConfigureAwait(continueOnCapturedContext: false);
		await StartSpoolerAsync().ConfigureAwait(continueOnCapturedContext: false);
		if (MscmsMissing())
		{
			await Task.Run((Func<Tuple<bool, string>>)CopyMscmsToDriverFolders).ConfigureAwait(continueOnCapturedContext: false);
		}
		if (new WindowsInstallEnvironment().MsiBusy())
		{
			progress?.Report(L("Đang chờ bản cài khác của Windows xong…", "Waiting for another Windows install to finish…"));
			await WaitMsiIdleAsync(TimeSpan.FromMinutes(5L), ct).ConfigureAwait(continueOnCapturedContext: false);
		}
	}

	private static async Task<DriverInstallResult> InstallOnceAsync(PrinterDriver d, DetectedPrinter target, IProgress<string> progress, CancellationToken ct)
	{
		DriverInstallResult res = new DriverInstallResult();
		if (d == null)
		{
			res.Error = PrinterDriverError.Unsupported;
			res.Message = PrinterDriverCatalog.ErrorText(res.Error);
			return res;
		}
		if (!ElevationService.IsElevated)
		{
			res.Error = PrinterDriverError.NotElevated;
			res.Message = PrinterDriverCatalog.ErrorText(res.Error);
			return res;
		}
		string work = Path.Combine(AdminWorkDir.Under("printer-driver"), Guid.NewGuid().ToString("N"));
		bool downloaded = false;
		bool viaInf = false;
		if (InstallGate.CurrentCount == 0)
		{
			progress?.Report(L("Đang chờ lượt cài driver khác xong…", "Waiting for another driver install to finish…"));
		}
		try
		{
			await InstallGate.WaitAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OperationCanceledException)
		{
			return Fail(res, PrinterDriverError.Cancelled, "cancel");
		}
		try
		{
			if (!AdminWorkDir.Ensure(Path.GetDirectoryName(work)) || !AdminWorkDir.CreateFresh(work))
			{
				return Fail(res, PrinterDriverError.InstallFailed, "work dir not admin-only: " + work);
			}
			string text = null;
			if (d.Resolve != null && d.Resolve.Type == "direct")
			{
				text = (SoftwareCatalogParser.HostAllowed(d.Resolve.Page, d.Resolve.FileHosts) ? d.Resolve.Page : "");
			}
			else if (d.Resolve != null)
			{
				progress?.Report(L("Đang tìm link tải trên trang hãng…", "Finding the download link on the vendor page…"));
				List<string> pageHosts = new List<string> { new Uri(d.Resolve.Page).IdnHost };
				(PrinterDriverError, string) tuple = await PrinterDriverCatalog.GetPageAsync(DriverHttp, d.Resolve.Page, pageHosts, ct).ConfigureAwait(continueOnCapturedContext: false);
				PrinterDriverError item = tuple.Item1;
				string item2 = tuple.Item2;
				text = ((item == PrinterDriverError.None) ? PrinterDriverCatalog.ExtractResolvedLink(item2, d.Resolve.Page, d.Resolve.FileHosts, d.Resolve.Want) : "");
				string next = ((item == PrinterDriverError.None && text.Length == 0) ? PrinterDriverCatalog.NextResolvePage(item2, d.Resolve.Page, d.Resolve.Want) : "");
				if (next.Length > 0)
				{
					(PrinterDriverError, string) tuple2 = await PrinterDriverCatalog.GetPageAsync(DriverHttp, next, pageHosts, ct).ConfigureAwait(continueOnCapturedContext: false);
					item = tuple2.Item1;
					item2 = tuple2.Item2;
					text = ((item == PrinterDriverError.None) ? PrinterDriverCatalog.ExtractResolvedLink(item2, next, d.Resolve.FileHosts, d.Resolve.Want) : "");
				}
				if (text.Length == 0 && d.MirrorUrl.Length == 0)
				{
					return Fail(res, (item == PrinterDriverError.None) ? PrinterDriverError.NoLink : item, "resolve " + d.Id);
				}
			}
			string text2 = ((d.Kind == "zip_inf") ? ".zip" : ".exe");
			string file = Path.Combine(work, "driver" + text2);
			PrinterDriverError printerDriverError = PrinterDriverError.NoLink;
			foreach (var (next, hosts, mirror) in PrinterDriverCatalog.Sources(d, text))
			{
				progress?.Report(mirror ? L("Tải từ máy chủ CA05 (dự phòng)…", "Downloading from the CA05 server (fallback)…") : L("Đang tải driver từ trang hãng…", "Downloading the driver from the vendor…"));
				try
				{
					File.Delete(file);
				}
				catch (IOException)
				{
				}
				Progress<double> progress2 = new Progress<double>((double p) =>
				{
					progress?.Report(L($"Đang tải… {p * 100.0:0}%", $"Downloading… {p * 100.0:0}%"));
				});
				printerDriverError = await PrinterDriverCatalog.DownloadAsync(DriverHttp, next, hosts, file, PrinterDriverCatalog.PinApplies(d, mirror) ? d.Size : 0, progress2, ct).ConfigureAwait(continueOnCapturedContext: false);
				Diag.Log("PrinterDriver", "Info", $"download {d.Id} {(mirror ? "mirror" : "vendor")} {next}: {printerDriverError}");
				res.FromMirror = mirror;
				if (printerDriverError == PrinterDriverError.None || !PrinterDriverCatalog.ShouldTryMirror(printerDriverError))
				{
					break;
				}
			}
			if (printerDriverError != PrinterDriverError.None)
			{
				return Fail(res, printerDriverError, "download " + d.Id);
			}
			downloaded = true;
			progress?.Report(L("Đang kiểm tra chữ ký và mã SHA-256…", "Checking signature and SHA-256…"));
			using (FileStream locked = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
			{
				string text3 = Convert.ToHexString(SHA256.HashData(locked)).ToLowerInvariant();
				SignatureCheck signatureCheck = (d.NeedsSigner ? new WindowsInstallHost().CheckSignature(file) : null);
				printerDriverError = PrinterDriverCatalog.CheckFile(d, text3, locked.Length, signatureCheck, res.FromMirror);
				if (printerDriverError != PrinterDriverError.None)
				{
					Diag.Log("PrinterDriver", "Warn", $"gate {d.Id}: {printerDriverError} sha={text3} signer={signatureCheck?.Subject}");
					return Fail(res, printerDriverError, "gate " + d.Id);
				}
				PackageStep step = await RunPackageAsync(d, file, locked, work, progress, ct).ConfigureAwait(continueOnCapturedContext: false);
				if (step.Err != PrinterDriverError.None)
				{
					return Fail(res, step.Err, "package " + d.Id);
				}
				if (step.Code == int.MinValue)
				{
					return Fail(res, PrinterDriverError.Cancelled, "cancel");
				}
				if (step.Code == -2147483647)
				{
					return Fail(res, PrinterDriverError.InstallFailed, "timeout", L($"Bộ cài chạy quá {InteractiveTimeout.TotalMinutes:0} phút — đã dừng.", $"The installer ran longer than {InteractiveTimeout.TotalMinutes:0} minutes — stopped."));
				}
				if (step.InfDir != null)
				{
					viaInf = true;
					progress?.Report(L("Đang nạp driver vào Windows (pnputil)…", "Adding the driver to Windows (pnputil)…"));
					PackageStep packageStep = step;
					packageStep.Code = await PnpAddDriverAsync(d.Id, step.InfDir).ConfigureAwait(continueOnCapturedContext: false);
					if (step.Code == 259)
					{
						step.Code = 0;
					}
				}
				res.RebootNeeded = PrinterInstallerSniff.RebootCode(step.Code);
				if (step.Code != 0 && !res.RebootNeeded)
				{
					res.ExitCode = step.Code;
					return Fail(res, PrinterDriverError.InstallFailed, (viaInf ? "pnputil " : "exe exit ") + step.Code, InstallExitText(step.Code));
				}
			}
			if (PrinterDriverAutoPlan.ForScanner(d, target))
			{
				progress?.Report(L("Đang quét lại thiết bị và kiểm tra máy scan…", "Re-scanning devices and checking the scanner…"));
				if (await ScanDevicesAndReadProblemAsync(target?.PnpId).ConfigureAwait(continueOnCapturedContext: false) == 28)
				{
					res.VerifyFailed = true;
					return Fail(res, PrinterDriverError.InstallFailed, "verify code 28", L("Đã chạy bộ cài " + d.Title + " nhưng máy scan vẫn chưa có driver (Code 28).", "Ran the " + d.Title + " installer but the scanner still has no driver (Code 28)."));
				}
			}
			var (flag, text4) = await AttachDriverAsync(d, target).ConfigureAwait(continueOnCapturedContext: false);
			if (!flag & viaInf)
			{
				return Fail(res, PrinterDriverError.InstallFailed, "verify printer driver", text4);
			}
			res.Error = PrinterDriverError.None;
			string value = (res.FromMirror ? L("nguồn: máy chủ CA05", "source: CA05 server") : L("nguồn: trang hãng", "source: vendor"));
			res.Message = L($"Đã cài {d.Title} ({value}).", $"Installed {d.Title} ({value}).") + ((text4.Length > 0) ? (" " + text4) : "") + (res.RebootNeeded ? (" " + L("Cần khởi động lại máy.", "Restart required.")) : "");
			Diag.Log("PrinterDriver", "Info", $"installed {d.Id} mirror={res.FromMirror} reboot={res.RebootNeeded}");
			return res;
		}
		catch (OperationCanceledException)
		{
			return Fail(res, PrinterDriverError.Cancelled, "cancel");
		}
		catch (Exception ex4) when (ex4 is IOException || ex4 is UnauthorizedAccessException || ex4 is HttpRequestException || ex4 is Win32Exception)
		{
			Diag.Log("PrinterDriver", "Warn", "install " + d.Id + ": " + Diag.Reason(ex4), ex4);
			return Fail(res, PrinterDriverError.InstallFailed, ex4.Message, L("Lỗi: ", "Error: ") + ex4.Message);
		}
		finally
		{
			res.Downloaded = downloaded;
			DeleteWorkDir(work);
			InstallGate.Release();
		}
	}

	private static void DeleteWorkDir(string work)
	{
		for (int i = 0; i < 3; i++)
		{
			try
			{
				if (Directory.Exists(work))
				{
					Directory.Delete(work, recursive: true);
				}
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
			{
				if (i == 2)
				{
					Diag.Silent("PrinterDriver.Cleanup", ex);
				}
				else
				{
					Thread.Sleep(2000);
				}
				continue;
			}
			break;
		}
		try
		{
			string directoryName = Path.GetDirectoryName(work);
			if (!Directory.Exists(directoryName))
			{
				return;
			}
			foreach (string item in Directory.EnumerateDirectories(directoryName))
			{
				if (Directory.GetCreationTimeUtc(item) < DateTime.UtcNow.AddDays(-1.0))
				{
					try
					{
						Directory.Delete(item, recursive: true);
					}
					catch (Exception ex2) when (ex2 is IOException || ex2 is UnauthorizedAccessException)
					{
					}
				}
			}
		}
		catch (Exception ex3) when (ex3 is IOException || ex3 is UnauthorizedAccessException)
		{
			Diag.Silent("PrinterDriver.Cleanup", ex3);
		}
	}

	private static async Task<PackageStep> RunPackageAsync(PrinterDriver d, string file, FileStream locked, string work, IProgress<string> progress, CancellationToken ct)
	{
		PackageStep step = new PackageStep();
		string dir = Path.Combine(work, "x");
		PackageStep packageStep;
		if (d.Kind == "zip_inf" || d.Kind == "exe_sfx_inf")
		{
			Directory.CreateDirectory(dir);
			progress?.Report(L("Đang giải nén gói driver…", "Extracting the driver package…"));
			step.Err = PrinterDriverCatalog.ExtractZip(file, dir);
			if (step.Err == PrinterDriverError.UnsafeArchive && d.Kind == "exe_sfx_inf")
			{
				string text = (d.SilentArgs.Contains("{dir}") ? d.SilentArgs.Replace("{dir}", dir) : PrinterInstallerSniff.SfxExtractArgs(PrinterInstallerSniff.Detect(locked), dir));
				if (text == null)
				{
					step.Err = PrinterDriverError.Unsupported;
					return step;
				}
				packageStep = step;
				packageStep.Code = await RunInstallerAsync(file, text, work, SilentTimeout, ct).ConfigureAwait(continueOnCapturedContext: false);
				if (step.Code == int.MinValue || step.Code == -2147483647)
				{
					step.Err = PrinterDriverError.None;
					return step;
				}
				step.Code = 0;
				step.Err = ((!HasInf(dir)) ? PrinterDriverError.NoInf : PrinterDriverError.None);
			}
			if (step.Err == PrinterDriverError.None)
			{
				step.InfDir = dir;
			}
			return step;
		}
		if (d.SilentArgs.Length > 0)
		{
			packageStep = step;
			packageStep.Code = await RunSilentThenInteractiveAsync((Exe: file, Args: d.SilentArgs), (Exe: file, Args: ""), work, progress, ct).ConfigureAwait(continueOnCapturedContext: false);
			return step;
		}
		PrinterInstallerSniff.Family fam = PrinterInstallerSniff.Detect(locked);
		Diag.Log("PrinterDriver", "Info", $"sniff {d.Id}: {fam}");
		if (PrinterInstallerSniff.IsSfx(fam))
		{
			Directory.CreateDirectory(dir);
			progress?.Report(L("Đang giải nén gói driver…", "Extracting the driver package…"));
			bool flag;
			if (fam == PrinterInstallerSniff.Family.ZipSfx)
			{
				PrinterDriverError printerDriverError = PrinterDriverCatalog.ExtractZip(file, dir);
				flag = printerDriverError == PrinterDriverError.None || printerDriverError == PrinterDriverError.NoInf;
			}
			else
			{
				int num = await RunInstallerAsync(file, PrinterInstallerSniff.SfxExtractArgs(fam, dir), work, SilentTimeout, ct).ConfigureAwait(continueOnCapturedContext: false);
				switch (num)
				{
				case int.MinValue:
					step.Code = num;
					return step;
				default:
					if (!Directory.EnumerateFileSystemEntries(dir).Any())
					{
						step.Code = num;
						return step;
					}
					break;
				case -2147483647:
					break;
				}
				flag = num == 0;
			}
			if (flag && HasInf(dir))
			{
				step.InfDir = dir;
				return step;
			}
			string text2 = (flag ? PrinterInstallerSniff.FindInnerInstaller(from f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
				select Path.GetRelativePath(dir, f)) : null);
			if (text2 != null)
			{
				string text3 = Path.Combine(dir, text2);
				PrinterInstallerSniff.Family family = PrinterInstallerSniff.Detect(text3);
				if (PrinterInstallerSniff.IsSfx(family))
				{
					family = PrinterInstallerSniff.Family.Unknown;
				}
				Diag.Log("PrinterDriver", "Info", $"sniff inner {d.Id}: {text2} {family}");
				packageStep = step;
				packageStep.Code = await RunFamilyAsync(family, text3, Path.GetDirectoryName(text3), progress, ct).ConfigureAwait(continueOnCapturedContext: false);
				return step;
			}
			fam = PrinterInstallerSniff.Family.Unknown;
		}
		if (fam == PrinterInstallerSniff.Family.Msi)
		{
			string msi = Path.Combine(work, "driver.msi");
			using (FileStream dst = new FileStream(msi, FileMode.CreateNew, FileAccess.Write, FileShare.None))
			{
				locked.Position = 0L;
				await locked.CopyToAsync(dst, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			locked.Position = 0L;
			using (new FileStream(msi, FileMode.Open, FileAccess.Read, FileShare.Read))
			{
				packageStep = step;
				packageStep.Code = await RunFamilyAsync(fam, msi, work, progress, ct).ConfigureAwait(continueOnCapturedContext: false);
				return step;
			}
		}
		packageStep = step;
		packageStep.Code = await RunFamilyAsync(fam, file, work, progress, ct).ConfigureAwait(continueOnCapturedContext: false);
		return step;
	}

	private static bool HasInf(string dir)
	{
		if (Directory.Exists(dir))
		{
			return Directory.EnumerateFiles(dir, "*.inf", SearchOption.AllDirectories).Any();
		}
		return false;
	}

	private static Task<int> RunFamilyAsync(PrinterInstallerSniff.Family fam, string file, string workDir, IProgress<string> progress, CancellationToken ct)
	{
		(string, string)? tuple = PrinterInstallerSniff.Silent(fam, file, Msiexec);
		(string, string) ui = PrinterInstallerSniff.Interactive(fam, file, Msiexec);
		if (!tuple.HasValue)
		{
			return RunInteractiveAsync(ui, workDir, progress, ct);
		}
		progress?.Report(L("Đang cài driver (chạy ngầm, " + PrinterInstallerSniff.Name(fam) + ")…", "Installing the driver (silent, " + PrinterInstallerSniff.Name(fam) + ")…"));
		return RunSilentThenInteractiveAsync(tuple.Value, ui, workDir, progress, ct);
	}

	private static async Task<int> RunSilentThenInteractiveAsync((string Exe, string Args) silent, (string Exe, string Args) ui, string workDir, IProgress<string> progress, CancellationToken ct)
	{
		progress?.Report(L("Đang cài driver (chạy ngầm)…", "Installing the driver (silent)…"));
		int num = await RunInstallerAsync(silent.Exe, silent.Args, workDir, SilentTimeout, ct).ConfigureAwait(continueOnCapturedContext: false);
		Diag.Log("PrinterDriver", "Info", "silent exit " + num);
		if (!PrinterInstallerSniff.RetryInteractive(num))
		{
			return num;
		}
		progress?.Report((num == -2147483647) ? L("Cài ngầm treo quá hạn — mở bộ cài có giao diện…", "Silent install timed out — opening the installer window…") : L($"Cài ngầm không thành công (mã {num}) — mở bộ cài có giao diện…", $"Silent install failed (code {num}) — opening the installer window…"));
		return await RunInteractiveAsync(ui, workDir, null, ct).ConfigureAwait(continueOnCapturedContext: false);
	}

	private static Task<int> RunInteractiveAsync((string Exe, string Args) ui, string workDir, IProgress<string> progress, CancellationToken ct)
	{
		progress?.Report(L("Đã mở bộ cài của hãng — bấm theo hướng dẫn trên bộ cài.", "Vendor installer opened — follow its steps."));
		return RunInstallerAsync(ui.Exe, ui.Args, workDir, InteractiveTimeout, ct);
	}

	private static async Task<int> PnpAddDriverAsync(string id, string dir)
	{
		string text = (await RunPsAsync("$pn = Join-Path $env:SystemRoot 'Sysnative\\pnputil.exe'; if (-not (Test-Path $pn)) { $pn = Join-Path $env:SystemRoot 'System32\\pnputil.exe' }\n$o = & $pn /add-driver (Join-Path " + PsQ(dir) + " '*.inf') /subdirs /install 2>&1 | Out-String\nWrite-Output $o; Write-Output ('EXIT:' + $LASTEXITCODE)", 600000).ConfigureAwait(continueOnCapturedContext: false)).Item2 ?? "";
		int num = ExitLine(text);
		Diag.Log("PrinterDriver", "Info", $"pnputil {id}: exit {num} " + Tail(text, 400));
		return num;
	}

	private static int ExitLine(string outp, string tag = "EXIT:")
	{
		if (!int.TryParse((from l in (outp ?? "").Split('\n')
			select l.Trim()).LastOrDefault((string l) => l.StartsWith(tag, StringComparison.Ordinal))?.Substring(tag.Length), out var result))
		{
			return -1;
		}
		return result;
	}

	private static async Task<int> ScanDevicesAndReadProblemAsync(string instanceId)
	{
		bool idOk = !string.IsNullOrWhiteSpace(instanceId) && instanceId.IndexOfAny(new char[5] { '"', '\'', '`', '\r', '\n' }) < 0;
		Tuple<int, string, string> tuple = await RunPsAsync("$pn = Join-Path $env:SystemRoot 'Sysnative\\pnputil.exe'; if (-not (Test-Path $pn)) { $pn = Join-Path $env:SystemRoot 'System32\\pnputil.exe' }\n& $pn /scan-devices 2>&1 | Out-Null\n" + (idOk ? ("Start-Sleep -Seconds 3\n$d = Get-PnpDevice -InstanceId " + PsQ(instanceId) + " -ErrorAction SilentlyContinue\nif ($d) { Write-Output ('CM:' + [int]$d.ConfigManagerErrorCode) }\n") : "") + "'END'", 180000).ConfigureAwait(continueOnCapturedContext: false);
		int num = (idOk ? ExitLine(tuple.Item2, "CM:") : (-1));
		Diag.Log("PrinterDriver", "Info", $"scanner verify {instanceId}: CM {num}");
		return num;
	}

	public static async Task<Tuple<bool, string>> ResetPnpDeviceAsync(string instanceId)
	{
		if (!ElevationService.IsElevated)
		{
			return Tuple.Create(item1: false, PrinterDriverCatalog.ErrorText(PrinterDriverError.NotElevated));
		}
		if (string.IsNullOrWhiteSpace(instanceId) || instanceId.IndexOfAny(new char[5] { '"', '\'', '`', '\r', '\n' }) >= 0)
		{
			return Tuple.Create(item1: false, L("Mã thiết bị không hợp lệ.", "Invalid device ID."));
		}
		string text = (await RunPsAsync("$pn = Join-Path $env:SystemRoot 'Sysnative\\pnputil.exe'; if (-not (Test-Path $pn)) { $pn = Join-Path $env:SystemRoot 'System32\\pnputil.exe' }\n$o = & $pn /remove-device " + PsQ(instanceId) + " 2>&1 | Out-String; $r = $LASTEXITCODE\n$o += & $pn /scan-devices 2>&1 | Out-String\nWrite-Output $o; Write-Output ('EXIT:' + $r)", 180000).ConfigureAwait(continueOnCapturedContext: false)).Item2 ?? "";
		int num = (int.TryParse((from l in text.Split('\n')
			select l.Trim()).LastOrDefault((string l) => l.StartsWith("EXIT:", StringComparison.Ordinal))?.Substring(5), out var result) ? result : (-1));
		Diag.Log("PrinterDriver", "Info", $"reset device {instanceId}: exit {num} " + Tail(text, 400));
		return (num == 0 || num == 3010) ? Tuple.Create(item1: true, L("Đã gỡ và quét lại thiết bị.", "Removed and re-scanned the device.")) : Tuple.Create(item1: false, L($"Gỡ / quét lại thiết bị không thành công (mã {num}).", $"Could not remove / re-scan the device (code {num})."));
	}

	private static string InstallExitText(int code)
	{
		string text = "0x" + code.ToString("X8");
		PrinterFixRule printerFixRule = PrinterDriverCatalog.FixFor(PrinterDriverCatalogService.Fixes, code);
		if (printerFixRule != null && printerFixRule.Vi.Length > 0 && printerFixRule.En.Length > 0)
		{
			return L(printerFixRule.Vi, printerFixRule.En) + ((printerFixRule.HintVi.Length > 0 && printerFixRule.HintEn.Length > 0) ? (" " + L(printerFixRule.HintVi, printerFixRule.HintEn)) : "") + " (" + text + ")";
		}
		switch (code)
		{
		case 1618:
			return L("Windows Installer đang bận với bản cài khác (mã 1618).", "Windows Installer is busy with another install (code 1618).");
		case 1223:
		case 1602:
			return L($"Bộ cài bị huỷ (mã {code}).", $"The installer was cancelled (code {code}).");
		case 1603:
			return L("Bộ cài lỗi nghiêm trọng (mã 1603) — thường do driver cũ xung đột hoặc máy đang chờ khởi động lại.", "Fatal installer error (code 1603) — usually a conflicting old driver or a pending restart.");
		case 5:
			return L("Bị từ chối quyền khi cài (mã 5).", "Access denied during install (code 5).");
		default:
			if (PrinterDriverCatalog.IsSignatureBlockExit(code))
			{
				return L("Windows chặn driver (chữ ký / chính sách, mã " + text + ").", "Windows blocked the driver (signature / policy, code " + text + ").");
			}
			return L($"Bộ cài thoát mã {code} ({text}).", $"Installer exited with code {code} ({text}).");
		}
	}

	private static async Task<bool> WaitMsiIdleAsync(TimeSpan max, CancellationToken ct)
	{
		WindowsInstallEnvironment env = new WindowsInstallEnvironment();
		DateTime until = DateTime.UtcNow + max;
		while (env.MsiBusy())
		{
			if (DateTime.UtcNow > until || ct.IsCancellationRequested)
			{
				return false;
			}
			await Task.Delay(3000, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		return true;
	}

	private static DriverInstallResult Fail(DriverInstallResult r, PrinterDriverError e, string log, string message = null)
	{
		r.Error = e;
		r.Message = message ?? PrinterDriverCatalog.ErrorText(e);
		Diag.Log("PrinterDriver", "Info", "fail: " + e.ToString() + " " + log);
		return r;
	}

	private static async Task<int> RunInstallerAsync(string file, string args, string workDir, TimeSpan timeout, CancellationToken ct)
	{
		if (ct.IsCancellationRequested)
		{
			return int.MinValue;
		}
		ProcessStartInfo startInfo = new ProcessStartInfo(file, args ?? "")
		{
			UseShellExecute = true,
			WorkingDirectory = workDir
		};
		using Process p = Process.Start(startInfo);
		if (p == null)
		{
			return -1;
		}
		using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		cts.CancelAfter(timeout);
		try
		{
			await p.WaitForExitAsync(cts.Token).ConfigureAwait(continueOnCapturedContext: false);
			return p.ExitCode;
		}
		catch (OperationCanceledException)
		{
			try
			{
				p.Kill(entireProcessTree: true);
			}
			catch (Exception ex2) when (ex2 is InvalidOperationException || ex2 is Win32Exception)
			{
			}
			return ct.IsCancellationRequested ? int.MinValue : (-2147483647);
		}
	}

	private static async Task<(bool Registered, string Message)> AttachDriverAsync(PrinterDriver d, DetectedPrinter t)
	{
		if (!PrinterDriverAutoPlan.AttachesQueue(d, t))
		{
			return (Registered: true, Message: "");
		}
		string text = (from l in ((await RunPsAsync("$names = @(" + string.Join(",", d.InfDriverNames.Select(PsQ)) + ")\nforeach ($n in $names) { try { if (-not (Get-PrinterDriver -Name $n -ErrorAction SilentlyContinue)) { Add-PrinterDriver -Name $n -ErrorAction Stop }; Write-Output ('OK:' + $n); break } catch { } }\n'END'", 240000).ConfigureAwait(continueOnCapturedContext: false)).Item2 ?? "").Split('\n')
			select l.Trim()).FirstOrDefault((string l) => l.StartsWith("OK:", StringComparison.Ordinal))?.Substring(3).Trim();
		if (string.IsNullOrEmpty(text))
		{
			return (Registered: false, Message: L("Chưa đăng ký được tên driver máy in (Add-PrinterDriver).", "Could not register the printer driver name (Add-PrinterDriver)."));
		}
		return (Registered: true, Message: await AttachQueueAsync(text, t).ConfigureAwait(continueOnCapturedContext: false));
	}

	private static async Task<string> AttachQueueAsync(string drv, DetectedPrinter t)
	{
		if (t == null)
		{
			return L("Driver “" + drv + "” đã sẵn sàng.", "Driver “" + drv + "” is ready.");
		}
		if (t.QueueName.Length > 0)
		{
			if (string.Equals(t.CurrentDriver, drv, StringComparison.OrdinalIgnoreCase))
			{
				return L("Máy in “" + t.QueueName + "” đã dùng driver này.", "Printer “" + t.QueueName + "” already uses this driver.");
			}
			Tuple<int, string, string> tuple = await RunPsAsync("Set-Printer -Name " + PsQ(t.QueueName) + " -DriverName " + PsQ(drv) + "\n'ok'", 120000).ConfigureAwait(continueOnCapturedContext: false);
			return (tuple.Item1 == 0) ? L("Đã gắn driver vào máy in “" + t.QueueName + "”.", "Driver attached to printer “" + t.QueueName + "”.") : (L("Chưa gắn được driver vào “" + t.QueueName + "”: ", "Could not attach the driver to “" + t.QueueName + "”: ") + Tail((tuple.Item3.Length > 0) ? tuple.Item3 : tuple.Item2, 200));
		}
		if (t.Ip.Length > 0 && (t.Raw9100 || t.Lpd515))
		{
			List<PrinterNetScanLogic.ExistingQueue> source = await GetExistingQueuesForNetScanAsync().ConfigureAwait(continueOnCapturedContext: false);
			return (await InstallNetworkPrinterAsync(new NetInstallRequest
			{
				Ip = t.Ip,
				Manufacturer = t.Brand,
				Model = t.Model,
				Raw9100 = t.Raw9100,
				Ipp631 = false,
				Lpd515 = t.Lpd515,
				Wsd = t.Wsd,
				IppPath = t.IppPath,
				QueueName = PrinterNetScanLogic.QueueName(t.Brand, t.Model, t.Ip, source.Select((PrinterNetScanLogic.ExistingQueue q) => q.Name)),
				Plan = new PrinterNetScanLogic.DriverPlan
				{
					Kind = PrinterNetScanLogic.DriverPlanKind.Installed,
					InstalledMatches = new List<string> { drv },
					Label = drv
				}
			}).ConfigureAwait(continueOnCapturedContext: false)).Message;
		}
		return L("Driver “" + drv + "” đã sẵn sàng — Windows tự tạo máy in khi cắm USB.", "Driver “" + drv + "” is ready — Windows creates the printer when USB is connected.");
	}
}
