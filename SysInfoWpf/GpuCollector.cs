using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;
using SysInfoWpf.Services;

namespace SysInfoWpf;

public sealed class GpuCollector : IDisposable
{
	private sealed class GpuRuntime
	{
		public GpuInfo Info;

		public bool IsNvmlCandidate;

		public bool IsIntegrated;

		public string PciBusId;

		public GpuTelemetryGate Gate;

		public bool IsPnpOnly;

		public string PnpInstanceId;

		public bool NameFromDb;

		public bool NvmlStaticDone;

		public GpuSpecRecord Spec;

		public bool IsHybridDiscrete;

		public int TempProbePasses;
	}

	private sealed class D3D12Probe
	{
		public bool DeviceCreated;

		public int Hr;

		public string Error;

		public int MaxFeatureLevel;

		public bool DirectMlDllPresent;
	}

	private sealed class RawAdapter
	{
		public string Description = string.Empty;

		public uint VendorId;

		public uint DeviceId;

		public uint SubSysId;

		public uint Revision;

		public ulong DedicatedVideoMemory;

		public ulong SharedSystemMemory;

		public long Luid;

		public uint DxgiFlags;

		public bool HasKmtType;

		public uint KmtTypeFlags;

		public bool HasPci;

		public uint PciBus;

		public uint PciDevice;

		public uint PciFunction;

		public uint WddmCode;

		public D3D12Probe Probe;
	}

	private static class GpuNative
	{
		[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
		private struct DXGI_ADAPTER_DESC1
		{
			[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
			public string Description;

			public uint VendorId;

			public uint DeviceId;

			public uint SubSysId;

			public uint Revision;

			public nuint DedicatedVideoMemory;

			public nuint DedicatedSystemMemory;

			public nuint SharedSystemMemory;

			public uint LuidLow;

			public int LuidHigh;

			public uint Flags;
		}

		[ComImport]
		[Guid("770aae78-f26f-4dba-a829-253c83d1b387")]
		[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
		private interface IDXGIFactory1
		{
			[PreserveSig]
			int SetPrivateData(in Guid name, uint dataSize, nint pData);

			[PreserveSig]
			int SetPrivateDataInterface(in Guid name, nint pUnknown);

			[PreserveSig]
			int GetPrivateData(in Guid name, ref uint pDataSize, nint pData);

			[PreserveSig]
			int GetParent(in Guid riid, out nint ppParent);

			[PreserveSig]
			int EnumAdapters(uint adapter, out nint ppAdapter);

			[PreserveSig]
			int MakeWindowAssociation(nint hWnd, uint flags);

			[PreserveSig]
			int GetWindowAssociation(out nint phWnd);

			[PreserveSig]
			int CreateSwapChain(nint pDevice, nint pDesc, out nint ppSwapChain);

			[PreserveSig]
			int CreateSoftwareAdapter(nint module, out nint ppAdapter);

			[PreserveSig]
			int EnumAdapters1(uint adapter, out nint ppAdapter);

			[PreserveSig]
			int IsCurrent();
		}

		[ComImport]
		[Guid("29038f61-3839-4626-91fd-086879011a05")]
		[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
		private interface IDXGIAdapter1
		{
			[PreserveSig]
			int SetPrivateData(in Guid name, uint dataSize, nint pData);

			[PreserveSig]
			int SetPrivateDataInterface(in Guid name, nint pUnknown);

			[PreserveSig]
			int GetPrivateData(in Guid name, ref uint pDataSize, nint pData);

			[PreserveSig]
			int GetParent(in Guid riid, out nint ppParent);

			[PreserveSig]
			int EnumOutputs(uint output, out nint ppOutput);

			[PreserveSig]
			int GetDesc(nint pDesc);

			[PreserveSig]
			int CheckInterfaceSupport(in Guid interfaceName, out long pUmdVersion);

			[PreserveSig]
			int GetDesc1(out DXGI_ADAPTER_DESC1 pDesc);
		}

		private struct LUID
		{
			public uint LowPart;

			public int HighPart;
		}

		private struct D3DKMT_OPENADAPTERFROMLUID
		{
			public LUID AdapterLuid;

			public uint hAdapter;
		}

		private struct D3DKMT_QUERYADAPTERINFO
		{
			public uint hAdapter;

			public int Type;

			public nint pPrivateDriverData;

			public uint PrivateDriverDataSize;
		}

		private struct D3DKMT_CLOSEADAPTER
		{
			public uint hAdapter;
		}

		private const int DXGI_ERROR_NOT_FOUND = -2005270526;

		private const int KMTQAITYPE_ADAPTERADDRESS = 6;

		private const int KMTQAITYPE_DRIVERVERSION = 13;

		private const int KMTQAITYPE_ADAPTERTYPE = 15;

		private static readonly int[] FeatureLevelsDescending = new int[5] { 49664, 49408, 49152, 45312, 45056 };

		private const uint LOAD_LIBRARY_SEARCH_APPLICATION_DIR = 512u;

		private const uint LOAD_LIBRARY_SEARCH_SYSTEM32 = 2048u;

		private static readonly Guid IidFactory4 = new Guid("1bc6ea02-ef36-464f-bf0c-21ca39e5168a");

		private static readonly Guid IidFactory1 = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");

		private static readonly Guid IidD3D12Device = new Guid("189819f1-1db6-4b57-be54-1821339b85f7");

		private static readonly object DirectMlLock = new object();

		private static bool _directMlChecked;

		private static bool _directMlPresent;

		[DllImport("dxgi.dll", ExactSpelling = true)]
		private static extern int CreateDXGIFactory2(uint flags, in Guid riid, out nint ppFactory);

		[DllImport("dxgi.dll", ExactSpelling = true)]
		private static extern int CreateDXGIFactory1(in Guid riid, out nint ppFactory);

		[DllImport("d3d12.dll", ExactSpelling = true)]
		private static extern int D3D12CreateDevice(nint pAdapter, int minimumFeatureLevel, in Guid riid, out nint ppDevice);

		[DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
		private static extern nint LoadLibraryExW(string lpLibFileName, nint hFile, uint dwFlags);

		[DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool FreeLibrary(nint hModule);

		[DllImport("gdi32.dll", ExactSpelling = true)]
		private static extern int D3DKMTOpenAdapterFromLuid(ref D3DKMT_OPENADAPTERFROMLUID pData);

		[DllImport("gdi32.dll", ExactSpelling = true)]
		private static extern int D3DKMTQueryAdapterInfo(ref D3DKMT_QUERYADAPTERINFO pData);

		[DllImport("gdi32.dll", ExactSpelling = true)]
		private static extern int D3DKMTCloseAdapter(ref D3DKMT_CLOSEADAPTER pData);

		private static bool IsDirectMlDllPresent()
		{
			lock (DirectMlLock)
			{
				if (_directMlChecked)
				{
					return _directMlPresent;
				}
				bool flag = false;
				try
				{
					nint num = LoadLibraryExW("directml.dll", IntPtr.Zero, 2560u);
					if (num != IntPtr.Zero)
					{
						flag = true;
						try
						{
							FreeLibrary(num);
						}
						catch (Exception ex)
						{
							Diag.Silent("GpuCollector.Catch", ex);
						}
					}
				}
				catch (DllNotFoundException ex2)
				{
					Diag.Silent("GpuCollector.Catch", ex2);
				}
				catch (EntryPointNotFoundException ex3)
				{
					Diag.Silent("GpuCollector.Catch", ex3);
				}
				catch (Exception ex4)
				{
					Diag.Log("GPU", "Info", "Kiểm tra directml.dll lỗi", ex4);
				}
				_directMlPresent = flag;
				_directMlChecked = true;
				return flag;
			}
		}

		public static List<RawAdapter> EnumerateAdapters()
		{
			return EnumerateAdapters(null);
		}

		public static List<RawAdapter> EnumerateAdapters(ICollection<long> knownLuids)
		{
			List<RawAdapter> list = new List<RawAdapter>();
			HashSet<long> hashSet = new HashSet<long>();
			bool directMlDll = IsDirectMlDllPresent();
			nint ppFactory = IntPtr.Zero;
			try
			{
				if (CreateDXGIFactory2(0u, in IidFactory4, out ppFactory) < 0 || ppFactory == IntPtr.Zero)
				{
					ppFactory = IntPtr.Zero;
					if (CreateDXGIFactory1(in IidFactory1, out ppFactory) < 0 || ppFactory == IntPtr.Zero)
					{
						return list;
					}
				}
			}
			catch (DllNotFoundException)
			{
				return list;
			}
			catch (EntryPointNotFoundException)
			{
				return list;
			}
			IDXGIFactory1 iDXGIFactory = null;
			try
			{
				iDXGIFactory = (IDXGIFactory1)Marshal.GetObjectForIUnknown(ppFactory);
				for (uint num = 0u; num < 64; num++)
				{
					int num2 = iDXGIFactory.EnumAdapters1(num, out var ppAdapter);
					if (num2 == -2005270526)
					{
						break;
					}
					if (num2 < 0 || ppAdapter == IntPtr.Zero)
					{
						continue;
					}
					IDXGIAdapter1 iDXGIAdapter = null;
					try
					{
						iDXGIAdapter = (IDXGIAdapter1)Marshal.GetObjectForIUnknown(ppAdapter);
						RawAdapter rawAdapter = ReadAdapter(iDXGIAdapter, ppAdapter, directMlDll, knownLuids);
						if (rawAdapter != null && hashSet.Add(rawAdapter.Luid))
						{
							list.Add(rawAdapter);
						}
					}
					catch (Exception ex3)
					{
						Diag.Log("GPU", "Warn", "Đọc adapter DXGI lỗi", ex3);
					}
					finally
					{
						if (iDXGIAdapter != null)
						{
							try
							{
								Marshal.ReleaseComObject(iDXGIAdapter);
							}
							catch (Exception ex4)
							{
								Diag.Silent("GpuCollector.Catch", ex4);
							}
						}
						Marshal.Release(ppAdapter);
					}
				}
			}
			finally
			{
				if (iDXGIFactory != null)
				{
					try
					{
						Marshal.ReleaseComObject(iDXGIFactory);
					}
					catch (Exception ex5)
					{
						Diag.Silent("GpuCollector.Catch", ex5);
					}
				}
				Marshal.Release(ppFactory);
			}
			return list;
		}

		private static RawAdapter ReadAdapter(IDXGIAdapter1 adapter, nint adapterPtr, bool directMlDll, ICollection<long> knownLuids)
		{
			if (adapter.GetDesc1(out var pDesc) < 0)
			{
				return null;
			}
			RawAdapter rawAdapter = new RawAdapter();
			rawAdapter.Description = pDesc.Description ?? string.Empty;
			rawAdapter.VendorId = pDesc.VendorId;
			rawAdapter.DeviceId = pDesc.DeviceId;
			rawAdapter.SubSysId = pDesc.SubSysId;
			rawAdapter.Revision = pDesc.Revision;
			rawAdapter.DedicatedVideoMemory = ((UIntPtr)pDesc.DedicatedVideoMemory).ToUInt64();
			rawAdapter.SharedSystemMemory = ((UIntPtr)pDesc.SharedSystemMemory).ToUInt64();
			rawAdapter.Luid = ((long)pDesc.LuidHigh << 32) | pDesc.LuidLow;
			rawAdapter.DxgiFlags = pDesc.Flags;
			QueryKmt(rawAdapter);
			if (IsVirtualOrSoftware(rawAdapter))
			{
				Diag.Log("GPU", "Info", "Bỏ qua adapter ảo/phần mềm: " + rawAdapter.Description);
				return null;
			}
			if (knownLuids != null && knownLuids.Contains(rawAdapter.Luid))
			{
				return rawAdapter;
			}
			rawAdapter.Probe = ProbeD3D12(adapterPtr, directMlDll);
			return rawAdapter;
		}

		private static bool IsVirtualOrSoftware(RawAdapter a)
		{
			if ((a.DxgiFlags & 3) != 0)
			{
				return true;
			}
			if (VirtualVendorIds.Contains(a.VendorId))
			{
				return true;
			}
			if (a.HasKmtType && (a.KmtTypeFlags & 0xC4) != 0)
			{
				return true;
			}
			return false;
		}

		private static void QueryKmt(RawAdapter raw)
		{
			try
			{
				D3DKMT_OPENADAPTERFROMLUID pData = new D3DKMT_OPENADAPTERFROMLUID
				{
					AdapterLuid = 
					{
						LowPart = (uint)(raw.Luid & 0xFFFFFFFFu),
						HighPart = (int)(raw.Luid >> 32)
					},
					hAdapter = 0u
				};
				if (D3DKMTOpenAdapterFromLuid(ref pData) != 0 || pData.hAdapter == 0)
				{
					return;
				}
				nint num = Marshal.AllocHGlobal(16);
				try
				{
					Marshal.WriteInt32(num, 0, 0);
					D3DKMT_QUERYADAPTERINFO pData2 = new D3DKMT_QUERYADAPTERINFO
					{
						hAdapter = pData.hAdapter,
						Type = 15,
						pPrivateDriverData = num,
						PrivateDriverDataSize = 4u
					};
					if (D3DKMTQueryAdapterInfo(ref pData2) == 0)
					{
						raw.HasKmtType = true;
						raw.KmtTypeFlags = (uint)Marshal.ReadInt32(num, 0);
					}
					for (int i = 0; i < 16; i += 4)
					{
						Marshal.WriteInt32(num, i, 0);
					}
					D3DKMT_QUERYADAPTERINFO pData3 = new D3DKMT_QUERYADAPTERINFO
					{
						hAdapter = pData.hAdapter,
						Type = 6,
						pPrivateDriverData = num,
						PrivateDriverDataSize = 16u
					};
					if (D3DKMTQueryAdapterInfo(ref pData3) == 0)
					{
						raw.HasPci = true;
						raw.PciBus = (uint)Marshal.ReadInt32(num, 0);
						raw.PciDevice = (uint)Marshal.ReadInt32(num, 4);
						raw.PciFunction = (uint)Marshal.ReadInt32(num, 8);
					}
					Marshal.WriteInt32(num, 0, 0);
					D3DKMT_QUERYADAPTERINFO pData4 = new D3DKMT_QUERYADAPTERINFO
					{
						hAdapter = pData.hAdapter,
						Type = 13,
						pPrivateDriverData = num,
						PrivateDriverDataSize = 4u
					};
					if (D3DKMTQueryAdapterInfo(ref pData4) == 0)
					{
						raw.WddmCode = (uint)Marshal.ReadInt32(num, 0);
					}
				}
				finally
				{
					Marshal.FreeHGlobal(num);
					D3DKMT_CLOSEADAPTER pData5 = new D3DKMT_CLOSEADAPTER
					{
						hAdapter = pData.hAdapter
					};
					D3DKMTCloseAdapter(ref pData5);
				}
			}
			catch (DllNotFoundException ex)
			{
				Diag.Silent("GpuCollector.Catch", ex);
			}
			catch (EntryPointNotFoundException ex2)
			{
				Diag.Silent("GpuCollector.Catch", ex2);
			}
			catch (Exception ex3)
			{
				Diag.Log("GPU", "Info", "D3DKMT query lỗi", ex3);
			}
		}

		private static D3D12Probe ProbeD3D12(nint adapterPtr, bool directMlDll)
		{
			D3D12Probe d3D12Probe = new D3D12Probe();
			d3D12Probe.DirectMlDllPresent = directMlDll;
			d3D12Probe.Hr = -2005270524;
			int[] featureLevelsDescending = FeatureLevelsDescending;
			foreach (int num in featureLevelsDescending)
			{
				nint ppDevice = IntPtr.Zero;
				try
				{
					int num2 = D3D12CreateDevice(adapterPtr, num, in IidD3D12Device, out ppDevice);
					if (num2 >= 0 && ppDevice != IntPtr.Zero)
					{
						d3D12Probe.DeviceCreated = true;
						d3D12Probe.MaxFeatureLevel = num;
						d3D12Probe.Hr = num2;
						d3D12Probe.Error = null;
						return d3D12Probe;
					}
					d3D12Probe.Hr = num2;
					ppDevice = IntPtr.Zero;
				}
				catch (DllNotFoundException)
				{
					d3D12Probe.Error = "d3d12.dll not found";
					return d3D12Probe;
				}
				catch (EntryPointNotFoundException)
				{
					d3D12Probe.Error = "D3D12CreateDevice not available";
					return d3D12Probe;
				}
				catch (Exception ex3)
				{
					d3D12Probe.Error = "D3D12 probe error: " + ex3.Message;
					return d3D12Probe;
				}
				finally
				{
					if (ppDevice != IntPtr.Zero)
					{
						try
						{
							Marshal.Release(ppDevice);
						}
						catch (Exception ex4)
						{
							Diag.Silent("GpuCollector.Catch", ex4);
						}
					}
				}
			}
			return d3D12Probe;
		}
	}

	private static readonly Regex IntelArcDiscreteRegex = new Regex("\\bArc(?:\\s*\\(TM\\))?\\s+(?:Pro\\s+)?[AB]\\d{2,3}", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex AmdIntegratedRegex = new Regex("Radeon\\W*(?:\\(TM\\)\\s*)?Graphics|Radeon\\W*(?:\\(TM\\)\\s*)?\\d{3}M\\b|Radeon\\W*(?:\\(TM\\)\\s*)?Vega\\s*\\d+\\s*Graphics|Radeon\\W*(?:\\(TM\\)\\s*)?80[4-6]0S\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex ProcessRegex = new Regex("(?<n>\\d+)\\s*nm", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex TensorGenRegex = new Regex("^\\s*Gen\\s*(?<n>\\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static string _cpuBrandCache;

	private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

	private const string DisplayClassKey = "SYSTEM\\CurrentControlSet\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}";

	private static readonly string[] DriverDateFormats = new string[5] { "M-d-yyyy", "M/d/yyyy", "MM-dd-yyyy", "MM/dd/yyyy", "yyyy-MM-dd" };

	public const int PollIntervalMs = 1000;

	public const int IdleEnterDebounceMs = 5000;

	public const int ResumeDebounceMs = 3000;

	public const double IdleLoadEpsilon = 0.05;

	public const string StateTelemetrySuspended = "Idle / Telemetry Suspended";

	public const string StateInitializing = "Initializing";

	public const string StateActive = "Active";

	public const string StateIdle = "Idle";

	private const int NvmlRetryIntervalMs = 30000;

	private const uint DxgiFlagRemote = 1u;

	private const uint DxgiFlagSoftware = 2u;

	private const uint KmtSoftwareDevice = 4u;

	private const uint KmtHybridDiscrete = 16u;

	private const uint KmtHybridIntegrated = 32u;

	private const uint KmtIndirectDisplay = 64u;

	private const uint KmtParavirtualized = 128u;

	private static readonly HashSet<uint> VirtualVendorIds = new HashSet<uint> { 5140u, 5549u, 33006u, 6840u, 22611u, 4660u, 6900u };

	private const int TempProbeSettlePasses = 10;

	private readonly object _enumLock = new object();

	private readonly object _threadLock = new object();

	private readonly ManualResetEventSlim _stopEvent = new ManualResetEventSlim(initialState: false);

	private readonly PdhGpuMemoryCounter _memory = new PdhGpuMemoryCounter();

	private readonly PdhGpuEngineCounter _engine = new PdhGpuEngineCounter();

	private readonly NvmlTelemetryService _nvml = new NvmlTelemetryService();

	private volatile IReadOnlyList<GpuInfo> _gpus = new GpuInfo[0];

	private List<GpuRuntime> _runtimes = new List<GpuRuntime>();

	private bool _enumerated;

	private bool _pdhInitialized;

	private long _nvmlNextAttemptMs;

	private long _lastPnpScanTick;

	private string _lastPnpSignature = string.Empty;

	private const int RefreshRetryDelayMs = 3000;

	private const int RefreshMaxRetries = 3;

	private int _refreshRetryCount;

	private long _refreshRetryAtTick;

	private Thread _thread;

	private volatile bool _disposed;

	public const string DriverMissingText = "⚠\ufe0f Chưa cài Driver (Chạy driver cơ bản Windows)";

	public const string SleepStatusText = "\ud83d\udca4 Đang ngủ (D3 Cold • Tiết kiệm pin)";

	public const string ActiveStatusText = "\ud83d\udfe2 Hoạt động";

	public const string DisabledStatusText = "⛔ Đã bị tắt trong Device Manager";

	public const string StateDriverMissing = "Driver Missing / No Telemetry";

	private const int PnpRescanMinIntervalMs = 5000;

	private const int CmProbDisabledCode = 22;

	public IReadOnlyList<GpuInfo> Gpus => _gpus;

	public bool IsRunning
	{
		get
		{
			lock (_threadLock)
			{
				return _thread != null && _thread.IsAlive;
			}
		}
	}

	public event EventHandler Enumerated;

	public event EventHandler<GpuAdaptersChangedEventArgs> AdaptersChanged;

	public event EventHandler Updated;

	private static string FormatNvmlPciBusId(uint bus, uint device, uint function)
	{
		CultureInfo invariantCulture = CultureInfo.InvariantCulture;
		InlineArray4<object> buffer = default;
		buffer[0] = 0u;
		buffer[1] = bus;
		buffer[2] = device;
		buffer[3] = function;
		return string.Format((IFormatProvider?)invariantCulture, "{0:X8}:{1:X2}:{2:X2}.{3}", (ReadOnlySpan<object?>)buffer);
	}

	internal static string VendorNameOf(uint vendorId)
	{
		return vendorId switch
		{
			4318u => "NVIDIA", 
			4098u => "AMD", 
			4130u => "AMD", 
			32902u => "Intel", 
			20803u => "Qualcomm", 
			5045u => "Arm", 
			_ => "Vendor 0x" + vendorId.ToString("X4", CultureInfo.InvariantCulture), 
		};
	}

	private static bool ClassifyDedicated(RawAdapter a, GpuSpecRecord rec)
	{
		if (a.HasKmtType)
		{
			if ((a.KmtTypeFlags & 0x10) != 0)
			{
				return true;
			}
			if ((a.KmtTypeFlags & 0x20) != 0)
			{
				return false;
			}
		}
		string input = a.Description ?? string.Empty;
		if (a.VendorId == 20803)
		{
			return false;
		}
		if (a.VendorId == 4318)
		{
			return true;
		}
		if (a.VendorId == 32902)
		{
			return IntelArcDiscreteRegex.IsMatch(input);
		}
		if ((a.VendorId == 4098 || a.VendorId == 4130) && AmdIntegratedRegex.IsMatch(input))
		{
			return false;
		}
		if (rec != null && rec.BusWidthBits.HasValue)
		{
			return true;
		}
		return a.DedicatedVideoMemory >= 1073741824;
	}

	private static GpuInfo BuildInfo(RawAdapter a, GpuSpecRecord rec, bool dedicated)
	{
		GpuInfo g = new GpuInfo();
		g.AdapterLuid = a.Luid;
		g.AdapterLuidSource = DataSource.DriverReport;
		g.VendorId = a.VendorId;
		g.VendorIdSource = DataSource.DriverReport;
		g.DeviceId = a.DeviceId;
		g.DeviceIdSource = DataSource.DriverReport;
		g.SubSysId = a.SubSysId;
		g.SubSysIdSource = DataSource.DriverReport;
		GpuInfo gpuInfo = g;
		CultureInfo invariantCulture = CultureInfo.InvariantCulture;
		InlineArray4<object> buffer = default;
		buffer[0] = a.VendorId;
		buffer[1] = a.DeviceId;
		buffer[2] = a.SubSysId;
		buffer[3] = a.Revision;
		gpuInfo.PciIdString = string.Format((IFormatProvider?)invariantCulture, "PCI\\VEN_{0:X4}&DEV_{1:X4}&SUBSYS_{2:X8}&REV_{3:X2}", (ReadOnlySpan<object?>)buffer);
		g.PciIdStringSource = DataSource.DriverReport;
		g.Name = (string.IsNullOrWhiteSpace(a.Description) ? "Unknown GPU" : a.Description.Trim());
		g.NameSource = DataSource.DriverReport;
		g.VendorName = VendorNameOf(a.VendorId);
		g.VendorNameSource = DataSource.DatabaseRef;
		g.IsDedicatedGpu = dedicated;
		g.IsDedicatedGpuSource = DataSource.DriverReport;
		Guard("MemoryLayout", () =>
		{
			ApplyMemoryLayout(g, a, rec, dedicated);
		});
		Guard("Probe", () =>
		{
			ApplyProbe(g, a.Probe);
		});
		Guard("Specs", () =>
		{
			ApplySpecs(g, rec);
		});
		Guard("AiFallback", () =>
		{
			ApplyAiFallback(g, rec);
		});
		Guard("DriverInfo", () =>
		{
			ApplyDriverInfo(g, a);
		});
		Guard("Derived", () =>
		{
			ApplyDerived(g);
		});
		Guard("Pillars", () =>
		{
			ApplyPillars(g, rec);
		});
		g.PowerStateDescription = "Initializing";
		g.PowerStateDescriptionSource = DataSource.DriverReport;
		return g;
	}

	private static void ApplyMemoryLayout(GpuInfo g, RawAdapter a, GpuSpecRecord rec, bool dedicated)
	{
		string text = ((rec != null && !string.IsNullOrWhiteSpace(rec.MemoryType)) ? rec.MemoryType.Trim() : string.Empty);
		if (dedicated)
		{
			g.DedicatedMemoryTotalBytes = a.DedicatedVideoMemory;
			g.DedicatedMemoryTotalBytesSource = DataSource.DriverReport;
			if (text.Length > 0)
			{
				g.MemoryType = text;
				g.MemoryTypeSource = DataSource.DatabaseRef;
			}
			return;
		}
		ulong dedicatedVideoMemory = a.DedicatedVideoMemory;
		ulong sharedSystemMemory = a.SharedSystemMemory;
		g.DedicatedMemoryTotalBytes = dedicatedVideoMemory + sharedSystemMemory;
		g.DedicatedMemoryTotalBytesSource = DataSource.DriverReport;
		g.SharedMemoryTotalBytes = sharedSystemMemory;
		g.SharedMemoryTotalBytesSource = DataSource.DriverReport;
		g.DedicatedReservedBytes = dedicatedVideoMemory;
		g.DedicatedReservedBytesSource = DataSource.DriverReport;
		if (text.Length == 0)
		{
			g.MemoryType = "System RAM (Shared)";
		}
		else if (text.IndexOf("shared", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			g.MemoryType = text;
		}
		else
		{
			g.MemoryType = text + " (Shared)";
		}
		g.MemoryTypeSource = ((text.Length > 0) ? DataSource.DatabaseRef : DataSource.DriverReport);
	}

	private static void ApplyProbe(GpuInfo g, D3D12Probe p)
	{
		string directMlStatus;
		if (p == null)
		{
			directMlStatus = "Unknown (Direct3D 12 probe not run)";
		}
		else if (!p.DeviceCreated)
		{
			directMlStatus = (string.IsNullOrEmpty(p.Error) ? ("Not supported (D3D12 device creation failed: 0x" + p.Hr.ToString("X8", CultureInfo.InvariantCulture) + ")") : ("Not supported (" + p.Error + ")"));
		}
		else
		{
			string text = FeatureLevelText(p.MaxFeatureLevel);
			g.DirectXVersion = "DirectX 12";
			g.DirectXVersionSource = DataSource.DriverReport;
			g.DirectXFeatureLevel = text;
			g.DirectXFeatureLevelSource = DataSource.DriverReport;
			directMlStatus = (p.DirectMlDllPresent ? ("Supported (D3D12 FL " + text + ", DirectML.dll present)") : ("D3D12 OK (FL " + text + ") - DirectML.dll not found"));
		}
		g.DirectMlStatus = directMlStatus;
		g.DirectMlStatusSource = DataSource.DriverReport;
		g.DirectMlAvailable = p != null && p.DeviceCreated && p.DirectMlDllPresent;
		g.DirectMlAvailableSource = DataSource.DriverReport;
	}

	private static string FeatureLevelText(int level)
	{
		return level switch
		{
			45056 => "11_0", 
			45312 => "11_1", 
			49152 => "12_0", 
			49408 => "12_1", 
			49664 => "12_2", 
			_ => "0x" + level.ToString("X", CultureInfo.InvariantCulture), 
		};
	}

	private static void ApplySpecs(GpuInfo g, GpuSpecRecord rec)
	{
		if (rec == null)
		{
			return;
		}
		g.SpecMatchTier = rec.MatchTier;
		g.SpecTierLabel = GpuSpecsDb.TierLabel(rec.MatchTier);
		g.IsReferenceNominal = rec.MatchTier >= 3;
		if (rec.MatchTier >= 3)
		{
			AppTelemetryService.ReportMissing("gpu", ((g.Name ?? "").Trim() + " [VEN_" + g.VendorId.ToString("X4", CultureInfo.InvariantCulture) + "&DEV_" + g.DeviceId.ToString("X4", CultureInfo.InvariantCulture) + "]").Trim());
		}
		g.IsWorkstationGpu = rec.IsWorkstation;
		if (!string.IsNullOrWhiteSpace(rec.ShaderUnitLabel))
		{
			g.ShaderUnitLabel = rec.ShaderUnitLabel;
		}
		if (!string.IsNullOrWhiteSpace(rec.ProcessNm))
		{
			g.ProcessNodeText = rec.ProcessNm;
			g.ProcessNodeTextSource = DataSource.DatabaseRef;
		}
		if (!string.IsNullOrWhiteSpace(rec.Codename))
		{
			g.Codename = rec.Codename;
			g.CodenameSource = DataSource.DatabaseRef;
		}
		if (!string.IsNullOrWhiteSpace(rec.Architecture))
		{
			g.Architecture = rec.Architecture;
			g.ArchitectureSource = DataSource.DatabaseRef;
		}
		int result = 0;
		bool flag = false;
		if (rec.ProcessNmValue.HasValue)
		{
			result = rec.ProcessNmValue.Value;
			flag = true;
		}
		else if (!string.IsNullOrEmpty(rec.ProcessNm))
		{
			Match match = ProcessRegex.Match(rec.ProcessNm);
			flag = match.Success && int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out result);
		}
		if (flag)
		{
			g.ProcessNm = result;
			g.ProcessNmSource = DataSource.DatabaseRef;
		}
		if (rec.TransistorsMillion.HasValue)
		{
			g.TransistorsMillion = rec.TransistorsMillion.Value;
			g.TransistorsMillionSource = DataSource.DatabaseRef;
		}
		if (rec.TdpWatts.HasValue)
		{
			g.TdpWatts = rec.TdpWatts.Value;
			g.TdpWattsSource = DataSource.DatabaseRef;
		}
		string text = rec.ShaderUnitName;
		if (string.IsNullOrWhiteSpace(text) && g.VendorId == 4318)
		{
			text = rec.ShaderUnitLabel;
		}
		if (!string.IsNullOrWhiteSpace(text))
		{
			g.ShaderUnitName = text;
			g.ShaderUnitNameSource = DataSource.DatabaseRef;
		}
		if (rec.ShadersCount.HasValue)
		{
			g.ShadersCount = rec.ShadersCount.Value;
			g.ShadersCountSource = DataSource.DatabaseRef;
		}
		if (rec.CudaCores.HasValue)
		{
			g.CudaCoresCount = rec.CudaCores.Value;
			g.CudaCoresCountSource = DataSource.DatabaseRef;
		}
		if (rec.RopsCount.HasValue)
		{
			g.RopsCount = rec.RopsCount.Value;
			g.RopsCountSource = DataSource.DatabaseRef;
		}
		if (rec.TmusCount.HasValue)
		{
			g.TmusCount = rec.TmusCount.Value;
			g.TmusCountSource = DataSource.DatabaseRef;
		}
		if (rec.Fp32Tflops.HasValue)
		{
			g.Fp32Tflops = rec.Fp32Tflops.Value;
			g.Fp32TflopsSource = DataSource.DatabaseRef;
		}
		if (rec.BaseClockMhz.HasValue)
		{
			g.BaseClockMhz = rec.BaseClockMhz.Value;
			g.BaseClockMhzSource = DataSource.DatabaseRef;
		}
		if (rec.BoostClockMhz.HasValue)
		{
			g.BoostClockMhz = rec.BoostClockMhz.Value;
			g.BoostClockMhzSource = DataSource.DatabaseRef;
		}
		if (rec.BusWidthBits.HasValue)
		{
			g.BusWidthBits = rec.BusWidthBits.Value;
			g.BusWidthBitsSource = DataSource.DatabaseRef;
		}
		if (rec.BandwidthGbps.HasValue)
		{
			g.BandwidthGbps = rec.BandwidthGbps.Value;
			g.BandwidthGbpsSource = DataSource.DatabaseRef;
		}
		if (!string.IsNullOrWhiteSpace(rec.CudaComputeCapability))
		{
			g.CudaComputeCapability = rec.CudaComputeCapability;
			g.CudaComputeCapabilitySource = DataSource.DatabaseRef;
		}
		if (rec.CountsKnown)
		{
			g.RayTracingCoresCount = rec.RtCores;
			g.RayTracingCoresCountSource = DataSource.DatabaseRef;
			g.TensorCoresCount = rec.TensorCores;
			g.TensorCoresCountSource = DataSource.DatabaseRef;
		}
		else
		{
			g.RayTracingCoresCount = null;
			g.RayTracingCoresCountSource = DataSource.Unknown;
			g.TensorCoresCount = null;
			g.TensorCoresCountSource = DataSource.Unknown;
		}
		if (!string.IsNullOrEmpty(rec.TensorCoreGen))
		{
			Match match2 = TensorGenRegex.Match(rec.TensorCoreGen);
			if (match2.Success && int.TryParse(match2.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var result2))
			{
				g.TensorCoreGen = result2;
				g.TensorCoreGenSource = DataSource.DatabaseRef;
			}
		}
		if (rec.EstimatedInt8Tops.HasValue)
		{
			g.EstimatedInt8DenseTops = rec.EstimatedInt8Tops.Value;
			g.EstimatedInt8DenseTopsSource = DataSource.DatabaseRef;
		}
		ApplyCpuIgpuSpecs(g);
	}

	private static string CpuBrand()
	{
		if (_cpuBrandCache != null)
		{
			return _cpuBrandCache;
		}
		string text = string.Empty;
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("HARDWARE\\DESCRIPTION\\System\\CentralProcessor\\0");
			text = (registryKey?.GetValue("ProcessorNameString") as string) ?? string.Empty;
		}
		catch (Exception ex)
		{
			Diag.Log("GPU", "Info", "Không đọc được ProcessorNameString: " + Diag.Reason(ex));
		}
		_cpuBrandCache = text.Trim();
		return _cpuBrandCache;
	}

	private static void ApplyCpuIgpuSpecs(GpuInfo g)
	{
		if (g == null || g.VendorId != 32902 || g.DeviceId == 0)
		{
			return;
		}
		CpuOfficialSpec cpuOfficialSpec = CpuOfficialDb.Find(CpuBrand());
		if (cpuOfficialSpec == null || !cpuOfficialSpec.IsIntel)
		{
			return;
		}
		string text = cpuOfficialSpec["IGpuDevId"];
		if (text.Length < 3 || !uint.TryParse(text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text.Substring(2) : text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result) || result != g.DeviceId)
		{
			return;
		}
		int? num = cpuOfficialSpec.Int("IGpuEU");
		int? num2 = cpuOfficialSpec.Int("IGpuXe");
		int? num3 = cpuOfficialSpec.Int("IGpuMaxMHz") ?? cpuOfficialSpec.Int("IGpuBurstMHz");
		int? num4 = cpuOfficialSpec.Int("IGpuBaseMHz");
		IgpuL0Info igpuL0Info = null;
		try
		{
			igpuL0Info = LevelZeroNpu.ReadIntegratedGpu();
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuCollector.L0", ex);
		}
		if (igpuL0Info != null && igpuL0Info.DeviceId == g.DeviceId && igpuL0Info.MaxClockMhz > 0)
		{
			g.BoostClockMhz = igpuL0Info.MaxClockMhz;
			g.BoostClockMhzSource = DataSource.HardwareDirect;
		}
		else if (num3.HasValue && num3.Value > 0)
		{
			g.BoostClockMhz = num3.Value;
			g.BoostClockMhzSource = DataSource.DatabaseRef;
		}
		if (num4.HasValue && num4.Value > 0)
		{
			g.BaseClockMhz = num4.Value;
			g.BaseClockMhzSource = DataSource.DatabaseRef;
		}
		if (num.HasValue && num.Value > 0 && !num2.HasValue)
		{
			int num5 = num.Value * 8;
			if (!g.ShadersCount.HasValue || g.ShadersCount.Value != num5)
			{
				g.ShadersCount = num5;
				g.ShadersCountSource = DataSource.DatabaseRef;
				g.TmusCount = null;
				g.RopsCount = null;
				g.Fp32Tflops = null;
				g.EstimatedInt8DenseTops = null;
			}
		}
	}

	private static void ApplyDriverInfo(GpuInfo g, RawAdapter a)
	{
		if (a.WddmCode >= 1000)
		{
			uint num = a.WddmCode / 1000;
			uint num2 = a.WddmCode % 1000 / 100;
			g.WddmVersion = "WDDM " + num.ToString(Ci) + "." + num2.ToString(Ci);
			g.WddmVersionSource = DataSource.DriverReport;
		}
		try
		{
			string value = string.Format(Ci, "ven_{0:x4}&dev_{1:x4}", a.VendorId, a.DeviceId);
			string text = (a.Description ?? string.Empty).Trim();
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}", writable: false);
			if (registryKey == null)
			{
				return;
			}
			RegistryKey registryKey2 = null;
			RegistryKey registryKey3 = null;
			try
			{
				string[] subKeyNames = registryKey.GetSubKeyNames();
				foreach (string text2 in subKeyNames)
				{
					if (text2.Length != 4 || !char.IsDigit(text2[0]))
					{
						continue;
					}
					RegistryKey registryKey4 = null;
					try
					{
						registryKey4 = registryKey.OpenSubKey(text2, writable: false);
					}
					catch
					{
						registryKey4 = null;
					}
					if (registryKey4 != null)
					{
						string text3 = ((registryKey4.GetValue("MatchingDeviceId") as string) ?? string.Empty).ToLowerInvariant();
						string a2 = ((registryKey4.GetValue("DriverDesc") as string) ?? string.Empty).Trim();
						if (registryKey2 == null && text3.IndexOf(value, StringComparison.Ordinal) >= 0)
						{
							registryKey2 = registryKey4;
						}
						else if (registryKey3 == null && text.Length > 0 && string.Equals(a2, text, StringComparison.OrdinalIgnoreCase))
						{
							registryKey3 = registryKey4;
						}
						else
						{
							registryKey4.Dispose();
						}
					}
				}
				RegistryKey registryKey5 = registryKey2 ?? registryKey3;
				if (registryKey5 != null)
				{
					ReadDriverValues(g, registryKey5);
				}
			}
			finally
			{
				registryKey2?.Dispose();
				registryKey3?.Dispose();
			}
		}
		catch (Exception ex)
		{
			Diag.Log("GPU", "Info", "Đọc thông tin driver từ Registry lỗi", ex);
		}
	}

	private static void ReadDriverValues(GpuInfo g, RegistryKey k)
	{
		string text = ((k.GetValue("DriverVersion") as string) ?? string.Empty).Trim();
		if (text.Length > 0)
		{
			string driverVersion = text;
			if (g.VendorId == 4318)
			{
				string text2 = NvidiaPublicVersion(text);
				if (text2 != null)
				{
					driverVersion = text2 + " (" + text + ")";
				}
			}
			g.DriverVersion = driverVersion;
			g.DriverVersionSource = DataSource.DriverReport;
		}
		DateTime? dateTime = null;
		if (k.GetValue("DriverDateData") is byte[] array && array.Length >= 8)
		{
			try
			{
				long num = BitConverter.ToInt64(array, 0);
				if (num > 0)
				{
					dateTime = DateTime.FromFileTimeUtc(num).Date;
				}
			}
			catch (ArgumentOutOfRangeException ex)
			{
				Diag.Silent("GpuCollector.Catch", ex);
			}
		}
		if (!dateTime.HasValue)
		{
			string text3 = ((k.GetValue("DriverDate") as string) ?? string.Empty).Trim();
			if (text3.Length > 0 && DateTime.TryParseExact(text3, DriverDateFormats, Ci, DateTimeStyles.None, out var result))
			{
				dateTime = result;
			}
		}
		if (dateTime.HasValue)
		{
			g.DriverDate = dateTime.Value;
			g.DriverDateSource = DataSource.DriverReport;
		}
		string text4 = ((k.GetValue("ProviderName") as string) ?? string.Empty).Trim();
		if (text4.Length > 0)
		{
			g.DriverProvider = text4;
			g.DriverProviderSource = DataSource.DriverReport;
		}
	}

	private static string NvidiaPublicVersion(string v)
	{
		string[] array = v.Split('.');
		if (array.Length != 4 || array[2].Length == 0 || array[3].Length < 4)
		{
			return null;
		}
		string text = array[2].Substring(array[2].Length - 1) + array[3];
		return text.Substring(0, text.Length - 2) + "." + text.Substring(text.Length - 2);
	}

	private static void ApplyMedia(GpuInfo g)
	{
		GpuSpecsDb.DescribeMedia(g.VendorId, g.DeviceId, g.Architecture, g.Name, out var engine, out var codecs);
		if (!string.IsNullOrEmpty(engine))
		{
			g.VideoEngineName = engine;
			g.VideoEngineNameSource = DataSource.DatabaseRef;
		}
		if (!string.IsNullOrEmpty(codecs))
		{
			g.VideoCodecsSupported = codecs;
			g.VideoCodecsSupportedSource = DataSource.DatabaseRef;
		}
	}

	private static void ApplyPillars(GpuInfo g, GpuSpecRecord rec)
	{
		if (g == null)
		{
			return;
		}
		try
		{
			GpuPillarInfo gpuPillarInfo = GpuSpecsDb.DescribePillars(g, rec);
			if (!string.IsNullOrWhiteSpace(gpuPillarInfo.ChipDie))
			{
				g.ChipDie = gpuPillarInfo.ChipDie;
				g.ChipDieSource = ((g.CodenameSource != DataSource.Unknown) ? g.CodenameSource : DataSource.DatabaseRef);
				if (string.IsNullOrWhiteSpace(g.Codename))
				{
					g.Codename = gpuPillarInfo.ChipDie;
					g.CodenameSource = DataSource.DatabaseRef;
				}
			}
			if (!string.IsNullOrWhiteSpace(gpuPillarInfo.ProcessText) && string.IsNullOrWhiteSpace(g.ProcessNodeText))
			{
				g.ProcessNodeText = gpuPillarInfo.ProcessText;
				g.ProcessNodeTextSource = DataSource.DatabaseRef;
			}
			if (!g.ProcessNm.HasValue && !string.IsNullOrEmpty(g.ProcessNodeText))
			{
				Match match = ProcessRegex.Match(g.ProcessNodeText);
				if (match.Success && int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var result))
				{
					g.ProcessNm = result;
					g.ProcessNmSource = DataSource.DatabaseRef;
				}
			}
			if (g.VendorId == 4318 && string.IsNullOrWhiteSpace(g.CudaComputeCapability) && !string.IsNullOrEmpty(gpuPillarInfo.ComputeCapability))
			{
				g.CudaComputeCapability = gpuPillarInfo.ComputeCapability;
				g.CudaComputeCapabilitySource = DataSource.DatabaseRef;
			}
			if (!g.TensorCoreGen.HasValue && gpuPillarInfo.TensorGen.HasValue)
			{
				g.TensorCoreGen = gpuPillarInfo.TensorGen;
				g.TensorCoreGenSource = DataSource.DatabaseRef;
			}
			if (g.RtCoreGenSource != DataSource.HardwareDirect)
			{
				g.RtCoreGen = gpuPillarInfo.RtGen;
				g.RtCoreGenSource = (gpuPillarInfo.RtGen.HasValue ? DataSource.DatabaseRef : DataSource.Unknown);
			}
			if (string.IsNullOrWhiteSpace(g.ShaderUnitLabel) && !string.IsNullOrWhiteSpace(gpuPillarInfo.ShaderUnitLabel))
			{
				g.ShaderUnitLabel = gpuPillarInfo.ShaderUnitLabel;
			}
			g.HasEccSupport = gpuPillarInfo.EccText;
			g.HasEccSupportSource = DataSource.DatabaseRef;
			g.TgpRange = gpuPillarInfo.TgpText;
			g.TgpRangeSource = DataSource.DatabaseRef;
			g.PcieInterface = gpuPillarInfo.PcieText;
			g.PcieInterfaceSource = DataSource.DatabaseRef;
			g.AiPerformanceTops = gpuPillarInfo.AiTopsText;
			g.AiPerformanceTopsSource = DataSource.DatabaseRef;
			if (!string.IsNullOrEmpty(gpuPillarInfo.VideoEngine))
			{
				g.VideoEngineName = gpuPillarInfo.VideoEngine;
				g.VideoEngineNameSource = DataSource.DatabaseRef;
			}
			if (!string.IsNullOrEmpty(gpuPillarInfo.Codecs))
			{
				g.VideoCodecsSupported = gpuPillarInfo.Codecs;
				g.VideoCodecsSupportedSource = DataSource.DatabaseRef;
			}
			g.DisplayOutputs = gpuPillarInfo.Display;
			g.DisplayOutputsSource = DataSource.DatabaseRef;
			g.DirectXApiLevel = gpuPillarInfo.DirectX;
			g.DirectXApiLevelSource = DataSource.DatabaseRef;
			g.VulkanVersion = gpuPillarInfo.Vulkan;
			g.VulkanVersionSource = DataSource.DatabaseRef;
			g.OpenGlVersion = gpuPillarInfo.OpenGl;
			g.OpenGlVersionSource = DataSource.DatabaseRef;
			g.OpenClVersion = gpuPillarInfo.OpenCl;
			g.OpenClVersionSource = DataSource.DatabaseRef;
			g.AiFrameworks = gpuPillarInfo.AiFrameworks;
			g.AiFrameworksSource = DataSource.DatabaseRef;
			g.IsvCertified = gpuPillarInfo.IsvText;
			g.IsvCertifiedSource = DataSource.DatabaseRef;
			g.IsWorkstationGpu = gpuPillarInfo.IsWorkstation;
		}
		catch (Exception ex)
		{
			Diag.Log("GPU", "Warn", "Ghép 5 trụ cột thông số GPU lỗi: " + g.Name, ex);
		}
	}

	private static void ApplyDerived(GpuInfo g)
	{
		ApplyMedia(g);
		if (!g.Fp32Tflops.HasValue)
		{
			double num;
			if (g.BoostClockMhz.HasValue && g.BoostClockMhz.Value > 0.0)
			{
				num = g.BoostClockMhz.Value;
			}
			else
			{
				num = ((g.BaseClockMhz.HasValue && g.BaseClockMhz.Value > 0.0) ? g.BaseClockMhz.Value : 0.0);
			}
			double num2 = 0.0;
			if (num > 0.0)
			{
				int num3 = (g.ShadersCount.HasValue ? g.ShadersCount.Value : (g.CudaCoresCount.HasValue ? g.CudaCoresCount.Value : 0));
				if (num3 > 0)
				{
					string text = g.ShaderUnitName ?? string.Empty;
					if (g.VendorId == 4318 || g.VendorId == 4098 || g.VendorId == 4130)
					{
						num2 = 2.0 * (double)num3;
					}
					else if (g.VendorId == 32902)
					{
						if (text.IndexOf("Execution", StringComparison.OrdinalIgnoreCase) >= 0 || text.Trim().StartsWith("EU", StringComparison.OrdinalIgnoreCase))
						{
							num2 = 16.0 * (double)num3;
						}
						else if (text.IndexOf("Shading", StringComparison.OrdinalIgnoreCase) >= 0)
						{
							num2 = 2.0 * (double)num3;
						}
					}
				}
			}
			if (num2 > 0.0)
			{
				g.Fp32Tflops = Math.Round(num2 * num / 1000000.0, 2);
				g.Fp32TflopsSource = DataSource.DatabaseRef;
			}
		}
		if (!g.IsDedicatedGpu)
		{
			if (g.BoostClockMhz.HasValue && g.BoostClockMhz.Value > 0.0)
			{
				g.ClockRangeText = MeasuredText.IgpuClockText(g.BoostClockMhz.Value);
				g.ClockRangeTextSource = g.BoostClockMhzSource;
			}
			else
			{
				g.ClockRangeText = "Không đọc được";
				g.ClockRangeTextSource = DataSource.Unknown;
			}
			if (g.TdpWatts.HasValue && g.TdpWatts.Value > 0.0)
			{
				g.PowerRangeText = "~" + g.TdpWatts.Value.ToString("0.#", Ci) + " W";
				g.PowerRangeTextSource = g.TdpWattsSource;
			}
			else
			{
				g.PowerRangeText = "Không đọc được";
				g.PowerRangeTextSource = DataSource.Unknown;
			}
		}
	}

	private static string LhmHardwareType(uint vendorId)
	{
		switch (vendorId)
		{
		case 4318u:
			return "GpuNvidia";
		case 32902u:
			return "GpuIntel";
		case 4098u:
		case 4130u:
			return "GpuAmd";
		default:
			return string.Empty;
		}
	}

	private static SensorReading[] LatestSensors()
	{
		try
		{
			return (App.Sensors != null) ? App.Sensors.Latest : null;
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static double? FindSensor(SensorReading[] snap, string hwType, SensorKind kind, double minExclusive, double maxInclusive, params string[] namePrefs)
	{
		if (snap == null || hwType.Length == 0)
		{
			return null;
		}
		foreach (string value in namePrefs)
		{
			foreach (SensorReading sensorReading in snap)
			{
				if (sensorReading != null && sensorReading.Kind == kind && string.Equals(sensorReading.HardwareType, hwType, StringComparison.Ordinal) && sensorReading.Name != null && sensorReading.Name.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0 && (kind != SensorKind.Temperature || (sensorReading.Name.IndexOf("Hot", StringComparison.OrdinalIgnoreCase) < 0 && sensorReading.Name.IndexOf("Max", StringComparison.OrdinalIgnoreCase) < 0 && sensorReading.Name.IndexOf("Limit", StringComparison.OrdinalIgnoreCase) < 0)) && sensorReading.Value > minExclusive && sensorReading.Value <= maxInclusive)
				{
					return sensorReading.Value;
				}
			}
		}
		return null;
	}

	private static void ApplyNonNvidiaTelemetry(GpuInfo g, bool integrated, bool allowKmt)
	{
		try
		{
			SensorReading[] snap = LatestSensors();
			string hwType = LhmHardwareType(g.VendorId);
			double? num = null;
			DataSource dataSource = DataSource.HardwareDirect;
			bool flag = false;
			bool flag2 = false;
			if (allowKmt && GpuKmtTemperature.TryRead(g.AdapterLuid, out var celsius))
			{
				num = celsius;
				dataSource = DataSource.DriverReport;
			}
			if (!num.HasValue)
			{
				num = FindSensor(snap, hwType, SensorKind.Temperature, 0.0, 150.0, "GPU Core", "Core", "GPU");
			}
			if (!num.HasValue & integrated)
			{
				CpuTempResult temperature = CpuThermal.GetTemperature();
				if (temperature != null && temperature.Available && temperature.Celsius > 0.0 && temperature.Celsius <= 150.0)
				{
					num = temperature.Celsius;
					flag = true;
				}
			}
			if ((!num.HasValue & integrated) && TryHudCpuTemperature(out var celsius2, out var estimated))
			{
				num = celsius2;
				flag = true;
				flag2 = estimated;
				dataSource = ((!estimated) ? DataSource.HardwareDirect : DataSource.Unknown);
			}
			g.GpuTemperatureC = (num.HasValue ? new double?(Math.Round(num.Value, 1)) : ((double?)null));
			g.GpuTemperatureCSource = (num.HasValue ? dataSource : DataSource.Unknown);
			g.IsTemperatureEstimated = num.HasValue & flag2;
			g.IsSocShared = integrated && (flag || !num.HasValue);
			g.HotspotTemperatureCSource = ((g.HotspotTemperatureC = FindSensorHotspot(snap, hwType)).HasValue ? DataSource.HardwareDirect : DataSource.Unknown);
			double? num3 = FindSensor(snap, hwType, SensorKind.Clock, 0.0, 6000.0, "GPU Core", "Core", "GPU");
			g.GraphicsClockMhz = (num3.HasValue ? new double?(Math.Round(num3.Value, 0)) : ((double?)null));
			g.GraphicsClockMhzSource = (num3.HasValue ? DataSource.HardwareDirect : DataSource.Unknown);
			double? num4 = FindSensor(snap, hwType, SensorKind.Clock, 0.0, 20000.0, "GPU Memory", "Memory");
			g.MemoryClockMhz = (num4.HasValue ? new double?(Math.Round(num4.Value, 0)) : ((double?)null));
			g.MemoryClockMhzSource = (num4.HasValue ? DataSource.HardwareDirect : DataSource.Unknown);
			double? num5 = FindSensor(snap, hwType, SensorKind.Power, 0.0, 1000.0, "GPU Core", "GPU Package", "GPU Power", "GPU");
			bool flag3 = false;
			if (!num5.HasValue & integrated)
			{
				num5 = FindSensor(snap, "Cpu", SensorKind.Power, 0.0, 1000.0, "Package");
				flag3 = num5.HasValue;
			}
			g.CurrentPowerWatts = (num5.HasValue ? new double?(Math.Round(num5.Value, 1)) : ((double?)null));
			g.CurrentPowerWattsSource = (num5.HasValue ? DataSource.HardwareDirect : DataSource.Unknown);
			g.IsPowerSocPackage = integrated & flag3;
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuCollector.ApplyNonNvidiaTelemetry", ex);
		}
	}

	private static bool TryHudCpuTemperature(out double celsius, out bool estimated)
	{
		celsius = 0.0;
		estimated = false;
		try
		{
			SensorService sensors = App.Sensors;
			if (sensors == null)
			{
				return false;
			}
			SystemMetricsSnapshot snapshot = SystemMetricService.GetSnapshot();
			double cpuLoadPercent = ((snapshot != null && snapshot.CpuReady) ? snapshot.CpuLoadPercent : sensors.CpuLoad);
			double cpuFreqGhz = ((snapshot != null && snapshot.CpuReady) ? snapshot.CpuClockGhz : 0.0);
			HudTempResult displayTemperature = sensors.GetDisplayTemperature(new GpuTempProbe(), new GpuTempProbe(), cpuLoadPercent, cpuFreqGhz);
			if (displayTemperature != null && displayTemperature.Available && string.Equals(displayTemperature.Kind, "cpu", StringComparison.Ordinal) && displayTemperature.Celsius > 0.0 && displayTemperature.Celsius <= 150.0)
			{
				celsius = displayTemperature.Celsius;
				estimated = displayTemperature.Estimated;
				return true;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuCollector.TryHudCpuTemperature", ex);
		}
		return false;
	}

	private static double? FindSensorHotspot(SensorReading[] snap, string hwType)
	{
		if (snap == null || hwType.Length == 0)
		{
			return null;
		}
		foreach (SensorReading sensorReading in snap)
		{
			if (sensorReading != null && sensorReading.Kind == SensorKind.Temperature && string.Equals(sensorReading.HardwareType, hwType, StringComparison.Ordinal) && sensorReading.Name != null && (sensorReading.Name.IndexOf("Hot Spot", StringComparison.OrdinalIgnoreCase) >= 0 || sensorReading.Name.IndexOf("Hotspot", StringComparison.OrdinalIgnoreCase) >= 0) && sensorReading.Value > 0.0 && sensorReading.Value <= 150.0)
			{
				return Math.Round(sensorReading.Value, 1);
			}
		}
		return null;
	}

	private static void ApplyNvidiaHotspot(GpuInfo g)
	{
		g.HotspotTemperatureCSource = ((g.HotspotTemperatureC = FindSensorHotspot(LatestSensors(), "GpuNvidia")).HasValue ? DataSource.HardwareDirect : DataSource.Unknown);
	}

	public bool IsTelemetrySuspended(GpuInfo gpu)
	{
		if (gpu == null)
		{
			return false;
		}
		return string.Equals(gpu.PowerStateDescription, "Idle / Telemetry Suspended", StringComparison.Ordinal);
	}

	public GpuCollector()
	{
		GpuSpecsDb.Reloaded += OnSpecsReloaded;
	}

	public IReadOnlyList<GpuInfo> Enumerate()
	{
		bool flag = false;
		lock (_enumLock)
		{
			if (_disposed)
			{
				return _gpus;
			}
			if (!_enumerated)
			{
				List<GpuInfo> list = new List<GpuInfo>();
				List<GpuRuntime> list2 = new List<GpuRuntime>();
				try
				{
					List<RawAdapter> list3 = GpuNative.EnumerateAdapters();
					foreach (RawAdapter item in list3)
					{
						Diag.Log("GPU", "Info", "DXGI thấy: " + item.Description + " | VEN_" + item.VendorId.ToString("X4") + " DEV_" + item.DeviceId.ToString("X4") + " | KMT=0x" + item.KmtTypeFlags.ToString("X"));
					}
					foreach (RawAdapter item2 in list3)
					{
						GpuRuntime gpuRuntime = null;
						try
						{
							gpuRuntime = CreateRuntime(item2);
						}
						catch (Exception ex)
						{
							Diag.Log("GPU", "Warn", "Dựng GPU từ DXGI lỗi (sẽ thử lại bằng quét PnP): " + item2.Description, ex);
						}
						if (gpuRuntime != null)
						{
							list.Add(gpuRuntime.Info);
							list2.Add(gpuRuntime);
							SafeEnrichNvidiaStatic(gpuRuntime);
						}
					}
				}
				catch (Exception ex2)
				{
					Diag.Log("GPU", "Warn", "Không liệt kê được GPU qua DXGI", ex2);
				}
				AppendPnpOnlyAdapters(list2, list);
				_lastPnpScanTick = Environment.TickCount64;
				_lastPnpSignature = DeviceWatcherService.PrimeGpuSignature();
				_runtimes = list2;
				_gpus = list.AsReadOnly();
				_enumerated = true;
				flag = true;
			}
		}
		if (flag)
		{
			RaiseSafe(Enumerated);
		}
		return _gpus;
	}

	private static void Guard(string step, Action a)
	{
		try
		{
			a();
		}
		catch (Exception ex)
		{
			Diag.Log("GPU", "Warn", "Bước nạp thông số GPU '" + step + "' lỗi (bỏ qua, giữ card)", ex);
		}
	}

	private void SafeEnrichNvidiaStatic(GpuRuntime rt)
	{
		try
		{
			EnrichNvidiaStatic(rt);
		}
		catch (Exception ex)
		{
			Diag.Log("GPU", "Warn", "Đọc thông số tĩnh NVML lỗi (giữ nguyên card trong danh sách): " + ((rt != null && rt.Info != null) ? rt.Info.Name : string.Empty), ex);
		}
	}

	private static GpuRuntime CreateRuntime(RawAdapter raw)
	{
		GpuSpecRecord gpuSpecRecord = null;
		try
		{
			gpuSpecRecord = GpuSpecsDb.FindSpecs(raw.VendorId, raw.DeviceId, raw.Description);
		}
		catch (Exception ex)
		{
			Diag.Log("GPU", "Warn", "GpuSpecsDb.FindSpecs lỗi cho " + raw.Description, ex);
		}
		bool flag = ClassifyDedicated(raw, gpuSpecRecord);
		GpuInfo info = BuildInfo(raw, gpuSpecRecord, flag);
		return new GpuRuntime
		{
			Info = info,
			Spec = gpuSpecRecord,
			IsHybridDiscrete = (flag && raw.HasKmtType && (raw.KmtTypeFlags & 0x10) != 0),
			IsIntegrated = !flag,
			IsNvmlCandidate = (flag && raw.VendorId == 4318 && raw.HasPci),
			PciBusId = (raw.HasPci ? FormatNvmlPciBusId(raw.PciBus, raw.PciDevice, raw.PciFunction) : null),
			Gate = new GpuTelemetryGate(5000, 3000)
		};
	}

	public void Start()
	{
		lock (_threadLock)
		{
			if (!_disposed && (_thread == null || !_thread.IsAlive))
			{
				_stopEvent.Reset();
				Thread thread = new Thread(WorkerMain);
				thread.IsBackground = true;
				thread.Name = "HNQA.GpuCollector";
				thread.Priority = ThreadPriority.BelowNormal;
				_thread = thread;
				thread.Start();
			}
		}
	}

	public void Stop()
	{
		Thread thread;
		lock (_threadLock)
		{
			thread = _thread;
			_thread = null;
		}
		try
		{
			_stopEvent.Set();
		}
		catch (ObjectDisposedException ex)
		{
			Diag.Silent("GpuCollector.Catch", ex);
		}
		if (thread != null && thread.IsAlive && thread != Thread.CurrentThread)
		{
			try
			{
				thread.Join(5000);
			}
			catch (Exception ex2)
			{
				Diag.Silent("GpuCollector.Catch", ex2);
			}
		}
	}

	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}
		_disposed = true;
		try
		{
			GpuSpecsDb.Reloaded -= OnSpecsReloaded;
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuCollector.Catch", ex);
		}
		Stop();
		try
		{
			_engine.Dispose();
		}
		catch (Exception ex2)
		{
			Diag.Silent("GpuCollector.Catch", ex2);
		}
		try
		{
			_memory.Dispose();
		}
		catch (Exception ex3)
		{
			Diag.Silent("GpuCollector.Catch", ex3);
		}
		try
		{
			_nvml.Dispose();
		}
		catch (Exception ex4)
		{
			Diag.Silent("GpuCollector.Catch", ex4);
		}
		try
		{
			_stopEvent.Dispose();
		}
		catch (Exception ex5)
		{
			Diag.Silent("GpuCollector.Catch", ex5);
		}
	}

	private void WorkerMain()
	{
		try
		{
			Enumerate();
			if (!_pdhInitialized)
			{
				_pdhInitialized = true;
				try
				{
					_memory.Initialize();
				}
				catch (Exception ex)
				{
					Diag.Log("GPU", "Warn", "PDH GPU Adapter Memory lỗi", ex);
				}
				try
				{
					_engine.Initialize();
				}
				catch (Exception ex2)
				{
					Diag.Log("GPU", "Warn", "PDH GPU Engine lỗi", ex2);
				}
			}
		}
		catch (Exception ex3)
		{
			Diag.Log("GPU", "Warn", "Khởi tạo GpuCollector lỗi", ex3);
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		long num = 1000L;
		while (!_stopEvent.IsSet)
		{
			long num2 = num - stopwatch.ElapsedMilliseconds;
			if (num2 > 0)
			{
				bool flag;
				try
				{
					flag = _stopEvent.Wait((int)num2);
				}
				catch (ObjectDisposedException)
				{
					break;
				}
				if (flag)
				{
					break;
				}
			}
			try
			{
				Tick(stopwatch.ElapsedMilliseconds);
			}
			catch (Exception ex5)
			{
				Diag.Log("GPU", "Warn", "Chu kỳ cập nhật GPU lỗi", ex5);
			}
			num += 1000;
			long elapsedMilliseconds = stopwatch.ElapsedMilliseconds;
			if (num < elapsedMilliseconds)
			{
				num = elapsedMilliseconds + 1000;
			}
		}
	}

	private void Tick(long nowMs)
	{
		long num = Interlocked.Read(in _refreshRetryAtTick);
		if (num != 0L && Environment.TickCount64 >= num)
		{
			Interlocked.Exchange(ref _refreshRetryAtTick, 0L);
			RefreshAdapters();
		}
		IReadOnlyList<GpuInfo> gpus = _gpus;
		List<GpuRuntime> runtimes = _runtimes;
		if (gpus.Count == 0)
		{
			return;
		}
		IReadOnlyDictionary<long, GpuEngineLoad> loads = null;
		bool primed = false;
		if (_engine.IsAvailable)
		{
			loads = _engine.Sample();
			primed = _engine.IsPrimed;
			_engine.Apply(gpus);
		}
		IReadOnlyDictionary<long, GpuMemoryUsage> mem = null;
		if (_memory.IsAvailable)
		{
			mem = _memory.Sample();
		}
		foreach (GpuRuntime item in runtimes)
		{
			if (!item.IsPnpOnly)
			{
				ApplyMemory(item, mem);
				UpdateOne(item, loads, primed, nowMs);
			}
		}
		RaiseSafe(Updated);
	}

	private static void ApplyMemory(GpuRuntime rt, IReadOnlyDictionary<long, GpuMemoryUsage> mem)
	{
		if (mem != null)
		{
			GpuInfo info = rt.Info;
			if (mem.TryGetValue(info.AdapterLuid, out var value))
			{
				info.DedicatedMemoryUsedBytes = (rt.IsIntegrated ? (value.DedicatedUsedBytes + value.SharedUsedBytes) : value.DedicatedUsedBytes);
				info.DedicatedMemoryUsedBytesSource = DataSource.DriverReport;
				info.SharedMemoryUsedBytes = value.SharedUsedBytes;
				info.SharedMemoryUsedBytesSource = DataSource.DriverReport;
			}
		}
	}

	private void UpdateOne(GpuRuntime rt, IReadOnlyDictionary<long, GpuEngineLoad> loads, bool primed, long nowMs)
	{
		GpuInfo info = rt.Info;
		bool flag = false;
		if (primed)
		{
			GpuEngineLoad value = null;
			flag = loads == null || !loads.TryGetValue(info.AdapterLuid, out value) || value == null || value.TotalLoadPercent < 0.05;
		}
		if (!rt.IsNvmlCandidate)
		{
			GpuInfo g = info;
			string state;
			if (primed)
			{
				state = (flag ? "Idle" : "Active");
			}
			else
			{
				state = "Initializing";
			}
			SetState(g, state);
			ApplyNonNvidiaTelemetry(info, rt.IsIntegrated, rt.IsIntegrated || !rt.IsHybridDiscrete || !flag);
			if ((!info.TemperatureProbeDone & primed) && (info.GpuTemperatureC.HasValue || ++rt.TempProbePasses >= 10))
			{
				info.TemperatureProbeDone = true;
			}
			SetPowerSaving(info, !rt.IsIntegrated && DgpuPowerState.IsAsleep(telemetrySuspended: false, rt.IsHybridDiscrete, primed, info.GpuLoadPercentage, info.CurrentPowerWatts));
			return;
		}
		if (!primed)
		{
			SetState(info, "Initializing");
			return;
		}
		rt.Gate.Update(flag, nowMs);
		if (rt.Gate.Suspended)
		{
			ClearTelemetry(info);
			SetState(info, "Idle / Telemetry Suspended");
			SetPowerSaving(info, asleep: true);
			return;
		}
		if (!EnsureNvml(nowMs))
		{
			ClearTelemetry(info);
			if (!flag)
			{
				ApplyTaskManagerTemperature(info);
			}
			SetState(info, flag ? "Idle" : "Active");
			SetPowerSaving(info, DgpuPowerState.IsAsleep(telemetrySuspended: false, rt.IsHybridDiscrete, loadKnown: true, (!flag) ? 100 : 0, null));
			return;
		}
		if (!rt.NvmlStaticDone)
		{
			EnrichNvidiaStatic(rt);
		}
		NvmlTelemetryData d = _nvml.Read(rt.PciBusId);
		ApplyNvml(info, d);
		ApplyTaskManagerTemperature(info);
		ApplyNvidiaHotspot(info);
		info.IsSocShared = false;
		info.IsTemperatureEstimated = false;
		info.IsPowerSocPackage = false;
		SetState(info, "Active");
		SetPowerSaving(info, asleep: false);
	}

	private static void SetPowerSaving(GpuInfo g, bool asleep)
	{
		g.IsPowerSaving = asleep;
		g.PowerSavingLabel = (asleep ? "\ud83d\udca4 Đang ngủ (Tiết kiệm pin)" : string.Empty);
		if (!g.IsDriverMissing)
		{
			g.StatusText = (asleep ? "\ud83d\udca4 Đang ngủ (D3 Cold • Tiết kiệm pin)" : "\ud83d\udfe2 Hoạt động");
		}
	}

	private static string CcText(int major, int minor)
	{
		return major.ToString(Ci) + "." + minor.ToString(Ci);
	}

	private static bool NameHas(string text, string key)
	{
		if (!string.IsNullOrEmpty(text))
		{
			return text.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0;
		}
		return false;
	}

	private void EnrichNvidiaStatic(GpuRuntime rt)
	{
		if (rt == null || !rt.IsNvmlCandidate || rt.NvmlStaticDone || string.IsNullOrEmpty(rt.PciBusId))
		{
			return;
		}
		try
		{
			if (!_nvml.IsAvailable && !_nvml.Initialize())
			{
				return;
			}
			NvmlStaticData nvmlStaticData = _nvml.ReadStatic(rt.PciBusId);
			if (nvmlStaticData == null || !nvmlStaticData.HasAnyData)
			{
				if (nvmlStaticData != null && !string.IsNullOrEmpty(nvmlStaticData.Error))
				{
					Diag.Log("GPU", "Info", "NVML thông số tĩnh: " + nvmlStaticData.Error);
				}
				return;
			}
			rt.NvmlStaticDone = true;
			GpuInfo info = rt.Info;
			NvSilicon nvSilicon = null;
			if (nvmlStaticData.CcMajor.HasValue)
			{
				info.CudaComputeCapability = CcText(nvmlStaticData.CcMajor.Value, nvmlStaticData.CcMinor.GetValueOrDefault());
				info.CudaComputeCapabilitySource = DataSource.HardwareDirect;
				nvSilicon = NvidiaSilicon.FromComputeCapability(nvmlStaticData.CcMajor.Value, nvmlStaticData.CcMinor.GetValueOrDefault(), info.Name);
			}
			if (nvSilicon != null)
			{
				string key = nvSilicon.Architecture.Split(' ')[0];
				if (string.IsNullOrWhiteSpace(info.Architecture) || !NameHas(info.Architecture, key))
				{
					info.Architecture = nvSilicon.Architecture;
				}
				info.ArchitectureSource = DataSource.HardwareDirect;
			}
			int num = 0;
			if (nvmlStaticData.CudaCores.HasValue && nvmlStaticData.CudaCores.Value != 0)
			{
				int value = (int)nvmlStaticData.CudaCores.Value;
				info.CudaCoresCount = value;
				info.CudaCoresCountSource = DataSource.HardwareDirect;
				info.ShadersCount = value;
				info.ShadersCountSource = DataSource.HardwareDirect;
				info.ShaderUnitName = "CUDA Cores";
				info.ShaderUnitNameSource = DataSource.HardwareDirect;
				if (nvSilicon != null && nvSilicon.CoresPerSm > 0 && value % nvSilicon.CoresPerSm == 0)
				{
					num = value / nvSilicon.CoresPerSm;
				}
			}
			if (nvSilicon != null && num > 0)
			{
				info.TensorCoresCount = num * nvSilicon.TensorPerSm;
				info.TensorCoresCountSource = DataSource.DatabaseRef;
				if (nvSilicon.TensorPerSm > 0 && nvSilicon.TensorGen > 0)
				{
					info.TensorCoreGen = nvSilicon.TensorGen;
					info.TensorCoreGenSource = DataSource.DatabaseRef;
				}
				info.RayTracingCoresCount = num * nvSilicon.RtPerSm;
				info.RayTracingCoresCountSource = DataSource.DatabaseRef;
				if (nvSilicon.TmuPerSm > 0)
				{
					info.TmusCount = num * nvSilicon.TmuPerSm;
					info.TmusCountSource = DataSource.DatabaseRef;
				}
				NvDie nvDie = NvidiaSilicon.FindDie(nvSilicon.Architecture, num);
				if (nvDie != null)
				{
					if (string.IsNullOrWhiteSpace(info.Codename))
					{
						info.Codename = nvDie.Codename;
						info.CodenameSource = DataSource.DatabaseRef;
					}
					if (!info.TransistorsMillion.HasValue)
					{
						info.TransistorsMillion = nvDie.TransistorsMillion;
						info.TransistorsMillionSource = DataSource.DatabaseRef;
					}
					if (!info.ProcessNm.HasValue)
					{
						info.ProcessNm = nvDie.ProcessNm;
						info.ProcessNmSource = DataSource.DatabaseRef;
					}
				}
			}
			if (nvSilicon != null && !info.ProcessNm.HasValue && nvSilicon.ProcessNm.HasValue)
			{
				info.ProcessNm = nvSilicon.ProcessNm.Value;
				info.ProcessNmSource = DataSource.DatabaseRef;
			}
			if (nvSilicon != null)
			{
				int num2 = NvidiaSilicon.RtCoreGeneration(nvSilicon.Architecture);
				if (num2 > 0 && nvSilicon.RtPerSm > 0)
				{
					info.RtCoreGen = num2;
					info.RtCoreGenSource = DataSource.DatabaseRef;
				}
			}
			if (nvmlStaticData.BusWidthBits.HasValue && nvmlStaticData.BusWidthBits.Value != 0)
			{
				info.BusWidthBits = (int)nvmlStaticData.BusWidthBits.Value;
				info.BusWidthBitsSource = DataSource.HardwareDirect;
			}
			double num3 = 0.0;
			if (nvmlStaticData.MaxMemoryMhz.HasValue && nvmlStaticData.MaxMemoryMhz.Value != 0)
			{
				num3 = (double)nvmlStaticData.MaxMemoryMhz.Value * 2.0 / 1000.0;
				if (info.BusWidthBits.HasValue && info.BusWidthBits.Value > 0)
				{
					info.BandwidthGbps = Math.Round((double)info.BusWidthBits.Value / 8.0 * num3, 1);
					info.BandwidthGbpsSource = ((info.BusWidthBitsSource == DataSource.DatabaseRef) ? DataSource.DatabaseRef : DataSource.DriverReport);
				}
			}
			if (string.IsNullOrWhiteSpace(info.MemoryType) && nvSilicon != null)
			{
				string text = NvidiaSilicon.GuessMemoryType(nvSilicon.Architecture, num3);
				if (text != null)
				{
					info.MemoryType = text;
					info.MemoryTypeSource = DataSource.DatabaseRef;
				}
			}
			if (nvmlStaticData.MaxGraphicsMhz.HasValue && nvmlStaticData.MaxGraphicsMhz.Value != 0)
			{
				info.BoostClockMhz = nvmlStaticData.MaxGraphicsMhz.Value;
				info.BoostClockMhzSource = DataSource.HardwareDirect;
			}
			if (info.CudaCoresCount.HasValue && info.BoostClockMhz.HasValue && info.BoostClockMhz.Value > 0.0)
			{
				info.Fp32Tflops = Math.Round(2.0 * (double)info.CudaCoresCount.Value * info.BoostClockMhz.Value / 1000000.0, 2);
				info.Fp32TflopsSource = DataSource.DatabaseRef;
			}
			if (nvmlStaticData.PcieMaxGen.HasValue && nvmlStaticData.PcieMaxWidth.HasValue && nvmlStaticData.PcieMaxGen.Value != 0)
			{
				info.PcieLinkMax = "PCIe Gen " + nvmlStaticData.PcieMaxGen.Value.ToString(Ci) + " x" + nvmlStaticData.PcieMaxWidth.Value.ToString(Ci);
				info.PcieLinkMaxSource = DataSource.HardwareDirect;
			}
			if (nvmlStaticData.PcieCurGen.HasValue && nvmlStaticData.PcieCurWidth.HasValue && nvmlStaticData.PcieCurGen.Value != 0)
			{
				info.PcieLinkCurrent = "PCIe Gen " + nvmlStaticData.PcieCurGen.Value.ToString(Ci) + " x" + nvmlStaticData.PcieCurWidth.Value.ToString(Ci);
				info.PcieLinkCurrentSource = DataSource.HardwareDirect;
			}
			double num4 = nvmlStaticData.PowerDefaultWatts ?? nvmlStaticData.PowerMaxWatts.GetValueOrDefault();
			if (num4 > 0.0)
			{
				info.TdpWatts = Math.Round(num4, 0);
				info.TdpWattsSource = DataSource.HardwareDirect;
			}
			ApplyPillars(info, rt.Spec);
			CultureInfo ci = Ci;
			InlineArray6<object> buffer = default;
			buffer[0] = info.Name;
			buffer[1] = (info.CudaCoresCount.HasValue ? info.CudaCoresCount.Value.ToString(Ci) : "?");
			buffer[2] = info.CudaComputeCapability ?? "?";
			buffer[3] = num;
			buffer[4] = (info.BusWidthBits.HasValue ? info.BusWidthBits.Value.ToString(Ci) : "?");
			buffer[5] = (info.BoostClockMhz.HasValue ? info.BoostClockMhz.Value.ToString("0", Ci) : "?");
			Diag.Log("GPU", "Info", string.Format((IFormatProvider?)ci, "NVML thông số tĩnh {0}: CUDA={1}, CC={2}, SM={3}, bus={4}-bit, boost={5} MHz", (ReadOnlySpan<object?>)buffer));
		}
		catch (Exception ex)
		{
			Diag.Log("GPU", "Warn", "Đọc thông số tĩnh NVIDIA lỗi: " + Diag.Reason(ex), ex);
		}
	}

	private bool EnsureNvml(long nowMs)
	{
		if (_nvml.IsAvailable)
		{
			return true;
		}
		if (nowMs < _nvmlNextAttemptMs)
		{
			return false;
		}
		bool flag = _nvml.Initialize();
		if (!flag)
		{
			_nvmlNextAttemptMs = nowMs + 30000;
		}
		return flag;
	}

	private static void SetState(GpuInfo g, string state)
	{
		g.PowerStateDescription = state;
		g.PowerStateDescriptionSource = DataSource.DriverReport;
	}

	private static void ApplyTaskManagerTemperature(GpuInfo g)
	{
		if (GpuKmtTemperature.TryRead(g.AdapterLuid, out var celsius))
		{
			g.GpuTemperatureC = celsius;
			g.GpuTemperatureCSource = DataSource.DriverReport;
		}
	}

	private static void ApplyNvml(GpuInfo g, NvmlTelemetryData d)
	{
		g.GpuTemperatureC = d.TemperatureC;
		g.GpuTemperatureCSource = (d.TemperatureC.HasValue ? DataSource.HardwareDirect : DataSource.Unknown);
		g.GraphicsClockMhz = d.GraphicsClockMhz;
		g.GraphicsClockMhzSource = (d.GraphicsClockMhz.HasValue ? DataSource.HardwareDirect : DataSource.Unknown);
		g.MemoryClockMhz = d.MemoryClockMhz;
		g.MemoryClockMhzSource = (d.MemoryClockMhz.HasValue ? DataSource.HardwareDirect : DataSource.Unknown);
		g.CurrentPowerWatts = ((d.CurrentPowerWatts.HasValue && SensorSanity.PlausibleGpuPower(d.CurrentPowerWatts.Value, d.PowerLimitWatts ?? g.TdpWatts.GetValueOrDefault(), g.Name)) ? d.CurrentPowerWatts : ((double?)null));
		if (d.ThrottleReasons.HasValue)
		{
			string text = NvmlTelemetryData.DescribeThrottle(d.ThrottleReasons.Value);
			g.ThrottleText = ((text.Length > 0) ? text : "Không hạ xung");
		}
		else
		{
			g.ThrottleText = "";
		}
		g.CurrentPowerWattsSource = (g.CurrentPowerWatts.HasValue ? DataSource.HardwareDirect : DataSource.Unknown);
		g.PowerManagementLimitWatts = d.PowerLimitWatts;
		g.PowerManagementLimitWattsSource = (d.PowerLimitWatts.HasValue ? DataSource.HardwareDirect : DataSource.Unknown);
	}

	private static void ClearTelemetry(GpuInfo g)
	{
		g.IsSocShared = false;
		g.IsPowerSocPackage = false;
		g.IsTemperatureEstimated = false;
		g.GpuTemperatureC = null;
		g.GpuTemperatureCSource = DataSource.Unknown;
		g.HotspotTemperatureC = null;
		g.HotspotTemperatureCSource = DataSource.Unknown;
		g.GraphicsClockMhz = null;
		g.GraphicsClockMhzSource = DataSource.Unknown;
		g.MemoryClockMhz = null;
		g.MemoryClockMhzSource = DataSource.Unknown;
		g.CurrentPowerWatts = null;
		g.CurrentPowerWattsSource = DataSource.Unknown;
		g.PowerManagementLimitWatts = null;
		g.PowerManagementLimitWattsSource = DataSource.Unknown;
	}

	private static void RaiseSafe(EventHandler handler)
	{
		if (handler == null)
		{
			return;
		}
		try
		{
			handler(null, EventArgs.Empty);
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuCollector.Catch", ex);
		}
	}

	public static string DeviceErrorStatusText(int code)
	{
		return "⚠\ufe0f Thiết bị báo lỗi (mã " + code.ToString(CultureInfo.InvariantCulture) + ")";
	}

	private static List<PnpDisplayDevice> SafeScanPnp()
	{
		try
		{
			return GpuPnpScanner.Scan();
		}
		catch (Exception ex)
		{
			Diag.Log("GPU", "Warn", "Quét PnP tìm GPU chưa có driver lỗi", ex);
			return new List<PnpDisplayDevice>();
		}
	}

	private static void AppendPnpOnlyAdapters(List<GpuRuntime> runtimes, List<GpuInfo> infos)
	{
		List<PnpDisplayDevice> list = SafeScanPnp();
		Diag.Log("GPU", "Info", "Quét PnP trả về " + list.Count + " thiết bị đồ họa");
		foreach (PnpDisplayDevice item in list)
		{
			Diag.Log("GPU", "Info", "PnP thấy: " + item.ResolvedName + " | " + item.InstanceId + " | class=" + item.PnpClass + " service=" + item.Service + " err=" + item.ErrorCode + " thiếuDriver=" + item.IsDriverMissing);
		}
		foreach (PnpDisplayDevice d in list)
		{
			if (!runtimes.Exists((GpuRuntime r) => !r.IsPnpOnly && r.Info.VendorId == d.VendorId && r.Info.DeviceId == d.DeviceId) && !runtimes.Exists((GpuRuntime r) => r.IsPnpOnly && string.Equals(r.PnpInstanceId, d.InstanceId, StringComparison.OrdinalIgnoreCase)))
			{
				try
				{
					GpuRuntime gpuRuntime = CreatePnpRuntime(d);
					runtimes.Add(gpuRuntime);
					infos.Add(gpuRuntime.Info);
				}
				catch (Exception ex)
				{
					Diag.Log("GPU", "Warn", "Dựng GPU chưa có driver lỗi: " + d.ResolvedName, ex);
				}
			}
		}
	}

	private void SyncPnpOnly(List<GpuRuntime> next, List<GpuInfo> added, List<GpuInfo> removed, bool force)
	{
		List<GpuRuntime> list = _runtimes.FindAll((GpuRuntime r) => r.IsPnpOnly);
		long tickCount = Environment.TickCount64;
		string text = DeviceWatcherService.ComputeGpuSignature();
		if (!GpuHotPlugLogic.ShouldScanWmiPnp(force, _lastPnpScanTick, tickCount, _lastPnpSignature, text))
		{
			foreach (GpuRuntime item in list)
			{
				GpuRuntime old = item;
				if (next.Exists((GpuRuntime x) => !x.IsPnpOnly && x.Info.VendorId == old.Info.VendorId && x.Info.DeviceId == old.Info.DeviceId))
				{
					removed.Add(old.Info);
				}
				else
				{
					next.Add(old);
				}
			}
			return;
		}
		_lastPnpScanTick = tickCount;
		_lastPnpSignature = text;
		List<(uint, uint)> list2 = new List<(uint, uint)>();
		foreach (GpuRuntime item2 in next)
		{
			if (!item2.IsPnpOnly)
			{
				list2.Add((item2.Info.VendorId, item2.Info.DeviceId));
			}
		}
		List<PnpDisplayDevice> scannedPnpDevices = SafeScanPnp();
		GpuPnpDiffResult<GpuRuntime, PnpDisplayDevice> gpuPnpDiffResult = GpuHotPlugLogic.DiffPnpOnly(list, list2, scannedPnpDevices, (GpuRuntime rt) => rt.PnpInstanceId, (PnpDisplayDevice dev) => dev.InstanceId, (PnpDisplayDevice dev) => (VendorId: dev.VendorId, DeviceId: dev.DeviceId));
		List<GpuRuntime> list3 = new List<GpuRuntime>(gpuPnpDiffResult.Kept);
		foreach (PnpDisplayDevice addedDevice in gpuPnpDiffResult.AddedDevices)
		{
			try
			{
				GpuRuntime gpuRuntime = CreatePnpRuntime(addedDevice);
				list3.Add(gpuRuntime);
				added.Add(gpuRuntime.Info);
			}
			catch (Exception ex)
			{
				Diag.Log("GPU", "Warn", "Dựng GPU chưa có driver lỗi: " + addedDevice.ResolvedName, ex);
			}
		}
		foreach (GpuRuntime item3 in gpuPnpDiffResult.Removed)
		{
			removed.Add(item3.Info);
		}
		next.AddRange(list3);
	}

	private static GpuRuntime CreatePnpRuntime(PnpDisplayDevice d)
	{
		GpuSpecRecord gpuSpecRecord = LookupSpecsForPnp(d.VendorId, d.DeviceId, d.ResolvedName, d.NameFromPnp);
		bool flag = ClassifyPnpDedicated(d, gpuSpecRecord);
		GpuInfo info = BuildPnpInfo(d, gpuSpecRecord, flag);
		return new GpuRuntime
		{
			Info = info,
			Spec = gpuSpecRecord,
			IsIntegrated = !flag,
			IsNvmlCandidate = false,
			PciBusId = null,
			Gate = new GpuTelemetryGate(5000, 3000),
			IsPnpOnly = true,
			PnpInstanceId = d.InstanceId,
			NameFromDb = !d.NameFromPnp
		};
	}

	private static GpuSpecRecord LookupSpecsForPnp(uint vendorId, uint deviceId, string name, bool nameFromPnp)
	{
		try
		{
			return GpuSpecsDb.FindSpecs(vendorId, deviceId, nameFromPnp ? name : string.Empty);
		}
		catch (Exception ex)
		{
			Diag.Log("GPU", "Warn", "Tra GpuSpecsDb cho GPU chưa có driver lỗi: " + name, ex);
			return null;
		}
	}

	private static bool ClassifyPnpDedicated(PnpDisplayDevice d, GpuSpecRecord rec)
	{
		if (d.VendorId == 4318)
		{
			return true;
		}
		if (d.VendorId == 20803)
		{
			return false;
		}
		string input = d.ResolvedName ?? string.Empty;
		if (d.VendorId == 32902)
		{
			if (!IntelArcDiscreteRegex.IsMatch(input))
			{
				return rec?.BusWidthBits.HasValue ?? false;
			}
			return true;
		}
		if (d.VendorId == 4098)
		{
			if (AmdIntegratedRegex.IsMatch(input))
			{
				return false;
			}
			return rec?.BusWidthBits.HasValue ?? false;
		}
		return false;
	}

	private static GpuInfo BuildPnpInfo(PnpDisplayDevice d, GpuSpecRecord rec, bool dedicated)
	{
		RawAdapter raw = new RawAdapter();
		raw.Description = d.ResolvedName;
		raw.VendorId = d.VendorId;
		raw.DeviceId = d.DeviceId;
		raw.SubSysId = d.SubSysId;
		raw.Revision = d.Revision;
		raw.Luid = SyntheticLuid(d.InstanceId);
		GpuInfo g = new GpuInfo();
		g.AdapterLuid = raw.Luid;
		g.VendorId = d.VendorId;
		g.VendorIdSource = DataSource.DriverReport;
		g.DeviceId = d.DeviceId;
		g.DeviceIdSource = DataSource.DriverReport;
		g.SubSysId = d.SubSysId;
		g.SubSysIdSource = DataSource.DriverReport;
		GpuInfo gpuInfo = g;
		CultureInfo invariantCulture = CultureInfo.InvariantCulture;
		InlineArray4<object> buffer = default;
		buffer[0] = d.VendorId;
		buffer[1] = d.DeviceId;
		buffer[2] = d.SubSysId;
		buffer[3] = d.Revision;
		gpuInfo.PciIdString = string.Format((IFormatProvider?)invariantCulture, "PCI\\VEN_{0:X4}&DEV_{1:X4}&SUBSYS_{2:X8}&REV_{3:X2}", (ReadOnlySpan<object?>)buffer);
		g.PciIdStringSource = DataSource.DriverReport;
		g.Name = d.ResolvedName;
		g.NameSource = (d.NameFromPnp ? DataSource.DriverReport : DataSource.DatabaseRef);
		g.PnpCaption = d.Caption;
		g.PnpInstanceId = d.InstanceId;
		g.VendorName = VendorNameOf(d.VendorId);
		g.VendorNameSource = DataSource.DatabaseRef;
		g.IsDedicatedGpu = dedicated;
		g.IsDedicatedGpuSource = DataSource.DriverReport;
		Guard("MemoryLayout", () =>
		{
			ApplyMemoryLayout(g, raw, rec, dedicated);
		});
		Guard("Probe", () =>
		{
			ApplyProbe(g, null);
		});
		Guard("Specs", () =>
		{
			ApplySpecs(g, rec);
		});
		if (d.IsDriverMissing)
		{
			g.IsDriverMissing = true;
			g.DriverMissingLabel = "⚠\ufe0f Chưa cài Driver (Chạy driver cơ bản Windows)";
			g.DriverVersion = "⚠\ufe0f Chưa cài Driver (Chạy driver cơ bản Windows)";
			g.DriverVersionSource = DataSource.DriverReport;
			g.DriverProvider = "Microsoft (Basic Display)";
			g.DriverProviderSource = DataSource.DriverReport;
			g.StatusText = "⚠\ufe0f Chưa cài Driver (Chạy driver cơ bản Windows)";
		}
		else
		{
			g.IsDriverMissing = false;
			g.DriverMissingLabel = string.Empty;
			g.DriverProvider = VendorNameOf(d.VendorId);
			g.DriverProviderSource = DataSource.DriverReport;
			if (d.ErrorCode == 22)
			{
				g.StatusText = "⛔ Đã bị tắt trong Device Manager";
			}
			else if (d.ErrorCode != 0)
			{
				g.StatusText = DeviceErrorStatusText(d.ErrorCode);
			}
			else
			{
				g.StatusText = "\ud83d\udca4 Đang ngủ (D3 Cold • Tiết kiệm pin)";
				if (dedicated)
				{
					g.IsPowerSaving = true;
					g.PowerSavingLabel = "\ud83d\udca4 Đang ngủ (Tiết kiệm pin)";
				}
			}
		}
		Guard("AiFallback", () =>
		{
			ApplyAiFallback(g, rec);
		});
		Guard("Derived", () =>
		{
			ApplyDerived(g);
		});
		Guard("Pillars", () =>
		{
			ApplyPillars(g, rec);
		});
		GpuInfo gpuInfo2 = g;
		string powerStateDescription;
		if (d.IsDriverMissing)
		{
			powerStateDescription = "Driver Missing / No Telemetry";
		}
		else
		{
			powerStateDescription = (g.IsPowerSaving ? "Idle / Telemetry Suspended" : "Idle");
		}
		gpuInfo2.PowerStateDescription = powerStateDescription;
		g.PowerStateDescriptionSource = DataSource.DriverReport;
		return g;
	}

	private static long SyntheticLuid(string key)
	{
		ulong num = 14695981039346656037uL;
		string text = (key ?? string.Empty).ToUpperInvariant();
		for (int i = 0; i < text.Length; i++)
		{
			num ^= text[i];
			num *= 1099511628211L;
		}
		return (long)(num | 0x4000000000000000L);
	}

	private static void ApplyAiFallback(GpuInfo g, GpuSpecRecord rec)
	{
		string pciId = (g.AiPciId = GpuSpecsDb.BuildPciToken(g.VendorId, g.DeviceId, g.SubSysId));
		g.GoogleSearchUrl = GpuSpecsDb.BuildGoogleSearchUrl(g.Name, pciId);
		g.GeminiPrompt = GpuSpecsDb.BuildGeminiPrompt(g.Name, pciId);
		g.NeedsAiLookup = GpuSpecsDb.NeedsAiLookup(rec);
	}

	public bool RefreshAdapters()
	{
		List<GpuInfo> list = new List<GpuInfo>();
		List<GpuInfo> list2 = new List<GpuInfo>();
		IReadOnlyList<GpuInfo> gpus;
		try
		{
			lock (_enumLock)
			{
				if (_disposed || !_enumerated)
				{
					return false;
				}
				HashSet<long> hashSet = new HashSet<long>();
				foreach (GpuRuntime runtime in _runtimes)
				{
					hashSet.Add(runtime.Info.AdapterLuid);
				}
				List<RawAdapter> list3 = GpuNative.EnumerateAdapters(hashSet);
				Dictionary<long, RawAdapter> dictionary = new Dictionary<long, RawAdapter>();
				List<RawAdapterCandidate> list4 = new List<RawAdapterCandidate>(list3.Count);
				foreach (RawAdapter item in list3)
				{
					dictionary[item.Luid] = item;
					bool dx12Ready = item.Probe == null || item.Probe.DeviceCreated;
					list4.Add(new RawAdapterCandidate(item.Luid, item.VendorId, item.DeviceId, dx12Ready));
				}
				GpuDxgiDiffResult<GpuRuntime> gpuDxgiDiffResult = GpuHotPlugLogic.DiffDxgiAdapters(_runtimes, list4, (GpuRuntime r) => r.Info.AdapterLuid, (GpuRuntime r) => r.IsPnpOnly, _refreshRetryCount);
				if (gpuDxgiDiffResult.IsTransientEmpty)
				{
					_refreshRetryCount = gpuDxgiDiffResult.NextRetryCount;
					if (gpuDxgiDiffResult.ShouldScheduleRetry)
					{
						Interlocked.Exchange(ref _refreshRetryAtTick, Environment.TickCount64 + 3000);
					}
					return false;
				}
				List<GpuRuntime> list5 = new List<GpuRuntime>(gpuDxgiDiffResult.Kept);
				foreach (RawAdapterCandidate addedCandidate in gpuDxgiDiffResult.AddedCandidates)
				{
					if (dictionary.TryGetValue(addedCandidate.Luid, out var value))
					{
						GpuRuntime gpuRuntime;
						try
						{
							gpuRuntime = CreateRuntime(value);
						}
						catch (Exception ex)
						{
							Diag.Log("GPU", "Warn", "Dựng GPU mới từ DXGI lỗi: " + value.Description, ex);
							continue;
						}
						SafeEnrichNvidiaStatic(gpuRuntime);
						list5.Add(gpuRuntime);
						list.Add(gpuRuntime.Info);
					}
				}
				foreach (GpuRuntime item2 in gpuDxgiDiffResult.Removed)
				{
					list2.Add(item2.Info);
				}
				bool force = list.Count > 0 || list2.Count > 0;
				SyncPnpOnly(list5, list, list2, force);
				_refreshRetryCount = gpuDxgiDiffResult.NextRetryCount;
				Interlocked.Exchange(ref _refreshRetryAtTick, gpuDxgiDiffResult.ShouldScheduleRetry ? (Environment.TickCount64 + 3000) : 0);
				if (list.Count == 0 && list2.Count == 0)
				{
					return false;
				}
				List<GpuInfo> list6 = new List<GpuInfo>(list5.Count);
				foreach (GpuRuntime item3 in list5)
				{
					list6.Add(item3.Info);
				}
				_runtimes = list5;
				_gpus = list6.AsReadOnly();
				gpus = _gpus;
			}
		}
		catch (Exception ex2)
		{
			Diag.Log("GPU", "Warn", "Quét lại danh sách GPU (hot-plug) lỗi", ex2);
			return false;
		}
		foreach (GpuInfo item4 in list)
		{
			Diag.Log("GPU", "Info", "Phát hiện GPU mới: " + item4.Name);
		}
		foreach (GpuInfo item5 in list2)
		{
			Diag.Log("GPU", "Info", "GPU đã bị ngắt: " + item5.Name);
		}
		EventHandler<GpuAdaptersChangedEventArgs> eventHandler = AdaptersChanged;
		if (eventHandler != null)
		{
			try
			{
				eventHandler(this, new GpuAdaptersChangedEventArgs(list, list2, gpus));
			}
			catch (Exception ex3)
			{
				Diag.Silent("GpuCollector.AdaptersChanged", ex3);
			}
		}
		return true;
	}

	private void OnSpecsReloaded()
	{
		List<GpuRuntime> list;
		lock (_enumLock)
		{
			if (_disposed || !_enumerated)
			{
				return;
			}
			list = new List<GpuRuntime>(_runtimes);
		}
		foreach (GpuRuntime item in list)
		{
			try
			{
				GpuInfo info = item.Info;
				GpuSpecRecord gpuSpecRecord = (item.IsPnpOnly ? LookupSpecsForPnp(info.VendorId, info.DeviceId, info.Name, !item.NameFromDb) : GpuSpecsDb.FindSpecs(info.VendorId, info.DeviceId, info.Name));
				if (item.IsPnpOnly && item.NameFromDb && gpuSpecRecord != null && !gpuSpecRecord.IsApproximate && !string.IsNullOrWhiteSpace(gpuSpecRecord.CommercialName))
				{
					info.Name = gpuSpecRecord.CommercialName;
				}
				ApplySpecs(info, gpuSpecRecord);
				ApplyAiFallback(info, gpuSpecRecord);
				ApplyDerived(info);
				item.Spec = gpuSpecRecord;
				ApplyPillars(info, gpuSpecRecord);
			}
			catch (Exception ex)
			{
				Diag.Log("GPU", "Warn", "Áp lại thông số GPU sau khi nạp gpu_specs.json lỗi", ex);
			}
		}
	}
}
