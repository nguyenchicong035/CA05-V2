using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace SysInfoWpf.Services;

internal static class DxgiLuminance
{
	public sealed class OutInfo
	{
		public string Device = "";

		public double Max;

		public double MaxFull;

		public double Min;

		public uint Bits;

		public int ColorSpace;

		public int CurW;

		public int CurH;

		public int CurHz;
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct DEVMODEW
	{
		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
		public string dmDeviceName;

		public ushort dmSpecVersion;

		public ushort dmDriverVersion;

		public ushort dmSize;

		public ushort dmDriverExtra;

		public uint dmFields;

		public int dmPositionX;

		public int dmPositionY;

		public uint dmDisplayOrientation;

		public uint dmDisplayFixedOutput;

		public short dmColor;

		public short dmDuplex;

		public short dmYResolution;

		public short dmTTOption;

		public short dmCollate;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
		public string dmFormName;

		public ushort dmLogPixels;

		public uint dmBitsPerPel;

		public uint dmPelsWidth;

		public uint dmPelsHeight;

		public uint dmDisplayFlags;

		public uint dmDisplayFrequency;

		public uint dmICMMethod;

		public uint dmICMIntent;

		public uint dmMediaType;

		public uint dmDitherType;

		public uint dmReserved1;

		public uint dmReserved2;

		public uint dmPanningWidth;

		public uint dmPanningHeight;
	}

	private struct DXGI_OUTPUT_DESC1
	{
		public unsafe fixed char DeviceName[32];

		public int Left;

		public int Top;

		public int Right;

		public int Bottom;

		public int AttachedToDesktop;

		public int Rotation;

		public nint Monitor;

		public uint BitsPerColor;

		public int ColorSpace;

		public float Rx;

		public float Ry;

		public float Gx;

		public float Gy;

		public float Bx;

		public float By;

		public float Wx;

		public float Wy;

		public float MinLuminance;

		public float MaxLuminance;

		public float MaxFullFrameLuminance;
	}

	private static readonly Guid IidFactory1 = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");

	private static readonly Guid IidOutput6 = new Guid("068346e8-aaec-4b84-add7-137f513f77a1");

	[DllImport("dxgi.dll", ExactSpelling = true)]
	private static extern int CreateDXGIFactory1(ref Guid riid, out nint ppFactory);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern bool EnumDisplaySettingsW(string lpszDeviceName, int iModeNum, ref DEVMODEW lpDevMode);

	public static bool TryGetDisplayMode(string deviceName, out int w, out int h, out int hz)
	{
		w = 0;
		h = 0;
		hz = 0;
		try
		{
			DEVMODEW lpDevMode = new DEVMODEW
			{
				dmSize = (ushort)Marshal.SizeOf<DEVMODEW>()
			};
			if (EnumDisplaySettingsW(string.IsNullOrWhiteSpace(deviceName) ? null : deviceName.TrimEnd('\0'), -1, ref lpDevMode))
			{
				w = (int)lpDevMode.dmPelsWidth;
				h = (int)lpDevMode.dmPelsHeight;
				hz = (int)lpDevMode.dmDisplayFrequency;
				return w > 0 && h > 0;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Collector.Catch", ex);
		}
		return false;
	}

	private unsafe static void* Slot(nint obj, int index)
	{
		return *(void**)((nint)(*(IntPtr*)obj) + (nint)index * (nint)sizeof(void*));
	}

	private unsafe static void Release(nint o)
	{
		if (o != IntPtr.Zero)
		{
			((delegate* unmanaged[Stdcall]<nint, uint>)Slot(o, 2))(o);
		}
	}

	public unsafe static List<OutInfo> Read()
	{
		List<OutInfo> list = new List<OutInfo>();
		nint ppFactory = IntPtr.Zero;
		try
		{
			Guid riid = IidFactory1;
			if (CreateDXGIFactory1(ref riid, out ppFactory) < 0 || ppFactory == IntPtr.Zero)
			{
				return list;
			}
			for (uint num = 0u; num < 16; num++)
			{
				nint zero = IntPtr.Zero;
				if (((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Slot(ppFactory, 12))(ppFactory, num, &zero) < 0 || zero == IntPtr.Zero)
				{
					break;
				}
				try
				{
					for (uint num2 = 0u; num2 < 16; num2++)
					{
						nint zero2 = IntPtr.Zero;
						if (((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Slot(zero, 7))(zero, num2, &zero2) < 0 || zero2 == IntPtr.Zero)
						{
							break;
						}
						nint zero3 = IntPtr.Zero;
						try
						{
							Guid iidOutput = IidOutput6;
							if (((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Slot(zero2, 0))(zero2, &iidOutput, &zero3) < 0 || zero3 == IntPtr.Zero)
							{
								continue;
							}
							DXGI_OUTPUT_DESC1 dXGI_OUTPUT_DESC = default;
							if (((delegate* unmanaged[Stdcall]<nint, DXGI_OUTPUT_DESC1*, int>)Slot(zero3, 27))(zero3, &dXGI_OUTPUT_DESC) >= 0 && dXGI_OUTPUT_DESC.AttachedToDesktop != 0)
							{
								string text = new string(dXGI_OUTPUT_DESC.DeviceName).TrimEnd('\0');
								TryGetDisplayMode(text, out var w, out var h, out var hz);
								if (w <= 0 || h <= 0)
								{
									w = Math.Max(0, dXGI_OUTPUT_DESC.Right - dXGI_OUTPUT_DESC.Left);
									h = Math.Max(0, dXGI_OUTPUT_DESC.Bottom - dXGI_OUTPUT_DESC.Top);
								}
								list.Add(new OutInfo
								{
									Device = text,
									Max = dXGI_OUTPUT_DESC.MaxLuminance,
									MaxFull = dXGI_OUTPUT_DESC.MaxFullFrameLuminance,
									Min = dXGI_OUTPUT_DESC.MinLuminance,
									Bits = dXGI_OUTPUT_DESC.BitsPerColor,
									ColorSpace = dXGI_OUTPUT_DESC.ColorSpace,
									CurW = w,
									CurH = h,
									CurHz = hz
								});
							}
						}
						finally
						{
							Release(zero3);
							Release(zero2);
						}
					}
				}
				finally
				{
					Release(zero);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Log("Display", "Info", "Không đọc được độ sáng từ DXGI: " + Diag.Reason(ex), ex);
		}
		finally
		{
			Release(ppFactory);
		}
		return list;
	}
}
