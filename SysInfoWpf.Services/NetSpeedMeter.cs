using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.NetworkInformation;

namespace SysInfoWpf.Services;

internal sealed class NetSpeedMeter
{
	private long _rx = -1L;

	private long _tx = -1L;

	private long _atMs;

	private readonly object _lock = new object();

	public double DownBps { get; private set; }

	public double UpBps { get; private set; }

	public string Adapters { get; private set; } = "";

	private static bool IsVirtual(NetworkInterface n)
	{
		string text = (n.Description + " " + n.Name).ToLowerInvariant();
		string[] array = new string[15]
		{
			"hyper-v", "vethernet", "wsl", "vmware", "virtualbox", "loopback", "pseudo", "npcap", "tap-windows", "wan miniport",
			"kernel debug", "teredo", "isatap", "filter-0", "scheduler-0"
		};
		foreach (string value in array)
		{
			if (text.Contains(value))
			{
				return true;
			}
		}
		return false;
	}

	public bool Sample()
	{
		lock (_lock)
		{
			return SampleCore();
		}
	}

	private bool SampleCore()
	{
		long num = 0L;
		long num2 = 0L;
		List<string> list = new List<string>();
		try
		{
			NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
			foreach (NetworkInterface networkInterface in allNetworkInterfaces)
			{
				if (networkInterface.OperationalStatus == OperationalStatus.Up && networkInterface.NetworkInterfaceType != NetworkInterfaceType.Loopback && networkInterface.NetworkInterfaceType != NetworkInterfaceType.Tunnel && !IsVirtual(networkInterface))
				{
					IPInterfaceStatistics iPStatistics;
					try
					{
						iPStatistics = networkInterface.GetIPStatistics();
					}
					catch (Exception)
					{
						continue;
					}
					num += iPStatistics.BytesReceived;
					num2 += iPStatistics.BytesSent;
					list.Add(networkInterface.Name);
				}
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("NetSpeedMeter", ex2);
			return false;
		}
		long tickCount = Environment.TickCount64;
		bool result = false;
		if (_rx >= 0 && tickCount > _atMs)
		{
			double num3 = (double)(tickCount - _atMs) / 1000.0;
			DownBps = ((num >= _rx) ? ((double)(num - _rx) / num3) : 0.0);
			UpBps = ((num2 >= _tx) ? ((double)(num2 - _tx) / num3) : 0.0);
			result = true;
		}
		_rx = num;
		_tx = num2;
		_atMs = tickCount;
		Adapters = string.Join(", ", list);
		return result;
	}

	public static string Format(double bytesPerSec, bool bits)
	{
		return Format(bytesPerSec, bits, LanguageManager.Culture);
	}

	public static string Format(double bytesPerSec, bool bits, CultureInfo culture)
	{
		CultureInfo cultureInfo = culture ?? CultureInfo.InvariantCulture;
		double num = Math.Max(0.0, bytesPerSec) * (double)((!bits) ? 1 : 8);
		string[] array = ((!bits) ? new string[4] { "B/s", "KB/s", "MB/s", "GB/s" } : new string[4] { "b/s", "Kb/s", "Mb/s", "Gb/s" });
		int num2 = 0;
		while (num >= 1000.0 && num2 < array.Length - 1)
		{
			num /= 1024.0;
			num2++;
		}
		string text;
		if (num2 != 0)
		{
			if (num < 10.0)
			{
				text = num.ToString("0.00", cultureInfo);
			}
			else
			{
				text = ((num < 100.0) ? num.ToString("0.0", cultureInfo) : num.ToString("0", cultureInfo));
			}
		}
		else
		{
			text = num.ToString("0", cultureInfo);
		}
		return text + " " + array[num2];
	}
}
