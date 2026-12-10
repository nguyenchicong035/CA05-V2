namespace SysInfoWpf.Services.SoftwareCenter.Install;

public static class InstallWatchText
{
	public static (string Vi, string En) RebootPending => (Vi: "Máy đang chờ khởi động lại — nên khởi động lại trước khi cài bộ thư viện VC++/.NET", En: "This PC is waiting for a restart — restart before installing the VC++/.NET libraries");

	public static (string Vi, string En) MsiBusy => (Vi: "Đang chờ Windows Installer — có bản cài khác đang chạy (thường là Windows Update)", En: "Waiting for Windows Installer — another install is running (often Windows Update)");

	public static (string Vi, string En) Stalled(int minutes)
	{
		return (Vi: $"Trình cài đứng yên {minutes} phút — có thể máy đang bận cập nhật Windows", En: $"The installer has not moved for {minutes} min — Windows may be busy updating");
	}

	public static (string Vi, string En) GaveUp(int minutes)
	{
		return (Vi: $"Trình cài đứng yên {minutes} phút nên CA05 đã dừng nó. Vui lòng khởi động lại máy rồi cài lại.", En: $"The installer stood still for {minutes} min, so CA05 stopped it. Please restart the PC, then install again.");
	}

	public static SoftwareInstallProgress MsiFreed()
	{
		return new SoftwareInstallProgress
		{
			Stage = SoftwareInstallStage.Installing,
			DetailVi = "Đang cài đặt…",
			DetailEn = "Installing…",
			Notice = InstallNotice.None
		};
	}
}
