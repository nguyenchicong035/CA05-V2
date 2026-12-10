namespace SysInfoWpf.Services;

public static class FirmwareRestartLogic
{
	public enum Mode
	{
		Unknown,
		Bios,
		Uefi
	}

	public enum Readiness
	{
		Ready,
		NotUefi,
		NeedsAdmin
	}

	public const string ShutdownArgs = "/r /fw /t 5";

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static Readiness Check(Mode mode, bool isAdmin)
	{
		if (mode != Mode.Bios)
		{
			if (isAdmin)
			{
				return Readiness.Ready;
			}
			return Readiness.NeedsAdmin;
		}
		return Readiness.NotUefi;
	}

	public static string FailureText(int exitCode)
	{
		return exitCode switch
		{
			5 => L("Windows từ chối yêu cầu: cần quyền Administrator.", "Windows denied the request: Administrator rights are required."), 
			1190 => L("Máy đã có một lệnh tắt hoặc khởi động lại đang chờ. Hủy lệnh đó bằng shutdown /a rồi thử lại.", "A shutdown or restart is already scheduled. Cancel it with shutdown /a and try again."), 
			_ => L($"shutdown.exe báo lỗi (mã {exitCode}). Máy có thể không hỗ trợ vào UEFI từ Windows.", $"shutdown.exe reported an error (code {exitCode}). This PC may not support entering UEFI from Windows."), 
		};
	}
}
