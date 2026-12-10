using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services;

public static class PrinterDiscovery
{
	public sealed class DiscoveryServiceState
	{
		public string ServiceName;

		public string DisplayName;

		public bool Running;

		public string StartType = "Unknown";
	}

	public sealed class DiscoveryInput
	{
		public string QueueName = "";

		public bool IsNetwork;

		public string PortName = "";

		public bool PortIsWsd;

		public string PortStoredAddress = "";

		public bool? StoredAddressReachable;

		public List<DiscoveryServiceState> Services = new List<DiscoveryServiceState>();

		public bool? NetworkDiscoveryOn;

		public bool? FilePrinterSharingOn;

		public bool InRegistry;

		public bool ListedInSystem;

		public bool IsOffline;
	}

	public sealed class DiscoveryResult
	{
		public bool MatchesRestartDisappearance;

		public bool AtRisk;

		public bool ServicesNeedFix;

		public bool AddressLikelyChanged;

		public string Summary;

		public List<string> Findings = new List<string>();

		public List<string> Recommendations = new List<string>();
	}

	public static readonly string[] DiscoveryServiceNames = new string[4] { "fdPHost", "FDResPub", "SSDPSRV", "upnphost" };

	public static string DiscoveryServiceDisplayName(string serviceName)
	{
		return serviceName switch
		{
			"fdPHost" => "Function Discovery Provider Host", 
			"FDResPub" => "Function Discovery Resource Publication", 
			"SSDPSRV" => "SSDP Discovery", 
			"upnphost" => "UPnP Device Host", 
			_ => serviceName, 
		};
	}

	public static DiscoveryResult Evaluate(DiscoveryInput input)
	{
		if (input == null)
		{
			input = new DiscoveryInput();
		}
		DiscoveryResult discoveryResult = new DiscoveryResult();
		if (input.PortIsWsd)
		{
			discoveryResult.Findings.Add("Máy in đang dùng cổng " + (string.IsNullOrWhiteSpace(input.PortName) ? "WSD" : input.PortName) + " — WSD không lưu IP cố định, phụ thuộc dịch vụ tìm thiết bị (SSDP/UPnP) nên hay bị “mồ côi” khi router đổi IP/DHCP.");
		}
		else if (!string.IsNullOrWhiteSpace(input.PortName))
		{
			discoveryResult.Findings.Add("Máy in dùng cổng " + input.PortName + (string.IsNullOrWhiteSpace(input.PortStoredAddress) ? "." : (" — địa chỉ lưu trong cổng: " + input.PortStoredAddress + ".")));
		}
		if (!input.PortIsWsd && !string.IsNullOrWhiteSpace(input.PortStoredAddress))
		{
			if (input.StoredAddressReachable == false)
			{
				discoveryResult.AddressLikelyChanged = true;
				discoveryResult.Findings.Add("Địa chỉ IP lưu trong cổng (" + input.PortStoredAddress + ") hiện KHÔNG tới được — rất có thể máy in đã đổi IP do DHCP (router cấp IP mới).");
			}
			else if (input.StoredAddressReachable == true)
			{
				discoveryResult.Findings.Add("Địa chỉ IP lưu trong cổng (" + input.PortStoredAddress + ") vẫn tới được.");
			}
			else
			{
				discoveryResult.Findings.Add("Không kiểm tra được khả năng tới được của địa chỉ lưu trong cổng (" + input.PortStoredAddress + ").");
			}
		}
		Dictionary<string, DiscoveryServiceState> dictionary = new Dictionary<string, DiscoveryServiceState>(StringComparer.OrdinalIgnoreCase);
		if (input.Services != null)
		{
			foreach (DiscoveryServiceState service in input.Services)
			{
				if (service != null && !string.IsNullOrWhiteSpace(service.ServiceName))
				{
					dictionary[service.ServiceName] = service;
				}
			}
		}
		string[] discoveryServiceNames = DiscoveryServiceNames;
		foreach (string text in discoveryServiceNames)
		{
			string text2 = DiscoveryServiceDisplayName(text);
			if (!dictionary.TryGetValue(text, out var value))
			{
				discoveryResult.Findings.Add("Dịch vụ " + text2 + " (" + text + "): không đọc được trạng thái.");
				discoveryResult.ServicesNeedFix = true;
			}
			else if (!value.Running || (!string.Equals(value.StartType, "Automatic", StringComparison.OrdinalIgnoreCase) && !string.Equals(value.StartType, "Auto", StringComparison.OrdinalIgnoreCase)))
			{
				discoveryResult.ServicesNeedFix = true;
				discoveryResult.Findings.Add("Dịch vụ " + text2 + " (" + text + "): " + (value.Running ? "đang chạy" : "CHƯA CHẠY") + " · StartType = " + (value.StartType ?? "Unknown") + " — máy in mạng có thể không được tìm thấy sau khởi động.");
			}
			else
			{
				discoveryResult.Findings.Add("Dịch vụ " + text2 + " (" + text + "): đang chạy · Automatic — OK.");
			}
		}
		if (input.NetworkDiscoveryOn == false)
		{
			discoveryResult.Findings.Add("Network discovery đang TẮT — máy tính không tự tìm thiết bị mạng.");
		}
		else if (input.NetworkDiscoveryOn == true)
		{
			discoveryResult.Findings.Add("Network discovery đang BẬT.");
		}
		else
		{
			discoveryResult.Findings.Add("Không đọc được trạng thái Network discovery.");
		}
		if (input.FilePrinterSharingOn == false)
		{
			discoveryResult.Findings.Add("File and Printer Sharing đang TẮT.");
		}
		else if (input.FilePrinterSharingOn == true)
		{
			discoveryResult.Findings.Add("File and Printer Sharing đang BẬT.");
		}
		else
		{
			discoveryResult.Findings.Add("Không đọc được trạng thái File and Printer Sharing.");
		}
		if (input.InRegistry && !input.ListedInSystem)
		{
			discoveryResult.Findings.Add("Máy in CÓ trong registry nhưng hệ thống KHÔNG liệt kê — đúng hiện tượng “mất sau khởi động lại”.");
		}
		else if (input.InRegistry && input.IsOffline)
		{
			discoveryResult.Findings.Add("Máy in có trong registry nhưng đang Offline.");
		}
		else if (!input.InRegistry)
		{
			discoveryResult.Findings.Add("Máy in KHÔNG có trong registry — chưa từng cài / đã bị gỡ khỏi hệ thống.");
		}
		bool flag = input.PortIsWsd || discoveryResult.AddressLikelyChanged || discoveryResult.ServicesNeedFix;
		discoveryResult.MatchesRestartDisappearance = (input.IsNetwork & flag) && input.InRegistry && (input.IsOffline || !input.ListedInSystem);
		discoveryResult.AtRisk = input.IsNetwork && !discoveryResult.MatchesRestartDisappearance && input.ListedInSystem && !input.IsOffline && (input.PortIsWsd || discoveryResult.ServicesNeedFix);
		if (discoveryResult.MatchesRestartDisappearance)
		{
			discoveryResult.Summary = "Windows chưa kịp tìm lại máy in mạng sau khi khởi động (máy in đổi IP, hoặc dịch vụ tìm thiết bị chưa chạy) — mở driver lên là kích hoạt tìm lại nên máy in hiện ra.";
		}
		else if (discoveryResult.AtRisk)
		{
			discoveryResult.Summary = "Máy in đang online, nhưng có nguy cơ mất sau khởi động lại (cổng WSD / dịch vụ tìm thiết bị chưa sẵn sàng).";
		}
		else if (!input.IsNetwork)
		{
			discoveryResult.Summary = "Đây không phải máy in mạng — lỗi “mất sau khởi động lại” kiểu WSD/DHCP không áp dụng.";
		}
		else
		{
			discoveryResult.Summary = "Không thấy dấu hiệu của lỗi “mất máy in sau khởi động lại” (WSD/DHCP/dịch vụ tìm thiết bị).";
		}
		if (discoveryResult.ServicesNeedFix)
		{
			discoveryResult.Recommendations.Add("Bật + chạy 4 dịch vụ tìm thiết bị (nút “Bật + chạy 4 dịch vụ tìm thiết bị”).");
		}
		if (discoveryResult.MatchesRestartDisappearance || discoveryResult.AtRisk)
		{
			discoveryResult.Recommendations.Add("Bấm “Tìm lại máy in ngay” — khởi động lại spooler + 4 dịch vụ tìm thiết bị + liệt kê lại (bản lập trình của việc “mở driver lên”).");
		}
		if (input.PortIsWsd)
		{
			discoveryResult.Recommendations.Add("Chuyển cổng WSD → Standard TCP/IP theo IP hiện tại của máy in (xem IP trên màn hình máy in / router). ⚠ Phải đặt IP tĩnh / đặt trước IP (DHCP reservation) cho máy in trên router, không thì IP đổi lại mất tiếp. Giữ cổng cũ, không xóa máy in.");
		}
		if (discoveryResult.AddressLikelyChanged)
		{
			discoveryResult.Recommendations.Add("Xác nhận IP hiện tại của máy in (màn hình máy in / router), nhập vào ô “IP hiện tại” rồi bấm “Chuyển sang cổng TCP/IP”.");
		}
		if (input.NetworkDiscoveryOn == false)
		{
			discoveryResult.Recommendations.Add("Bật Network discovery (Settings → Network → Advanced network settings → Network discovery), rồi bấm “Kiểm tra lại”.");
		}
		return discoveryResult;
	}
}
