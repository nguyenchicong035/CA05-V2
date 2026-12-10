using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace SysInfoWpf.Services;

public static class NvApiInfo
{
	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate nint QueryFn(uint id);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int InitFn();

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int EnumFn([Out] nint[] handles, out int count);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int RamMakerFn(nint gpu, out int maker);

	private const uint ID_Initialize = 22079528u;

	private const uint ID_EnumPhysicalGPUs = 3853292063u;

	private const uint ID_GetRamMaker = 1118740842u;

	private static readonly string[] Makers = new string[11]
	{
		"", "Samsung", "Qimonda", "Elpida", "Etron", "Nanya", "SK Hynix", "Mosel Vitelic", "Winbond", "Elite",
		"Micron"
	};

	private static List<string> _cache;

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern nint LoadLibrary(string name);

	[DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true)]
	private static extern nint GetProcAddress(nint h, string name);

	public static IReadOnlyList<string> RamMakers()
	{
		if (_cache != null)
		{
			return _cache;
		}
		List<string> list = new List<string>();
		try
		{
			if (Environment.Is64BitProcess && OperatingSystem.IsWindows())
			{
				nint num = LoadLibrary("nvapi64.dll");
				nint num2 = ((num != IntPtr.Zero) ? GetProcAddress(num, "nvapi_QueryInterface") : IntPtr.Zero);
				if (num2 != IntPtr.Zero)
				{
					QueryFn delegateForFunctionPointer = Marshal.GetDelegateForFunctionPointer<QueryFn>(num2);
					nint num3 = delegateForFunctionPointer(22079528u);
					nint num4 = delegateForFunctionPointer(3853292063u);
					nint num5 = delegateForFunctionPointer(1118740842u);
					if (num3 != IntPtr.Zero && num4 != IntPtr.Zero && num5 != IntPtr.Zero && Marshal.GetDelegateForFunctionPointer<InitFn>(num3)() == 0)
					{
						nint[] array = new nint[64];
						if (Marshal.GetDelegateForFunctionPointer<EnumFn>(num4)(array, out var count) == 0)
						{
							RamMakerFn delegateForFunctionPointer2 = Marshal.GetDelegateForFunctionPointer<RamMakerFn>(num5);
							for (int i = 0; i < count && i < 64; i++)
							{
								string item = "";
								try
								{
									if (delegateForFunctionPointer2(array[i], out var maker) == 0 && maker > 0 && maker < Makers.Length)
									{
										item = Makers[maker];
									}
								}
								catch (Exception ex)
								{
									Diag.Silent("NvApiInfo.Catch", ex);
								}
								list.Add(item);
							}
						}
					}
				}
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("NvApiInfo", ex2);
		}
		_cache = list;
		return list;
	}

	public static string SingleRamMaker()
	{
		IReadOnlyList<string> readOnlyList = RamMakers();
		string text = null;
		foreach (string item in readOnlyList)
		{
			if (item.Length == 0)
			{
				return "";
			}
			if (text == null)
			{
				text = item;
			}
			else if (text != item)
			{
				return "";
			}
		}
		return text ?? "";
	}
}
