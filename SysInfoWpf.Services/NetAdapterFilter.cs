using System;
using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class NetAdapterFilter
{
	private static readonly string[] VirtualWords = new string[39]
	{
		"QoS Packet Scheduler", "WFP ", "LightWeight Filter", "Filter Driver", "WAN Miniport", "Hyper-V", "vEthernet", "Virtual", "Loopback", "Pseudo-Interface",
		"Bluetooth", "Personal Area Network", "Wi-Fi Direct", "WiFi Direct", "Kernel Debug", "Teredo", "ISATAP", "6to4", "IP-HTTPS", "TAP-Windows",
		"TAP-", "Wintun", "WireGuard", "OpenVPN", "Tailscale", "ZeroTier", "VMware", "VirtualBox", "Npcap", "AnyConnect",
		"Fortinet", "PANGP", "Container", "Docker", "WSL", "KM-TEST", "RAS Async", "Microsoft ISATAP", "Network Monitor"
	};

	private static readonly string[] FilterWords = new string[38]
	{
		"Filter Driver", "Native WiFi Filter", "Virtual WiFi Filter", "LightWeight Filter", "QoS Packet Scheduler", "WFP ", "-WFP", "Npcap", "WinPcap", "Network Monitor",
		"WAN Miniport", "Kernel Debug", "Teredo", "6to4", "IP-HTTPS", "isatap", "Pseudo-Interface", "Loopback", "RAS Async", "Wi-Fi Direct",
		"WiFi Direct", "KM-TEST", "Hyper-V", "vEthernet", "Virtual", "VMware", "VirtualBox", "TAP-Windows", "TAP Adapter", "Wintun",
		"WireGuard", "OpenVPN", "ZeroTier", "Tailscale", "Hamachi", "Container", "Docker", "WSL"
	};

	private static readonly Regex FilterInstanceSuffix = new Regex("-\\d{4}$", RegexOptions.CultureInvariant);

	public static bool IsPhysicalUp(string name, string description, NetworkInterfaceType type, OperationalStatus status)
	{
		if (status != OperationalStatus.Up)
		{
			return false;
		}
		if (type == NetworkInterfaceType.Unknown || (uint)(type - 23) <= 1u || type == NetworkInterfaceType.Tunnel)
		{
			return false;
		}
		name = (name ?? "").Trim();
		description = (description ?? "").Trim();
		if (name.Length == 0 && description.Length == 0)
		{
			return false;
		}
		if (name.StartsWith("Local Area Connection*", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		string[] virtualWords = VirtualWords;
		foreach (string value in virtualWords)
		{
			if (name.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0 || description.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return false;
			}
		}
		return true;
	}

	public static bool IsVirtualOrFilter(string name, string description, bool isUp = false, NetworkInterfaceType? type = null)
	{
		if (type == NetworkInterfaceType.Loopback || type == NetworkInterfaceType.Tunnel)
		{
			return true;
		}
		name = (name ?? "").Trim();
		description = (description ?? "").Trim();
		if (name.Length == 0 && description.Length == 0)
		{
			return true;
		}
		if (name.StartsWith("Local Area Connection*", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (FilterInstanceSuffix.IsMatch(name) || FilterInstanceSuffix.IsMatch(description))
		{
			return true;
		}
		string[] filterWords = FilterWords;
		foreach (string value in filterWords)
		{
			if (name.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0 || description.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return true;
			}
		}
		if (name.IndexOf("Bluetooth", StringComparison.OrdinalIgnoreCase) >= 0 || description.IndexOf("Bluetooth", StringComparison.OrdinalIgnoreCase) >= 0 || description.IndexOf("Personal Area Network", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return !isUp;
		}
		return false;
	}

	public static string NicIdFromLhmIdentifier(string identifier)
	{
		if (string.IsNullOrEmpty(identifier))
		{
			return "";
		}
		int num = identifier.IndexOf("/nic/", StringComparison.OrdinalIgnoreCase);
		if (num < 0)
		{
			return "";
		}
		string text = identifier.Substring(num + "/nic/".Length);
		int num2 = text.IndexOf('/');
		if (num2 >= 0)
		{
			text = text.Substring(0, num2);
		}
		try
		{
			text = Uri.UnescapeDataString(text);
		}
		catch (Exception)
		{
			return "";
		}
		return text.Trim();
	}

	public static bool Allows(string lhmIdentifier, ICollection<string> allowedIds)
	{
		if (allowedIds == null || allowedIds.Count == 0)
		{
			return false;
		}
		string text = NicIdFromLhmIdentifier(lhmIdentifier);
		if (text.Length > 0)
		{
			return allowedIds.Contains(text);
		}
		return false;
	}
}
