namespace SysInfoWpf.Services.SoftwareCenter.Install;

public static class InstallSourceText
{
	public static (string Vi, string En) Label(InstallSourceKind k)
	{
		return k switch
		{
			InstallSourceKind.Direct => (Vi: "Tải thẳng từ hãng · CA05 kiểm tệp", En: "Direct from publisher · file checked by CA05"), 
			InstallSourceKind.Store => (Vi: "Microsoft Store · Microsoft quản lý", En: "Microsoft Store · managed by Microsoft"), 
			InstallSourceKind.Winget => (Vi: "Qua WinGet · hãng quản lý", En: "Via WinGet · managed by publisher"), 
			_ => (Vi: "", En: ""), 
		};
	}
}
