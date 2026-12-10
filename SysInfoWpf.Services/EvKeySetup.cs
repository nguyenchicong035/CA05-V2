using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using SysInfoWpf.Services.Phien5;
using SysInfoWpf.Services.SoftwareCenter;

namespace SysInfoWpf.Services;

internal static class EvKeySetup
{
	public sealed class Env
	{
		public string ProgramDir = "";

		public string[] ShortcutDirs = Array.Empty<string>();

		public Func<bool> StopRunning = () => false;

		public Action<string, string> CreateShortcut = (string lnk, string exe) =>
		{
		};

		public Func<string, bool> RegisterTask = (string xml) => false;

		public Func<bool> RunTask = () => false;

		public Action DeleteTask = () =>
		{
		};

		public Action<string> Launch = (string exe) =>
		{
		};

		public Action<string, string> WriteArp = (string exe, string version) =>
		{
		};

		public Action DeleteArp = () =>
		{
		};
	}

	public readonly record struct Outcome(bool Ok, string Vi, string En, string Dir);

	private const string ArpKey = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\EVKey";

	private const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

	public const string Slug = "evkey";

	public const string TaskName = "EVKey - Vietnamese Keyboard";

	public const string UninstallArg = "--evkey-uninstall";

	private const string SettingFile = "setting.tree";

	private const string LinkName = "EVKey.lnk";

	private static readonly string[] ExeNames = new string[3] { "EVKey64.exe", "EVKeyArm64.exe", "EVKey32.exe" };

	private const string DefaultTree = "# EVKey tree storage\r\nauto_cs{\r\n}\r\nblacklist{\r\n}\r\noff_vn{\r\n}\r\non_vn{\r\n}\r\nsetting{\r\n  AMarcro=1\r\n  AResKey=0\r\n  AUpdate=1\r\n  AUpper=0\r\n  AutoStart=1\r\n  CASF1=1\r\n  CASF10=1\r\n  CASF11=1\r\n  CASF12=1\r\n  CASF2=1\r\n  CASF3=1\r\n  CASF4=1\r\n  CASF5=1\r\n  CASF6=1\r\n  CASF7=1\r\n  CASF8=1\r\n  CASF9=1\r\n  CConvert=1\r\n  CSuggestion=1\r\n  CSuggestion2=0\r\n  CTIcon=0\r\n  CUnicode=0\r\n  Codec=0\r\n  DefSound=1\r\n  DisFOK=0\r\n  EApp=0\r\n  EBColor=4294934528\r\n  EColor=4294638330\r\n  EMacro=1\r\n  FKey=7\r\n  FMark=1\r\n  GMode=0\r\n  ICCharset=0\r\n  InputMech=0\r\n  Lang=1\r\n  NPCAM=0\r\n  NSound=1\r\n  OCCharset=1\r\n  RAdmin=1\r\n  RKey=1073741825\r\n  RemoveTone=0\r\n  SBrowser=0\r\n  SCheck=1\r\n  SCodec=10\r\n  SConso=0\r\n  SGui=0\r\n  SInput=0\r\n  SKey=3\r\n  SMetro=0\r\n  SModern=1\r\n  SSKey=1\r\n  ThemeColor=0\r\n  ToCapEachWord=0\r\n  ToLower=0\r\n  ToSenCase=0\r\n  ToUpper=0\r\n  Type=1\r\n  UseIME=0\r\n  UseSpCase=0\r\n  VBColor=4286578943\r\n  VColor=4294638330\r\n}\r\nspecial_cases{\r\n}\r\nuser_method_input{\r\n}\r\n";

	public const string ArpKeyPath = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\EVKey";

	private static readonly Regex OwnCmdArgs = new Regex("^/d (?:/s )?/c \"?.*\\(if exist \"(?<dir>[^\"]+)\\\\EVKey64\\.exe\" rd /s /q", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex OwnCmdLinks = new Regex(" & del /f /q \"(?<lnk>[^\"]+)\"", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public static byte[] DefaultSettingTree => Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("# EVKey tree storage\r\nauto_cs{\r\n}\r\nblacklist{\r\n}\r\noff_vn{\r\n}\r\non_vn{\r\n}\r\nsetting{\r\n  AMarcro=1\r\n  AResKey=0\r\n  AUpdate=1\r\n  AUpper=0\r\n  AutoStart=1\r\n  CASF1=1\r\n  CASF10=1\r\n  CASF11=1\r\n  CASF12=1\r\n  CASF2=1\r\n  CASF3=1\r\n  CASF4=1\r\n  CASF5=1\r\n  CASF6=1\r\n  CASF7=1\r\n  CASF8=1\r\n  CASF9=1\r\n  CConvert=1\r\n  CSuggestion=1\r\n  CSuggestion2=0\r\n  CTIcon=0\r\n  CUnicode=0\r\n  Codec=0\r\n  DefSound=1\r\n  DisFOK=0\r\n  EApp=0\r\n  EBColor=4294934528\r\n  EColor=4294638330\r\n  EMacro=1\r\n  FKey=7\r\n  FMark=1\r\n  GMode=0\r\n  ICCharset=0\r\n  InputMech=0\r\n  Lang=1\r\n  NPCAM=0\r\n  NSound=1\r\n  OCCharset=1\r\n  RAdmin=1\r\n  RKey=1073741825\r\n  RemoveTone=0\r\n  SBrowser=0\r\n  SCheck=1\r\n  SCodec=10\r\n  SConso=0\r\n  SGui=0\r\n  SInput=0\r\n  SKey=3\r\n  SMetro=0\r\n  SModern=1\r\n  SSKey=1\r\n  ThemeColor=0\r\n  ToCapEachWord=0\r\n  ToLower=0\r\n  ToSenCase=0\r\n  ToUpper=0\r\n  Type=1\r\n  UseIME=0\r\n  UseSpCase=0\r\n  VBColor=4286578943\r\n  VColor=4294638330\r\n}\r\nspecial_cases{\r\n}\r\nuser_method_input{\r\n}\r\n".Replace("\r\n", "\n").Replace("\n", "\r\n"))).ToArray();

	public static Env RealEnv()
	{
		string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "EVKey");
		string[] linkDirs = new string[2]
		{
			Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
			Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)
		}.Where((string d) => d.Length > 0).ToArray();
		return new Env
		{
			ProgramDir = dir,
			ShortcutDirs = linkDirs,
			StopRunning = StopRunningReal,
			CreateShortcut = CreateShortcutReal,
			RegisterTask = RegisterTaskReal,
			RunTask = () => Schtasks("/Run", "/TN", "EVKey - Vietnamese Keyboard"),
			DeleteTask = () =>
			{
				Schtasks("/Delete", "/TN", "EVKey - Vietnamese Keyboard", "/F");
			},
			Launch = (string exe) =>
			{
				ShellLaunch.Open(exe);
			},
			WriteArp = (string exe, string version) =>
			{
				WriteArpReal(exe, version, dir, linkDirs);
			},
			DeleteArp = () =>
			{
				DeleteArpReal(dir);
			}
		};
	}

	private static bool StopRunningReal()
	{
		bool result = false;
		string[] exeNames = ExeNames;
		for (int i = 0; i < exeNames.Length; i++)
		{
			Process[] processesByName = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exeNames[i]));
			foreach (Process process in processesByName)
			{
				using (process)
				{
					result = true;
					try
					{
						process.Kill();
						process.WaitForExit(5000);
					}
					catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException)
					{
						Diag.Silent("EvKey.Stop", ex);
					}
				}
			}
		}
		return result;
	}

	internal static void CreateShortcutReal(string lnk, string exe)
	{
		try
		{
			Type typeFromProgID = Type.GetTypeFromProgID("WScript.Shell");
			if (typeFromProgID == null)
			{
				return;
			}
			dynamic val = Activator.CreateInstance(typeFromProgID);
			try
			{
				dynamic val2 = val.CreateShortcut(lnk);
				val2.TargetPath = exe;
				val2.WorkingDirectory = Path.GetDirectoryName(exe);
				val2.Save();
			}
			finally
			{
				Marshal.FinalReleaseComObject(val);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("EvKey.Shortcut", ex);
		}
	}

	private static bool Schtasks(params string[] args)
	{
		ProcResult procResult = AppCenterService.Runner.Run(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), args, 30000);
		Diag.Log("EvKey", (procResult.ExitCode == 0) ? "Info" : "Warn", "schtasks " + args[0] + " exit " + procResult.ExitCode);
		if (procResult.Started && !procResult.TimedOut)
		{
			return procResult.ExitCode == 0;
		}
		return false;
	}

	private static bool RegisterTaskReal(string xml)
	{
		try
		{
			return SecureTaskXmlFile.Use("qa98-evktask-", xml, (string file) => Schtasks("/Create", "/TN", "EVKey - Vietnamese Keyboard", "/XML", file, "/F"));
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
		{
			Diag.Silent("EvKey.Task", ex);
			return false;
		}
	}

	private static void WriteArpReal(string exe, string version, string dir, string[] linkDirs)
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.CreateSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\EVKey");
			string value = BuildUninstallCommand(Environment.SystemDirectory, dir, linkDirs, Environment.Is64BitOperatingSystem) ?? ("\"" + Environment.ProcessPath + "\" --evkey-uninstall");
			registryKey2.SetValue("DisplayName", "EVKey");
			registryKey2.SetValue("DisplayVersion", version);
			registryKey2.SetValue("Publisher", "Lâm Quang Minh");
			registryKey2.SetValue("InstallLocation", Path.GetDirectoryName(exe));
			registryKey2.SetValue("DisplayIcon", exe);
			registryKey2.SetValue("UninstallString", value);
			registryKey2.SetValue("QuietUninstallString", value);
			registryKey2.SetValue("NoModify", 1, RegistryValueKind.DWord);
			registryKey2.SetValue("NoRepair", 1, RegistryValueKind.DWord);
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException)
		{
			Diag.Silent("EvKey.Arp", ex);
		}
	}

	private static void DeleteArpReal(string dir)
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			registryKey.DeleteSubKeyTree("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\EVKey", throwOnMissingSubKey: false);
			using RegistryKey registryKey2 = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run", writable: true);
			if (registryKey2?.GetValue("EVKey") is string text && text.Contains(dir, StringComparison.OrdinalIgnoreCase))
			{
				registryKey2.DeleteValue("EVKey", throwOnMissingValue: false);
			}
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException)
		{
			Diag.Silent("EvKey.ArpDelete", ex);
		}
	}

	public static string ArchFolder(CpuArch a)
	{
		return a switch
		{
			CpuArch.X64 => "x64", 
			CpuArch.Arm64 => "arm64", 
			CpuArch.X86 => "x86", 
			_ => "", 
		};
	}

	public static string ExeName(CpuArch a)
	{
		return a switch
		{
			CpuArch.X64 => ExeNames[0], 
			CpuArch.Arm64 => ExeNames[1], 
			CpuArch.X86 => ExeNames[2], 
			_ => "", 
		};
	}

	public static bool WantsAdminAutoStart(byte[] tree)
	{
		string t = Encoding.Unicode.GetString(tree ?? Array.Empty<byte>());
		if (On("AutoStart"))
		{
			return On("RAdmin");
		}
		return false;
		bool On(string k)
		{
			return Regex.IsMatch(t, "^\\s*" + k + "=1\\s*$", RegexOptions.Multiline);
		}
	}

	public static string TaskXml(string exe)
	{
		return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n  <RegistrationInfo>\r\n    <URI>\\EVKey - Vietnamese Keyboard</URI>\r\n  </RegistrationInfo>\r\n  <Triggers>\r\n    <LogonTrigger>\r\n      <Enabled>true</Enabled>\r\n    </LogonTrigger>\r\n  </Triggers>\r\n  <Principals>\r\n    <Principal id=\"Author\">\r\n      <RunLevel>HighestAvailable</RunLevel>\r\n    </Principal>\r\n  </Principals>\r\n  <Settings>\r\n    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n    <AllowHardTerminate>true</AllowHardTerminate>\r\n    <StartWhenAvailable>true</StartWhenAvailable>\r\n    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\r\n    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n    <Enabled>true</Enabled>\r\n    <Hidden>false</Hidden>\r\n    <RunOnlyIfIdle>false</RunOnlyIfIdle>\r\n    <WakeToRun>false</WakeToRun>\r\n    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\r\n    <Priority>7</Priority>\r\n  </Settings>\r\n  <Actions Context=\"Author\">\r\n    <Exec>\r\n      <Command>" + SecurityElement.Escape(exe) + "</Command>\r\n      <Arguments>-ft</Arguments>\r\n    </Exec>\r\n  </Actions>\r\n</Task>";
	}

	private static bool IsLink(string path)
	{
		try
		{
			return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
		{
			return true;
		}
	}

	public static Outcome Install(string extracted, CpuArch arch, PostInstallSpec spec, string version, Env env)
	{
		try
		{
			string text = ExeName(arch);
			string text2 = Path.Combine(extracted, ArchFolder(arch));
			if (text.Length == 0 || !File.Exists(Path.Combine(text2, text)))
			{
				return new Outcome(Ok: false, "Gói EVKey không có bản cho kiến trúc máy này.", "The EVKey package has no build for this PC's architecture.", "");
			}
			bool flag = env.StopRunning();
			Directory.CreateDirectory(env.ProgramDir);
			if (IsLink(env.ProgramDir))
			{
				return new Outcome(Ok: false, "Thư mục cài EVKey là liên kết — không ghi vào đó.", "The EVKey install folder is a link — not writing into it.", "");
			}
			string[] files = Directory.GetFiles(text2);
			foreach (string text3 in files)
			{
				string fileName = Path.GetFileName(text3);
				string text4 = Path.Combine(env.ProgramDir, fileName);
				if (fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || !File.Exists(text4))
				{
					File.Copy(text3, text4, overwrite: true);
				}
			}
			string text5 = Path.Combine(env.ProgramDir, text);
			List<KeyValuePair<string, byte[]>> list = ((spec != null && spec.Files.Count > 0) ? spec.Files : new List<KeyValuePair<string, byte[]>>
			{
				new KeyValuePair<string, byte[]>("setting.tree", DefaultSettingTree)
			});
			bool flag2 = false;
			foreach (KeyValuePair<string, byte[]> item in list)
			{
				string path = Path.Combine(env.ProgramDir, item.Key);
				if (PostInstallSpec.SafeFileName(item.Key) && (!File.Exists(path) || (spec != null && spec.Overwrite && !IsLink(path))))
				{
					File.WriteAllBytes(path, item.Value);
					flag2 = true;
				}
			}
			files = env.ShortcutDirs;
			foreach (string path2 in files)
			{
				env.CreateShortcut(Path.Combine(path2, "EVKey.lnk"), text5);
			}
			env.WriteArp(text5, version ?? "");
			string path3 = Path.Combine(env.ProgramDir, "setting.tree");
			bool flag3 = File.Exists(path3) && WantsAdminAutoStart(File.ReadAllBytes(path3));
			bool flag4 = flag3 && env.RegisterTask(TaskXml(text5));
			if ((flag || spec == null || spec.Launch) && (!flag4 || !env.RunTask()))
			{
				env.Launch(text5);
			}
			try
			{
				Directory.Delete(extracted, recursive: true);
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
			{
				Diag.Silent("EvKey.Staging", ex);
			}
			string text6 = "Đã cài EVKey vào " + env.ProgramDir + " · đã tạo lối tắt";
			string text7 = "EVKey installed to " + env.ProgramDir + " · shortcut created";
			text6 += (flag2 ? " · đã đặt cấu hình mặc định" : " · giữ cấu hình đang có");
			text7 += (flag2 ? " · default settings applied" : " · existing settings kept");
			if (flag4)
			{
				text6 += " · tự chạy quyền admin khi đăng nhập";
				text7 += " · starts as administrator at sign-in";
			}
			else if (flag3)
			{
				text6 += " · không tạo được tác vụ tự khởi động";
				text7 += " · could not create the startup task";
			}
			return new Outcome(Ok: true, text6, text7, env.ProgramDir);
		}
		catch (Exception ex2) when (ex2 is IOException || ex2 is UnauthorizedAccessException)
		{
			Diag.Log("EvKey", "Warn", "install", ex2);
			return new Outcome(Ok: false, "Không ghi được vào thư mục cài EVKey (tệp đang bị khoá). Đóng EVKey rồi thử lại.", "Could not write to the EVKey install folder (a file is locked). Close EVKey and try again.", "");
		}
	}

	private static bool HasCmdSpecial(string s)
	{
		return s.IndexOfAny(new char[8] { '%', '"', '^', '&', '|', '<', '>', '!' }) >= 0;
	}

	public static string BuildUninstallCommand(string system32, string programDir, string[] shortcutDirs, bool is64BitOs)
	{
		if (string.IsNullOrEmpty(system32) || string.IsNullOrEmpty(programDir) || !Path.IsPathFullyQualified(system32) || !Path.IsPathFullyQualified(programDir))
		{
			return null;
		}
		string[] array = (from d in shortcutDirs ?? Array.Empty<string>()
			where !string.IsNullOrEmpty(d)
			select Path.Combine(d, "EVKey.lnk")).ToArray();
		if (HasCmdSpecial(system32) || HasCmdSpecial(programDir) || array.Any((string l) => HasCmdSpecial(l) || !Path.IsPathFullyQualified(l)))
		{
			return null;
		}
		string value = programDir.TrimEnd('\\');
		string text = Path.Combine(system32, "cmd.exe");
		string taskkill = Path.Combine(system32, "taskkill.exe");
		string value2 = Path.Combine(system32, "schtasks.exe");
		string value3 = Path.Combine(system32, "reg.exe");
		StringBuilder stringBuilder = new StringBuilder("\"" + text + "\" /d /s /c \"");
		stringBuilder.Append(string.Join(" & ", ExeNames.Select((string n) => "\"" + taskkill + "\" /f /im " + n)));
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(23, 2, stringBuilder2);
		handler.AppendLiteral(" & \"");
		handler.AppendFormatted(value2);
		handler.AppendLiteral("\" /delete /tn \"");
		handler.AppendFormatted("EVKey - Vietnamese Keyboard");
		handler.AppendLiteral("\" /f");
		stringBuilder3.Append(ref handler);
		string[] array2 = array;
		foreach (string value4 in array2)
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder4 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(15, 1, stringBuilder2);
			handler.AppendLiteral(" & del /f /q \"");
			handler.AppendFormatted(value4);
			handler.AppendLiteral("\"");
			stringBuilder4.Append(ref handler);
		}
		array2 = ExeNames;
		foreach (string value5 in array2)
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder5 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(29, 3, stringBuilder2);
			handler.AppendLiteral(" & (if exist \"");
			handler.AppendFormatted(value);
			handler.AppendLiteral("\\");
			handler.AppendFormatted(value5);
			handler.AppendLiteral("\" rd /s /q \"");
			handler.AppendFormatted(value);
			handler.AppendLiteral("\")");
			stringBuilder5.Append(ref handler);
		}
		stringBuilder.Append($" & \"{value3}\" delete \"HKLM\\{"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\EVKey"}\" /f" + (is64BitOs ? " /reg:64" : ""));
		stringBuilder.Append('"');
		return stringBuilder.ToString();
	}

	private static void Split(string cmd, out string exe, out string args)
	{
		string text = (cmd ?? "").Trim();
		exe = "";
		args = "";
		if (text.Length == 0)
		{
			return;
		}
		if (text[0] == '"')
		{
			int num = text.IndexOf('"', 1);
			if (num > 0)
			{
				exe = text.Substring(1, num - 1);
				args = text.Substring(num + 1).Trim();
				return;
			}
		}
		int num2 = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
		if (num2 > 0)
		{
			exe = text.Substring(0, num2 + 4);
			args = text.Substring(num2 + 4).Trim();
		}
		else
		{
			int num3 = text.IndexOf(' ');
			exe = ((num3 > 0) ? text.Substring(0, num3) : text);
			args = ((num3 > 0) ? text.Substring(num3 + 1).Trim() : "");
		}
	}

	public static bool IsOwnUninstall(string exe, string args, string system32)
	{
		if (string.IsNullOrWhiteSpace(exe))
		{
			return false;
		}
		string text = (args ?? "").Trim();
		if (string.Equals(text, "--evkey-uninstall", StringComparison.OrdinalIgnoreCase))
		{
			if (exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
			{
				return Path.IsPathFullyQualified(exe);
			}
			return false;
		}
		if (string.IsNullOrEmpty(system32) || !string.Equals(exe, Path.Combine(system32, "cmd.exe"), StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		Match match = OwnCmdArgs.Match(text);
		if (!match.Success)
		{
			return false;
		}
		string[] shortcutDirs = (from x in OwnCmdLinks.Matches(text)
			select Path.GetDirectoryName(x.Groups["lnk"].Value) ?? "").ToArray();
		bool is64BitOs = text.TrimEnd('"').EndsWith(" /reg:64", StringComparison.OrdinalIgnoreCase);
		string text2 = BuildUninstallCommand(system32, match.Groups["dir"].Value, shortcutDirs, is64BitOs);
		if (text2 != null)
		{
			return string.Equals(text2, "\"" + exe + "\" " + text, StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static bool IsOwnUninstall(string commandLine, string system32)
	{
		Split(commandLine, out var exe, out var args);
		return IsOwnUninstall(exe, args, system32);
	}

	public static bool Uninstall(Env env)
	{
		try
		{
			env.StopRunning();
			env.DeleteTask();
			string[] shortcutDirs = env.ShortcutDirs;
			for (int i = 0; i < shortcutDirs.Length; i++)
			{
				File.Delete(Path.Combine(shortcutDirs[i], "EVKey.lnk"));
			}
			env.DeleteArp();
			if (Directory.Exists(env.ProgramDir) && !IsLink(env.ProgramDir) && ExeNames.Any((string n) => File.Exists(Path.Combine(env.ProgramDir, n))))
			{
				Directory.Delete(env.ProgramDir, recursive: true);
			}
			return !Directory.Exists(env.ProgramDir);
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
		{
			Diag.Log("EvKey", "Warn", "uninstall", ex);
			return false;
		}
	}
}
