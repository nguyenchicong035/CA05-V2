using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace SysInfoWpf.Services;

public static class ShellLaunch
{
	[ComImport]
	[Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85")]
	[InterfaceType(ComInterfaceType.InterfaceIsDual)]
	private interface IShellWindows
	{
		void _get_Count();

		void _Item();

		void _NewEnum();

		void _Register();

		void _RegisterPending();

		void _Revoke();

		void _OnNavigate();

		void _OnActivated();

		[return: MarshalAs(UnmanagedType.IDispatch)]
		object FindWindowSW([MarshalAs(UnmanagedType.Struct)] ref object pvarLoc, [MarshalAs(UnmanagedType.Struct)] ref object pvarLocRoot, int swClass, out int phwnd, int swfwOptions);
	}

	[ComImport]
	[Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IComServiceProvider
	{
		[PreserveSig]
		int QueryService(ref Guid guidService, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppvObject);
	}

	[ComImport]
	[Guid("000214E2-0000-0000-C000-000000000046")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IShellBrowser
	{
		void _GetWindow();

		void _ContextSensitiveHelp();

		void _InsertMenusSB();

		void _SetMenuSB();

		void _RemoveMenusSB();

		void _SetStatusTextSB();

		void _EnableModelessSB();

		void _TranslateAcceleratorSB();

		void _BrowseObject();

		void _GetViewStateStream();

		void _GetControlWindow();

		void _SendControlMsg();

		[PreserveSig]
		int QueryActiveShellView(out IShellView ppshv);
	}

	[ComImport]
	[Guid("000214E3-0000-0000-C000-000000000046")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IShellView
	{
		void _GetWindow();

		void _ContextSensitiveHelp();

		void _TranslateAccelerator();

		void _EnableModeless();

		void _UIActivate();

		void _Refresh();

		void _CreateViewWindow();

		void _DestroyViewWindow();

		void _GetCurrentInfo();

		void _AddPropertySheetPages();

		void _SaveViewState();

		void _SelectItem();

		[PreserveSig]
		int GetItemObject(uint uItem, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
	}

	private const int SW_SHOWNORMAL = 1;

	private const int ASSOCSTR_COMMAND = 1;

	private const int ASSOCSTR_PROGID = 20;

	private const int ASSOCF_NOTRUNCATE = 32;

	private const int ASSOCF_IS_PROTOCOL = 4096;

	private static readonly Guid CLSID_ShellWindows = new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39");

	private static readonly Guid SID_STopLevelBrowser = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");

	private static readonly Guid IID_IDispatch = new Guid("00020400-0000-0000-C000-000000000046");

	private const int SWC_DESKTOP = 8;

	private const int SWFO_NEEDDISPATCH = 1;

	private const uint SVGIO_BACKGROUND = 0u;

	public static bool Open(string target)
	{
		string text = Normalize(target);
		if (text == null)
		{
			return false;
		}
		return Launch(text, "", "Mở: " + text);
	}

	public static bool RunAsUser(string exe, string args)
	{
		string text = (exe ?? "").Replace("\"", "").Trim();
		if (text.Length == 0 || !text.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(text))
		{
			return false;
		}
		if (!ElevationService.IsElevated)
		{
			return StartNormal(text, args, "Mở: " + text);
		}
		bool timedOut;
		return TryDesktopShellExecute(text, args ?? "", out timedOut) | timedOut;
	}

	public static bool OpenFolder(string path)
	{
		string text = (path ?? "").Replace("\"", "").Trim();
		if (text.Length == 0)
		{
			return false;
		}
		if (!ElevationService.IsElevated)
		{
			return StartNormal("explorer.exe", "\"" + text + "\"", "Mở thư mục: " + text);
		}
		return Launch(text, "", "Mở thư mục: " + text);
	}

	public static bool SelectInExplorer(string file)
	{
		string text = (file ?? "").Replace("\"", "").Trim();
		if (text.Length == 0)
		{
			return false;
		}
		string args = "/select,\"" + text + "\"";
		if (!ElevationService.IsElevated)
		{
			return StartNormal("explorer.exe", args, "Chọn tệp trong Explorer: " + text);
		}
		if (TryDesktopShellExecute("explorer.exe", args, out var timedOut) | timedOut)
		{
			return true;
		}
		return false;
	}

	private static string Normalize(string target)
	{
		string text = (target ?? "").Trim();
		if (text.Length == 0)
		{
			return null;
		}
		if (Uri.TryCreate(text, UriKind.Absolute, out Uri result) && !result.IsFile)
		{
			if (result.Scheme == Uri.UriSchemeHttp || result.Scheme == Uri.UriSchemeHttps)
			{
				return result.AbsoluteUri;
			}
			Diag.Silent("ShellLaunch: từ chối scheme không an toàn '" + result.Scheme + "'");
			return null;
		}
		return text.Replace("\"", "");
	}

	private static bool IsWebUrl(string t)
	{
		if (Uri.TryCreate(t, UriKind.Absolute, out Uri result) && !result.IsFile)
		{
			if (!(result.Scheme == Uri.UriSchemeHttp))
			{
				return result.Scheme == Uri.UriSchemeHttps;
			}
			return true;
		}
		return false;
	}

	private static bool Launch(string target, string args, string what)
	{
		if (!ElevationService.IsElevated)
		{
			return StartNormal(target, args, what);
		}
		if (IsWebUrl(target))
		{
			return LaunchUrlElevated(target, what);
		}
		bool timedOut;
		if (string.IsNullOrEmpty(args) && File.Exists(target) && TryResolveFileCommand(target, out var exe, out var args2))
		{
			if (TryDesktopShellExecute(exe, args2, out timedOut))
			{
				Diag.Silent("ShellLaunch: mở tệp bằng ứng dụng mặc định qua shell desktop (" + Path.GetFileName(exe) + ")");
				return true;
			}
			if (timedOut)
			{
				return true;
			}
		}
		if (TryDesktopShellExecute(target, args, out timedOut))
		{
			return true;
		}
		if (timedOut)
		{
			return true;
		}
		Diag.Silent("ShellLaunch: không có shell desktop quyền thường, không mở bằng quyền admin (" + what + ")");
		return false;
	}

	private static bool StartNormal(string file, string args, string what)
	{
		try
		{
			ProcessStartInfo processStartInfo = new ProcessStartInfo(file)
			{
				UseShellExecute = true
			};
			if (!string.IsNullOrEmpty(args))
			{
				processStartInfo.Arguments = args;
			}
			using (Process.Start(processStartInfo))
			{
			}
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("ShellLaunch: không mở được (" + what + ")", ex);
			return false;
		}
	}

	private static bool LaunchUrlElevated(string url, string what)
	{
		bool timedOut;
		if (TryResolveBrowserCommand(url, out var exe, out var args))
		{
			if (TryDesktopShellExecute(exe, args, out timedOut))
			{
				Diag.Silent("ShellLaunch: mở URL bằng trình duyệt mặc định qua shell desktop (" + Path.GetFileName(exe) + ")");
				return true;
			}
			if (timedOut)
			{
				return true;
			}
			Diag.Silent("ShellLaunch: shell desktop không chạy được trình duyệt " + exe + " → thử ShellExecute URL qua shell (" + what + ")");
		}
		if (TryDesktopShellExecute(url, "", out timedOut))
		{
			Diag.Silent("ShellLaunch: mở URL bằng IShellDispatch2.ShellExecute(url) (" + what + ")");
			return true;
		}
		if (timedOut)
		{
			return true;
		}
		Diag.Silent("ShellLaunch: không có shell desktop quyền thường, không mở URL bằng quyền admin (" + what + ")");
		return false;
	}

	internal static bool TryResolveBrowserCommand(string url, out string exe, out string args)
	{
		exe = null;
		args = null;
		try
		{
			if (!Uri.TryCreate(url, UriKind.Absolute, out Uri result) || (result.Scheme != Uri.UriSchemeHttp && result.Scheme != Uri.UriSchemeHttps))
			{
				return false;
			}
			string absoluteUri = result.AbsoluteUri;
			string text = absoluteUri;
			foreach (char c in text)
			{
				if (c == '"' || char.IsWhiteSpace(c) || char.IsControl(c))
				{
					Diag.Silent("ShellLaunch: URL có ký tự không an toàn, bỏ qua lệnh trình duyệt");
					return false;
				}
			}
			string text2 = AssocQuery(result.Scheme, 1);
			if (string.IsNullOrWhiteSpace(text2))
			{
				Diag.Silent("ShellLaunch: AssocQueryString(" + result.Scheme + ") không có lệnh (ProgId=" + AssocQuery(result.Scheme, 20) + ")");
				return false;
			}
			text2 = Environment.ExpandEnvironmentVariables(text2.Trim());
			string text3;
			string text4;
			if (text2.StartsWith("\""))
			{
				int num = text2.IndexOf('"', 1);
				if (num < 0)
				{
					return false;
				}
				text3 = text2.Substring(1, num - 1);
				text4 = text2.Substring(num + 1);
			}
			else
			{
				int num2 = text2.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
				if (num2 < 0)
				{
					return false;
				}
				text3 = text2.Substring(0, num2 + 4);
				text4 = text2.Substring(num2 + 4);
			}
			text3 = text3.Trim();
			string fileName = Path.GetFileName(text3);
			if (!text3.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !Path.IsPathRooted(text3) || !File.Exists(text3) || fileName.Equals("OpenWith.exe", StringComparison.OrdinalIgnoreCase) || fileName.Equals("rundll32.exe", StringComparison.OrdinalIgnoreCase) || fileName.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase))
			{
				Diag.Silent("ShellLaunch: lệnh trình duyệt không dùng được: " + text2);
				return false;
			}
			text4 = text4.Trim().Replace("%*", "");
			bool flag = false;
			string[] array = new string[3] { "%1", "%L", "%l" };
			foreach (string text5 in array)
			{
				if (text4.Contains(text5))
				{
					text4 = text4.Replace(text5, absoluteUri);
					flag = true;
				}
			}
			if (!flag)
			{
				text4 = ((text4.Length > 0) ? (text4 + " ") : "") + "\"" + absoluteUri + "\"";
			}
			exe = text3;
			args = text4.Trim();
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("ShellLaunch: không xác định được trình duyệt mặc định", ex);
			return false;
		}
	}

	internal static bool TryResolveFileCommand(string path, out string exe, out string args)
	{
		exe = null;
		args = null;
		try
		{
			string fullPath = Path.GetFullPath(path);
			string extension = Path.GetExtension(fullPath);
			if (string.IsNullOrEmpty(extension) || fullPath.IndexOf('"') >= 0)
			{
				return false;
			}
			string text = AssocQueryFile(extension);
			if (string.IsNullOrWhiteSpace(text))
			{
				return false;
			}
			text = Environment.ExpandEnvironmentVariables(text.Trim());
			string text2;
			string text3;
			if (text.StartsWith("\""))
			{
				int num = text.IndexOf('"', 1);
				if (num < 0)
				{
					return false;
				}
				text2 = text.Substring(1, num - 1);
				text3 = text.Substring(num + 1);
			}
			else
			{
				int num2 = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
				if (num2 < 0)
				{
					return false;
				}
				text2 = text.Substring(0, num2 + 4);
				text3 = text.Substring(num2 + 4);
			}
			text2 = text2.Trim();
			string fileName = Path.GetFileName(text2);
			if (!text2.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !Path.IsPathRooted(text2) || !File.Exists(text2) || fileName.Equals("OpenWith.exe", StringComparison.OrdinalIgnoreCase) || fileName.Equals("rundll32.exe", StringComparison.OrdinalIgnoreCase) || fileName.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
			text3 = text3.Trim().Replace("%*", "");
			bool flag = false;
			string[] array = new string[3] { "\"%1\"", "\"%L\"", "\"%l\"" };
			foreach (string text4 in array)
			{
				if (text3.Contains(text4))
				{
					text3 = text3.Replace(text4, "\"" + fullPath + "\"");
					flag = true;
				}
			}
			array = new string[3] { "%1", "%L", "%l" };
			foreach (string text5 in array)
			{
				if (text3.Contains(text5))
				{
					text3 = text3.Replace(text5, text3.Contains("--single-argument") ? fullPath : ("\"" + fullPath + "\""));
					flag = true;
				}
			}
			if (!flag)
			{
				text3 = ((text3.Length > 0) ? (text3 + " ") : "") + "\"" + fullPath + "\"";
			}
			exe = text2;
			args = text3.Trim();
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("ShellLaunch: không xác định được ứng dụng mở tệp", ex);
			return false;
		}
	}

	private static string AssocQueryFile(string ext)
	{
		try
		{
			uint pcchOut = 0u;
			AssocQueryStringW(32, 1, ext, "open", null, ref pcchOut);
			if (pcchOut == 0 || pcchOut > 32768)
			{
				return null;
			}
			StringBuilder stringBuilder = new StringBuilder((int)pcchOut);
			return (AssocQueryStringW(32, 1, ext, "open", stringBuilder, ref pcchOut) == 0) ? stringBuilder.ToString() : null;
		}
		catch (Exception ex)
		{
			Diag.Silent("ShellLaunch: AssocQueryString(tệp) lỗi", ex);
			return null;
		}
	}

	private static string AssocQuery(string assoc, int str)
	{
		try
		{
			uint pcchOut = 0u;
			AssocQueryStringW(4128, str, assoc, "open", null, ref pcchOut);
			if (pcchOut == 0 || pcchOut > 32768)
			{
				return null;
			}
			StringBuilder stringBuilder = new StringBuilder((int)pcchOut);
			return (AssocQueryStringW(4128, str, assoc, "open", stringBuilder, ref pcchOut) == 0) ? stringBuilder.ToString() : null;
		}
		catch (Exception ex)
		{
			Diag.Silent("ShellLaunch: AssocQueryString lỗi", ex);
			return null;
		}
	}

	[DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
	private static extern int AssocQueryStringW(int flags, int str, string pszAssoc, string pszExtra, StringBuilder pszOut, ref uint pcchOut);

	private static bool TryDesktopShellExecute(string file, string args, out bool timedOut)
	{
		timedOut = false;
		bool ok = false;
		Exception err = null;
		if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
		{
			Work();
		}
		else
		{
			Thread thread = new Thread(Work);
			thread.IsBackground = true;
			thread.Name = "ShellLaunch";
			thread.SetApartmentState(ApartmentState.STA);
			thread.Start();
			if (!thread.Join(TimeSpan.FromSeconds(10L)))
			{
				timedOut = true;
				Diag.Silent("ShellLaunch: shell desktop không phản hồi sau 10 giây (" + file + ")");
				return false;
			}
		}
		if (err != null)
		{
			Diag.Silent("ShellLaunch: IShellDispatch2.ShellExecute thất bại (" + file + ")", err);
		}
		return ok;
		void Work()
		{
			try
			{
				ok = DesktopShellExecuteSta(file, args ?? "");
			}
			catch (Exception ex)
			{
				err = ex;
			}
		}
	}

	private static bool DesktopShellExecuteSta(string file, string args)
	{
		object obj = null;
		object obj2 = null;
		object ppvObject = null;
		object ppv = null;
		object obj3 = null;
		IShellView ppshv = null;
		try
		{
			Type typeFromCLSID = Type.GetTypeFromCLSID(CLSID_ShellWindows, throwOnError: false);
			if (typeFromCLSID == null)
			{
				return false;
			}
			obj = Activator.CreateInstance(typeFromCLSID);
			IShellWindows shellWindows = (IShellWindows)obj;
			object pvarLoc = CSIDL_DESKTOP_VARIANT();
			object pvarLocRoot = null;
			obj2 = shellWindows.FindWindowSW(ref pvarLoc, ref pvarLocRoot, 8, out var _, 1);
			if (obj2 == null)
			{
				return false;
			}
			Guid guidService = SID_STopLevelBrowser;
			Guid riid = typeof(IShellBrowser).GUID;
			if (((IComServiceProvider)obj2).QueryService(ref guidService, ref riid, out ppvObject) < 0 || ppvObject == null)
			{
				return false;
			}
			if (((IShellBrowser)ppvObject).QueryActiveShellView(out ppshv) < 0 || ppshv == null)
			{
				return false;
			}
			Guid riid2 = IID_IDispatch;
			if (ppshv.GetItemObject(0u, ref riid2, out ppv) < 0 || ppv == null)
			{
				return false;
			}
			obj3 = ppv.GetType().InvokeMember("Application", BindingFlags.GetProperty, null, ppv, null);
			if (obj3 == null)
			{
				return false;
			}
			obj3.GetType().InvokeMember("ShellExecute", BindingFlags.InvokeMethod, null, obj3, new object[5] { file, args, "", "", 1 });
			return true;
		}
		finally
		{
			Release(obj3);
			Release(ppv);
			Release(ppshv);
			Release(ppvObject);
			Release(obj2);
			Release(obj);
		}
	}

	private static object CSIDL_DESKTOP_VARIANT()
	{
		return 0;
	}

	private static void Release(object o)
	{
		try
		{
			if (o != null && Marshal.IsComObject(o))
			{
				Marshal.ReleaseComObject(o);
			}
		}
		catch (Exception)
		{
		}
	}
}
