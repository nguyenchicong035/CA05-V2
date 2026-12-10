using System;
using System.IO;
using System.Text;

namespace SysInfoWpf.Services;

internal static class SecureTaskXmlFile
{
	private static string SecureDir()
	{
		string text = Path.Combine(AppPaths.Common, "sys");
		string? directoryName = Path.GetDirectoryName(text);
		Directory.CreateDirectory(directoryName);
		if (!UpdateService.IsTrustedContainer(directoryName))
		{
			throw new UnauthorizedAccessException(LanguageManager.IsEnglish ? "Unsafe task directory." : "Thư mục tác vụ không an toàn.");
		}
		DirectoryInfo directoryInfo = new DirectoryInfo(text);
		if (directoryInfo.Exists)
		{
			if ((directoryInfo.Attributes & FileAttributes.ReparsePoint) != 0)
			{
				throw new UnauthorizedAccessException(LanguageManager.IsEnglish ? "Task directory is a link." : "Thư mục tác vụ là liên kết.");
			}
			directoryInfo.SetAccessControl(UpdateService.AdminOnlySecurity());
		}
		else
		{
			UpdateService.AdminOnlySecurity().CreateDirectory(text);
		}
		if (!UpdateService.IsTrustedContainer(text))
		{
			throw new UnauthorizedAccessException(LanguageManager.IsEnglish ? "Task directory ACL verification failed." : "Không xác nhận được quyền an toàn của thư mục tác vụ.");
		}
		return text;
	}

	public static T Use<T>(string prefix, string xml, Func<string, T> use)
	{
		string text = Path.Combine(SecureDir(), prefix + Guid.NewGuid().ToString("N") + ".xml");
		try
		{
			File.WriteAllText(text, xml, Encoding.Unicode);
			return use(text);
		}
		finally
		{
			try
			{
				File.Delete(text);
			}
			catch (Exception ex)
			{
				Diag.Silent("SecureTaskXmlFile.Delete", ex);
			}
		}
	}
}
