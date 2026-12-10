using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace SysInfoWpf.Services;

public static class LevelZeroNpu
{
	private struct DeviceProps
	{
		public uint stype;

		public nint pNext;

		public uint type;

		public uint vendorId;

		public uint deviceId;

		public uint flags;

		public uint subdeviceId;

		public uint coreClockRate;

		public ulong maxMemAllocSize;

		public uint maxHardwareContexts;

		public uint maxCommandQueuePriority;

		public uint numThreadsPerEU;

		public uint physicalEUSimdWidth;

		public uint numEUsPerSubslice;

		public uint numSubslicesPerSlice;

		public uint numSlices;

		public ulong timerResolution;

		public uint timestampValidBits;

		public uint kernelTimestampValidBits;

		public unsafe fixed byte uuid[16];

		public unsafe fixed byte name[256];
	}

	private struct MemProps
	{
		public uint stype;

		public nint pNext;

		public uint flags;

		public uint maxClockRate;

		public uint maxBusWidth;

		public ulong totalSize;

		public unsafe fixed byte name[256];
	}

	private struct QueueGroupProps
	{
		public uint stype;

		public nint pNext;

		public uint flags;

		public nuint maxMemoryFillPatternSize;

		public uint numQueues;
	}

	private struct DriverProps
	{
		public uint stype;

		public nint pNext;

		public unsafe fixed byte uuid[16];

		public uint driverVersion;
	}

	private struct Desc3
	{
		public uint stype;

		public nint pNext;

		public uint flags;
	}

	private struct QueueDesc
	{
		public uint stype;

		public nint pNext;

		public uint ordinal;

		public uint index;

		public uint flags;

		public uint mode;

		public uint priority;
	}

	private struct ListDesc
	{
		public uint stype;

		public nint pNext;

		public uint commandQueueGroupOrdinal;

		public uint flags;
	}

	private struct DevMemDesc
	{
		public uint stype;

		public nint pNext;

		public uint flags;

		public uint ordinal;
	}

	public const uint ZE_DEVICE_TYPE_VPU = 5u;

	private const uint ST_DEVICE_PROPERTIES = 3u;

	private const uint ST_DEVICE_MEMORY_PROPERTIES = 7u;

	private const uint ST_COMMAND_QUEUE_GROUP_PROPERTIES = 6u;

	private const uint ST_DRIVER_PROPERTIES = 1u;

	private const uint ST_CONTEXT_DESC = 13u;

	private const uint ST_COMMAND_QUEUE_DESC = 14u;

	private const uint ST_COMMAND_LIST_DESC = 15u;

	private const uint ST_DEVICE_MEM_ALLOC_DESC = 21u;

	private const uint ST_HOST_MEM_ALLOC_DESC = 22u;

	private const uint ST_INIT_DRIVER_TYPE_DESC = 131105u;

	private const uint ZE_INIT_DRIVER_TYPE_FLAG_NPU = 2u;

	private const uint QG_COMPUTE = 1u;

	private const uint QG_COPY = 2u;

	private const uint ZE_DEVICE_TYPE_GPU = 1u;

	private const uint ZE_INIT_DRIVER_TYPE_FLAG_GPU = 1u;

	private const uint ZE_INIT_FLAG_GPU_ONLY = 1u;

	private const uint ZE_DEVICE_PROPERTY_FLAG_INTEGRATED = 1u;

	private const uint ZE_DEVICE_PROPERTY_FLAG_SUBDEVICE = 2u;

	private const uint ZE_COMMAND_QUEUE_MODE_ASYNCHRONOUS = 2u;

	private const ulong SyncTimeoutNs = 2000000000uL;

	private const uint LOAD_WITH_ALTERED_SEARCH_PATH = 8u;

	private static readonly object _lock = new object();

	private static nint _lib;

	private static string _libPath = "";

	private static readonly object _igpuLock = new object();

	private static bool _igpuDone;

	private static IgpuL0Info _igpu;

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern nint LoadLibraryExW(string path, nint file, uint flags);

	public static string FindLoader(string levelZeroDriverPath)
	{
		foreach (string item in LoaderCandidates(Environment.SystemDirectory, levelZeroDriverPath))
		{
			try
			{
				if (File.Exists(item))
				{
					return item;
				}
			}
			catch
			{
			}
		}
		return "";
	}

	public static List<string> LoaderCandidates(string system32, string levelZeroDriverPath)
	{
		List<string> list = new List<string>();
		if (!string.IsNullOrWhiteSpace(system32))
		{
			list.Add(Path.Combine(system32, "ze_loader.dll"));
		}
		string text = (levelZeroDriverPath ?? "").Trim().Trim('"');
		if (text.Length > 0)
		{
			try
			{
				string directoryName = Path.GetDirectoryName(text);
				if (!string.IsNullOrEmpty(directoryName))
				{
					string text2 = Path.Combine(directoryName, "ze_loader.dll");
					if (!list.Contains(text2, StringComparer.OrdinalIgnoreCase))
					{
						list.Add(text2);
					}
				}
			}
			catch
			{
			}
		}
		return list;
	}

	public static string ResultName(uint r)
	{
		switch (r)
		{
		case 1u:
			if (r != 1)
			{
				break;
			}
			return "ZE_RESULT_NOT_READY";
		case 0u:
			return "ZE_RESULT_SUCCESS";
		case 1879048193u:
			return "ZE_RESULT_ERROR_DEVICE_LOST";
		case 1879048194u:
			return "ZE_RESULT_ERROR_OUT_OF_HOST_MEMORY";
		case 1879048195u:
			return "ZE_RESULT_ERROR_OUT_OF_DEVICE_MEMORY";
		case 1879048198u:
			return "ZE_RESULT_ERROR_DEVICE_REQUIRES_RESET";
		case 1879048199u:
			return "ZE_RESULT_ERROR_DEVICE_IN_LOW_POWER_STATE";
		case 1879113728u:
			return "ZE_RESULT_ERROR_INSUFFICIENT_PERMISSIONS";
		case 1879113729u:
			return "ZE_RESULT_ERROR_NOT_AVAILABLE";
		case 1879179264u:
			return "ZE_RESULT_ERROR_DEPENDENCY_UNAVAILABLE";
		case 2013265921u:
			return "ZE_RESULT_ERROR_UNINITIALIZED";
		case 2013265922u:
			return "ZE_RESULT_ERROR_UNSUPPORTED_VERSION";
		case 2013265923u:
			return "ZE_RESULT_ERROR_UNSUPPORTED_FEATURE";
		case 2013265924u:
			return "ZE_RESULT_ERROR_INVALID_ARGUMENT";
		case 2013265925u:
			return "ZE_RESULT_ERROR_INVALID_NULL_HANDLE";
		case 2013265927u:
			return "ZE_RESULT_ERROR_INVALID_NULL_POINTER";
		case 2013265928u:
			return "ZE_RESULT_ERROR_INVALID_SIZE";
		case 2013265929u:
			return "ZE_RESULT_ERROR_UNSUPPORTED_SIZE";
		case 2013265930u:
			return "ZE_RESULT_ERROR_UNSUPPORTED_ALIGNMENT";
		case 2013265932u:
			return "ZE_RESULT_ERROR_INVALID_ENUMERATION";
		case 2013265933u:
			return "ZE_RESULT_ERROR_UNSUPPORTED_ENUMERATION";
		case 2013265945u:
			return "ZE_RESULT_ERROR_INVALID_COMMAND_LIST_TYPE";
		case 2147483646u:
			return "ZE_RESULT_ERROR_UNKNOWN";
		}
		return "ze_result_t 0x" + r.ToString("X8", CultureInfo.InvariantCulture);
	}

	private static nint Load(string path, LevelZeroNpuResult r)
	{
		lock (_lock)
		{
			if (_lib != IntPtr.Zero)
			{
				if (!string.Equals(_libPath, path, StringComparison.OrdinalIgnoreCase))
				{
					r.Log.Add("ze_loader đã nạp từ trước: " + _libPath);
				}
				return _lib;
			}
			nint num = LoadLibraryExW(path, IntPtr.Zero, 8u);
			if (num == IntPtr.Zero)
			{
				r.Log.Add("LoadLibraryEx(" + path + ") lỗi Win32 " + Marshal.GetLastWin32Error());
				return IntPtr.Zero;
			}
			_lib = num;
			_libPath = path;
			return num;
		}
	}

	private static nint Exp(nint lib, string name)
	{
		if (!NativeLibrary.TryGetExport(lib, name, out var address))
		{
			return IntPtr.Zero;
		}
		return address;
	}

	private static bool Ok(LevelZeroNpuResult r, string call, uint res)
	{
		r.Log.Add(call + " = " + ResultName(res) + " (0x" + res.ToString("X8", CultureInfo.InvariantCulture) + ")");
		if (res != 0 && r.Error.Length == 0)
		{
			r.Error = call + " trả " + ResultName(res);
		}
		return res == 0;
	}

	private unsafe static string Str(byte* p, int max)
	{
		int i;
		for (i = 0; i < max && p[i] != 0; i++)
		{
		}
		return Encoding.UTF8.GetString(p, i).Trim();
	}

	public unsafe static LevelZeroNpuResult Run(string loaderPath, CancellationToken ct, int latencyRounds = 200, ulong copyBytes = 67108864uL, int copyRounds = 6)
	{
		LevelZeroNpuResult levelZeroNpuResult = new LevelZeroNpuResult
		{
			LoaderPath = (loaderPath ?? "")
		};
		if (string.IsNullOrEmpty(loaderPath))
		{
			levelZeroNpuResult.Error = "Không tìm thấy ze_loader.dll (System32 / thư mục driver NPU)";
			return levelZeroNpuResult;
		}
		try
		{
			levelZeroNpuResult.LoaderVersion = (FileVersionInfo.GetVersionInfo(loaderPath).FileVersion ?? "").Trim();
		}
		catch
		{
		}
		nint zero = IntPtr.Zero;
		nint zero2 = IntPtr.Zero;
		nint zero3 = IntPtr.Zero;
		nint zero4 = IntPtr.Zero;
		nint zero5 = IntPtr.Zero;
		nint zero6 = IntPtr.Zero;
		nint zero7 = IntPtr.Zero;
		nint zero8 = IntPtr.Zero;
		nint zero9 = IntPtr.Zero;
		nint zero10 = IntPtr.Zero;
		nint num = IntPtr.Zero;
		nint num2 = IntPtr.Zero;
		nint num3 = IntPtr.Zero;
		nint num4 = IntPtr.Zero;
		try
		{
			Stopwatch stopwatch = Stopwatch.StartNew();
			zero10 = Load(loaderPath, levelZeroNpuResult);
			if (zero10 == IntPtr.Zero)
			{
				levelZeroNpuResult.Error = "Không nạp được " + loaderPath;
				return levelZeroNpuResult;
			}
			nint num5 = Exp(zero10, "zeInitDrivers");
			delegate* unmanaged<uint, uint> obj2 = (delegate* unmanaged<uint, uint>)Exp(zero10, "zeInit");
			delegate* unmanaged<uint*, nint*, uint> obj3 = (delegate* unmanaged<uint*, nint*, uint>)Exp(zero10, "zeDriverGet");
			delegate* unmanaged<nint, uint*, uint> obj4 = (delegate* unmanaged<nint, uint*, uint>)Exp(zero10, "zeDriverGetApiVersion");
			delegate* unmanaged<nint, DriverProps*, uint> obj5 = (delegate* unmanaged<nint, DriverProps*, uint>)Exp(zero10, "zeDriverGetProperties");
			delegate* unmanaged<nint, uint*, nint*, uint> obj6 = (delegate* unmanaged<nint, uint*, nint*, uint>)Exp(zero10, "zeDeviceGet");
			delegate* unmanaged<nint, DeviceProps*, uint> obj7 = (delegate* unmanaged<nint, DeviceProps*, uint>)Exp(zero10, "zeDeviceGetProperties");
			delegate* unmanaged<nint, uint*, MemProps*, uint> obj8 = (delegate* unmanaged<nint, uint*, MemProps*, uint>)Exp(zero10, "zeDeviceGetMemoryProperties");
			delegate* unmanaged<nint, uint*, QueueGroupProps*, uint> obj9 = (delegate* unmanaged<nint, uint*, QueueGroupProps*, uint>)Exp(zero10, "zeDeviceGetCommandQueueGroupProperties");
			delegate* unmanaged<nint, Desc3*, nint*, uint> obj10 = (delegate* unmanaged<nint, Desc3*, nint*, uint>)Exp(zero10, "zeContextCreate");
			num = Exp(zero10, "zeContextDestroy");
			delegate* unmanaged<nint, nint, QueueDesc*, nint*, uint> obj11 = (delegate* unmanaged<nint, nint, QueueDesc*, nint*, uint>)Exp(zero10, "zeCommandQueueCreate");
			num2 = Exp(zero10, "zeCommandQueueDestroy");
			delegate* unmanaged<nint, nint, ListDesc*, nint*, uint> obj12 = (delegate* unmanaged<nint, nint, ListDesc*, nint*, uint>)Exp(zero10, "zeCommandListCreate");
			num3 = Exp(zero10, "zeCommandListDestroy");
			delegate* unmanaged<nint, uint> obj13 = (delegate* unmanaged<nint, uint>)Exp(zero10, "zeCommandListClose");
			delegate* unmanaged<nint, nint, uint, nint*, uint> obj14 = (delegate* unmanaged<nint, nint, uint, nint*, uint>)Exp(zero10, "zeCommandListAppendBarrier");
			delegate* unmanaged<nint, nint, nint, nuint, nint, uint, nint*, uint> obj15 = (delegate* unmanaged<nint, nint, nint, nuint, nint, uint, nint*, uint>)Exp(zero10, "zeCommandListAppendMemoryCopy");
			delegate* unmanaged<nint, uint, nint*, nint, uint> obj16 = (delegate* unmanaged<nint, uint, nint*, nint, uint>)Exp(zero10, "zeCommandQueueExecuteCommandLists");
			delegate* unmanaged<nint, ulong, uint> obj17 = (delegate* unmanaged<nint, ulong, uint>)Exp(zero10, "zeCommandQueueSynchronize");
			delegate* unmanaged<nint, Desc3*, nuint, nuint, nint*, uint> obj18 = (delegate* unmanaged<nint, Desc3*, nuint, nuint, nint*, uint>)Exp(zero10, "zeMemAllocHost");
			delegate* unmanaged<nint, DevMemDesc*, nuint, nuint, nint, nint*, uint> obj19 = (delegate* unmanaged<nint, DevMemDesc*, nuint, nuint, nint, nint*, uint>)Exp(zero10, "zeMemAllocDevice");
			num4 = Exp(zero10, "zeMemFree");
			if (obj3 == (delegate* unmanaged<uint*, nint*, uint>)null || obj6 == (delegate* unmanaged<nint, uint*, nint*, uint>)null || obj7 == (delegate* unmanaged<nint, DeviceProps*, uint>)null || obj10 == (delegate* unmanaged<nint, Desc3*, nint*, uint>)null || obj11 == (delegate* unmanaged<nint, nint, QueueDesc*, nint*, uint>)null || obj12 == (delegate* unmanaged<nint, nint, ListDesc*, nint*, uint>)null || obj13 == (delegate* unmanaged<nint, uint>)null || obj14 == (delegate* unmanaged<nint, nint, uint, nint*, uint>)null || obj16 == (delegate* unmanaged<nint, uint, nint*, nint, uint>)null || obj17 == (delegate* unmanaged<nint, ulong, uint>)null || (num5 == IntPtr.Zero && obj2 == (delegate* unmanaged<uint, uint>)null))
			{
				levelZeroNpuResult.Error = "ze_loader.dll thiếu hàm Level Zero cần thiết";
				return levelZeroNpuResult;
			}
			List<nint> list = new List<nint>();
			if (num5 != IntPtr.Zero)
			{
				delegate* unmanaged<uint*, nint*, Desc3*, uint> obj20 = (delegate* unmanaged<uint*, nint*, Desc3*, uint>)num5;
				Desc3 desc = new Desc3
				{
					stype = 131105u,
					pNext = IntPtr.Zero,
					flags = 2u
				};
				uint num6 = 0u;
				if (Ok(levelZeroNpuResult, "zeInitDrivers(NPU, count)", obj20(&num6, null, &desc)) && num6 != 0)
				{
					nint[] array = new nint[num6];
					fixed (nint* ptr = array)
					{
						if (Ok(levelZeroNpuResult, "zeInitDrivers(NPU) n=" + num6, obj20(&num6, ptr, &desc)))
						{
							for (int i = 0; i < num6; i++)
							{
								list.Add(array[i]);
							}
						}
					}
				}
			}
			if (list.Count == 0 && obj2 != (delegate* unmanaged<uint, uint>)null)
			{
				levelZeroNpuResult.Error = "";
				if (Ok(levelZeroNpuResult, "zeInit(0)", obj2(0u)))
				{
					uint num7 = 0u;
					if (Ok(levelZeroNpuResult, "zeDriverGet(count)", obj3(&num7, null)) && num7 != 0)
					{
						nint[] array2 = new nint[num7];
						fixed (nint* ptr2 = array2)
						{
							if (Ok(levelZeroNpuResult, "zeDriverGet n=" + num7, obj3(&num7, ptr2)))
							{
								for (int j = 0; j < num7; j++)
								{
									list.Add(array2[j]);
								}
							}
						}
					}
				}
			}
			if (list.Count == 0)
			{
				if (levelZeroNpuResult.Error.Length == 0)
				{
					levelZeroNpuResult.Error = "Level Zero không có driver nào";
				}
				return levelZeroNpuResult;
			}
			nint num8 = IntPtr.Zero;
			nint num9 = IntPtr.Zero;
			DeviceProps deviceProps = default;
			foreach (nint item in list)
			{
				uint num10 = 0u;
				if (!Ok(levelZeroNpuResult, "zeDeviceGet(count)", obj6(item, &num10, null)) || num10 == 0)
				{
					continue;
				}
				nint[] array3 = new nint[num10];
				fixed (nint* ptr3 = array3)
				{
					if (!Ok(levelZeroNpuResult, "zeDeviceGet n=" + num10, obj6(item, &num10, ptr3)))
					{
						continue;
					}
				}
				nint[] array4 = array3;
				foreach (nint num11 in array4)
				{
					DeviceProps deviceProps2 = new DeviceProps
					{
						stype = 3u
					};
					if (Ok(levelZeroNpuResult, "zeDeviceGetProperties", obj7(num11, &deviceProps2)))
					{
						levelZeroNpuResult.Log.Add("  thiết bị type=" + deviceProps2.type + " vendor=0x" + deviceProps2.vendorId.ToString("X4", CultureInfo.InvariantCulture) + " name=" + Str(deviceProps2.name, 256));
						if (deviceProps2.type == 5 && num9 == IntPtr.Zero)
						{
							num8 = item;
							num9 = num11;
							deviceProps = deviceProps2;
						}
					}
				}
			}
			if (num9 == IntPtr.Zero)
			{
				levelZeroNpuResult.Error = "Level Zero không có thiết bị NPU (ZE_DEVICE_TYPE_VPU)";
				return levelZeroNpuResult;
			}
			levelZeroNpuResult.Error = "";
			levelZeroNpuResult.DeviceType = deviceProps.type;
			levelZeroNpuResult.VendorId = deviceProps.vendorId;
			levelZeroNpuResult.DeviceId = deviceProps.deviceId;
			levelZeroNpuResult.Flags = deviceProps.flags;
			levelZeroNpuResult.CoreClockRaw = deviceProps.coreClockRate;
			levelZeroNpuResult.MaxMemAllocSize = deviceProps.maxMemAllocSize;
			levelZeroNpuResult.MaxHwContexts = deviceProps.maxHardwareContexts;
			levelZeroNpuResult.NumSlices = deviceProps.numSlices;
			levelZeroNpuResult.SubslicesPerSlice = deviceProps.numSubslicesPerSlice;
			levelZeroNpuResult.EusPerSubslice = deviceProps.numEUsPerSubslice;
			levelZeroNpuResult.ThreadsPerEu = deviceProps.numThreadsPerEU;
			levelZeroNpuResult.SimdWidth = deviceProps.physicalEUSimdWidth;
			levelZeroNpuResult.DeviceName = Str(deviceProps.name, 256);
			if (obj4 != (delegate* unmanaged<nint, uint*, uint>)null)
			{
				uint num12 = 0u;
				if (Ok(levelZeroNpuResult, "zeDriverGetApiVersion", obj4(num8, &num12)))
				{
					levelZeroNpuResult.ApiVersion = (num12 >> 16) + "." + (num12 & 0xFFFF);
				}
			}
			if (obj5 != (delegate* unmanaged<nint, DriverProps*, uint>)null)
			{
				DriverProps driverProps = new DriverProps
				{
					stype = 1u
				};
				if (Ok(levelZeroNpuResult, "zeDriverGetProperties", obj5(num8, &driverProps)))
				{
					levelZeroNpuResult.DriverVersionRaw = driverProps.driverVersion;
				}
			}
			if (obj8 != (delegate* unmanaged<nint, uint*, MemProps*, uint>)null)
			{
				uint num13 = 0u;
				if (Ok(levelZeroNpuResult, "zeDeviceGetMemoryProperties(count)", obj8(num9, &num13, null)) && num13 != 0)
				{
					MemProps[] array5 = new MemProps[num13];
					for (int l = 0; l < num13; l++)
					{
						array5[l].stype = 7u;
					}
					fixed (MemProps* ptr4 = array5)
					{
						if (Ok(levelZeroNpuResult, "zeDeviceGetMemoryProperties n=" + num13, obj8(num9, &num13, ptr4)))
						{
							levelZeroNpuResult.MemoryCount = (int)num13;
							for (int m = 0; m < num13; m++)
							{
								levelZeroNpuResult.MemoryTotalBytes += ptr4[m].totalSize;
								if (levelZeroNpuResult.MemoryName.Length == 0)
								{
									levelZeroNpuResult.MemoryName = Str(ptr4[m].name, 256);
								}
							}
						}
					}
				}
			}
			uint num14 = 0u;
			uint num15 = 0u;
			bool flag = false;
			bool flag2 = false;
			if (obj9 != (delegate* unmanaged<nint, uint*, QueueGroupProps*, uint>)null)
			{
				uint num16 = 0u;
				if (Ok(levelZeroNpuResult, "zeDeviceGetCommandQueueGroupProperties(count)", obj9(num9, &num16, null)) && num16 != 0 && num16 < 64)
				{
					QueueGroupProps[] array6 = new QueueGroupProps[num16];
					for (int n = 0; n < num16; n++)
					{
						array6[n].stype = 6u;
					}
					fixed (QueueGroupProps* ptr5 = array6)
					{
						if (Ok(levelZeroNpuResult, "zeDeviceGetCommandQueueGroupProperties n=" + num16, obj9(num9, &num16, ptr5)))
						{
							List<string> list2 = new List<string>();
							for (uint num17 = 0u; num17 < num16; num17++)
							{
								uint flags = ptr5[num17].flags;
								list2.Add("#" + num17 + " " + (((flags & 1) != 0) ? "compute" : "") + (((flags & 1) != 0 && (flags & 2) != 0) ? "+" : "") + (((flags & 2) != 0) ? "copy" : "") + " ×" + ptr5[num17].numQueues);
								if (!flag2 && (flags & 1) != 0)
								{
									num14 = num17;
									flag2 = true;
								}
								if ((flags & 2) != 0 && (!flag || (flags & 1) == 0))
								{
									num15 = num17;
									flag = true;
								}
							}
							levelZeroNpuResult.QueueGroups = string.Join(", ", list2);
						}
					}
				}
			}
			if (!flag2)
			{
				num14 = 0u;
			}
			if (!flag)
			{
				num15 = num14;
			}
			Desc3 desc2 = new Desc3
			{
				stype = 13u
			};
			if (!Ok(levelZeroNpuResult, "zeContextCreate", obj10(num8, &desc2, &zero)))
			{
				return levelZeroNpuResult;
			}
			QueueDesc queueDesc = new QueueDesc
			{
				stype = 14u,
				ordinal = num14,
				index = 0u,
				mode = 2u
			};
			if (!Ok(levelZeroNpuResult, "zeCommandQueueCreate(ordinal " + num14 + ")", obj11(zero, num9, &queueDesc, &zero2)))
			{
				return levelZeroNpuResult;
			}
			ListDesc listDesc = new ListDesc
			{
				stype = 15u,
				commandQueueGroupOrdinal = num14
			};
			if (!Ok(levelZeroNpuResult, "zeCommandListCreate(ordinal " + num14 + ")", obj12(zero, num9, &listDesc, &zero3)))
			{
				return levelZeroNpuResult;
			}
			if (!Ok(levelZeroNpuResult, "zeCommandListAppendBarrier", obj14(zero3, IntPtr.Zero, 0u, null)))
			{
				return levelZeroNpuResult;
			}
			if (!Ok(levelZeroNpuResult, "zeCommandListClose", obj13(zero3)))
			{
				return levelZeroNpuResult;
			}
			levelZeroNpuResult.InitMs = stopwatch.Elapsed.TotalMilliseconds;
			nint num18 = zero3;
			uint num19 = 0u;
			uint num20 = 0u;
			for (int num21 = 0; num21 < 10; num21++)
			{
				if (ct.IsCancellationRequested)
				{
					break;
				}
				num19 = obj16(zero2, 1u, &num18, IntPtr.Zero);
				if (num19 != 0)
				{
					break;
				}
				num20 = obj17(zero2, 2000000000uL);
				if (num20 != 0)
				{
					break;
				}
			}
			Ok(levelZeroNpuResult, "zeCommandQueueExecuteCommandLists (làm nóng)", num19);
			if (num19 == 0)
			{
				Ok(levelZeroNpuResult, "zeCommandQueueSynchronize (làm nóng)", num20);
			}
			if (num19 != 0 || num20 != 0)
			{
				return levelZeroNpuResult;
			}
			List<double> list3 = new List<double>(latencyRounds);
			Stopwatch stopwatch2 = Stopwatch.StartNew();
			for (int num22 = 0; num22 < latencyRounds && !ct.IsCancellationRequested; num22++)
			{
				long timestamp = Stopwatch.GetTimestamp();
				num19 = obj16(zero2, 1u, &num18, IntPtr.Zero);
				if (num19 == 0)
				{
					num20 = obj17(zero2, 2000000000uL);
					long timestamp2 = Stopwatch.GetTimestamp();
					switch (num20)
					{
					case 1u:
						levelZeroNpuResult.LatencyTimeouts++;
						continue;
					case 0u:
						list3.Add((double)(timestamp2 - timestamp) * 1000000.0 / (double)Stopwatch.Frequency);
						continue;
					}
				}
				break;
			}
			stopwatch2.Stop();
			Ok(levelZeroNpuResult, "zeCommandQueueExecuteCommandLists ×" + list3.Count, num19);
			Ok(levelZeroNpuResult, "zeCommandQueueSynchronize ×" + list3.Count, (num20 != 1) ? num20 : 0u);
			if (list3.Count > 0)
			{
				list3.Sort();
				double num23 = 0.0;
				foreach (double item2 in list3)
				{
					num23 += item2;
				}
				levelZeroNpuResult.LatencySamples = list3.Count;
				levelZeroNpuResult.LatencyMeanUs = num23 / (double)list3.Count;
				int num24 = list3.Count / 2;
				levelZeroNpuResult.LatencyMedianUs = ((list3.Count % 2 == 1) ? list3[num24] : ((list3[num24 - 1] + list3[num24]) / 2.0));
				levelZeroNpuResult.LatencyP95Us = list3[Math.Min(list3.Count - 1, (int)Math.Ceiling(0.95 * (double)list3.Count) - 1)];
				levelZeroNpuResult.LatencyMinUs = list3[0];
				levelZeroNpuResult.LatencyMaxUs = list3[list3.Count - 1];
				levelZeroNpuResult.CommandRateOps = ((stopwatch2.Elapsed.TotalSeconds > 0.0) ? ((double)list3.Count / stopwatch2.Elapsed.TotalSeconds) : 0.0);
				levelZeroNpuResult.Ok = levelZeroNpuResult.LatencyMedianUs > 0.0;
			}
			if (!levelZeroNpuResult.Ok)
			{
				if (levelZeroNpuResult.Error.Length == 0)
				{
					levelZeroNpuResult.Error = "Không đo được độ trễ (" + levelZeroNpuResult.LatencyTimeouts + " vòng quá 2 s)";
				}
				return levelZeroNpuResult;
			}
			if (ct.IsCancellationRequested)
			{
				return levelZeroNpuResult;
			}
			if (obj18 == (delegate* unmanaged<nint, Desc3*, nuint, nuint, nint*, uint>)null || obj19 == (delegate* unmanaged<nint, DevMemDesc*, nuint, nuint, nint, nint*, uint>)null || num4 == IntPtr.Zero || obj15 == (delegate* unmanaged<nint, nint, nint, nuint, nint, uint, nint*, uint>)null)
			{
				levelZeroNpuResult.CopyNote = "ze_loader thiếu hàm cấp phát / sao chép bộ nhớ";
				return levelZeroNpuResult;
			}
			ulong num25 = copyBytes;
			if (levelZeroNpuResult.MaxMemAllocSize != 0 && num25 > levelZeroNpuResult.MaxMemAllocSize)
			{
				num25 = levelZeroNpuResult.MaxMemAllocSize & 0xFFFFFFFFFFFFF000uL;
			}
			if (num25 < 1048576)
			{
				levelZeroNpuResult.CopyNote = "maxMemAllocSize quá nhỏ";
				return levelZeroNpuResult;
			}
			Desc3 desc3 = new Desc3
			{
				stype = 22u
			};
			DevMemDesc devMemDesc = new DevMemDesc
			{
				stype = 21u,
				ordinal = 0u
			};
			if (!OkCopy(levelZeroNpuResult, "zeMemAllocHost(" + (num25 >> 20) + " MB)", obj18(zero, &desc3, (nuint)num25, 4096u, &zero7)))
			{
				return levelZeroNpuResult;
			}
			if (!OkCopy(levelZeroNpuResult, "zeMemAllocHost(" + (num25 >> 20) + " MB, đọc lại)", obj18(zero, &desc3, (nuint)num25, 4096u, &zero8)))
			{
				return levelZeroNpuResult;
			}
			if (!OkCopy(levelZeroNpuResult, "zeMemAllocDevice(" + (num25 >> 20) + " MB)", obj19(zero, &devMemDesc, (nuint)num25, 4096u, num9, &zero9)))
			{
				return levelZeroNpuResult;
			}
			levelZeroNpuResult.CopyMb = (double)num25 / 1048576.0;
			ulong* ptr6 = (ulong*)zero7;
			ulong num26 = num25 / 8;
			for (ulong num27 = 0uL; num27 < num26; num27++)
			{
				ptr6[num27] = 11400714819323198485uL * (num27 + 1);
			}
			new Span<byte>((void*)zero8, checked((int)Math.Min(num25, 2147483647uL))).Clear();
			if (num15 != num14)
			{
				QueueDesc queueDesc2 = new QueueDesc
				{
					stype = 14u,
					ordinal = num15,
					index = 0u,
					mode = 2u
				};
				if (!OkCopy(levelZeroNpuResult, "zeCommandQueueCreate(copy ordinal " + num15 + ")", obj11(zero, num9, &queueDesc2, &zero4)))
				{
					return levelZeroNpuResult;
				}
			}
			nint num28 = ((zero4 != IntPtr.Zero) ? zero4 : zero2);
			ListDesc listDesc2 = new ListDesc
			{
				stype = 15u,
				commandQueueGroupOrdinal = num15
			};
			if (!OkCopy(levelZeroNpuResult, "zeCommandListCreate(copy H2D)", obj12(zero, num9, &listDesc2, &zero5)))
			{
				return levelZeroNpuResult;
			}
			if (!OkCopy(levelZeroNpuResult, "zeCommandListAppendMemoryCopy(host→device)", obj15(zero5, zero9, zero7, (nuint)num25, IntPtr.Zero, 0u, null)))
			{
				return levelZeroNpuResult;
			}
			if (!OkCopy(levelZeroNpuResult, "zeCommandListClose(H2D)", obj13(zero5)))
			{
				return levelZeroNpuResult;
			}
			if (!OkCopy(levelZeroNpuResult, "zeCommandListCreate(copy D2H)", obj12(zero, num9, &listDesc2, &zero6)))
			{
				return levelZeroNpuResult;
			}
			if (!OkCopy(levelZeroNpuResult, "zeCommandListAppendMemoryCopy(device→host)", obj15(zero6, zero8, zero9, (nuint)num25, IntPtr.Zero, 0u, null)))
			{
				return levelZeroNpuResult;
			}
			if (!OkCopy(levelZeroNpuResult, "zeCommandListClose(D2H)", obj13(zero6)))
			{
				return levelZeroNpuResult;
			}
			double num29 = double.MaxValue;
			double num30 = double.MaxValue;
			uint num31 = 0u;
			uint num32 = 0u;
			for (int num33 = 0; num33 < copyRounds + 1; num33++)
			{
				if (ct.IsCancellationRequested)
				{
					break;
				}
				nint num34 = zero5;
				long timestamp3 = Stopwatch.GetTimestamp();
				num31 = obj16(num28, 1u, &num34, IntPtr.Zero);
				if (num31 != 0)
				{
					break;
				}
				num32 = obj17(num28, 10000000000uL);
				if (num32 != 0)
				{
					break;
				}
				long timestamp4 = Stopwatch.GetTimestamp();
				nint num35 = zero6;
				num31 = obj16(num28, 1u, &num35, IntPtr.Zero);
				if (num31 != 0)
				{
					break;
				}
				num32 = obj17(num28, 10000000000uL);
				if (num32 != 0)
				{
					break;
				}
				long timestamp5 = Stopwatch.GetTimestamp();
				if (num33 != 0)
				{
					num29 = Math.Min(num29, (double)(timestamp4 - timestamp3) / (double)Stopwatch.Frequency);
					num30 = Math.Min(num30, (double)(timestamp5 - timestamp4) / (double)Stopwatch.Frequency);
				}
			}
			OkCopy(levelZeroNpuResult, "zeCommandQueueExecuteCommandLists(copy)", num31);
			if (num31 == 0)
			{
				OkCopy(levelZeroNpuResult, "zeCommandQueueSynchronize(copy)", num32);
			}
			if (num31 != 0 || num32 != 0)
			{
				return levelZeroNpuResult;
			}
			if (num29 < double.MaxValue && num29 > 0.0)
			{
				levelZeroNpuResult.CopyH2DGbs = (double)num25 / num29 / 1000000000.0;
			}
			if (num30 < double.MaxValue && num30 > 0.0)
			{
				levelZeroNpuResult.CopyD2HGbs = (double)num25 / num30 / 1000000000.0;
			}
			ulong* ptr7 = (ulong*)zero8;
			bool copyVerified = true;
			for (ulong num36 = 0uL; num36 < num26; num36++)
			{
				if (ptr7[num36] != (ulong)(-7046029254386353131L * (long)(num36 + 1)))
				{
					copyVerified = false;
					break;
				}
			}
			levelZeroNpuResult.CopyVerified = copyVerified;
			levelZeroNpuResult.Log.Add("Kiểm dữ liệu sau host→NPU→host: " + (levelZeroNpuResult.CopyVerified ? "khớp từng byte" : "SAI LỆCH"));
			if (!levelZeroNpuResult.CopyVerified)
			{
				levelZeroNpuResult.CopyNote = "Dữ liệu đọc lại từ bộ nhớ NPU không khớp";
			}
		}
		catch (Exception ex)
		{
			if (levelZeroNpuResult.Error.Length == 0)
			{
				levelZeroNpuResult.Error = ex.GetType().Name + ": " + ex.Message;
			}
			levelZeroNpuResult.Ok = false;
		}
		finally
		{
			try
			{
				delegate* unmanaged<nint, nint, uint> obj21 = (delegate* unmanaged<nint, nint, uint>)num4;
				delegate* unmanaged<nint, uint> obj22 = (delegate* unmanaged<nint, uint>)num3;
				delegate* unmanaged<nint, uint> obj23 = (delegate* unmanaged<nint, uint>)num2;
				delegate* unmanaged<nint, uint> obj24 = (delegate* unmanaged<nint, uint>)num;
				if (obj21 != (delegate* unmanaged<nint, nint, uint>)null && zero != IntPtr.Zero)
				{
					if (zero9 != IntPtr.Zero)
					{
						obj21(zero, zero9);
					}
					if (zero8 != IntPtr.Zero)
					{
						obj21(zero, zero8);
					}
					if (zero7 != IntPtr.Zero)
					{
						obj21(zero, zero7);
					}
				}
				if (obj22 != (delegate* unmanaged<nint, uint>)null)
				{
					if (zero6 != IntPtr.Zero)
					{
						obj22(zero6);
					}
					if (zero5 != IntPtr.Zero)
					{
						obj22(zero5);
					}
					if (zero3 != IntPtr.Zero)
					{
						obj22(zero3);
					}
				}
				if (obj23 != (delegate* unmanaged<nint, uint>)null)
				{
					if (zero4 != IntPtr.Zero)
					{
						obj23(zero4);
					}
					if (zero2 != IntPtr.Zero)
					{
						obj23(zero2);
					}
				}
				if (obj24 != (delegate* unmanaged<nint, uint>)null && zero != IntPtr.Zero)
				{
					obj24(zero);
				}
			}
			catch
			{
			}
		}
		return levelZeroNpuResult;
	}

	public static IgpuL0Info ReadIntegratedGpu()
	{
		lock (_igpuLock)
		{
			if (_igpuDone)
			{
				return _igpu;
			}
			_igpuDone = true;
			string loader = FindLoader("");
			if (loader.Length == 0)
			{
				return null;
			}
			IgpuL0Info res = null;
			Thread thread = new Thread(() =>
			{
				try
				{
					res = ReadIgpuCore(loader);
				}
				catch (Exception ex)
				{
					Diag.Silent("LevelZero.Igpu", ex);
				}
			});
			thread.IsBackground = true;
			thread.Name = "L0IgpuReader";
			thread.Start();
			_igpu = (thread.Join(5000) ? res : null);
			return _igpu;
		}
	}

	private unsafe static IgpuL0Info ReadIgpuCore(string loader)
	{
		LevelZeroNpuResult r = new LevelZeroNpuResult
		{
			LoaderPath = loader
		};
		nint num = Load(loader, r);
		if (num == IntPtr.Zero)
		{
			return null;
		}
		nint num2 = Exp(num, "zeInitDrivers");
		delegate* unmanaged<uint, uint> obj = (delegate* unmanaged<uint, uint>)Exp(num, "zeInit");
		delegate* unmanaged<uint*, nint*, uint> obj2 = (delegate* unmanaged<uint*, nint*, uint>)Exp(num, "zeDriverGet");
		delegate* unmanaged<nint, uint*, nint*, uint> obj3 = (delegate* unmanaged<nint, uint*, nint*, uint>)Exp(num, "zeDeviceGet");
		delegate* unmanaged<nint, DeviceProps*, uint> obj4 = (delegate* unmanaged<nint, DeviceProps*, uint>)Exp(num, "zeDeviceGetProperties");
		if (obj3 == (delegate* unmanaged<nint, uint*, nint*, uint>)null || obj4 == (delegate* unmanaged<nint, DeviceProps*, uint>)null)
		{
			return null;
		}
		List<nint> list = new List<nint>();
		if (num2 != IntPtr.Zero)
		{
			delegate* unmanaged<uint*, nint*, Desc3*, uint> obj5 = (delegate* unmanaged<uint*, nint*, Desc3*, uint>)num2;
			Desc3 desc = new Desc3
			{
				stype = 131105u,
				flags = 1u
			};
			uint num3 = 0u;
			if (obj5(&num3, null, &desc) == 0 && num3 != 0)
			{
				nint[] array = new nint[num3];
				fixed (nint* ptr = array)
				{
					if (obj5(&num3, ptr, &desc) == 0)
					{
						list.AddRange(array.Take((int)num3));
					}
				}
			}
		}
		if (list.Count == 0 && obj != (delegate* unmanaged<uint, uint>)null && obj2 != (delegate* unmanaged<uint*, nint*, uint>)null && obj(1u) == 0)
		{
			uint num4 = 0u;
			if (obj2(&num4, null) == 0 && num4 != 0)
			{
				nint[] array2 = new nint[num4];
				fixed (nint* ptr2 = array2)
				{
					if (obj2(&num4, ptr2) == 0)
					{
						list.AddRange(array2.Take((int)num4));
					}
				}
			}
		}
		foreach (nint item in list)
		{
			uint num5 = 0u;
			if (obj3(item, &num5, null) != 0 || num5 == 0)
			{
				continue;
			}
			nint[] array3 = new nint[num5];
			fixed (nint* ptr3 = array3)
			{
				if (obj3(item, &num5, ptr3) != 0)
				{
					continue;
				}
			}
			nint[] array4 = array3;
			foreach (nint num6 in array4)
			{
				DeviceProps deviceProps = new DeviceProps
				{
					stype = 3u
				};
				if (obj4(num6, &deviceProps) == 0 && deviceProps.type == 1 && deviceProps.vendorId == 32902 && (deviceProps.flags & 1) != 0 && (deviceProps.flags & 2) == 0)
				{
					return IgpuL0Info.From(deviceProps.deviceId, deviceProps.coreClockRate, deviceProps.numSlices, deviceProps.numSubslicesPerSlice, deviceProps.numEUsPerSubslice, Str(deviceProps.name, 256));
				}
			}
		}
		return null;
	}

	private static bool OkCopy(LevelZeroNpuResult r, string call, uint res)
	{
		r.Log.Add(call + " = " + ResultName(res) + " (0x" + res.ToString("X8", CultureInfo.InvariantCulture) + ")");
		if (res != 0 && r.CopyNote.Length == 0)
		{
			r.CopyNote = call + " trả " + ResultName(res);
		}
		return res == 0;
	}
}
