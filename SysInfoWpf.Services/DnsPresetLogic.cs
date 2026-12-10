using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;

namespace SysInfoWpf.Services;

public static class DnsPresetLogic
{
	public enum DnsOutcome
	{
		Success,
		Partial,
		Failed
	}

	private static readonly string[] VirtualMarkers = new string[26]
	{
		"vmware", "virtualbox", "hyper-v", "vethernet", "virtual", "tap-windows", "tap adapter", "wintun", "wireguard", "openvpn",
		"zerotier", "tailscale", "hamachi", "npcap", "loopback", "bluetooth", "wi-fi direct", "teredo", "isatap", "lightweight filter",
		"wfp native", "wfp 802.3", "filter-0000", "qos packet scheduler", "kernel debug", "local area connection*"
	};

	public static string ActivePreset(string staticServers, string firstDns)
	{
		string text = (staticServers ?? "").Trim();
		if (text.Length == 0)
		{
			return "dhcp";
		}
		switch (text.Split(new char[3] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries)[0])
		{
		case "1.1.1.1":
		case "1.0.0.1":
			return "1.1.1.1";
		case "8.8.8.8":
		case "8.8.4.4":
			return "8.8.8.8";
		case "94.140.14.14":
		case "94.140.15.15":
			return "94.140.14.14";
		default:
			return "";
		}
	}

	private static string[] SplitServers(string s)
	{
		return (s ?? "").Split(new char[3] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries);
	}

	private static bool SameIp(string a, string b)
	{
		if (!IPAddress.TryParse(a, out IPAddress address) || !IPAddress.TryParse(b, out IPAddress address2))
		{
			return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
		}
		return address.Equals(address2);
	}

	public static (bool Primary, bool Secondary) CheckServers(string nameServer, string primary, string secondary)
	{
		string[] array = SplitServers(nameServer);
		if (string.IsNullOrWhiteSpace(primary))
		{
			return (Primary: array.Length == 0, Secondary: array.Length == 0);
		}
		bool item = array.Length != 0 && SameIp(array[0], primary);
		bool item2 = string.IsNullOrWhiteSpace(secondary) || (array.Length > 1 && SameIp(array[1], secondary));
		return (Primary: item, Secondary: item2);
	}

	public static DnsOutcome NicOutcome(bool v4Primary, bool v4Secondary, bool v6Primary, bool v6Secondary)
	{
		if (v4Primary)
		{
			if (!(v4Secondary & v6Primary & v6Secondary))
			{
				return DnsOutcome.Partial;
			}
			return DnsOutcome.Success;
		}
		return DnsOutcome.Failed;
	}

	public static DnsOutcome Combine(IReadOnlyCollection<DnsOutcome> nics, bool flushOk)
	{
		if (nics == null || nics.Count == 0 || nics.All((DnsOutcome o) => o == DnsOutcome.Failed))
		{
			return DnsOutcome.Failed;
		}
		if (!(nics.All((DnsOutcome o) => o == DnsOutcome.Success) & flushOk))
		{
			return DnsOutcome.Partial;
		}
		return DnsOutcome.Success;
	}

	public static bool IsVirtualAdapter(string name, string description)
	{
		if (NetAdapterFilter.IsVirtualOrFilter(name, description))
		{
			return true;
		}
		string text = (name + " " + description).ToLowerInvariant();
		string[] virtualMarkers = VirtualMarkers;
		foreach (string value in virtualMarkers)
		{
			if (text.Contains(value))
			{
				return true;
			}
		}
		return false;
	}

	public static (string Primary, string Secondary) Ipv6For(string ipv4Primary)
	{
		return (ipv4Primary ?? "").Trim() switch
		{
			"1.1.1.1" => (Primary: "2606:4700:4700::1111", Secondary: "2606:4700:4700::1001"), 
			"8.8.8.8" => (Primary: "2001:4860:4860::8888", Secondary: "2001:4860:4860::8844"), 
			"94.140.14.14" => (Primary: "2a10:50c0::ad1:ff", Secondary: "2a10:50c0::ad2:ff"), 
			_ => (Primary: null, Secondary: null), 
		};
	}
}
