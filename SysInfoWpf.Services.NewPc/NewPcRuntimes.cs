using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using SysInfoWpf.Services.Phien5;

namespace SysInfoWpf.Services.NewPc;

public static class NewPcRuntimes
{
	public const string DirectXId = "Microsoft.DirectX";

	public const string PhysXId = "Nvidia.PhysX";

	public const string GroupBase = "base";

	public const string GroupDotNet = "dotnet";

	public const string GroupJava = "java";

	public const string GroupWinApp = "winapp";

	public const string GroupOffice = "office";

	public const string GroupMedia = "media";

	public const string GroupTools = "tools";

	public static readonly IReadOnlyList<(string Key, string Vi, string En)> Groups = new (string, string, string)[7]
	{
		Gr("base", "Nền tảng Windows cơ bản", "Core Windows runtimes"),
		Gr("media", "Đa phương tiện & game", "Media & games"),
		Gr("dotnet", ".NET", ".NET"),
		Gr("java", "Java", "Java"),
		Gr("winapp", "Thư viện cho ứng dụng Windows mới", "Libraries for newer Windows apps"),
		Gr("office", "Văn phòng & kế toán", "Office & accounting"),
		Gr("tools", "Công cụ & ngôn ngữ lập trình", "Tools & programming languages")
	};

	public static readonly IReadOnlyList<NewPcRuntime> All = new NewPcRuntime[35]
	{
		R("Microsoft.DirectX", "DirectX 9–11 cũ (June 2010) · cho game và phần mềm đồ họa đời cũ", "Legacy DirectX 9–11 (June 2010) · for older games and graphics apps", def: true, "media"),
		R("Microsoft.XNARedist", "XNA Framework 4.0 · cho game cũ viết bằng XNA", "XNA Framework 4.0 · for older games built with XNA", def: false, "media"),
		R("CreativeTechnology.OpenAL", "Âm thanh 3D cho game cũ", "3D audio for older games", def: false, "media"),
		R("Nvidia.PhysX", "Hiệu ứng vật lý cho game · chỉ máy có GPU NVIDIA", "Game physics effects · only for PCs with an NVIDIA GPU", def: false, "media", nvidiaOnly: true),
		R("KhronosGroup.VulkanRT", "Vulkan Runtime · cho game và phần mềm đồ họa dùng Vulkan", "Vulkan Runtime · for games and graphics apps that use Vulkan", def: false, "media"),
		R("CodecGuide.K-LiteCodecPack.Standard", "K-Lite Codec Pack · mở được hầu hết định dạng video và âm thanh", "K-Lite Codec Pack · plays most video and audio formats", def: false, "media"),
		R("HARMAN.AdobeAIR", "Adobe AIR · cho phần mềm và game cũ viết bằng AIR", "Adobe AIR · for older apps and games built with AIR", def: false, "media"),
		R("Microsoft.DotNet.DesktopRuntime.10", "Cho ứng dụng Windows viết bằng .NET 10", "For Windows apps built with .NET 10", def: false, "dotnet"),
		R("Microsoft.DotNet.DesktopRuntime.9", "Cho ứng dụng Windows cần đúng .NET 9 · đã hết hỗ trợ", "For Windows apps that need .NET 9 · no longer supported", def: false, "dotnet"),
		R("Microsoft.DotNet.DesktopRuntime.8", "Cho ứng dụng Windows viết bằng .NET 8", "For Windows apps built with .NET 8", def: false, "dotnet"),
		R("Microsoft.DotNet.DesktopRuntime.7", "Cho ứng dụng Windows cần đúng .NET 7 · đã hết hỗ trợ", "For Windows apps that need .NET 7 · no longer supported", def: false, "dotnet"),
		R("Microsoft.DotNet.DesktopRuntime.6", "Cho ứng dụng Windows cần đúng .NET 6 · đã hết hỗ trợ", "For Windows apps that need .NET 6 · no longer supported", def: false, "dotnet"),
		R("Microsoft.DotNet.DesktopRuntime.5", "Cho ứng dụng Windows cần đúng .NET 5 · đã hết hỗ trợ", "For Windows apps that need .NET 5 · no longer supported", def: false, "dotnet"),
		R("Microsoft.DotNet.DesktopRuntime.3_1", "Cho ứng dụng Windows cần đúng .NET Core 3.1 · đã hết hỗ trợ", "For Windows apps that need .NET Core 3.1 · no longer supported", def: false, "dotnet"),
		R("Microsoft.DotNet.AspNetCore.10", "Cho ứng dụng web / dịch vụ chạy trên máy viết bằng ASP.NET Core 10", "For local web apps and services built with ASP.NET Core 10", def: false, "dotnet"),
		R("Microsoft.DotNet.AspNetCore.9", "Cho ứng dụng web / dịch vụ chạy trên máy viết bằng ASP.NET Core 9", "For local web apps and services built with ASP.NET Core 9", def: false, "dotnet"),
		R("Microsoft.DotNet.AspNetCore.8", "Cho ứng dụng web / dịch vụ chạy trên máy viết bằng ASP.NET Core 8", "For local web apps and services built with ASP.NET Core 8", def: false, "dotnet"),
		R("Microsoft.DotNet.Runtime.10", ".NET Runtime 10 · cho công cụ dòng lệnh và dịch vụ viết bằng .NET 10", ".NET Runtime 10 · for command-line tools and services built with .NET 10", def: false, "dotnet"),
		R("Microsoft.DotNet.Runtime.8", ".NET Runtime 8 · cho công cụ dòng lệnh và dịch vụ viết bằng .NET 8", ".NET Runtime 8 · for command-line tools and services built with .NET 8", def: false, "dotnet"),
		R("EclipseAdoptium.Temurin.21.JRE", "Java 21 · chạy phần mềm viết bằng Java", "Java 21 · runs apps built with Java", def: false, "java"),
		R("EclipseAdoptium.Temurin.17.JRE", "Java 17 · cho phần mềm cần đúng Java 17", "Java 17 · for apps that need Java 17", def: false, "java"),
		R("EclipseAdoptium.Temurin.11.JRE", "Java 11 · cho phần mềm cần đúng Java 11", "Java 11 · for apps that need Java 11", def: false, "java"),
		R("EclipseAdoptium.Temurin.8.JRE", "Java 8 · cho phần mềm Java cũ (chữ ký số, công cụ doanh nghiệp…)", "Java 8 · for older Java apps (digital signing, business tools…)", def: false, "java"),
		R("Microsoft.EdgeWebView2Runtime", "Hiện nội dung web trong ứng dụng (Teams, Office, Zalo…)", "Shows web content inside apps (Teams, Office, Zalo…)", def: false, "winapp"),
		R("Microsoft.WindowsAppRuntime.1.8", "Cho ứng dụng Windows mới viết bằng WinUI 3", "For newer Windows apps built with WinUI 3", def: false, "winapp"),
		R("Microsoft.WindowsAppRuntime.1.7", "Windows App Runtime 1.7 · cho ứng dụng WinUI 3 cần đúng bản 1.7", "Windows App Runtime 1.7 · for WinUI 3 apps that need version 1.7", def: false, "winapp"),
		R("Microsoft.WindowsAppRuntime.1.6", "Windows App Runtime 1.6 · cho ứng dụng WinUI 3 cần đúng bản 1.6", "Windows App Runtime 1.6 · for WinUI 3 apps that need version 1.6", def: false, "winapp"),
		R("Microsoft.UI.Xaml.2.8", "WinUI 2.8 · thư viện giao diện cho ứng dụng Microsoft Store", "WinUI 2.8 · UI library for Microsoft Store apps", def: false, "winapp"),
		R("Microsoft.VCLibs.Desktop.14", "Thư viện C++ cho ứng dụng đóng gói (MSIX / Microsoft Store)", "C++ libraries for packaged apps (MSIX / Microsoft Store)", def: false, "winapp"),
		R("Microsoft.VSTOR", "Visual Studio Tools for Office · cho phần bổ trợ Excel / Word", "Visual Studio Tools for Office · for Excel / Word add-ins", def: false, "office"),
		R("Microsoft.msodbcsql.18", "Trình kết nối SQL Server (ODBC 18) · cho phần mềm kế toán, bán hàng", "SQL Server connector (ODBC 18) · for accounting and sales apps", def: false, "office"),
		R("Microsoft.AccessDatabaseEngine.2016", "Access Database Engine 2016 · đọc tệp Access / Excel từ phần mềm khác", "Access Database Engine 2016 · lets other apps read Access / Excel files", def: false, "office"),
		R("Python.Python.3.13", "Python 3.13 · chạy script và công cụ viết bằng Python", "Python 3.13 · runs scripts and tools written in Python", def: false, "tools"),
		R("OpenJS.NodeJS.LTS", "Node.js LTS · chạy công cụ viết bằng JavaScript", "Node.js LTS · runs tools written in JavaScript", def: false, "tools"),
		R("Microsoft.PowerShell", "PowerShell 7 · dòng lệnh mới của Microsoft", "PowerShell 7 · Microsoft's modern command shell", def: false, "tools")
	};

	private static NewPcRuntime R(string id, string vi, string en, bool def, string group, bool nvidiaOnly = false)
	{
		return new NewPcRuntime(id, vi, en, def, nvidiaOnly, group);
	}

	private static (string Key, string Vi, string En) Gr(string key, string vi, string en)
	{
		return (Key: key, Vi: vi, En: en);
	}

	public static int GroupRank(string key)
	{
		for (int i = 0; i < Groups.Count; i++)
		{
			if (string.Equals(Groups[i].Key, key, StringComparison.OrdinalIgnoreCase))
			{
				return i;
			}
		}
		return -1;
	}

	public static string GroupOfTask(string taskId)
	{
		if (string.IsNullOrEmpty(taskId))
		{
			return null;
		}
		if (taskId.StartsWith("netfx", StringComparison.OrdinalIgnoreCase) || string.Equals(taskId, "vc", StringComparison.OrdinalIgnoreCase) || taskId.StartsWith("vc:", StringComparison.OrdinalIgnoreCase))
		{
			return "base";
		}
		if (!taskId.StartsWith("app:", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		string id = taskId.Substring(4);
		return All.FirstOrDefault((NewPcRuntime r) => string.Equals(r.WingetId, id, StringComparison.OrdinalIgnoreCase))?.Group;
	}

	public static (string Vi, string En) Describe(NewPcRuntime r, string catalogVi, string catalogEn)
	{
		string text = (catalogVi ?? "").Trim();
		string text2 = (catalogEn ?? "").Trim();
		return (Vi: (text.Length > 0) ? text : r.Vi, En: (text2.Length > 0) ? text2 : r.En);
	}

	public static IEnumerable<NewPcRuntime> Visible(Func<string, bool> inCatalog, bool hasNvidia)
	{
		return All.Where((NewPcRuntime r) => (!r.NvidiaOnly | hasNvidia) && inCatalog(r.WingetId));
	}

	public static bool DirectXPresent(Func<string, bool> exists, string system32, string sysWow64)
	{
		return SymptomEngine.DirectXFiles.All((string f) => exists(Path.Combine(system32, f)) && (string.IsNullOrEmpty(sysWow64) || exists(Path.Combine(sysWow64, f))));
	}

	public static bool DirectXPresentNow()
	{
		try
		{
			string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
			return DirectXPresent(File.Exists, Path.Combine(folderPath, "System32"), Environment.Is64BitOperatingSystem ? Path.Combine(folderPath, "SysWOW64") : null);
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.dx", ex);
			return false;
		}
	}

	public static bool HasNvidiaGpu()
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Enum\\PCI", writable: false);
			if (registryKey == null)
			{
				return false;
			}
			foreach (string item in from n in registryKey.GetSubKeyNames()
				where n.StartsWith("VEN_10DE&", StringComparison.OrdinalIgnoreCase)
				select n)
			{
				using RegistryKey registryKey2 = registryKey.OpenSubKey(item, writable: false);
				string[] array = registryKey2?.GetSubKeyNames() ?? Array.Empty<string>();
				foreach (string name in array)
				{
					using RegistryKey registryKey3 = registryKey2.OpenSubKey(name, writable: false);
					if (string.Equals(registryKey3?.GetValue("ClassGUID") as string, "{4d36e968-e325-11ce-bfc1-08002be10318}", StringComparison.OrdinalIgnoreCase) && registryKey3.GetSubKeyNames().Contains("Control", StringComparer.OrdinalIgnoreCase))
					{
						return true;
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.nvidia", ex);
		}
		return false;
	}
}
