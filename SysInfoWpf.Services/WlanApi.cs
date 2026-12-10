using System;
using System.Runtime.InteropServices;
using System.Text;

namespace SysInfoWpf.Services;

public static class WlanApi
{
	private const int OpCurrentConnection = 7;

	private const int InterfaceInfoSize = 532;

	[DllImport("wlanapi.dll")]
	private static extern uint WlanOpenHandle(uint clientVersion, nint reserved, out uint negotiated, out nint handle);

	[DllImport("wlanapi.dll")]
	private static extern uint WlanCloseHandle(nint handle, nint reserved);

	[DllImport("wlanapi.dll")]
	private static extern uint WlanEnumInterfaces(nint handle, nint reserved, out nint list);

	[DllImport("wlanapi.dll")]
	private static extern uint WlanQueryInterface(nint handle, ref Guid guid, int opCode, nint reserved, out uint size, out nint data, out int valueType);

	[DllImport("wlanapi.dll")]
	private static extern void WlanFreeMemory(nint p);

	private static string Phy(int t)
	{
		switch (t)
		{
		case 4:
			return "802.11a";
		case 5:
			return "802.11b";
		case 6:
			return "802.11g";
		case 7:
			return "Wi-Fi 4   (802.11n)";
		case 8:
			return "Wi-Fi 5   (802.11ac)";
		case 9:
			return "802.11ad (WiGig)";
		case 10:
			return "Wi-Fi 6 / 6E   (802.11ax)";
		case 11:
			return "Wi-Fi 7   (802.11be)";
		default:
			if (t <= 0)
			{
				return "";
			}
			return "PHY type " + t;
		}
	}

	private static string Auth(int a)
	{
		switch (a)
		{
		case 1:
			return "Open";
		case 2:
			return "Shared key";
		case 3:
			return "WPA-Enterprise";
		case 4:
			return "WPA-Personal";
		case 6:
			return "WPA2-Enterprise";
		case 7:
			return "WPA2-Personal";
		case 8:
			return "WPA3-Enterprise";
		case 9:
			return "WPA3-Personal (SAE)";
		case 10:
			return "OWE (Enhanced Open)";
		default:
			if (a <= 0)
			{
				return "";
			}
			return "Mã " + a;
		}
	}

	private static string Cipher(int c)
	{
		return c switch
		{
			0 => "Không mã hóa", 
			1 => "WEP-40", 
			2 => "TKIP", 
			4 => "CCMP (AES)", 
			5 => "WEP-104", 
			8 => "GCMP", 
			9 => "GCMP-256", 
			_ => "", 
		};
	}

	public static WlanInfo Query()
	{
		nint handle = IntPtr.Zero;
		try
		{
			if (WlanOpenHandle(2u, IntPtr.Zero, out var negotiated, out handle) != 0)
			{
				return null;
			}
			if (WlanEnumInterfaces(handle, IntPtr.Zero, out var list) != 0)
			{
				return null;
			}
			try
			{
				int num = Marshal.ReadInt32(list, 0);
				for (int i = 0; i < num; i++)
				{
					nint num2 = IntPtr.Add(list, 8 + i * 532);
					byte[] array = new byte[16];
					Marshal.Copy(num2, array, 0, 16);
					Guid guid = new Guid(array);
					if (Marshal.ReadInt32(num2, 528) != 1 || WlanQueryInterface(handle, ref guid, 7, IntPtr.Zero, out negotiated, out var data, out var _) != 0)
					{
						continue;
					}
					try
					{
						int num3 = Math.Min(32, Marshal.ReadInt32(data, 520));
						byte[] array2 = new byte[num3];
						if (num3 > 0)
						{
							Marshal.Copy(IntPtr.Add(data, 524), array2, 0, num3);
						}
						return new WlanInfo
						{
							Ssid = Encoding.UTF8.GetString(array2),
							Phy = Phy(Marshal.ReadInt32(data, 568)),
							SignalPct = Marshal.ReadInt32(data, 576),
							RxMbps = Marshal.ReadInt32(data, 580) / 1000,
							TxMbps = Marshal.ReadInt32(data, 584) / 1000,
							Auth = Auth(Marshal.ReadInt32(data, 596)),
							Cipher = Cipher(Marshal.ReadInt32(data, 600))
						};
					}
					finally
					{
						WlanFreeMemory(data);
					}
				}
			}
			finally
			{
				WlanFreeMemory(list);
			}
			return null;
		}
		catch (Exception ex)
		{
			Diag.Log("Network", "Warn", "WlanAPI lỗi: " + Diag.Reason(ex), ex);
			return null;
		}
		finally
		{
			if (handle != IntPtr.Zero)
			{
				WlanCloseHandle(handle, IntPtr.Zero);
			}
		}
	}
}
