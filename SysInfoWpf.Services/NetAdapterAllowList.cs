using System;
using System.Collections.Generic;
using System.Net.NetworkInformation;

namespace SysInfoWpf.Services;

public sealed class NetAdapterAllowList
{
	public const int RefreshMs = 60000;

	private HashSet<string> _ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private long _at = -4611686018427387904L;

	private volatile bool _dirty = true;

	private bool _hooked;

	public bool Allows(string lhmIdentifier)
	{
		long tickCount = Environment.TickCount64;
		if (!_hooked)
		{
			_hooked = true;
			try
			{
				NetworkChange.NetworkAddressChanged += (object? s, EventArgs e) =>
				{
					_dirty = true;
				};
				NetworkChange.NetworkAvailabilityChanged += (object? s, NetworkAvailabilityEventArgs e) =>
				{
					_dirty = true;
				};
			}
			catch (Exception ex)
			{
				Diag.Silent("NetAdapterAllowList.Hook", ex);
			}
		}
		if (_dirty || tickCount - _at >= 60000)
		{
			_dirty = false;
			_at = tickCount;
			_ids = Scan();
		}
		return NetAdapterFilter.Allows(lhmIdentifier, _ids);
	}

	private static HashSet<string> Scan()
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		try
		{
			NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
			foreach (NetworkInterface networkInterface in allNetworkInterfaces)
			{
				if (NetAdapterFilter.IsPhysicalUp(networkInterface.Name, networkInterface.Description, networkInterface.NetworkInterfaceType, networkInterface.OperationalStatus))
				{
					hashSet.Add(networkInterface.Id);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NetAdapterAllowList.Scan", ex);
		}
		return hashSet;
	}
}
