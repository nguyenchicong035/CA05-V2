using System;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Reflection;
using System.Security;
using System.Threading.Tasks;

namespace SysInfoWpf.Services;

public static class UserErrorText
{
	public static string AccessDenied(bool en)
	{
		if (!en)
		{
			return "Không có quyền truy cập — hãy chạy CA05 bằng quyền Administrator";
		}
		return "Access denied — run CA05 as Administrator";
	}

	public static string WmiAccessDenied(bool en)
	{
		if (!en)
		{
			return "Windows từ chối truy vấn phần cứng (WMI) — hãy chạy CA05 bằng quyền Administrator";
		}
		return "Windows refused the hardware query (WMI) — run CA05 as Administrator";
	}

	public static string NotFound(bool en)
	{
		if (!en)
		{
			return "Không tìm thấy tệp hoặc thư mục";
		}
		return "File or folder not found";
	}

	public static string InUse(bool en)
	{
		if (!en)
		{
			return "Tệp đang được chương trình khác sử dụng — hãy đóng chương trình đó rồi thử lại";
		}
		return "The file is in use by another program — close that program and try again";
	}

	public static string DiskFull(bool en)
	{
		if (!en)
		{
			return "Ổ đĩa đã hết dung lượng trống";
		}
		return "The drive is out of free space";
	}

	public static string Network(bool en)
	{
		if (!en)
		{
			return "Mất kết nối mạng hoặc quá thời gian chờ — hãy kiểm tra mạng rồi thử lại";
		}
		return "No network connection or the request timed out — check the network and try again";
	}

	public static string Unknown(bool en)
	{
		if (!en)
		{
			return "Không rõ nguyên nhân — chi tiết đã ghi vào nhật ký";
		}
		return "Unknown cause — details were logged";
	}

	public static string Describe(Exception ex, bool en)
	{
		while ((ex is AggregateException || ex is TargetInvocationException) && ex.InnerException != null)
		{
			ex = ex.InnerException;
		}
		if (ex == null)
		{
			return Unknown(en);
		}
		string text = OwnMessage(ex, en);
		if (text != null)
		{
			return text;
		}
		int num = ((ex is Win32Exception ex2) ? ex2.NativeErrorCode : (((ex.HResult & -65536) == -2147024896) ? (ex.HResult & 0xFFFF) : 0));
		if (!(ex is UnauthorizedAccessException) && !(ex is SecurityException))
		{
			switch (num)
			{
			case 5:
				break;
			case 32:
			case 33:
				return InUse(en);
			case 39:
			case 112:
				return DiskFull(en);
			default:
				if (ex is FileNotFoundException || ex is DirectoryNotFoundException || ex is DriveNotFoundException || num == 2 || num == 3)
				{
					return NotFound(en);
				}
				if (ex is TimeoutException || (ex is TaskCanceledException && ex.InnerException is TimeoutException) || ex is HttpRequestException || ex is WebException || ex is SocketException)
				{
					return Network(en);
				}
				return Unknown(en);
			}
		}
		return AccessDenied(en);
	}

	private static string OwnMessage(Exception ex, bool en)
	{
		try
		{
			if (ex.TargetSite?.DeclaringType?.Assembly != typeof(UserErrorText).Assembly)
			{
				return null;
			}
			string text = ex.Message?.Trim();
			if (string.IsNullOrEmpty(text))
			{
				return null;
			}
			if (!en)
			{
				return LanguageManager.HasVietnamese(text) ? text : null;
			}
			string text2 = LanguageManager.Translate(text, toEnglish: true);
			return LanguageManager.HasVietnamese(text2) ? null : text2;
		}
		catch
		{
			return null;
		}
	}
}
