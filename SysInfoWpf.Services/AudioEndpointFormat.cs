using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace SysInfoWpf.Services;

public static class AudioEndpointFormat
{
	[ComImport]
	[Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
	private class MMDeviceEnumeratorCom
	{
	}

	[ComImport]
	[Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IMMDeviceEnumerator
	{
		[PreserveSig]
		int EnumAudioEndpoints(int dataFlow, int stateMask, out nint devices);

		[PreserveSig]
		int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
	}

	[ComImport]
	[Guid("D666063F-1587-4E43-81F1-B948E807363F")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IMMDevice
	{
		[PreserveSig]
		int Activate(ref Guid iid, int clsCtx, nint activationParams, out nint iface);

		[PreserveSig]
		int OpenPropertyStore(int access, out nint store);

		[PreserveSig]
		int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);

		[PreserveSig]
		int GetState(out int state);
	}

	private const string MmKey = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\MMDevices\\Audio\\";

	private const string PkDeviceFormat = "{f19f064d-082c-4e27-bc73-6882a1bb8e4c},0";

	private const string PkDeviceDesc = "{a45c254e-df1c-4efd-8020-67d146a850e0},2";

	private const string PkInterfaceName = "{b3f8fa53-0004-438e-9003-51a46e139bfc},6";

	public static AudioFormat ParseFormatBlob(byte[] blob)
	{
		if (blob == null || blob.Length < 24)
		{
			return null;
		}
		ushort num = BitConverter.ToUInt16(blob, 8);
		int num2 = BitConverter.ToUInt16(blob, 10);
		int num3 = (int)BitConverter.ToUInt32(blob, 12);
		int num4 = BitConverter.ToUInt16(blob, 22);
		if (num == 65534 && blob.Length >= 36)
		{
			int num5 = BitConverter.ToUInt16(blob, 26);
			if (num5 > 0 && num5 <= num4)
			{
				num4 = num5;
			}
		}
		if (num2 <= 0 || num2 > 32 || num3 < 4000 || num3 > 768000 || num4 <= 0 || num4 > 64)
		{
			return null;
		}
		return new AudioFormat
		{
			Channels = num2,
			SampleRate = num3,
			Bits = num4
		};
	}

	public static string RegistryKeyFromDeviceId(string id)
	{
		if (string.IsNullOrEmpty(id))
		{
			return null;
		}
		int num = id.LastIndexOf("}.{", StringComparison.Ordinal);
		if (num < 0)
		{
			return null;
		}
		return id.Substring(num + 2);
	}

	public static bool TryReadDefault(bool capture, out string name, out AudioFormat format)
	{
		name = null;
		format = null;
		string text = RegistryKeyFromDeviceId(DefaultEndpointId(capture));
		if (text == null)
		{
			return false;
		}
		using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\MMDevices\\Audio\\" + (capture ? "Capture\\" : "Render\\") + text + "\\Properties"))
		{
			if (registryKey == null)
			{
				return false;
			}
			string text2 = registryKey.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2") as string;
			string text3 = registryKey.GetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},6") as string;
			name = (string.IsNullOrWhiteSpace(text3) ? text2 : (text2 + " (" + text3 + ")"));
			format = ParseFormatBlob(registryKey.GetValue("{f19f064d-082c-4e27-bc73-6882a1bb8e4c},0") as byte[]);
		}
		return !string.IsNullOrWhiteSpace(name);
	}

	private static string DefaultEndpointId(bool capture)
	{
		IMMDeviceEnumerator iMMDeviceEnumerator = null;
		IMMDevice device = null;
		try
		{
			iMMDeviceEnumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
			if (iMMDeviceEnumerator.GetDefaultAudioEndpoint(capture ? 1 : 0, 0, out device) != 0 || device == null)
			{
				return null;
			}
			string id;
			return (device.GetId(out id) == 0) ? id : null;
		}
		catch (Exception ex)
		{
			Diag.Silent("Audio.DefaultEndpoint", ex);
			return null;
		}
		finally
		{
			if (device != null)
			{
				Marshal.ReleaseComObject(device);
			}
			if (iMMDeviceEnumerator != null)
			{
				Marshal.ReleaseComObject(iMMDeviceEnumerator);
			}
		}
	}
}
