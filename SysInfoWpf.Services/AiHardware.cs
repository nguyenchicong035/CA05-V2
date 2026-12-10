using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SysInfoWpf.Services;

public static class AiHardware
{
	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate uint ReleaseFn(nint self);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int CreateListFn(nint self, uint count, [In] Guid[] attrs, ref Guid riid, out nint list);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int GetAdapterFn(nint self, uint index, ref Guid riid, out nint adapter);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate uint GetCountFn(nint self);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	[return: MarshalAs(UnmanagedType.U1)]
	private delegate bool IsAttrFn(nint self, ref Guid attr);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int GetPropFn(nint self, uint prop, nuint size, nint buf);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int GetPropSizeFn(nint self, uint prop, out nuint size);

	public sealed class AiBenchResult
	{
		public double Int8Multi;

		public double Int8Single;

		public double Fp32Multi;

		public double Fp32Single;

		public int Threads;

		public string Path = "";

		public double Seconds;

		public string Summary => string.Format(CultureInfo.InvariantCulture, "INT8: {0:N0} GOPS (đa luồng) · {1:N0} GOPS (1 luồng)   ·   FP32: {2:N0} GFLOPS", Int8Multi, Int8Single, Fp32Multi);
	}

	private struct D3D11BufferDesc
	{
		public uint ByteWidth;

		public uint Usage;

		public uint BindFlags;

		public uint CPUAccessFlags;

		public uint MiscFlags;

		public uint StructureByteStride;
	}

	private struct D3D11UavDesc
	{
		public uint Format;

		public uint ViewDimension;

		public uint FirstElement;

		public uint NumElements;

		public uint Flags;
	}

	private struct D3D11QueryDesc
	{
		public uint Query;

		public uint MiscFlags;
	}

	private struct D3D11Box
	{
		public uint Left;

		public uint Top;

		public uint Front;

		public uint Right;

		public uint Bottom;

		public uint Back;
	}

	private struct D3D11MappedSubresource
	{
		public nint pData;

		public uint RowPitch;

		public uint DepthPitch;
	}

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private unsafe delegate int D3D12CheckFeatureFn(nint self, int feature, void* data, uint size);

	private struct QueueDesc
	{
		public int Type;

		public int Priority;

		public int Flags;

		public uint NodeMask;
	}

	private struct D3D12HeapProperties
	{
		public int Type;

		public int CPUPageProperty;

		public int MemoryPoolPreference;

		public uint CreationNodeMask;

		public uint VisibleNodeMask;
	}

	private struct D3D12ResourceDesc
	{
		public int Dimension;

		public ulong Alignment;

		public ulong Width;

		public uint Height;

		public ushort DepthOrArraySize;

		public ushort MipLevels;

		public uint Format;

		public uint SampleCount;

		public uint SampleQuality;

		public int Layout;

		public int Flags;
	}

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int CreateQueueFn(nint self, ref QueueDesc desc, ref Guid riid, out nint queue);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int CreateAllocFn(nint self, int type, ref Guid riid, out nint alloc);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int CreateCmdListFn(nint self, uint nodeMask, int type, nint alloc, nint initState, ref Guid riid, out nint list);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int CreateCommittedResFn(nint self, ref D3D12HeapProperties heapProps, int heapFlags, ref D3D12ResourceDesc desc, int initialState, nint clearVal, ref Guid riid, out nint resource);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int CreateFenceFn(nint self, ulong initialValue, int flags, ref Guid riid, out nint fence);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int QueueSignalFn(nint self, nint fence, ulong value);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate void QueueExecFn(nint self, uint count, ref nint cmdList);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int QueueGetFreqFn(nint self, out ulong freq);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate ulong FenceGetCompletedFn(nint self);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int FenceSetEventFn(nint self, ulong value, nint hEvent);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int CmdAllocResetFn(nint self);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int CmdListCloseFn(nint self);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int CmdListResetFn(nint self, nint alloc, nint pso);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate void CmdListCopyBufferFn(nint self, nint dst, ulong dstOff, nint src, ulong srcOff, ulong numBytes);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int DmlCreateFn(nint d3d12, int flags, ref Guid riid, out nint dml);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int DmlCheckFn(nint self, int feature, uint qSize, nint q, uint sSize, nint s);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int DmlCreateOperatorFn(nint self, ref DmlMatMulCore.DmlOperatorDesc desc, ref Guid riid, out nint op);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int DmlCompileOperatorFn(nint self, nint op, int flags, ref Guid riid, out nint compiled);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int DmlCreateOperatorInitializerFn(nint self, uint count, ref nint ops, ref Guid riid, out nint init);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int DmlCreateCommandRecorderFn(nint self, ref Guid riid, out nint recorder);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int DmlCreateBindingTableFn(nint self, ref DmlMatMulCore.DmlBindingTableDesc desc, ref Guid riid, out nint table);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate DmlMatMulCore.DmlBindingProperties DmlGetBindingPropertiesFn(nint self);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate void DmlBindInputsFn(nint self, uint count, ref DmlMatMulCore.DmlBindingDesc bindings);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate void DmlBindOutputsFn(nint self, uint count, ref DmlMatMulCore.DmlBindingDesc bindings);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate void DmlBindTempFn(nint self, ref DmlMatMulCore.DmlBindingDesc binding);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate void DmlBindPersistFn(nint self, ref DmlMatMulCore.DmlBindingDesc binding);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate void DmlRecordDispatchFn(nint self, nint cmdList, nint dispatchable, nint bindings);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int D3D12CreateDescriptorHeapFn(nint self, ref DmlMatMulCore.D3D12DescriptorHeapDesc desc, ref Guid riid, out nint heap);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate ulong D3D12HeapGetCpuHandleFn(nint self);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate ulong D3D12HeapGetGpuHandleFn(nint self);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate void CmdListSetDescriptorHeapsFn(nint self, uint count, ref nint heaps);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate void CmdListResourceBarrierFn(nint self, uint count, ref DmlMatMulCore.D3D12ResourceBarrier barriers);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int ResourceMapFn(nint self, uint subresource, nint readRange, out nint data);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate void ResourceUnmapFn(nint self, uint subresource, nint writtenRange);

	private static List<NpuDevice> _npuCache;

	private static DateTime _npuCacheAt;

	private static readonly object _npuCacheLock = new object();

	private const int NpuCacheTtlSeconds = 10;

	private static readonly Guid IID_IDXCoreAdapterFactory = new Guid("78ee5945-c36e-4b13-a669-005dd11c0f06");

	private static readonly Guid IID_IDXCoreAdapterList = new Guid("526c7776-40e9-459b-b711-f32ad76dfc28");

	private static readonly Guid IID_IDXCoreAdapter = new Guid("f0db4c7f-fe5a-42a2-bd62-f2a6cf6fc83e");

	private static readonly Guid ATTR_GRAPHICS = new Guid("0c9ece4d-2f6e-4f01-8c96-e89e331b47b1");

	private static readonly Guid ATTR_COMPUTE = new Guid("248e2800-a793-4724-abaa-23a6de1be090");

	private static readonly Guid ATTR_ML = new Guid("b71b0d41-1088-422f-a27c-0250b7d3a988");

	private static readonly Guid ATTR_HW_NPU = new Guid("d46140c4-add7-451b-9e56-06fe8c3b58ed");

	private static List<DxAdapter> _dxCache;

	private static DateTime _dxAt;

	private static long _primaryLuid = -1L;

	private static PdhGpuEngineCounter _engine;

	private static readonly object _engineLock = new object();

	private static readonly object _npuLoadLock = new object();

	private static double? _npuCached;

	private static long _npuCachedLuid;

	private static long _npuCachedAt = -4611686018427387904L;

	private static int _npuSampling;

	private const int NpuCacheMs = 900;

	private const uint D3D11_SDK_VERSION = 7u;

	private const uint D3D11_USAGE_DEFAULT = 0u;

	private const uint D3D11_USAGE_STAGING = 3u;

	private const uint D3D11_BIND_UNORDERED_ACCESS = 128u;

	private const uint D3D11_CPU_ACCESS_READ = 131072u;

	private const uint D3D11_RESOURCE_MISC_BUFFER_STRUCTURED = 64u;

	private const uint D3D11_UAV_DIMENSION_BUFFER = 1u;

	private const uint D3D11_QUERY_EVENT = 0u;

	private const uint D3DCOMPILE_OPTIMIZATION_LEVEL3 = 32768u;

	private const int DXGI_ERROR_NOT_FOUND = -2005270526;

	private const uint DXGI_ADAPTER_FLAG_SOFTWARE = 2u;

	private const uint VendorMicrosoft = 5140u;

	private const int GpuGroups = 256;

	private const int GpuThreadsPerGroup = 256;

	private const int GpuAluLoops = 128;

	private const string HlslFp32 = "\r\nRWStructuredBuffer<uint> g_out : register(u0);\r\n[numthreads(256, 1, 1)]\r\nvoid main(uint3 id : SV_DispatchThreadID)\r\n{\r\n    float x = (float)(id.x & 255u) * 0.0009765625f + 1.0001f;\r\n    float y = 0.9999f;\r\n    float c0 = 1.0f, c1 = 1.1f, c2 = 1.2f, c3 = 1.3f, c4 = 1.4f, c5 = 1.5f, c6 = 1.6f, c7 = 1.7f;\r\n    float c8 = 0.2f, c9 = 0.3f, c10 = 0.4f, c11 = 0.5f, c12 = 0.6f, c13 = 0.7f, c14 = 0.8f, c15 = 0.9f;\r\n    [loop] for (uint i = 0; i < 128u; i++)\r\n    {\r\n        c0 = mad(c0, x, y); c1 = mad(c1, x, c0); c2 = mad(c2, x, c1); c3 = mad(c3, x, c2);\r\n        c4 = mad(c4, x, c3); c5 = mad(c5, x, c4); c6 = mad(c6, x, c5); c7 = mad(c7, x, c6);\r\n        c8 = mad(c8, x, c7); c9 = mad(c9, x, c8); c10 = mad(c10, x, c9); c11 = mad(c11, x, c10);\r\n        c12 = mad(c12, x, c11); c13 = mad(c13, x, c12); c14 = mad(c14, x, c13); c15 = mad(c15, x, c14);\r\n    }\r\n    float s = (c0 + c1 + c2 + c3) + (c4 + c5 + c6 + c7) + (c8 + c9 + c10 + c11) + (c12 + c13 + c14 + c15);\r\n    g_out[id.x & 1023u] = asuint(s);\r\n}";

	private const string HlslFp16 = "\r\nRWStructuredBuffer<uint> g_out : register(u0);\r\n[numthreads(256, 1, 1)]\r\nvoid main(uint3 id : SV_DispatchThreadID)\r\n{\r\n    min16float x = (min16float)((float)(id.x & 255u) * 0.0009765625f + 0.5001f);\r\n    min16float y = (min16float)0.4999f;\r\n    min16float c0 = 1.0, c1 = 1.1, c2 = 1.2, c3 = 1.3, c4 = 1.4, c5 = 1.5, c6 = 1.6, c7 = 1.7;\r\n    min16float c8 = 0.2, c9 = 0.3, c10 = 0.4, c11 = 0.5, c12 = 0.6, c13 = 0.7, c14 = 0.8, c15 = 0.9;\r\n    [loop] for (uint i = 0; i < 128u; i++)\r\n    {\r\n        c0 = mad(c0, x, y); c1 = mad(c1, x, c0); c2 = mad(c2, x, c1); c3 = mad(c3, x, c2);\r\n        c4 = mad(c4, x, c3); c5 = mad(c5, x, c4); c6 = mad(c6, x, c5); c7 = mad(c7, x, c6);\r\n        c8 = mad(c8, x, c7); c9 = mad(c9, x, c8); c10 = mad(c10, x, c9); c11 = mad(c11, x, c10);\r\n        c12 = mad(c12, x, c11); c13 = mad(c13, x, c12); c14 = mad(c14, x, c13); c15 = mad(c15, x, c14);\r\n    }\r\n    float s = (float)((c0 + c1 + c2 + c3) + (c4 + c5 + c6 + c7)) + (float)((c8 + c9 + c10 + c11) + (c12 + c13 + c14 + c15));\r\n    g_out[id.x & 1023u] = f32tof16(s);\r\n}";

	private const string HlslFp16Fallback = "\r\nRWStructuredBuffer<uint> g_out : register(u0);\r\n[numthreads(256, 1, 1)]\r\nvoid main(uint3 id : SV_DispatchThreadID)\r\n{\r\n    float x = 1.0005f + (float)(id.x & 7u) * 0.000001f, y = 0.9995f - (float)(id.x & 3u) * 0.000001f;\r\n    float4 a0 = (float)(id.x & 63u) * 0.01f + float4(1.0f, 1.1f, 1.2f, 1.3f);\r\n    float4 a1 = a0 + 0.2f, a2 = a0 + 0.4f, a3 = a0 + 0.6f;\r\n    float4 a4 = a0 + 0.8f, a5 = a0 + 1.0f, a6 = a0 + 1.2f, a7 = a0 + 1.4f;\r\n    [loop] for (uint i = 0; i < 128u; i++)\r\n    {\r\n        a0 = mad(a0, x, y); a1 = mad(a1, x, a0); a2 = mad(a2, x, a1); a3 = mad(a3, x, a2);\r\n        a4 = mad(a4, x, a3); a5 = mad(a5, x, a4); a6 = mad(a6, x, a5); a7 = mad(a7, x, a6);\r\n    }\r\n    float4 s = a0 + a1 + a2 + a3 + a4 + a5 + a6 + a7;\r\n    g_out[id.x & 1023u] = f32tof16((s.x + s.y) + (s.z + s.w)) | (f32tof16(s.w) << 16);\r\n}";

	private const string HlslInt8 = "\r\nRWStructuredBuffer<uint> g_out : register(u0);\r\n[numthreads(256, 1, 1)]\r\nvoid main(uint3 id : SV_DispatchThreadID)\r\n{\r\n    uint w = (id.x * 1664525u + 1013904223u);\r\n    uint a0 = 0x03020104u, a1 = 0x05030201u;\r\n    uint acc0 = id.x + 1u, acc1 = id.x + 2u, acc2 = id.x + 3u, acc3 = id.x + 4u;\r\n    uint acc4 = id.x + 5u, acc5 = id.x + 6u, acc6 = id.x + 7u, acc7 = id.x + 8u;\r\n    [loop] for (uint i = 0; i < 128u; i++)\r\n    {\r\n        uint x = w + i;\r\n        acc0 += ((x & 0xFFu) * (a0 & 0xFFu)) + (((x >> 8) & 0xFFu) * ((a0 >> 8) & 0xFFu)) + (((x >> 16) & 0xFFu) * ((a0 >> 16) & 0xFFu)) + ((x >> 24) * (a0 >> 24));\r\n        acc1 += ((acc0 & 0xFFu) * (a1 & 0xFFu)) + (((acc0 >> 8) & 0xFFu) * ((a1 >> 8) & 0xFFu)) + (((acc0 >> 16) & 0xFFu) * ((a1 >> 16) & 0xFFu)) + ((acc0 >> 24) * (a1 >> 24));\r\n        acc2 += ((acc1 & 0xFFu) * 3u) + (((acc1 >> 8) & 0xFFu) * 5u) + (((acc1 >> 16) & 0xFFu) * 7u) + ((acc1 >> 24) * 11u);\r\n        acc3 += ((acc2 & 0xFFu) * 2u) + (((acc2 >> 8) & 0xFFu) * 9u) + (((acc2 >> 16) & 0xFFu) * 4u) + ((acc2 >> 24) * 6u);\r\n        acc4 += ((acc3 & 0xFFu) * 7u) + (((acc3 >> 8) & 0xFFu) * 3u) + (((acc3 >> 16) & 0xFFu) * 5u) + ((acc3 >> 24) * 2u);\r\n        acc5 += ((acc4 & 0xFFu) * 11u) + (((acc4 >> 8) & 0xFFu) * 2u) + (((acc4 >> 16) & 0xFFu) * 3u) + ((acc4 >> 24) * 5u);\r\n        acc6 += ((acc5 & 0xFFu) * 5u) + (((acc5 >> 8) & 0xFFu) * 7u) + (((acc5 >> 16) & 0xFFu) * 2u) + ((acc5 >> 24) * 3u);\r\n        acc7 += ((acc6 & 0xFFu) * 3u) + (((acc6 >> 8) & 0xFFu) * 4u) + (((acc6 >> 16) & 0xFFu) * 9u) + ((acc6 >> 24) * 7u);\r\n    }\r\n    uint s = acc0 ^ acc1 ^ acc2 ^ acc3 ^ acc4 ^ acc5 ^ acc6 ^ acc7;\r\n    g_out[id.x & 1023u] = s;\r\n}";

	private const uint BwReadsPerThread = 128u;

	private const string HlslMemBw = "\r\nRWStructuredBuffer<uint4> g_buf : register(u0);\r\n[numthreads(256, 1, 1)]\r\nvoid main(uint3 id : SV_DispatchThreadID)\r\n{\r\n    uint idx = id.x & 65535u;\r\n    uint4 acc = uint4(0u, 0u, 0u, 0u);\r\n    [loop] for (uint k = 0u; k < 128u; k++) acc ^= g_buf[idx + k * 65536u];\r\n    g_buf[idx] = acc + uint4(1u, 2u, 3u, 4u);\r\n}";

	private static readonly Guid IID_ID3D12Device = new Guid("189819f1-1db6-4b57-be54-1821339b85f7");

	private static readonly Guid IID_ID3D12CommandQueue = new Guid("0ec870a6-5d7e-4c22-8cfc-5baae07616ed");

	private static readonly Guid IID_ID3D12CommandAllocator = new Guid("6102dee4-af59-4b09-b999-b44d73f09b24");

	private static readonly Guid IID_ID3D12GraphicsCommandList = new Guid("5b160d0f-ac1b-4185-8ba8-b3ae42a5a455");

	private static readonly Guid IID_ID3D12Fence = new Guid("0a753dcf-c4d8-4b91-adf6-be5a60d95a76");

	private static readonly Guid IID_ID3D12Resource = new Guid("696442be-a72e-4059-bc79-5b5c98040fad");

	private static readonly Guid IID_IDMLDevice = new Guid("6dbd6437-96fd-423f-a98c-ae5e7c2a573f");

	private const int FL_1_0_GENERIC = 256;

	private const int FL_1_0_CORE = 4096;

	private const int FL_11_0 = 45056;

	public static AiBenchResult LastBench { get; private set; }

	public static GpuAiBenchResult LastGpuAiBench { get; private set; }

	public static NpuTestResult LastNpuTest { get; private set; }

	public static void InvalidateNpuCache()
	{
		lock (_npuCacheLock)
		{
			_npuCache = null;
		}
	}

	public static List<NpuDevice> FindNpus(bool forceRefresh = false)
	{
		lock (_npuCacheLock)
		{
			if (!forceRefresh && _npuCache != null && (DateTime.UtcNow - _npuCacheAt).TotalSeconds < 10.0)
			{
				return new List<NpuDevice>(_npuCache);
			}
		}
		List<NpuDevice> list = FindNpusUncached();
		lock (_npuCacheLock)
		{
			_npuCache = list;
			_npuCacheAt = DateTime.UtcNow;
		}
		return new List<NpuDevice>(list);
	}

	private static List<NpuDevice> FindNpusUncached()
	{
		List<NpuDevice> list = new List<NpuDevice>();
		try
		{
			foreach (WmiObj item in Wmi.Query("Win32_PnPEntity", "root\\cimv2", "PNPClass = 'ComputeAccelerator' OR Name LIKE '%AI Boost%' OR Name LIKE '%NPU%' OR Name LIKE 'AMD IPU%' OR Name LIKE '%Hexagon%' OR Name LIKE '%Neural Processing%' OR Name LIKE '%XDNA%'", "AI", "Name,Manufacturer,PNPClass,DeviceID,Status,ConfigManagerErrorCode", quiet: true))
			{
				string text = item.S("Name");
				if (text.Length != 0 && text.IndexOf("Input", StringComparison.OrdinalIgnoreCase) < 0)
				{
					NpuDevice npuDevice = new NpuDevice
					{
						Name = text,
						Manufacturer = item.S("Manufacturer"),
						PnpClass = item.S("PNPClass"),
						DeviceId = item.S("DeviceID"),
						Status = item.S("Status"),
						ErrorCode = (int)item.L("ConfigManagerErrorCode")
					};
					ReadDriver(npuDevice);
					list.Add(npuDevice);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AI.FindNpus", ex);
		}
		try
		{
			List<NpuCatalog.NpuAdapterInfo> list2 = new List<NpuCatalog.NpuAdapterInfo>();
			foreach (DxAdapter item2 in DxCoreAdapters())
			{
				list2.Add(new NpuCatalog.NpuAdapterInfo
				{
					Luid = item2.Luid,
					VendorId = item2.VendorId,
					DeviceId = item2.DeviceId,
					Description = item2.Description,
					Graphics = item2.Graphics,
					Compute = item2.Compute,
					Ml = item2.Ml
				});
			}
			foreach (NpuDevice item3 in list)
			{
				(int, int, int) tuple = NpuCatalog.ParsePci(item3.DeviceId);
				NpuCatalog.NpuAdapterInfo npuAdapterInfo = NpuCatalog.MatchNpuAdapter(list2, 0L, tuple.Item1, tuple.Item2, item3.Name, list.Count == 1);
				if (npuAdapterInfo != null)
				{
					item3.Luid = npuAdapterInfo.Luid;
				}
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("AI.MatchLuid", ex2);
		}
		return list;
	}

	private static void ReadDriver(NpuDevice d)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(d.DeviceId))
			{
				return;
			}
			using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Enum\\" + d.DeviceId))
			{
				string text = ((registryKey?.GetValue("Driver") as string) ?? "").Trim();
				if (text.Length > 0)
				{
					using RegistryKey registryKey2 = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Class\\" + text);
					if (registryKey2 != null)
					{
						d.DriverVersion = ((registryKey2.GetValue("DriverVersion") as string) ?? "").Trim();
						string text2 = ((registryKey2.GetValue("DriverDate") as string) ?? "").Trim();
						if (text2.Length > 0)
						{
							if (DateTime.TryParseExact(text2, new string[3] { "M-d-yyyy", "MM-dd-yyyy", "yyyy-MM-dd" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var result))
							{
								d.DriverDate = result.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
							}
							else
							{
								d.DriverDate = text2;
							}
						}
						ReadDriverRegistration(d, registryKey2);
						if (d.DriverVersion.Length > 0)
						{
							return;
						}
					}
				}
			}
			string text3 = d.DeviceId.Replace("\\", "\\\\").Replace("'", "\\'");
			WmiObj wmiObj = Wmi.First("Win32_PnPSignedDriver", "root\\cimv2", "DeviceID = '" + text3 + "'", "AI", "DriverVersion,DriverDate");
			if (wmiObj != null)
			{
				d.DriverVersion = wmiObj.S("DriverVersion");
				string text4 = wmiObj.S("DriverDate");
				if (text4.Length >= 8 && DateTime.TryParseExact(text4.Substring(0, 8), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var result2))
				{
					d.DriverDate = result2.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AI.ReadDriver", ex);
		}
	}

	internal static void ReadDriverRegistration(NpuDevice d, RegistryKey clsKey)
	{
		try
		{
			d.InfSection = ((clsKey.GetValue("InfSection") as string) ?? "").Trim();
			d.InfPath = ((clsKey.GetValue("InfPath") as string) ?? "").Trim();
			object value = clsKey.GetValue("UserModeDriverName");
			d.D3D12UmdRegistered = ((value is string[] source) ? source.Any((string s) => !string.IsNullOrWhiteSpace(s) && s.Trim() != "<>") : (value is string text && text.Trim().Length > 0));
			object value2 = clsKey.GetValue("LevelZeroDriverPath");
			d.LevelZeroDriverPath = ((value2 is string[] source2) ? (source2.FirstOrDefault((string s) => !string.IsNullOrWhiteSpace(s)) ?? "") : ((value2 as string) ?? "")).Trim();
			d.LevelZeroRegistered = d.LevelZeroDriverPath.Length > 0;
		}
		catch (Exception ex)
		{
			Diag.Silent("AI.ReadDriverReg", ex);
			d.D3D12UmdRegistered = null;
		}
	}

	public static string ErrorText(int code)
	{
		return code switch
		{
			0 => "", 
			10 => "Mã 10 - thiết bị không khởi động được (driver lỗi / không hợp phiên bản)", 
			22 => "Mã 22 - thiết bị đang bị TẮT trong Device Manager", 
			28 => "Mã 28 - CHƯA CÀI DRIVER", 
			31 => "Mã 31 - driver không nạp được", 
			43 => "Mã 43 - Windows dừng thiết bị do báo lỗi", 
			45 => "Mã 45 - thiết bị hiện không kết nối (tắt trong BIOS / tiết kiệm điện)", 
			_ => "Mã lỗi Device Manager " + code, 
		};
	}

	[DllImport("dxcore.dll", ExactSpelling = true)]
	private static extern int DXCoreCreateAdapterFactory(ref Guid riid, out nint ppv);

	private static T Slot<T>(nint com, int index) where T : Delegate
	{
		return Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(com), index * IntPtr.Size));
	}

	private static void Release(nint com)
	{
		if (com != IntPtr.Zero)
		{
			Slot<ReleaseFn>(com, 2)(com);
		}
	}

	public static List<DxAdapter> DxCoreAdapters()
	{
		if (_dxCache != null && (DateTime.UtcNow - _dxAt).TotalSeconds < 30.0)
		{
			return _dxCache;
		}
		List<DxAdapter> list = new List<DxAdapter>();
		nint ppv = IntPtr.Zero;
		nint list2 = IntPtr.Zero;
		try
		{
			Guid riid = IID_IDXCoreAdapterFactory;
			if (DXCoreCreateAdapterFactory(ref riid, out ppv) < 0 || ppv == IntPtr.Zero)
			{
				return list;
			}
			HashSet<long> hashSet = new HashSet<long>();
			Guid[] array = new Guid[3] { ATTR_HW_NPU, ATTR_ML, ATTR_COMPUTE };
			foreach (Guid guid in array)
			{
				Guid riid2 = IID_IDXCoreAdapterList;
				list2 = IntPtr.Zero;
				try
				{
					if (Slot<CreateListFn>(ppv, 3)(ppv, 1u, new Guid[1] { guid }, ref riid2, out list2) < 0 || list2 == IntPtr.Zero)
					{
						continue;
					}
					goto IL_00fe;
				}
				catch (Exception ex)
				{
					Diag.Silent("AI.DXCore.Attr", ex);
				}
				continue;
				IL_00fe:
				try
				{
					uint num = Slot<GetCountFn>(list2, 4)(list2);
					for (uint num2 = 0u; num2 < num && num2 < 16; num2++)
					{
						Guid riid3 = IID_IDXCoreAdapter;
						if (Slot<GetAdapterFn>(list2, 3)(list2, num2, ref riid3, out var adapter) < 0 || adapter == IntPtr.Zero)
						{
							continue;
						}
						try
						{
							IsAttrFn isAttrFn = Slot<IsAttrFn>(adapter, 4);
							Guid attr = ATTR_GRAPHICS;
							Guid attr2 = ATTR_COMPUTE;
							Guid attr3 = ATTR_ML;
							DxAdapter dxAdapter = new DxAdapter
							{
								Graphics = isAttrFn(adapter, ref attr),
								Compute = isAttrFn(adapter, ref attr2),
								Ml = isAttrFn(adapter, ref attr3)
							};
							dxAdapter.Description = PropString(adapter, 2u);
							dxAdapter.Luid = PropInt64(adapter, 0u);
							dxAdapter.DedicatedMemory = (ulong)PropInt64(adapter, 7u);
							dxAdapter.Hardware = PropBool(adapter, 11u);
							dxAdapter.Integrated = PropBool(adapter, 12u);
							dxAdapter.DriverVersion = (ulong)PropInt64(adapter, 1u);
							dxAdapter.KmdModel = (uint)PropInt64(adapter, 4u);
							dxAdapter.DedicatedSystemMemory = (ulong)PropInt64(adapter, 8u);
							dxAdapter.SharedSystemMemory = (ulong)PropInt64(adapter, 9u);
							ReadHardwareId(adapter, dxAdapter);
							if (hashSet.Add(dxAdapter.Luid))
							{
								list.Add(dxAdapter);
							}
						}
						finally
						{
							Release(adapter);
						}
					}
				}
				finally
				{
					Release(list2);
					list2 = IntPtr.Zero;
				}
			}
		}
		catch (DllNotFoundException ex2)
		{
			Diag.Silent("AiHardware.Catch", ex2);
		}
		catch (EntryPointNotFoundException ex3)
		{
			Diag.Silent("AiHardware.Catch", ex3);
		}
		catch (Exception ex4)
		{
			Diag.Silent("AI.DXCore", ex4);
		}
		finally
		{
			Release(list2);
			Release(ppv);
		}
		_dxCache = list;
		_dxAt = DateTime.UtcNow;
		return list;
	}

	private static nint PropBuf(nint ad, uint prop, out int size)
	{
		size = 0;
		if (Slot<GetPropSizeFn>(ad, 7)(ad, prop, out var size2) < 0)
		{
			return IntPtr.Zero;
		}
		size = (int)((UIntPtr)size2).ToUInt32();
		if (size <= 0 || size > 4096)
		{
			return IntPtr.Zero;
		}
		nint num = Marshal.AllocHGlobal(size);
		if (Slot<GetPropFn>(ad, 6)(ad, prop, size2, num) < 0)
		{
			Marshal.FreeHGlobal(num);
			return IntPtr.Zero;
		}
		return num;
	}

	private static string PropString(nint ad, uint prop)
	{
		nint num = PropBuf(ad, prop, out var _);
		if (num == IntPtr.Zero)
		{
			return "";
		}
		try
		{
			return (Marshal.PtrToStringAnsi(num) ?? "").Trim();
		}
		finally
		{
			Marshal.FreeHGlobal(num);
		}
	}

	private static long PropInt64(nint ad, uint prop)
	{
		nint num = PropBuf(ad, prop, out var size);
		if (num == IntPtr.Zero)
		{
			return 0L;
		}
		try
		{
			if (prop == 0 && size >= 8)
			{
				return ((long)Marshal.ReadInt32(num, 4) << 32) | (uint)Marshal.ReadInt32(num, 0);
			}
			return (size >= 8) ? Marshal.ReadInt64(num) : Marshal.ReadInt32(num);
		}
		finally
		{
			Marshal.FreeHGlobal(num);
		}
	}

	private static void ReadHardwareId(nint ad, DxAdapter a)
	{
		nint num = PropBuf(ad, 3u, out var size);
		if (num == IntPtr.Zero)
		{
			return;
		}
		try
		{
			if (size >= 16)
			{
				a.VendorId = Marshal.ReadInt32(num, 0);
				a.DeviceId = Marshal.ReadInt32(num, 4);
				a.Revision = Marshal.ReadInt32(num, 12);
			}
		}
		finally
		{
			Marshal.FreeHGlobal(num);
		}
	}

	private static bool PropBool(nint ad, uint prop)
	{
		nint num = PropBuf(ad, prop, out var _);
		if (num == IntPtr.Zero)
		{
			return false;
		}
		try
		{
			return Marshal.ReadByte(num) != 0;
		}
		finally
		{
			Marshal.FreeHGlobal(num);
		}
	}

	public static long PrimaryNpuLuid()
	{
		if (_primaryLuid >= 0)
		{
			return _primaryLuid;
		}
		long num = 0L;
		try
		{
			foreach (NpuDevice item in FindNpus())
			{
				if (item.Working && item.Luid != 0L)
				{
					num = item.Luid;
					break;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AI.PrimaryNpu", ex);
		}
		_primaryLuid = num;
		return num;
	}

	public static double? NpuLoad(long luid)
	{
		if (luid == 0L)
		{
			return null;
		}
		if (Dispatcher.FromThread(Thread.CurrentThread) == null)
		{
			return SampleNpuLoad(luid);
		}
		long tickCount = Environment.TickCount64;
		double? result;
		bool flag2;
		lock (_npuLoadLock)
		{
			bool flag = _npuCachedLuid == luid;
			result = (flag ? _npuCached : ((double?)null));
			flag2 = !flag || tickCount - _npuCachedAt >= 900;
		}
		if (flag2 && Interlocked.CompareExchange(ref _npuSampling, 1, 0) == 0)
		{
			Task.Run(() =>
			{
				try
				{
					SampleNpuLoad(luid);
				}
				finally
				{
					Interlocked.Exchange(ref _npuSampling, 0);
				}
			});
		}
		return result;
	}

	private static double? SampleNpuLoad(long luid)
	{
		double? num = SampleNpuLoadCore(luid);
		lock (_npuLoadLock)
		{
			_npuCached = num;
			_npuCachedLuid = luid;
			_npuCachedAt = Environment.TickCount64;
			return num;
		}
	}

	private static double? SampleNpuLoadCore(long luid)
	{
		try
		{
			lock (_engineLock)
			{
				if (_engine == null)
				{
					_engine = new PdhGpuEngineCounter();
					if (!_engine.Initialize())
					{
						return null;
					}
				}
				_engine.Sample();
				if (!_engine.IsPrimed)
				{
					return null;
				}
				GpuEngineLoad load;
				return _engine.TryGetLoad(luid, out load) ? Math.Max(0.0, Math.Min(100.0, load.TotalLoadPercent)) : 0.0;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AI.NpuLoad", ex);
			return null;
		}
	}

	public static string CpuAiIsa()
	{
		List<string> list = new List<string>();
		try
		{
			if (X86Base.IsSupported)
			{
				(int Eax, int Ebx, int Ecx, int Edx) tuple = X86Base.CpuId(7, 0);
				int item = tuple.Ebx;
				int item2 = tuple.Ecx;
				int item3 = tuple.Edx;
				int item4 = X86Base.CpuId(7, 1).Eax;
				bool isSupported = Avx512F.IsSupported;
				if (Avx2.IsSupported)
				{
					list.Add("AVX2 (INT8 qua VPMADDUBSW)");
				}
				if ((item4 & 0x10) != 0)
				{
					list.Add("AVX-VNNI");
				}
				if (((item2 & 0x800) != 0) & isSupported)
				{
					list.Add("AVX-512 VNNI");
				}
				if (((item4 & 0x20) != 0) & isSupported)
				{
					list.Add("AVX-512 BF16");
				}
				if ((item & 0x10000) != 0 && !isSupported)
				{
					list.Add("AVX-512 (CPU có nhưng đang tắt)");
				}
				if ((item3 & 0x1000000) != 0)
				{
					list.Add("AMX-TILE");
				}
				if ((item3 & 0x2000000) != 0)
				{
					list.Add("AMX-INT8");
				}
				if ((item3 & 0x400000) != 0)
				{
					list.Add("AMX-BF16");
				}
			}
			else if (AdvSimd.IsSupported)
			{
				list.Add("NEON");
				if (Dp.IsSupported)
				{
					list.Add("DotProd (SDOT / UDOT INT8)");
				}
				if (Rdm.IsSupported)
				{
					list.Add("RDM");
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AI.Isa", ex);
		}
		return string.Join(", ", list);
	}

	public static AiBenchResult RunAiBench(Action<double, string> progress, CancellationToken ct)
	{
		int processorCount = Environment.ProcessorCount;
		AiBenchResult aiBenchResult = new AiBenchResult
		{
			Threads = processorCount,
			Path = ((!Avx2.IsSupported) ? (Dp.IsSupported ? "ARM NEON DotProd (SDOT)" : "Vô hướng (CPU không có lệnh SIMD hỗ trợ)") : (Fma.IsSupported ? "AVX2 (VPMADDUBSW) + FMA3" : "AVX2 (VPMADDUBSW)"))
		};
		Stopwatch stopwatch = Stopwatch.StartNew();
		progress?.Invoke(0.02, "Làm nóng CPU (lên xung)...");
		Measure(processorCount, fp: false, 300, ct);
		progress?.Invoke(0.1, "INT8 - 1 luồng...");
		aiBenchResult.Int8Single = Best(1, fp: false, 400, ct);
		progress?.Invoke(0.28, "INT8 - " + processorCount + " luồng...");
		aiBenchResult.Int8Multi = Best(processorCount, fp: false, 700, ct);
		progress?.Invoke(0.58, "FP32 - 1 luồng...");
		aiBenchResult.Fp32Single = Best(1, fp: true, 400, ct);
		progress?.Invoke(0.76, "FP32 - " + processorCount + " luồng...");
		aiBenchResult.Fp32Multi = Best(processorCount, fp: true, 700, ct);
		aiBenchResult.Seconds = stopwatch.Elapsed.TotalSeconds;
		progress?.Invoke(1.0, "Xong");
		LastBench = aiBenchResult;
		return aiBenchResult;
	}

	private static double Best(int threads, bool fp, int ms, CancellationToken ct)
	{
		return Math.Max(Measure(threads, fp, ms, ct), Measure(threads, fp, ms, ct));
	}

	private static double Measure(int threads, bool fp, int ms, CancellationToken ct)
	{
		ct.ThrowIfCancellationRequested();
		long total = 0L;
		TimeSpan stop = TimeSpan.FromMilliseconds(ms);
		Barrier start = new Barrier(threads + 1);
		try
		{
			Thread[] array = new Thread[threads];
			for (int i = 0; i < threads; i++)
			{
				array[i] = new Thread(() =>
				{
					int sink = 0;
					float sink2 = 0f;
					long num2 = 0L;
					start.SignalAndWait();
					Stopwatch stopwatch = Stopwatch.StartNew();
					while (stopwatch.Elapsed < stop && !ct.IsCancellationRequested)
					{
						num2 += (fp ? FmaBlock(4000, ref sink2) : Int8Block(4000, ref sink));
					}
					double totalSeconds = stopwatch.Elapsed.TotalSeconds;
					Interlocked.Add(ref total, (long)((double)num2 / Math.Max(totalSeconds, 0.001) * ((double)ms / 1000.0)));
					if (sink == 24301 && sink2 == 1.2345f)
					{
						Console.Write("");
					}
				})
				{
					IsBackground = true,
					Name = "AiBench"
				};
				array[i].Start();
			}
			start.SignalAndWait();
			Thread[] array2 = array;
			for (int num = 0; num < array2.Length; num++)
			{
				array2[num].Join();
			}
		}
		finally
		{
			if (start != null)
			{
				((IDisposable)start).Dispose();
			}
		}
		ct.ThrowIfCancellationRequested();
		return (double)total / ((double)ms / 1000.0) / 1000000000.0;
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static long Int8Block(int iters, ref int sink)
	{
		if (Avx2.IsSupported)
		{
			Vector256<byte> left = Vector256.Create((byte)3);
			Vector256<byte> right = Vector256.Create((byte)1);
			Vector256<short> right2 = Vector256.Create((short)1);
			Vector256<sbyte> right3 = Vector256.Create((sbyte)1);
			Vector256<sbyte> right4 = Vector256.Create((sbyte)2);
			Vector256<sbyte> right5 = Vector256.Create((sbyte)3);
			Vector256<sbyte> right6 = Vector256.Create((sbyte)4);
			Vector256<sbyte> right7 = Vector256.Create((sbyte)5);
			Vector256<sbyte> right8 = Vector256.Create((sbyte)6);
			Vector256<sbyte> right9 = Vector256.Create((sbyte)7);
			Vector256<sbyte> right10 = Vector256.Create((sbyte)(-3));
			Vector256<int> left2 = default;
			Vector256<int> vector = default;
			Vector256<int> left3 = default;
			Vector256<int> vector2 = default;
			Vector256<int> left4 = default;
			Vector256<int> vector3 = default;
			Vector256<int> left5 = default;
			Vector256<int> vector4 = default;
			for (int i = 0; i < iters; i++)
			{
				left2 = Avx2.Add(left2, Avx2.MultiplyAddAdjacent(Avx2.MultiplyAddAdjacent(left, right3), right2));
				vector = Avx2.Add(vector, Avx2.MultiplyAddAdjacent(Avx2.MultiplyAddAdjacent(left, right4), right2));
				left3 = Avx2.Add(left3, Avx2.MultiplyAddAdjacent(Avx2.MultiplyAddAdjacent(left, right5), right2));
				vector2 = Avx2.Add(vector2, Avx2.MultiplyAddAdjacent(Avx2.MultiplyAddAdjacent(left, right6), right2));
				left4 = Avx2.Add(left4, Avx2.MultiplyAddAdjacent(Avx2.MultiplyAddAdjacent(left, right7), right2));
				vector3 = Avx2.Add(vector3, Avx2.MultiplyAddAdjacent(Avx2.MultiplyAddAdjacent(left, right8), right2));
				left5 = Avx2.Add(left5, Avx2.MultiplyAddAdjacent(Avx2.MultiplyAddAdjacent(left, right9), right2));
				vector4 = Avx2.Add(vector4, Avx2.MultiplyAddAdjacent(Avx2.MultiplyAddAdjacent(left, right10), right2));
				left = Avx2.Add(left, right);
			}
			Vector256<int> vector5 = Avx2.Add(Avx2.Add(Avx2.Add(left2, vector), Avx2.Add(left3, vector2)), Avx2.Add(Avx2.Add(left4, vector3), Avx2.Add(left5, vector4)));
			sink ^= vector5.GetElement(0);
			return (long)iters * 8L * 32 * 2;
		}
		if (Dp.IsSupported)
		{
			Vector128<sbyte> left6 = Vector128.Create((sbyte)3);
			Vector128<sbyte> right11 = Vector128.Create((sbyte)1);
			Vector128<sbyte> right12 = Vector128.Create((sbyte)1);
			Vector128<sbyte> right13 = Vector128.Create((sbyte)2);
			Vector128<sbyte> right14 = Vector128.Create((sbyte)3);
			Vector128<sbyte> right15 = Vector128.Create((sbyte)4);
			Vector128<int> vector6 = default;
			Vector128<int> vector7 = default;
			Vector128<int> vector8 = default;
			Vector128<int> vector9 = default;
			for (int j = 0; j < iters; j++)
			{
				vector6 = Dp.DotProduct(vector6, left6, right12);
				vector7 = Dp.DotProduct(vector7, left6, right13);
				vector8 = Dp.DotProduct(vector8, left6, right14);
				vector9 = Dp.DotProduct(vector9, left6, right15);
				left6 = AdvSimd.Add(left6, right11);
			}
			sink ^= AdvSimd.Add(AdvSimd.Add(vector6, vector7), AdvSimd.Add(vector8, vector9)).GetElement(0);
			return (long)iters * 4L * 16 * 2;
		}
		int num = 0;
		sbyte b = 3;
		sbyte b2 = 5;
		for (int k = 0; k < iters; k++)
		{
			num += b * b2;
			b++;
		}
		sink ^= num;
		return (long)iters * 2L;
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static long FmaBlock(int iters, ref float sink)
	{
		if (Fma.IsSupported)
		{
			Vector256<float> b = Vector256.Create(1.0001f);
			Vector256<float> c = Vector256.Create(0.9999f);
			Vector256<float> vector = Vector256.Create(1f);
			Vector256<float> vector2 = vector;
			Vector256<float> vector3 = vector;
			Vector256<float> vector4 = vector;
			Vector256<float> vector5 = vector;
			Vector256<float> vector6 = vector;
			Vector256<float> vector7 = vector;
			Vector256<float> vector8 = vector;
			Vector256<float> vector9 = vector;
			Vector256<float> vector10 = vector;
			for (int i = 0; i < iters; i++)
			{
				vector = Fma.MultiplyAdd(vector, b, c);
				vector2 = Fma.MultiplyAdd(vector2, b, c);
				vector3 = Fma.MultiplyAdd(vector3, b, c);
				vector4 = Fma.MultiplyAdd(vector4, b, c);
				vector5 = Fma.MultiplyAdd(vector5, b, c);
				vector6 = Fma.MultiplyAdd(vector6, b, c);
				vector7 = Fma.MultiplyAdd(vector7, b, c);
				vector8 = Fma.MultiplyAdd(vector8, b, c);
				vector9 = Fma.MultiplyAdd(vector9, b, c);
				vector10 = Fma.MultiplyAdd(vector10, b, c);
			}
			sink += Avx.Add(Avx.Add(Avx.Add(vector, vector2), Avx.Add(vector3, vector4)), Avx.Add(Avx.Add(Avx.Add(vector5, vector6), Avx.Add(vector7, vector8)), Avx.Add(vector9, vector10))).GetElement(0);
			return (long)iters * 10L * 8 * 2;
		}
		if (AdvSimd.IsSupported)
		{
			Vector128<float> right = Vector128.Create(1.0001f);
			Vector128<float> addend = Vector128.Create(0.9999f);
			Vector128<float> vector11 = Vector128.Create(1f);
			Vector128<float> vector12 = vector11;
			Vector128<float> vector13 = vector11;
			Vector128<float> vector14 = vector11;
			Vector128<float> vector15 = vector11;
			Vector128<float> vector16 = vector11;
			Vector128<float> vector17 = vector11;
			Vector128<float> vector18 = vector11;
			for (int j = 0; j < iters; j++)
			{
				vector11 = AdvSimd.FusedMultiplyAdd(addend, vector11, right);
				vector12 = AdvSimd.FusedMultiplyAdd(addend, vector12, right);
				vector13 = AdvSimd.FusedMultiplyAdd(addend, vector13, right);
				vector14 = AdvSimd.FusedMultiplyAdd(addend, vector14, right);
				vector15 = AdvSimd.FusedMultiplyAdd(addend, vector15, right);
				vector16 = AdvSimd.FusedMultiplyAdd(addend, vector16, right);
				vector17 = AdvSimd.FusedMultiplyAdd(addend, vector17, right);
				vector18 = AdvSimd.FusedMultiplyAdd(addend, vector18, right);
			}
			sink += vector11.GetElement(0) + vector12.GetElement(0) + vector13.GetElement(0) + vector14.GetElement(0) + vector15.GetElement(0) + vector16.GetElement(0) + vector17.GetElement(0) + vector18.GetElement(0);
			return (long)iters * 8L * 4 * 2;
		}
		float num = 1f;
		for (int k = 0; k < iters; k++)
		{
			num = num * 1.0001f + 0.9999f;
		}
		sink += num;
		return (long)iters * 2L;
	}

	public static string CopilotPlus(int? npuTops, bool npuPresent, double ramGb, double diskGb)
	{
		List<string> list = new List<string>();
		if (!npuPresent)
		{
			list.Add("không có NPU hoạt động");
		}
		else
		{
			if (!npuTops.HasValue)
			{
				return "Chưa xác định: không có số TOPS chính hãng của NPU";
			}
			if (npuTops.Value < 40)
			{
				list.Add("NPU " + npuTops.Value + " TOPS (yêu cầu ≥ 40)");
			}
		}
		if (ramGb > 0.0 && ramGb < 15.5)
		{
			list.Add("RAM " + Math.Round(ramGb) + " GB (yêu cầu ≥ 16)");
		}
		if (diskGb > 0.0 && diskGb < 250.0)
		{
			list.Add("ổ " + Math.Round(diskGb) + " GB (yêu cầu ≥ 256)");
		}
		if (list.Count != 0)
		{
			return "Chưa đạt: " + string.Join("; ", list);
		}
		return "Đạt yêu cầu phần cứng";
	}

	[DllImport("dxgi.dll", ExactSpelling = true)]
	private static extern int CreateDXGIFactory1(ref Guid riid, out nint ppFactory);

	[DllImport("d3d11.dll", ExactSpelling = true)]
	private static extern int D3D11CreateDevice(nint pAdapter, int driverType, nint software, uint flags, nint pFeatureLevels, uint featureLevels, uint sdkVersion, out nint ppDevice, out int pFeatureLevel, out nint ppImmediateContext);

	[DllImport("d3dcompiler_47.dll", ExactSpelling = true)]
	private static extern int D3DCompile(nint pSrcData, nuint srcDataSize, nint pSourceName, nint pDefines, nint pInclude, [MarshalAs(UnmanagedType.LPStr)] string pEntrypoint, [MarshalAs(UnmanagedType.LPStr)] string pTarget, uint flags1, uint flags2, out nint ppCode, out nint ppErrorMsgs);

	private unsafe static void* ComFn(nint obj, int index)
	{
		return ((IntPtr*)((nint)(*(IntPtr*)((IntPtr)obj).ToPointer()) + (nint)index * (nint)sizeof(nint)))->ToPointer();
	}

	private unsafe static void ComRelease(ref nint obj)
	{
		if (obj != IntPtr.Zero)
		{
			try
			{
				((delegate* unmanaged[Stdcall]<nint, int>)ComFn(obj, 2))(obj);
			}
			catch (Exception ex)
			{
				Diag.Silent("AiHardware.Catch", ex);
			}
			obj = IntPtr.Zero;
		}
	}

	public unsafe static List<GpuAiAdapterInfo> ListGpuAiAdapters()
	{
		List<GpuAiAdapterInfo> list = new List<GpuAiAdapterInfo>();
		nint ppFactory = IntPtr.Zero;
		try
		{
			List<DxAdapter> source = DxCoreAdapters();
			Guid riid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
			if (CreateDXGIFactory1(ref riid, out ppFactory) < 0 || ppFactory == IntPtr.Zero)
			{
				return list;
			}
			byte* ptr = stackalloc byte[320];
			for (uint num = 0u; num < 32; num++)
			{
				nint obj = IntPtr.Zero;
				int num2 = ((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)ComFn(ppFactory, 12))(ppFactory, num, &obj);
				if (num2 == -2005270526 || num2 < 0 || obj == IntPtr.Zero)
				{
					break;
				}
				try
				{
					for (int i = 0; i < 320; i++)
					{
						ptr[i] = 0;
					}
					if (((delegate* unmanaged[Stdcall]<nint, byte*, int>)ComFn(obj, 10))(obj, ptr) < 0)
					{
						continue;
					}
					string text = (Marshal.PtrToStringUni((nint)ptr) ?? "").Trim();
					uint num3 = ((uint*)ptr)[64];
					uint deviceId = ((uint*)ptr)[65];
					uint subSysId = ((uint*)ptr)[66];
					uint revision = ((uint*)ptr)[67];
					ulong num4;
					ulong dedicatedSystemBytes;
					ulong sharedSystemBytes;
					long luid;
					uint num5;
					if (IntPtr.Size == 8)
					{
						num4 = ((ulong*)ptr)[34];
						dedicatedSystemBytes = ((ulong*)ptr)[35];
						sharedSystemBytes = ((ulong*)ptr)[36];
						luid = ((long*)ptr)[37];
						num5 = ((uint*)ptr)[76];
					}
					else
					{
						num4 = ((uint*)ptr)[68];
						dedicatedSystemBytes = ((uint*)ptr)[69];
						sharedSystemBytes = ((uint*)ptr)[70];
						luid = *(long*)(ptr + 284);
						num5 = ((uint*)ptr)[73];
					}
					if (!GpuStress.IsVirtualGpuVendor(num3) && (num5 & 2) == 0 && text.Length != 0)
					{
						DxAdapter dxAdapter = source.FirstOrDefault((DxAdapter x) => x.Luid == luid);
						bool isDiscrete = ((dxAdapter != null) ? (!dxAdapter.Integrated) : (num4 >= 1610612736 || num3 == 4318));
						ClassifyGpuAiStatic(num3, deviceId, text, isDiscrete, num4, out var hasDedicatedAiCores, out var tier, out var engineName, out var supportSummary);
						GpuAiAdapterInfo item = new GpuAiAdapterInfo
						{
							DxgiIndex = num,
							Name = text,
							VendorId = num3,
							DeviceId = deviceId,
							SubSysId = subSysId,
							Revision = revision,
							DedicatedVramBytes = num4,
							DedicatedSystemBytes = dedicatedSystemBytes,
							SharedSystemBytes = sharedSystemBytes,
							Luid = luid,
							IsDiscrete = isDiscrete,
							HasDedicatedAiCores = hasDedicatedAiCores,
							InitialTier = tier,
							AiEngineName = engineName,
							AiSupportSummary = supportSummary,
							DriverVersion = ((dxAdapter != null && dxAdapter.DriverVersion != 0L) ? NpuCatalog.DriverVersionText(dxAdapter.DriverVersion) : ""),
							KmdModel = (dxAdapter?.KmdModel ?? 0)
						};
						list.Add(item);
					}
				}
				finally
				{
					ComRelease(ref obj);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AI.ListGpuAdapters", ex);
		}
		finally
		{
			ComRelease(ref ppFactory);
		}
		return (from a in list
			orderby a.IsDiscrete descending, a.DedicatedVramBytes descending
			select a).ToList();
	}

	public static void ClassifyGpuAiStatic(uint vendorId, uint deviceId, string name, bool isDiscrete, ulong vramBytes, out bool hasDedicatedAiCores, out GpuAiSupportTier tier, out string engineName, out string supportSummary)
	{
		string text = name ?? "";
		hasDedicatedAiCores = false;
		if (vendorId == 4318 || text.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("GeForce", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("Quadro", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			if (text.IndexOf("RTX", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("Ada", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("A100", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("H100", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("H200", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("B100", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("B200", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("L40", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("L4", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("Titan V", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("A2000", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("A3000", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("A4000", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("A5000", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("A1000", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("A500", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				hasDedicatedAiCores = true;
				tier = GpuAiSupportTier.DedicatedTensor;
				engineName = "Có nhân AI chuyên dụng: NVIDIA Tensor Cores + CUDA + DirectML (FP16 / INT8 / INT4 phần cứng)";
				supportSummary = "Hỗ trợ AI chuyên dụng (Có nhân Tensor Cores phần cứng)";
			}
			else
			{
				tier = GpuAiSupportTier.ShaderAccelerated;
				engineName = "Không có nhân Tensor Cores · Tăng tốc AI qua nhân CUDA Shader (FP32 / DP4a) + DirectML";
				supportSummary = "Hỗ trợ AI qua CUDA Shader (Không có nhân Tensor Cores chuyên dụng)";
			}
		}
		else if (vendorId == 4098 || vendorId == 4130 || text.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			if (text.IndexOf("740M", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("760M", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("780M", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("840M", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("860M", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("880M", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("890M", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("8040", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("8050", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("8060", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("RX 7", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("RX 8", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("RX 9", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("W7", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("Instinct", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				hasDedicatedAiCores = true;
				tier = GpuAiSupportTier.DedicatedTensor;
				engineName = "Có mạch tăng tốc AI: AMD RDNA 3/3.5 AI Accelerators (WMMA Matrix FP16/INT8) + DirectML";
				supportSummary = "Hỗ trợ AI phần cứng (Có mạch WMMA AI Accelerators)";
			}
			else if (isDiscrete || text.IndexOf("680M", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("660M", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("RX 6", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("RX 5", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				tier = GpuAiSupportTier.ShaderAccelerated;
				engineName = "Không có nhân AI riêng · Tăng tốc AI qua AMD Compute Units (FP16 Rapid Packed Math + DirectML)";
				supportSummary = "Hỗ trợ AI qua Compute Shader (Không có nhân AI ma trận riêng)";
			}
			else
			{
				tier = GpuAiSupportTier.BasicShader;
				engineName = "Card tích hợp AMD Radeon phổ thông · Không có nhân AI chuyên dụng (chỉ chạy qua Shader + DirectML)";
				supportSummary = "Hỗ trợ AI hạn chế (Card tích hợp không có nhân AI riêng)";
			}
		}
		else if (vendorId == 32902 || text.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			if (text.IndexOf("Arc", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				if (Regex.IsMatch(text, "Arc\\s+(A|B)\\d", RegexOptions.IgnoreCase) || Regex.IsMatch(text, "Arc\\s+\\d+\\s*V\\b", RegexOptions.IgnoreCase) || text.IndexOf("Arc Pro", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					hasDedicatedAiCores = true;
					tier = GpuAiSupportTier.DedicatedTensor;
					engineName = "Có nhân AI chuyên dụng: Intel Xe Matrix Extensions (XMX) / Xe-Core DP4a + DirectML & OpenVINO";
					supportSummary = "Hỗ trợ AI chuyên dụng (Intel Arc XMX / Xe-Core AI)";
				}
				else
				{
					tier = GpuAiSupportTier.ShaderAccelerated;
					engineName = "Không có nhân XMX riêng · iGPU Intel Arc (Xe-LPG) tăng tốc AI qua nhân đồ họa (DP4a INT8 + FP16 + DirectML & OpenVINO)";
					supportSummary = "Hỗ trợ AI cơ bản qua Shader (iGPU Intel Arc, không có nhân XMX riêng)";
				}
			}
			else if (text.IndexOf("Iris", StringComparison.OrdinalIgnoreCase) >= 0 && text.IndexOf("Xe", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				tier = GpuAiSupportTier.ShaderAccelerated;
				engineName = "Không có nhân XMX riêng · Tăng tốc AI cơ bản qua 80–96 nhân đồ họa Iris Xe (DP4a INT8 + FP16 + DirectML)";
				supportSummary = "Hỗ trợ AI cơ bản qua Shader (Không có nhân AI XMX/Tensor riêng)";
			}
			else
			{
				tier = GpuAiSupportTier.BasicShader;
				engineName = "Không có nhân AI chuyên dụng (Tensor / XMX) · Card tích hợp Intel UHD/HD chỉ chạy tính toán cơ bản qua EU Shader";
				supportSummary = "Hỗ trợ AI rất hạn chế (Card tích hợp phổ thông, không có nhân AI riêng)";
			}
		}
		else if (text.IndexOf("Adreno", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("Qualcomm", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			tier = GpuAiSupportTier.ShaderAccelerated;
			engineName = "Qualcomm Adreno Shader / Micro-Tile FP16 + DirectML (tác vụ AI chính trên máy Snapdragon chạy qua Hexagon NPU)";
			supportSummary = "Hỗ trợ AI qua Adreno Shader + DirectML";
		}
		else
		{
			tier = ((!isDiscrete) ? GpuAiSupportTier.BasicShader : GpuAiSupportTier.ShaderAccelerated);
			engineName = (isDiscrete ? "DirectX 12 Compute Shader + DirectML" : "Card tích hợp phổ thông (Không có nhân AI chuyên dụng)");
			supportSummary = (isDiscrete ? "Hỗ trợ AI qua DirectX Compute Shader" : "Hỗ trợ AI hạn chế (Card tích hợp không có nhân AI riêng)");
		}
	}

	public static GpuAiBenchResult RunGpuAiBench(GpuAiAdapterInfo target, Action<double, string> progress, CancellationToken ct)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		GpuAiBenchResult gpuAiBenchResult = new GpuAiBenchResult();
		List<NpuCheck> checks = gpuAiBenchResult.Checks;
		progress?.Invoke(0.04, "Nhận diện card đồ họa & phân loại kiến trúc phần cứng...");
		List<GpuAiAdapterInfo> source = ListGpuAiAdapters();
		if (target == null)
		{
			target = source.FirstOrDefault();
		}
		else
		{
			GpuAiAdapterInfo gpuAiAdapterInfo = source.FirstOrDefault((GpuAiAdapterInfo a) => a.Luid == target.Luid && a.Luid != 0) ?? source.FirstOrDefault((GpuAiAdapterInfo a) => string.Equals(a.Name, target.Name, StringComparison.OrdinalIgnoreCase));
			if (gpuAiAdapterInfo != null)
			{
				target = gpuAiAdapterInfo;
			}
		}
		gpuAiBenchResult.Adapter = target;
		if (target == null)
		{
			gpuAiBenchResult.SupportTier = GpuAiSupportTier.None;
			gpuAiBenchResult.SupportHeadline = "Không tìm thấy GPU phần cứng";
			checks.Add(new NpuCheck("Card đồ họa (GPU) cho AI", NpuCheckState.Fail, "Không tìm thấy card đồ họa phần cứng hỗ trợ DirectX Compute", critical: true));
			gpuAiBenchResult.Seconds = stopwatch.Elapsed.TotalSeconds;
			LastGpuAiBench = gpuAiBenchResult;
			return gpuAiBenchResult;
		}
		gpuAiBenchResult.HasDedicatedAiCores = target.HasDedicatedAiCores;
		gpuAiBenchResult.SupportTier = target.InitialTier;
		checks.Add(new NpuCheck("Card đồ họa & Phân loại phần cứng", NpuCheckState.Info, target.Name + " · " + target.RoleText + ((target.DriverVersion.Length > 0) ? (" · Driver " + target.DriverVersion) : "")));
		progress?.Invoke(0.15, "Kiểm tra GPU có hỗ trợ AI phần cứng không (D3D12 Feature & DirectML)...");
		ProbeGpuD3D12AndDml(target, gpuAiBenchResult, checks, ct);
		ct.ThrowIfCancellationRequested();
		if (target.IsDiscrete)
		{
			NpuCheckState st = ((!(target.VramGb >= 5.5)) ? ((!(target.VramGb >= 2.0)) ? NpuCheckState.Info : NpuCheckState.Warn) : NpuCheckState.Pass);
			string detail = ((target.VramGb >= 5.5) ? string.Format(CultureInfo.InvariantCulture, "VRAM riêng: {0:0.#} GB (đủ lớn để nạp mô hình AI trực tiếp) · RAM chia sẻ thêm: {1:0.#} GB", target.VramGb, target.SharedGb) : string.Format(CultureInfo.InvariantCulture, "VRAM riêng: {0:0.#} GB (hạn chế cho mô hình AI lớn) · RAM hệ thống chia sẻ thêm: {1:0.#} GB", target.VramGb, target.SharedGb));
			checks.Add(new NpuCheck("Bộ nhớ phục vụ mô hình AI (VRAM / Shared RAM)", st, detail));
		}
		else
		{
			string detail2 = string.Format(CultureInfo.InvariantCulture, "Không có VRAM tốc độ cao riêng (chỉ đặt trước {0:0.#} GB) · Dùng chung RAM hệ thống tối đa {1:0.#} GB — tốc độ suy luận AI bị giới hạn bởi băng thông RAM máy.", target.VramGb, target.SharedGb);
			checks.Add(new NpuCheck("Bộ nhớ phục vụ mô hình AI (VRAM / Shared RAM)", NpuCheckState.Info, detail2));
		}
		MeasureGpuComputeShaders(target, gpuAiBenchResult, checks, progress, ct);
		ct.ThrowIfCancellationRequested();
		progress?.Invoke(0.95, "Tổng hợp kết quả đo & khả năng vận hành thực tế...");
		EvaluateGpuAiReadiness(target, gpuAiBenchResult, checks);
		gpuAiBenchResult.Seconds = stopwatch.Elapsed.TotalSeconds;
		LastGpuAiBench = gpuAiBenchResult;
		return gpuAiBenchResult;
	}

	private unsafe static void ProbeGpuD3D12AndDml(GpuAiAdapterInfo target, GpuAiBenchResult res, List<NpuCheck> C, CancellationToken ct)
	{
		nint ppFactory = IntPtr.Zero;
		nint obj = IntPtr.Zero;
		nint factory = IntPtr.Zero;
		nint list = IntPtr.Zero;
		nint num = IntPtr.Zero;
		nint device = IntPtr.Zero;
		nint queue = IntPtr.Zero;
		nint fence = IntPtr.Zero;
		nint dml = IntPtr.Zero;
		try
		{
			Guid riid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
			if (CreateDXGIFactory1(ref riid, out ppFactory) >= 0 && ppFactory != IntPtr.Zero)
			{
				nint zero = IntPtr.Zero;
				if (((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)ComFn(ppFactory, 12))(ppFactory, target.DxgiIndex, &zero) >= 0 && zero != IntPtr.Zero)
				{
					obj = zero;
				}
			}
			if (obj == IntPtr.Zero && target.Luid != 0L)
			{
				try
				{
					num = OpenDxAdapter(target.Luid, out factory, out list, allowGraphicsToo: true);
				}
				catch (Exception ex)
				{
					Diag.Silent("AiHardware.Catch", ex);
				}
			}
			nint num2 = ((obj != IntPtr.Zero) ? obj : num);
			if (num2 == IntPtr.Zero)
			{
				res.SupportTier = GpuAiSupportTier.None;
				res.SupportHeadline = "Không hỗ trợ AI (Không mở được Adapter đồ họa)";
				C.Add(new NpuCheck("Kiểm tra GPU có hỗ trợ AI phần cứng không", NpuCheckState.Fail, "Không mở được thiết bị phần cứng của GPU để kiểm tra DirectX 12 / DirectML.", critical: true));
				return;
			}
			Guid riid2 = IID_ID3D12Device;
			int num3 = D3D12CreateDevice(num2, 45056, ref riid2, out device);
			if (num3 < 0 || device == IntPtr.Zero)
			{
				num3 = D3D12CreateDevice(num2, 4096, ref riid2, out device);
			}
			if (device == IntPtr.Zero)
			{
				res.HasD3D12Compute = false;
				res.SupportTier = GpuAiSupportTier.None;
				res.SupportHeadline = "Không hỗ trợ DirectX 12 / DirectML AI";
				C.Add(new NpuCheck("Kiểm tra GPU có hỗ trợ AI phần cứng không", NpuCheckState.Fail, "GPU không hỗ trợ DirectX 12 Compute (mã 0x" + num3.ToString("X8", CultureInfo.InvariantCulture) + ") — không chạy được DirectML / Windows ML.", critical: true));
				return;
			}
			res.HasD3D12Compute = true;
			try
			{
				D3D12CheckFeatureFn d3D12CheckFeatureFn = Slot<D3D12CheckFeatureFn>(device, 13);
				int num4 = 0;
				int[] array = new int[7] { 103, 102, 101, 100, 98, 96, 81 };
				for (int i = 0; i < array.Length; i++)
				{
					int num5 = array[i];
					if (d3D12CheckFeatureFn(device, 7, &num5, 4u) >= 0 && num5 >= 81)
					{
						num4 = num5;
						break;
					}
				}
				if (num4 > 0)
				{
					res.ShaderModelText = string.Format(CultureInfo.InvariantCulture, "SM {0}.{1}", (num4 >> 4) & 0xF, num4 & 0xF);
					if (num4 >= 100)
					{
						res.HasDp4aInt8 = true;
					}
				}
				int* ptr = stackalloc int[6];
				for (int j = 0; j < 6; j++)
				{
					ptr[j] = 0;
				}
				if (d3D12CheckFeatureFn(device, 8, ptr, 24u) >= 0)
				{
					res.HasWaveOps = *ptr != 0;
					res.TotalSimdLanes = (uint)Math.Max(0, ptr[3]);
				}
				int* ptr2 = stackalloc int[3];
				*ptr2 = (ptr2[1] = (ptr2[2] = 0));
				if (d3D12CheckFeatureFn(device, 23, ptr2, 12u) >= 0)
				{
					res.HasNativeFp16 = ptr2[2] != 0;
				}
				int* ptr3 = stackalloc int[6];
				for (int k = 0; k < 6; k++)
				{
					ptr3[k] = 0;
				}
				if (d3D12CheckFeatureFn(device, 37, ptr3, 24u) >= 0 && ptr3[5] > 0)
				{
					res.HasWaveMma = true;
					res.HasDedicatedAiCores = true;
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("AI.GpuD3D12Features", ex2);
			}
			QueueDesc desc = new QueueDesc
			{
				Type = 2,
				Priority = 0,
				Flags = 0,
				NodeMask = 0u
			};
			Guid riid3 = IID_ID3D12CommandQueue;
			Guid riid4 = IID_ID3D12Fence;
			if (Slot<CreateQueueFn>(device, 8)(device, ref desc, ref riid3, out queue) >= 0 && queue != IntPtr.Zero && Slot<CreateFenceFn>(device, 36)(device, 0uL, 0, ref riid4, out fence) >= 0 && fence != IntPtr.Zero)
			{
				using ManualResetEvent manualResetEvent = new ManualResetEvent(initialState: false);
				nint hEvent = manualResetEvent.SafeWaitHandle.DangerousGetHandle();
				QueueSignalFn queueSignalFn = Slot<QueueSignalFn>(queue, 14);
				FenceGetCompletedFn fenceGetCompletedFn = Slot<FenceGetCompletedFn>(fence, 8);
				FenceSetEventFn fenceSetEventFn = Slot<FenceSetEventFn>(fence, 9);
				for (ulong num6 = 1uL; num6 <= 4; num6++)
				{
					queueSignalFn(queue, fence, num6);
					if (fenceGetCompletedFn(fence) < num6)
					{
						manualResetEvent.Reset();
						if (fenceSetEventFn(fence, num6, hEvent) >= 0)
						{
							manualResetEvent.WaitOne(30);
						}
					}
				}
				Stopwatch stopwatch = Stopwatch.StartNew();
				int num7 = 0;
				for (int l = 1; l <= 40; l++)
				{
					if (ct.IsCancellationRequested)
					{
						break;
					}
					ulong num8 = (ulong)(10 + l);
					if (queueSignalFn(queue, fence, num8) < 0)
					{
						break;
					}
					if (fenceGetCompletedFn(fence) < num8)
					{
						manualResetEvent.Reset();
						if (fenceSetEventFn(fence, num8, hEvent) >= 0)
						{
							manualResetEvent.WaitOne(20);
						}
					}
					num7++;
				}
				stopwatch.Stop();
				if (num7 > 0 && stopwatch.Elapsed.TotalMilliseconds > 0.0)
				{
					res.DispatchLatencyUs = stopwatch.Elapsed.TotalMilliseconds * 1000.0 / (double)num7;
				}
			}
			string text = SystemDirectMlVersion();
			if (NativeLibrary.TryLoad("DirectML.dll", typeof(AiHardware).Assembly, DllImportSearchPath.System32, out var handle) && NativeLibrary.TryGetExport(handle, "DMLCreateDevice", out var address))
			{
				Guid riid5 = IID_IDMLDevice;
				if (Marshal.GetDelegateForFunctionPointer<DmlCreateFn>(address)(device, 0, ref riid5, out dml) >= 0 && dml != IntPtr.Zero)
				{
					res.HasDirectMl = true;
					int num9 = DmlMaxFeatureLevel(dml);
					res.DmlFeatureLevel = ((num9 > 0) ? NpuCatalog.DmlLevelText(num9) : "");
					res.SupportedTensorTypes = QueryDmlTensorDataTypes(dml);
					if (res.SupportedTensorTypes.IndexOf("FP16", StringComparison.Ordinal) >= 0 && res.HasNativeFp16)
					{
						res.HasNativeFp16 = true;
					}
					if (res.SupportedTensorTypes.IndexOf("INT8", StringComparison.Ordinal) >= 0 && res.ShaderModelText.Length > 0 && string.CompareOrdinal(res.ShaderModelText, "SM 6.4") >= 0)
					{
						res.HasDp4aInt8 = true;
					}
				}
			}
			if (res.HasDedicatedAiCores)
			{
				res.SupportTier = GpuAiSupportTier.DedicatedTensor;
				res.SupportHeadline = "CÓ HỖ TRỢ AI CHUYÊN DỤNG (Nhân Tensor / XMX / WMMA phần cứng)";
				res.SupportDetail = target.AiEngineName + " · Tăng tốc phần cứng trực tiếp các mô hình AI (LLM, tạo ảnh, nhận diện giọng nói, xử lý video).";
				C.Add(new NpuCheck("Kiểm tra GPU có hỗ trợ AI phần cứng không", NpuCheckState.Pass, res.SupportHeadline + " — " + res.SupportDetail, critical: true));
			}
			else if (res.HasDirectMl && target.IsDiscrete && (res.HasNativeFp16 || res.HasDp4aInt8))
			{
				res.SupportTier = GpuAiSupportTier.ShaderAccelerated;
				res.SupportHeadline = "HỖ TRỢ AI QUA SHADER (Card rời có DirectML, không có nhân Tensor riêng)";
				res.SupportDetail = "GPU không có nhân Tensor/XMX chuyên dụng nhưng là card rời hỗ trợ tập lệnh " + (res.HasNativeFp16 ? "FP16 16-bit " : "") + (res.HasDp4aInt8 ? "DP4a INT8 " : "") + "và DirectML — chạy được các tác vụ AI tầm trung.";
				C.Add(new NpuCheck("Kiểm tra GPU có hỗ trợ AI phần cứng không", NpuCheckState.Pass, res.SupportHeadline + " — " + res.SupportDetail, critical: true));
			}
			else if (res.HasDirectMl)
			{
				res.SupportTier = ((target.InitialTier != GpuAiSupportTier.ShaderAccelerated) ? GpuAiSupportTier.BasicShader : GpuAiSupportTier.ShaderAccelerated);
				res.SupportHeadline = (target.IsDiscrete ? "HỖ TRỢ AI CƠ BẢN (Không có nhân AI chuyên dụng)" : "HỖ TRỢ AI HẠN CHẾ — Card tích hợp (iGPU) KHÔNG có nhân AI chuyên dụng");
				res.SupportDetail = "GPU này KHÔNG có nhân xử lý AI riêng (Tensor Cores / Intel XMX / NPU). Mọi phép tính AI phải chạy nhờ trên nhân đồ họa tích hợp (" + (res.HasNativeFp16 ? "có FP16, " : "không có FP16 phần cứng, ") + (res.HasDp4aInt8 ? "có DP4a INT8" : "không có DP4a INT8") + ") qua DirectML — chỉ phù hợp tác vụ rất nhẹ.";
				C.Add(new NpuCheck("Kiểm tra GPU có hỗ trợ AI phần cứng không", NpuCheckState.Warn, res.SupportHeadline + ": " + res.SupportDetail, critical: true));
			}
			else
			{
				res.SupportTier = GpuAiSupportTier.BasicShader;
				res.SupportHeadline = "HỖ TRỢ AI RẤT HẠN CHẾ (Chỉ chạy Compute Shader cơ bản)";
				res.SupportDetail = "Không mở được DirectML trên GPU này — chỉ chạy được tính toán shader thông thường.";
				C.Add(new NpuCheck("Kiểm tra GPU có hỗ trợ AI phần cứng không", NpuCheckState.Warn, res.SupportHeadline + ": " + res.SupportDetail, critical: true));
			}
			List<string> list2 = new List<string>();
			list2.Add("Nhân AI ma trận riêng (Tensor/XMX/WMMA): " + (res.HasDedicatedAiCores ? "CÓ" : "KHÔNG"));
			list2.Add("FP16 16-bit phần cứng: " + (res.HasNativeFp16 ? "CÓ" : "KHÔNG (giả lập 32-bit)"));
			list2.Add("DP4a INT8 phần cứng: " + (res.HasDp4aInt8 ? "CÓ" : "KHÔNG"));
			if (res.ShaderModelText.Length > 0)
			{
				list2.Add("Shader Model: " + res.ShaderModelText);
			}
			if (res.HasWaveOps)
			{
				list2.Add("Wave SIMD: Có" + ((res.TotalSimdLanes != 0) ? (" (" + res.TotalSimdLanes + " lanes)") : ""));
			}
			if (res.DispatchLatencyUs > 0.0)
			{
				list2.Add(string.Format(CultureInfo.InvariantCulture, "Độ trễ hàng lệnh D3D12: {0:0.0} µs", res.DispatchLatencyUs));
			}
			C.Add(new NpuCheck("Tập lệnh phần cứng AI trên GPU (D3D12 Feature Check)", (!res.HasDedicatedAiCores && (!res.HasNativeFp16 || !res.HasDp4aInt8)) ? NpuCheckState.Info : NpuCheckState.Pass, string.Join(" · ", list2)));
			if (res.HasDirectMl)
			{
				C.Add(new NpuCheck("DirectML / Windows ML & Kiểu Tensor hỗ trợ", NpuCheckState.Pass, "DirectML " + ((res.DmlFeatureLevel.Length > 0) ? ("mức " + res.DmlFeatureLevel) : "hoạt động") + ((text.Length > 0) ? (" (DirectML.dll " + text + ")") : "") + ((res.SupportedTensorTypes.Length > 0) ? (" · Kiểu Tensor: " + res.SupportedTensorTypes) : "")));
			}
			else
			{
				C.Add(new NpuCheck("DirectML / Windows ML trên GPU", NpuCheckState.Warn, "Không khởi tạo được DirectML trên GPU này — các ứng dụng Windows ML sẽ chuyển về chạy trên CPU."));
			}
		}
		catch (Exception ex3)
		{
			Diag.Silent("AI.GpuD3D12", ex3);
			C.Add(new NpuCheck("Kiểm tra DirectX 12 & DirectML trên GPU", NpuCheckState.Warn, "Không kiểm tra trọn vẹn D3D12/DirectML: " + Diag.UserReason(ex3)));
		}
		finally
		{
			Release(dml);
			Release(fence);
			Release(queue);
			Release(device);
			Release(num);
			Release(list);
			Release(factory);
			ComRelease(ref obj);
			ComRelease(ref ppFactory);
		}
	}

	private static nint CompileHlsl(string hlsl)
	{
		nint num = Marshal.StringToHGlobalAnsi(hlsl);
		nint ppCode = IntPtr.Zero;
		nint ppErrorMsgs = IntPtr.Zero;
		try
		{
			if (D3DCompile(num, (uint)Encoding.ASCII.GetByteCount(hlsl), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, "main", "cs_5_0", 32768u, 0u, out ppCode, out ppErrorMsgs) < 0 || ppCode == IntPtr.Zero)
			{
				ComRelease(ref ppCode);
				return IntPtr.Zero;
			}
			return ppCode;
		}
		finally
		{
			Marshal.FreeHGlobal(num);
			ComRelease(ref ppErrorMsgs);
		}
	}

	private unsafe static nint CreateCs(nint dev, string hlsl)
	{
		nint obj = CompileHlsl(hlsl);
		if (obj == IntPtr.Zero)
		{
			return IntPtr.Zero;
		}
		try
		{
			void* ptr = ((delegate* unmanaged[Stdcall]<nint, void*>)ComFn(obj, 3))(obj);
			nuint num = ((delegate* unmanaged[Stdcall]<nint, nuint>)ComFn(obj, 4))(obj);
			nint zero = IntPtr.Zero;
			return (((delegate* unmanaged[Stdcall]<nint, nint, nuint, nint, nint*, int>)ComFn(dev, 18))(dev, (nint)ptr, num, IntPtr.Zero, &zero) >= 0) ? zero : IntPtr.Zero;
		}
		finally
		{
			ComRelease(ref obj);
		}
	}

	private unsafe static void MeasureGpuComputeShaders(GpuAiAdapterInfo target, GpuAiBenchResult res, List<NpuCheck> C, Action<double, string> progress, CancellationToken ct)
	{
		nint ppFactory = IntPtr.Zero;
		nint obj = IntPtr.Zero;
		nint ppDevice = IntPtr.Zero;
		nint ppImmediateContext = IntPtr.Zero;
		nint obj2 = IntPtr.Zero;
		nint obj3 = IntPtr.Zero;
		nint obj4 = IntPtr.Zero;
		nint obj5 = IntPtr.Zero;
		nint obj6 = IntPtr.Zero;
		nint obj7 = IntPtr.Zero;
		nint obj8 = IntPtr.Zero;
		nint obj9 = IntPtr.Zero;
		nint obj10 = IntPtr.Zero;
		nint obj11 = IntPtr.Zero;
		nint obj12 = IntPtr.Zero;
		try
		{
			Guid riid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
			if (CreateDXGIFactory1(ref riid, out ppFactory) < 0 || ppFactory == IntPtr.Zero)
			{
				C.Add(new NpuCheck("Đo thông lượng AI Shader thực tế trên GPU", NpuCheckState.Fail, "Không mở được DXGI Factory để đo hiệu năng GPU.", critical: true));
				return;
			}
			nint zero = IntPtr.Zero;
			if (((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)ComFn(ppFactory, 12))(ppFactory, target.DxgiIndex, &zero) < 0 || zero == IntPtr.Zero)
			{
				C.Add(new NpuCheck("Đo thông lượng AI Shader thực tế trên GPU", NpuCheckState.Fail, "Không mở được DXGI Adapter cho " + target.Name + ".", critical: true));
				return;
			}
			obj = zero;
			int num = D3D11CreateDevice(obj, 0, IntPtr.Zero, 0u, IntPtr.Zero, 0u, 7u, out ppDevice, out var pFeatureLevel, out ppImmediateContext);
			if (num < 0 || ppDevice == IntPtr.Zero || ppImmediateContext == IntPtr.Zero || pFeatureLevel < 45056)
			{
				C.Add(new NpuCheck("Đo thông lượng AI Shader thực tế trên GPU", NpuCheckState.Fail, "Không mở được thiết bị Direct3D 11 Compute Shader (cs_5_0) trên " + target.Name + " (0x" + num.ToString("X8", CultureInfo.InvariantCulture) + ").", critical: true));
				return;
			}
			res.D3DFeatureLevel = pFeatureLevel;
			D3D11BufferDesc d3D11BufferDesc = new D3D11BufferDesc
			{
				ByteWidth = 4096u,
				Usage = 0u,
				BindFlags = 128u,
				CPUAccessFlags = 0u,
				MiscFlags = 64u,
				StructureByteStride = 4u
			};
			nint zero2 = IntPtr.Zero;
			if (((delegate* unmanaged[Stdcall]<nint, D3D11BufferDesc*, nint, nint*, int>)ComFn(ppDevice, 3))(ppDevice, &d3D11BufferDesc, IntPtr.Zero, &zero2) < 0 || zero2 == IntPtr.Zero)
			{
				C.Add(new NpuCheck("Đo thông lượng AI Shader thực tế trên GPU", NpuCheckState.Fail, "Không tạo được bộ đệm UAV trên GPU.", critical: true));
				return;
			}
			obj6 = zero2;
			D3D11BufferDesc d3D11BufferDesc2 = new D3D11BufferDesc
			{
				ByteWidth = 64u,
				Usage = 3u,
				BindFlags = 0u,
				CPUAccessFlags = 131072u,
				MiscFlags = 0u,
				StructureByteStride = 0u
			};
			zero2 = IntPtr.Zero;
			if (((delegate* unmanaged[Stdcall]<nint, D3D11BufferDesc*, nint, nint*, int>)ComFn(ppDevice, 3))(ppDevice, &d3D11BufferDesc2, IntPtr.Zero, &zero2) >= 0)
			{
				obj8 = zero2;
			}
			D3D11UavDesc d3D11UavDesc = new D3D11UavDesc
			{
				Format = 0u,
				ViewDimension = 1u,
				FirstElement = 0u,
				NumElements = 1024u,
				Flags = 0u
			};
			zero2 = IntPtr.Zero;
			if (((delegate* unmanaged[Stdcall]<nint, nint, D3D11UavDesc*, nint*, int>)ComFn(ppDevice, 8))(ppDevice, obj6, &d3D11UavDesc, &zero2) < 0 || zero2 == IntPtr.Zero)
			{
				C.Add(new NpuCheck("Đo thông lượng AI Shader thực tế trên GPU", NpuCheckState.Fail, "Không tạo được UnorderedAccessView trên GPU.", critical: true));
				return;
			}
			obj7 = zero2;
			D3D11QueryDesc d3D11QueryDesc = new D3D11QueryDesc
			{
				Query = 0u,
				MiscFlags = 0u
			};
			zero2 = IntPtr.Zero;
			((delegate* unmanaged[Stdcall]<nint, D3D11QueryDesc*, nint*, int>)ComFn(ppDevice, 24))(ppDevice, &d3D11QueryDesc, &zero2);
			obj11 = zero2;
			zero2 = IntPtr.Zero;
			((delegate* unmanaged[Stdcall]<nint, D3D11QueryDesc*, nint*, int>)ComFn(ppDevice, 24))(ppDevice, &d3D11QueryDesc, &zero2);
			obj12 = zero2;
			obj2 = CreateCs(ppDevice, "\r\nRWStructuredBuffer<uint> g_out : register(u0);\r\n[numthreads(256, 1, 1)]\r\nvoid main(uint3 id : SV_DispatchThreadID)\r\n{\r\n    float x = (float)(id.x & 255u) * 0.0009765625f + 1.0001f;\r\n    float y = 0.9999f;\r\n    float c0 = 1.0f, c1 = 1.1f, c2 = 1.2f, c3 = 1.3f, c4 = 1.4f, c5 = 1.5f, c6 = 1.6f, c7 = 1.7f;\r\n    float c8 = 0.2f, c9 = 0.3f, c10 = 0.4f, c11 = 0.5f, c12 = 0.6f, c13 = 0.7f, c14 = 0.8f, c15 = 0.9f;\r\n    [loop] for (uint i = 0; i < 128u; i++)\r\n    {\r\n        c0 = mad(c0, x, y); c1 = mad(c1, x, c0); c2 = mad(c2, x, c1); c3 = mad(c3, x, c2);\r\n        c4 = mad(c4, x, c3); c5 = mad(c5, x, c4); c6 = mad(c6, x, c5); c7 = mad(c7, x, c6);\r\n        c8 = mad(c8, x, c7); c9 = mad(c9, x, c8); c10 = mad(c10, x, c9); c11 = mad(c11, x, c10);\r\n        c12 = mad(c12, x, c11); c13 = mad(c13, x, c12); c14 = mad(c14, x, c13); c15 = mad(c15, x, c14);\r\n    }\r\n    float s = (c0 + c1 + c2 + c3) + (c4 + c5 + c6 + c7) + (c8 + c9 + c10 + c11) + (c12 + c13 + c14 + c15);\r\n    g_out[id.x & 1023u] = asuint(s);\r\n}");
			obj3 = CreateCs(ppDevice, "\r\nRWStructuredBuffer<uint> g_out : register(u0);\r\n[numthreads(256, 1, 1)]\r\nvoid main(uint3 id : SV_DispatchThreadID)\r\n{\r\n    min16float x = (min16float)((float)(id.x & 255u) * 0.0009765625f + 0.5001f);\r\n    min16float y = (min16float)0.4999f;\r\n    min16float c0 = 1.0, c1 = 1.1, c2 = 1.2, c3 = 1.3, c4 = 1.4, c5 = 1.5, c6 = 1.6, c7 = 1.7;\r\n    min16float c8 = 0.2, c9 = 0.3, c10 = 0.4, c11 = 0.5, c12 = 0.6, c13 = 0.7, c14 = 0.8, c15 = 0.9;\r\n    [loop] for (uint i = 0; i < 128u; i++)\r\n    {\r\n        c0 = mad(c0, x, y); c1 = mad(c1, x, c0); c2 = mad(c2, x, c1); c3 = mad(c3, x, c2);\r\n        c4 = mad(c4, x, c3); c5 = mad(c5, x, c4); c6 = mad(c6, x, c5); c7 = mad(c7, x, c6);\r\n        c8 = mad(c8, x, c7); c9 = mad(c9, x, c8); c10 = mad(c10, x, c9); c11 = mad(c11, x, c10);\r\n        c12 = mad(c12, x, c11); c13 = mad(c13, x, c12); c14 = mad(c14, x, c13); c15 = mad(c15, x, c14);\r\n    }\r\n    float s = (float)((c0 + c1 + c2 + c3) + (c4 + c5 + c6 + c7)) + (float)((c8 + c9 + c10 + c11) + (c12 + c13 + c14 + c15));\r\n    g_out[id.x & 1023u] = f32tof16(s);\r\n}");
			bool flag = false;
			if (obj3 == IntPtr.Zero)
			{
				obj3 = CreateCs(ppDevice, "\r\nRWStructuredBuffer<uint> g_out : register(u0);\r\n[numthreads(256, 1, 1)]\r\nvoid main(uint3 id : SV_DispatchThreadID)\r\n{\r\n    float x = (float)(id.x & 255u) * 0.0009765625f + 1.0001f;\r\n    float y = 0.9999f;\r\n    float c0 = 1.0f, c1 = 1.1f, c2 = 1.2f, c3 = 1.3f, c4 = 1.4f, c5 = 1.5f, c6 = 1.6f, c7 = 1.7f;\r\n    float c8 = 0.2f, c9 = 0.3f, c10 = 0.4f, c11 = 0.5f, c12 = 0.6f, c13 = 0.7f, c14 = 0.8f, c15 = 0.9f;\r\n    [loop] for (uint i = 0; i < 128u; i++)\r\n    {\r\n        c0 = mad(c0, x, y); c1 = mad(c1, x, c0); c2 = mad(c2, x, c1); c3 = mad(c3, x, c2);\r\n        c4 = mad(c4, x, c3); c5 = mad(c5, x, c4); c6 = mad(c6, x, c5); c7 = mad(c7, x, c6);\r\n        c8 = mad(c8, x, c7); c9 = mad(c9, x, c8); c10 = mad(c10, x, c9); c11 = mad(c11, x, c10);\r\n        c12 = mad(c12, x, c11); c13 = mad(c13, x, c12); c14 = mad(c14, x, c13); c15 = mad(c15, x, c14);\r\n    }\r\n    float s = (c0 + c1 + c2 + c3) + (c4 + c5 + c6 + c7) + (c8 + c9 + c10 + c11) + (c12 + c13 + c14 + c15);\r\n    g_out[id.x & 1023u] = asuint(s);\r\n}");
				flag = true;
			}
			obj4 = CreateCs(ppDevice, "\r\nRWStructuredBuffer<uint> g_out : register(u0);\r\n[numthreads(256, 1, 1)]\r\nvoid main(uint3 id : SV_DispatchThreadID)\r\n{\r\n    uint w = (id.x * 1664525u + 1013904223u);\r\n    uint a0 = 0x03020104u, a1 = 0x05030201u;\r\n    uint acc0 = id.x + 1u, acc1 = id.x + 2u, acc2 = id.x + 3u, acc3 = id.x + 4u;\r\n    uint acc4 = id.x + 5u, acc5 = id.x + 6u, acc6 = id.x + 7u, acc7 = id.x + 8u;\r\n    [loop] for (uint i = 0; i < 128u; i++)\r\n    {\r\n        uint x = w + i;\r\n        acc0 += ((x & 0xFFu) * (a0 & 0xFFu)) + (((x >> 8) & 0xFFu) * ((a0 >> 8) & 0xFFu)) + (((x >> 16) & 0xFFu) * ((a0 >> 16) & 0xFFu)) + ((x >> 24) * (a0 >> 24));\r\n        acc1 += ((acc0 & 0xFFu) * (a1 & 0xFFu)) + (((acc0 >> 8) & 0xFFu) * ((a1 >> 8) & 0xFFu)) + (((acc0 >> 16) & 0xFFu) * ((a1 >> 16) & 0xFFu)) + ((acc0 >> 24) * (a1 >> 24));\r\n        acc2 += ((acc1 & 0xFFu) * 3u) + (((acc1 >> 8) & 0xFFu) * 5u) + (((acc1 >> 16) & 0xFFu) * 7u) + ((acc1 >> 24) * 11u);\r\n        acc3 += ((acc2 & 0xFFu) * 2u) + (((acc2 >> 8) & 0xFFu) * 9u) + (((acc2 >> 16) & 0xFFu) * 4u) + ((acc2 >> 24) * 6u);\r\n        acc4 += ((acc3 & 0xFFu) * 7u) + (((acc3 >> 8) & 0xFFu) * 3u) + (((acc3 >> 16) & 0xFFu) * 5u) + ((acc3 >> 24) * 2u);\r\n        acc5 += ((acc4 & 0xFFu) * 11u) + (((acc4 >> 8) & 0xFFu) * 2u) + (((acc4 >> 16) & 0xFFu) * 3u) + ((acc4 >> 24) * 5u);\r\n        acc6 += ((acc5 & 0xFFu) * 5u) + (((acc5 >> 8) & 0xFFu) * 7u) + (((acc5 >> 16) & 0xFFu) * 2u) + ((acc5 >> 24) * 3u);\r\n        acc7 += ((acc6 & 0xFFu) * 3u) + (((acc6 >> 8) & 0xFFu) * 4u) + (((acc6 >> 16) & 0xFFu) * 9u) + ((acc6 >> 24) * 7u);\r\n    }\r\n    uint s = acc0 ^ acc1 ^ acc2 ^ acc3 ^ acc4 ^ acc5 ^ acc6 ^ acc7;\r\n    g_out[id.x & 1023u] = s;\r\n}");
			obj5 = CreateCs(ppDevice, "\r\nRWStructuredBuffer<uint4> g_buf : register(u0);\r\n[numthreads(256, 1, 1)]\r\nvoid main(uint3 id : SV_DispatchThreadID)\r\n{\r\n    uint idx = id.x & 65535u;\r\n    uint4 acc = uint4(0u, 0u, 0u, 0u);\r\n    [loop] for (uint k = 0u; k < 128u; k++) acc ^= g_buf[idx + k * 65536u];\r\n    g_buf[idx] = acc + uint4(1u, 2u, 3u, 4u);\r\n}");
			if (obj2 == IntPtr.Zero && obj4 == IntPtr.Zero)
			{
				C.Add(new NpuCheck("Đo thông lượng AI Shader thực tế trên GPU", NpuCheckState.Fail, "Không biên dịch / nạp được Compute Shader cs_5_0 trên driver GPU này.", critical: true));
				return;
			}
			nint num2 = obj7;
			((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, uint*, void>)ComFn(ppImmediateContext, 68))(ppImmediateContext, 0u, 1u, &num2, null);
			double num3 = 65536.0;
			progress?.Invoke(0.3, "Làm nóng GPU (đưa xung nhịp lên mức Boost)...");
			if (obj2 != IntPtr.Zero)
			{
				RunKernelTimed(ppImmediateContext, obj2, obj11, obj12, obj6, obj8, 256u, num3 * 128.0 * 16.0 * 2.0, 280, ct);
			}
			progress?.Invoke(0.45, "Đo tốc độ AI FP32 (Dense Neural FMA) trên GPU...");
			if (obj2 != IntPtr.Zero)
			{
				double opsPerDispatch = num3 * 128.0 * 16.0 * 2.0;
				res.Fp32Gflops = Math.Max(RunKernelTimed(ppImmediateContext, obj2, obj11, obj12, obj6, obj8, 256u, opsPerDispatch, 480, ct), RunKernelTimed(ppImmediateContext, obj2, obj11, obj12, obj6, obj8, 256u, opsPerDispatch, 480, ct));
				res.Fp32Tflops = res.Fp32Gflops / 1000.0;
			}
			progress?.Invoke(0.62, "Đo tốc độ AI FP16 (Half-Precision Tensor) trên GPU...");
			if (obj3 != IntPtr.Zero)
			{
				double opsPerDispatch2 = num3 * 128.0 * 16.0 * 2.0;
				res.Fp16Gflops = Math.Max(RunKernelTimed(ppImmediateContext, obj3, obj11, obj12, obj6, obj8, 256u, opsPerDispatch2, 480, ct), RunKernelTimed(ppImmediateContext, obj3, obj11, obj12, obj6, obj8, 256u, opsPerDispatch2, 480, ct));
				res.Fp16Tflops = res.Fp16Gflops / 1000.0;
				if (flag)
				{
					res.Fp16Unreliable = true;
					res.Fp16Gflops = 0.0;
					res.Fp16Tflops = 0.0;
				}
				else if (res.Fp32Gflops > 0.0 && res.Fp16Gflops > res.Fp32Gflops * 2.2)
				{
					Diag.Silent(string.Format(CultureInfo.InvariantCulture, "GpuAiBench: FP16 {0:0} GFLOPS > 2.2 × FP32 {1:0} → bỏ (driver rút gọn kernel)", res.Fp16Gflops, res.Fp32Gflops));
					res.Fp16Unreliable = true;
					res.Fp16Gflops = 0.0;
					res.Fp16Tflops = 0.0;
				}
			}
			progress?.Invoke(0.78, "Đo tốc độ AI INT8 (Quantized Dot-Product) trên GPU...");
			if (obj4 != IntPtr.Zero)
			{
				double opsPerDispatch3 = num3 * 128.0 * 8.0 * 8.0;
				res.Int8Gops = Math.Max(RunKernelTimed(ppImmediateContext, obj4, obj11, obj12, obj6, obj8, 256u, opsPerDispatch3, 480, ct), RunKernelTimed(ppImmediateContext, obj4, obj11, obj12, obj6, obj8, 256u, opsPerDispatch3, 480, ct));
				res.Int8Tops = res.Int8Gops / 1000.0;
			}
			progress?.Invoke(0.9, "Đo băng thông truyền tải bộ đệm Tensor trên VRAM...");
			if (obj5 != IntPtr.Zero)
			{
				D3D11BufferDesc d3D11BufferDesc3 = new D3D11BufferDesc
				{
					ByteWidth = 134217728u,
					Usage = 0u,
					BindFlags = 128u,
					CPUAccessFlags = 0u,
					MiscFlags = 64u,
					StructureByteStride = 16u
				};
				zero2 = IntPtr.Zero;
				if (((delegate* unmanaged[Stdcall]<nint, D3D11BufferDesc*, nint, nint*, int>)ComFn(ppDevice, 3))(ppDevice, &d3D11BufferDesc3, IntPtr.Zero, &zero2) >= 0 && zero2 != IntPtr.Zero)
				{
					obj9 = zero2;
					D3D11UavDesc d3D11UavDesc2 = new D3D11UavDesc
					{
						Format = 0u,
						ViewDimension = 1u,
						FirstElement = 0u,
						NumElements = 8388608u,
						Flags = 0u
					};
					zero2 = IntPtr.Zero;
					if (((delegate* unmanaged[Stdcall]<nint, nint, D3D11UavDesc*, nint*, int>)ComFn(ppDevice, 8))(ppDevice, obj9, &d3D11UavDesc2, &zero2) >= 0 && zero2 != IntPtr.Zero)
					{
						obj10 = zero2;
						nint num4 = obj10;
						((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, uint*, void>)ComFn(ppImmediateContext, 68))(ppImmediateContext, 0u, 1u, &num4, null);
						double opsPerDispatch4 = num3 * 2064.0;
						res.MemoryBandwidthGbs = RunKernelTimed(ppImmediateContext, obj5, obj11, obj12, obj9, obj8, 256u, opsPerDispatch4, 380, ct);
					}
				}
			}
			if (res.HasValidMeasurement)
			{
				C.Add(new NpuCheck("Đo thông lượng AI Shader thực tế trên GPU", NpuCheckState.Pass, res.Summary + ((res.MemoryBandwidthGbs > 0.0) ? string.Format(CultureInfo.InvariantCulture, " · Băng thông Tensor: {0:0.0} GB/s", res.MemoryBandwidthGbs) : "")));
			}
			else
			{
				C.Add(new NpuCheck("Đo thông lượng AI Shader thực tế trên GPU", NpuCheckState.Fail, "Không đo được thông lượng trên GPU (Compute Shader trả về 0 GOPS / 0 GFLOPS) — kiểm tra lại driver đồ họa.", critical: true));
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AI.GpuCompute", ex);
			C.Add(new NpuCheck("Đo thông lượng AI Shader thực tế trên GPU", NpuCheckState.Fail, "Lỗi khi chạy bài đo Compute Shader trên GPU: " + Diag.UserReason(ex), critical: true));
		}
		finally
		{
			try
			{
				if (ppImmediateContext != IntPtr.Zero)
				{
					((delegate* unmanaged[Stdcall]<nint, void>)ComFn(ppImmediateContext, 110))(ppImmediateContext);
					((delegate* unmanaged[Stdcall]<nint, void>)ComFn(ppImmediateContext, 111))(ppImmediateContext);
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("AiHardware.Catch", ex2);
			}
			ComRelease(ref obj11);
			ComRelease(ref obj12);
			ComRelease(ref obj10);
			ComRelease(ref obj9);
			ComRelease(ref obj8);
			ComRelease(ref obj7);
			ComRelease(ref obj6);
			ComRelease(ref obj5);
			ComRelease(ref obj4);
			ComRelease(ref obj3);
			ComRelease(ref obj2);
			ComRelease(ref ppImmediateContext);
			ComRelease(ref ppDevice);
			ComRelease(ref obj);
			ComRelease(ref ppFactory);
		}
	}

	private static void EvaluateGpuAiReadiness(GpuAiAdapterInfo target, GpuAiBenchResult r, List<NpuCheck> C)
	{
		if (!r.HasValidMeasurement)
		{
			C.Add(new NpuCheck("Khả năng vận hành mô hình AI thực tế", NpuCheckState.Fail, "Chưa đo được thông lượng thực tế trên GPU — không thể xác nhận khả năng chạy mô hình AI.", critical: true));
			return;
		}
		double num = Math.Max(r.Int8Tops, Math.Max(r.Fp16Tflops, r.Fp32Tflops));
		if (target.IsDiscrete && r.HasDedicatedAiCores && target.VramGb >= 11.5 && num >= 8.0)
		{
			C.Add(new NpuCheck("Khả năng vận hành mô hình AI thực tế", NpuCheckState.Pass, string.Format(CultureInfo.InvariantCulture, "Đỉnh {0:0.##} TOPS + VRAM riêng {1:0.#} GB + nhân AI chuyên dụng: chạy rất mượt LLM 8B – 14B Q4 (Ollama / LM Studio), tạo ảnh Stable Diffusion XL / Flux và dựng hình AI nặng.", num, target.VramGb)));
		}
		else if (target.IsDiscrete && target.VramGb >= 5.5 && num >= 3.5)
		{
			C.Add(new NpuCheck("Khả năng vận hành mô hình AI thực tế", NpuCheckState.Pass, string.Format(CultureInfo.InvariantCulture, "Đỉnh {0:0.##} TOPS + VRAM riêng {1:0.#} GB: chạy tốt mô hình LLM 7B – 8B lượng tử hóa (Llama-3 / Qwen 7B Q4), Stable Diffusion 1.5 / SDXL Turbo, tách nền và nâng nét AI.", num, target.VramGb)));
		}
		else if (num >= 2.0 && (r.HasDedicatedAiCores || r.HasNativeFp16 || r.HasDp4aInt8))
		{
			NpuCheckState st = ((!target.IsDiscrete && !r.HasDedicatedAiCores) ? NpuCheckState.Info : NpuCheckState.Pass);
			C.Add(new NpuCheck("Khả năng vận hành mô hình AI thực tế", st, string.Format(CultureInfo.InvariantCulture, "Đỉnh {0:0.##} TOPS: chạy được các mô hình AI nhỏ – vừa (LLM 1.5B – 3B như Phi-3 / Qwen 3B, nhận diện giọng nói Whisper, khử ồn và xóa phông webcam). Không phù hợp mô hình LLM 7B+ nặng.", num)));
		}
		else
		{
			C.Add(new NpuCheck("Khả năng vận hành mô hình AI thực tế", NpuCheckState.Warn, string.Format(CultureInfo.InvariantCulture, "Đỉnh {0:0.##} TOPS · Card tích hợp phổ thông không có nhân AI riêng: chỉ phù hợp tác vụ AI rất nhẹ (lọc ồn âm thanh, xóa phông cơ bản, OCR nhẹ). Dù RAM chia sẻ tối đa {1:0.#} GB, sức tính của GPU này không đủ để chạy mượt LLM lớn hay tạo ảnh Stable Diffusion.", num, target.SharedGb)));
		}
	}

	private unsafe static bool SyncViaStaging(nint ctx, nint gpuBuf, nint stageBuf)
	{
		if (gpuBuf == IntPtr.Zero || stageBuf == IntPtr.Zero)
		{
			return false;
		}
		try
		{
			D3D11Box d3D11Box = new D3D11Box
			{
				Left = 0u,
				Top = 0u,
				Front = 0u,
				Right = 16u,
				Bottom = 1u,
				Back = 1u
			};
			((delegate* unmanaged[Stdcall]<nint, nint, uint, uint, uint, uint, nint, uint, D3D11Box*, void>)ComFn(ctx, 46))(ctx, stageBuf, 0u, 0u, 0u, 0u, gpuBuf, 0u, &d3D11Box);
			D3D11MappedSubresource d3D11MappedSubresource = default;
			if (((delegate* unmanaged[Stdcall]<nint, nint, uint, uint, uint, D3D11MappedSubresource*, int>)ComFn(ctx, 14))(ctx, stageBuf, 0u, 1u, 0u, &d3D11MappedSubresource) < 0)
			{
				return false;
			}
			((delegate* unmanaged[Stdcall]<nint, nint, uint, void>)ComFn(ctx, 15))(ctx, stageBuf, 0u);
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("AiHardware.Catch", ex);
			return false;
		}
	}

	private unsafe static double RunKernelTimed(nint ctx, nint cs, nint q0, nint q1, nint gpuBuf, nint stageBuf, uint groups, double opsPerDispatch, int durationMs, CancellationToken ct)
	{
		((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void>)ComFn(ctx, 69))(ctx, cs, null, 0u);
		delegate* unmanaged[Stdcall]<nint, uint, uint, uint, void> obj = (delegate* unmanaged[Stdcall]<nint, uint, uint, uint, void>)ComFn(ctx, 41);
		delegate* unmanaged[Stdcall]<nint, void> obj2 = (delegate* unmanaged[Stdcall]<nint, void>)ComFn(ctx, 111);
		bool flag = q0 != IntPtr.Zero && q1 != IntPtr.Zero;
		uint num = 4u;
		if (flag)
		{
			try
			{
				uint num2 = ((delegate* unmanaged[Stdcall]<nint, uint>)ComFn(q0, 7))(q0);
				if (num2 >= 4 && num2 <= 16)
				{
					num = num2;
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("AiHardware.Catch", ex);
			}
		}
		if (flag)
		{
			delegate* unmanaged[Stdcall]<nint, nint, void> obj3 = (delegate* unmanaged[Stdcall]<nint, nint, void>)ComFn(ctx, 28);
			delegate* unmanaged[Stdcall]<nint, nint, void*, uint, uint, int> obj4 = (delegate* unmanaged[Stdcall]<nint, nint, void*, uint, uint, int>)ComFn(ctx, 29);
			int num3 = 4;
			nint[] array = new nint[2] { q0, q1 };
			int[] array2 = new int[2] { num3, num3 };
			ulong* ptr = stackalloc ulong[2];
			Stopwatch stopwatch = Stopwatch.StartNew();
			for (int i = 0; i < 2; i++)
			{
				for (int j = 0; j < num3; j++)
				{
					obj(ctx, groups, 1u, 1u);
				}
				obj3(ctx, array[i]);
				obj2(ctx);
			}
			int num4 = 0;
			long num5 = 0L;
			long num6 = stopwatch.ElapsedTicks;
			bool flag2 = false;
			while (stopwatch.ElapsedMilliseconds < durationMs && !ct.IsCancellationRequested)
			{
				long num7 = Stopwatch.GetTimestamp() + 2 * Stopwatch.Frequency;
				int num8 = 0;
				while (true)
				{
					*ptr = 0uL;
					ptr[1] = 0uL;
					int num9 = obj4(ctx, array[num4], ptr, num, 0u);
					if (num9 == 0 && *(uint*)ptr != 0)
					{
						break;
					}
					if (num9 < 0 || Stopwatch.GetTimestamp() > num7)
					{
						flag2 = true;
						break;
					}
					if (ct.IsCancellationRequested)
					{
						return 0.0;
					}
					if (++num8 < 40)
					{
						Thread.SpinWait(32);
					}
					else
					{
						Thread.Sleep(1);
					}
				}
				if (flag2)
				{
					break;
				}
				long elapsedTicks = stopwatch.ElapsedTicks;
				double val = (double)(elapsedTicks - num6) * 1000.0 / (double)Stopwatch.Frequency;
				num6 = elapsedTicks;
				num5 += array2[num4];
				if (stopwatch.ElapsedMilliseconds < durationMs)
				{
					double val2 = 18.0 / Math.Max(0.5, val);
					num3 = Math.Max(1, Math.Min(512, (int)Math.Round((double)num3 * Math.Max(0.5, Math.Min(2.5, val2)))));
					for (int k = 0; k < num3; k++)
					{
						obj(ctx, groups, 1u, 1u);
					}
					obj3(ctx, array[num4]);
					obj2(ctx);
					array2[num4] = num3;
				}
				else
				{
					array2[num4] = 0;
				}
				num4 ^= 1;
			}
			if (!flag2)
			{
				if (array2[num4] > 0)
				{
					long num10 = Stopwatch.GetTimestamp() + Stopwatch.Frequency;
					while (Stopwatch.GetTimestamp() < num10)
					{
						*ptr = 0uL;
						int num11 = obj4(ctx, array[num4], ptr, num, 0u);
						if (num11 == 0 && *(uint*)ptr != 0)
						{
							num5 += array2[num4];
							break;
						}
						if (num11 < 0)
						{
							break;
						}
						Thread.Sleep(1);
					}
				}
				stopwatch.Stop();
				if (num5 > 0)
				{
					double num12 = Math.Max(0.001, stopwatch.Elapsed.TotalSeconds);
					return (double)num5 * opsPerDispatch / num12 / 1000000000.0;
				}
			}
		}
		int num13 = 4;
		long num14 = 0L;
		Stopwatch stopwatch2 = Stopwatch.StartNew();
		while (stopwatch2.ElapsedMilliseconds < durationMs && !ct.IsCancellationRequested)
		{
			long elapsedTicks2 = stopwatch2.ElapsedTicks;
			for (int l = 0; l < num13; l++)
			{
				obj(ctx, groups, 1u, 1u);
			}
			obj2(ctx);
			if (!SyncViaStaging(ctx, gpuBuf, stageBuf))
			{
				break;
			}
			num14 += num13;
			double val3 = (double)(stopwatch2.ElapsedTicks - elapsedTicks2) * 1000.0 / (double)Stopwatch.Frequency;
			double val4 = 20.0 / Math.Max(0.5, val3);
			num13 = Math.Max(1, Math.Min(512, (int)Math.Round((double)num13 * Math.Max(0.5, Math.Min(2.5, val4)))));
		}
		stopwatch2.Stop();
		if (num14 <= 0)
		{
			return 0.0;
		}
		double num15 = Math.Max(0.001, stopwatch2.Elapsed.TotalSeconds);
		return (double)num14 * opsPerDispatch / num15 / 1000000000.0;
	}

	[DllImport("d3d12.dll", ExactSpelling = true)]
	private static extern int D3D12CreateDevice(nint adapter, int minimumFeatureLevel, ref Guid riid, out nint device);

	public static string SystemDirectMlVersion()
	{
		try
		{
			string text = Path.Combine(Environment.SystemDirectory, "DirectML.dll");
			if (!File.Exists(text))
			{
				return "";
			}
			FileVersionInfo versionInfo = FileVersionInfo.GetVersionInfo(text);
			return (versionInfo.ProductVersion ?? versionInfo.FileVersion ?? "").Trim();
		}
		catch (Exception ex)
		{
			Diag.Silent("AI.DmlVer", ex);
			return "";
		}
	}

	public static string DetectAiRuntimes()
	{
		List<string> list = new List<string>();
		try
		{
			string systemDirectory = Environment.SystemDirectory;
			string text = SystemDirectMlVersion();
			if (text.Length > 0)
			{
				list.Add("DirectML (" + text + ")");
			}
			if (File.Exists(Path.Combine(systemDirectory, "onnxruntime.dll")))
			{
				FileVersionInfo versionInfo = FileVersionInfo.GetVersionInfo(Path.Combine(systemDirectory, "onnxruntime.dll"));
				string text2 = (versionInfo.ProductVersion ?? versionInfo.FileVersion ?? "").Trim();
				list.Add("ONNX Runtime" + ((text2.Length > 0) ? (" (" + text2 + ")") : ""));
			}
			if (File.Exists(Path.Combine(systemDirectory, "Windows.AI.MachineLearning.dll")))
			{
				list.Add("Windows ML (WinML)");
			}
			if (File.Exists(Path.Combine(systemDirectory, "ze_intel_npu.dll")) || File.Exists(Path.Combine(systemDirectory, "ze_loader.dll")))
			{
				list.Add("Intel Level Zero / OpenVINO NPU");
			}
			if (Directory.Exists("C:\\Program Files\\RyzenAI") || File.Exists(Path.Combine(systemDirectory, "amdxdna.dll")))
			{
				list.Add("AMD Ryzen AI Runtime");
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AI.Runtimes", ex);
		}
		if (list.Count <= 0)
		{
			return "DirectML / Windows AI cơ bản";
		}
		return string.Join(" · ", list);
	}

	public static bool HasStudioEffects()
	{
		try
		{
			return Wmi.Query("Win32_PnPEntity", "root\\cimv2", "Name LIKE '%Studio Effects%'", "AI", "Name", quiet: true).Any();
		}
		catch (Exception ex)
		{
			Diag.Silent("AI.Studio", ex);
			return false;
		}
	}

	internal static nint OpenDxAdapter(long luid, out nint factory, out nint list, bool allowGraphicsToo = false)
	{
		factory = IntPtr.Zero;
		list = IntPtr.Zero;
		Guid riid = IID_IDXCoreAdapterFactory;
		if (DXCoreCreateAdapterFactory(ref riid, out factory) < 0 || factory == IntPtr.Zero)
		{
			return IntPtr.Zero;
		}
		Guid[] array = ((!allowGraphicsToo) ? new Guid[2] { ATTR_HW_NPU, ATTR_ML } : new Guid[3] { ATTR_HW_NPU, ATTR_ML, ATTR_GRAPHICS });
		foreach (Guid guid in array)
		{
			Guid riid2 = IID_IDXCoreAdapterList;
			if (Slot<CreateListFn>(factory, 3)(factory, 1u, new Guid[1] { guid }, ref riid2, out list) < 0 || list == IntPtr.Zero)
			{
				list = IntPtr.Zero;
				continue;
			}
			uint num = Slot<GetCountFn>(list, 4)(list);
			for (uint num2 = 0u; num2 < num && num2 < 32; num2++)
			{
				Guid riid3 = IID_IDXCoreAdapter;
				if (Slot<GetAdapterFn>(list, 3)(list, num2, ref riid3, out var adapter) >= 0 && adapter != IntPtr.Zero)
				{
					if (PropInt64(adapter, 0u) == luid)
					{
						return adapter;
					}
					Release(adapter);
				}
			}
			Release(list);
			list = IntPtr.Zero;
		}
		return IntPtr.Zero;
	}

	public static NpuTestResult RunNpuSelfTest(NpuDevice npu, Action<double, string> progress, CancellationToken ct)
	{
		Stopwatch sw = Stopwatch.StartNew();
		NpuTestResult npuTestResult = new NpuTestResult();
		List<NpuCheck> checks = npuTestResult.Checks;
		progress?.Invoke(0.03, "Tìm NPU trong Windows...");
		if (npu == null)
		{
			npu = (from d in FindNpus()
				orderby d.Working descending
				select d).FirstOrDefault();
		}
		npuTestResult.Device = npu;
		if (npu == null)
		{
			checks.Add(new NpuCheck("Thiết bị NPU trong Windows", NpuCheckState.Fail, "Không thấy NPU (lớp Compute Accelerator) - chip không có NPU, NPU tắt trong BIOS hoặc chưa cài driver", critical: true));
			Finish(npuTestResult, sw, progress);
			return npuTestResult;
		}
		(int, int, int) tuple = NpuCatalog.ParsePci(npu.DeviceId);
		npuTestResult.Arch = NpuCatalog.Identify(tuple.Item1, tuple.Item2, npu.Name);
		checks.Add(npu.Working ? new NpuCheck("Thiết bị NPU trong Windows", NpuCheckState.Pass, npu.Name + " - hoạt động bình thường (Mã lỗi 0)", critical: true) : new NpuCheck("Thiết bị NPU trong Windows", NpuCheckState.Fail, ErrorText(npu.ErrorCode) + ((npu.Status.Length > 0) ? (" (" + npu.Status + ")") : ""), critical: true));
		progress?.Invoke(0.1, "Kiểm tra driver NPU của hãng...");
		if (npu.DriverVersion.Length == 0)
		{
			checks.Add(new NpuCheck("Driver NPU của hãng", NpuCheckState.Fail, "Chưa có driver - cài driver NPU từ trang hỗ trợ của hãng máy / Intel / AMD / Qualcomm", critical: true));
		}
		else
		{
			NpuCheckState st = NpuCheckState.Pass;
			string text = "Phiên bản " + npu.DriverVersion + ((npu.DriverDate.Length > 0) ? (", ngày " + npu.DriverDate) : "");
			if (DateTime.TryParseExact(npu.DriverDate, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var result) && (DateTime.Now - result).TotalDays > 540.0)
			{
				st = NpuCheckState.Warn;
				text += " - đã hơn 18 tháng; bản mới thường nhanh hơn và hỗ trợ thêm mô hình AI";
			}
			checks.Add(new NpuCheck("Driver NPU của hãng", st, text, critical: true));
		}
		progress?.Invoke(0.18, "Kiểm tra Windows ML / DXCore & kiến trúc nhân AI...");
		DxAdapter dxAdapter = null;
		List<NpuCatalog.NpuAdapterInfo> list = null;
		bool dxCoreQueried = false;
		try
		{
			List<DxAdapter> list2 = DxCoreAdapters();
			dxCoreQueried = true;
			list = new List<NpuCatalog.NpuAdapterInfo>();
			foreach (DxAdapter item2 in list2)
			{
				list.Add(new NpuCatalog.NpuAdapterInfo
				{
					Luid = item2.Luid,
					VendorId = item2.VendorId,
					DeviceId = item2.DeviceId,
					Description = item2.Description,
					Graphics = item2.Graphics,
					Compute = item2.Compute,
					Ml = item2.Ml
				});
			}
			NpuCatalog.NpuAdapterInfo matched = NpuCatalog.MatchNpuAdapter(list, npu.Luid, tuple.Item1, tuple.Item2, npu.Name, allowSingleFallback: true);
			if (matched != null)
			{
				dxAdapter = list2.FirstOrDefault((DxAdapter a) => a.Luid == matched.Luid);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AI.Test.DXCore", ex);
		}
		npuTestResult.Adapter = dxAdapter;
		bool flag = npu.Working && npu.DriverVersion.Length > 0;
		if (dxAdapter == null)
		{
			checks.Add(new NpuCheck("Windows ML / DXCore nhìn thấy NPU", flag ? NpuCheckState.Warn : NpuCheckState.Fail, NpuCatalog.DxCoreNoMatchMessage(Environment.OSVersion.Version.Build, dxCoreQueried, list?.Count ?? 0) + (flag ? (" NPU vẫn dùng được qua runtime riêng của hãng: " + VendorRuntimeHint(tuple.Item1)) : ""), !flag));
			checks.Add(new NpuCheck("Chẩn đoán DXCore (DXCore thực tế thấy gì)", NpuCheckState.Info, NpuCatalog.DescribeDxCoreAdapters(list)));
		}
		else
		{
			checks.Add(new NpuCheck("Windows ML / DXCore nhìn thấy NPU", NpuCheckState.Pass, dxAdapter.Description + (dxAdapter.IsNpu ? " · bộ tăng tốc AI chuyên dụng (Generic ML)" : " · hỗ trợ cả ML + Compute"), critical: true));
			if (npuTestResult.Arch == null && dxAdapter.VendorId != 0)
			{
				npuTestResult.Arch = NpuCatalog.Identify(dxAdapter.VendorId, dxAdapter.DeviceId, dxAdapter.Description);
			}
			if (npuTestResult.Arch != null && npuTestResult.Arch.Engines.Length > 0)
			{
				checks.Add(new NpuCheck("Cấu trúc nhân AI & Tập dữ liệu chuẩn", NpuCheckState.Info, npuTestResult.Arch.Engines + " · Hỗ trợ chuẩn: " + npuTestResult.Arch.Precision + " · Khung AI: " + npuTestResult.Arch.Frameworks));
			}
			string text2 = NpuCatalog.KmdModelText(dxAdapter.KmdModel, dxAdapter.IsNpu);
			if (text2.Length > 0)
			{
				checks.Add(new NpuCheck("Mô hình driver hạt nhân (MCDM)", NpuCheckState.Info, text2 + ((dxAdapter.DriverVersion != 0L) ? (" · build " + NpuCatalog.DriverVersionText(dxAdapter.DriverVersion)) : "")));
			}
			checks.Add(new NpuCheck("Bộ nhớ NPU được phép truy cập", NpuCheckState.Info, "Dùng chung RAM hệ thống tối đa " + NpuCatalog.Bytes(dxAdapter.SharedSystemMemory) + ((dxAdapter.DedicatedSystemMemory != 0) ? (" · dành riêng " + NpuCatalog.Bytes(dxAdapter.DedicatedSystemMemory)) : "") + ((dxAdapter.DedicatedMemory != 0) ? (" · bộ nhớ riêng " + NpuCatalog.Bytes(dxAdapter.DedicatedMemory)) : " · kiến trúc Unified Memory (chia sẻ trực tiếp RAM hệ thống)")));
		}
		ct.ThrowIfCancellationRequested();
		long num = dxAdapter?.Luid ?? npu.Luid;
		if (num != 0L)
		{
			NpuLoad(num);
		}
		progress?.Invoke(0.32, "Mở thiết bị DirectX 12 & kiểm tra hàng lệnh trên NPU...");
		if (dxAdapter == null)
		{
			checks.Add(new NpuCheck("Mở thiết bị DirectX 12 trên NPU", NpuCheckState.Skip, "Bỏ qua - DXCore không thấy NPU", critical: true));
		}
		else
		{
			ProbeD3D12AndDml(dxAdapter.Luid, npuTestResult, checks, progress, ct, flag, VendorRuntimeHint(tuple.Item1));
		}
		ct.ThrowIfCancellationRequested();
		if (!npuTestResult.D3D12Opened && npu.Working && (LevelZeroLogic.AppliesTo(tuple.Item1) || (tuple.Item1 == 0 && npu.LevelZeroRegistered)))
		{
			ProbeLevelZero(npu, npuTestResult, checks, progress, ct);
		}
		ct.ThrowIfCancellationRequested();
		progress?.Invoke(0.8, "Đọc bộ đếm tải NPU (Task Manager PDH)...");
		double? num2 = null;
		if (num != 0L)
		{
			for (int num3 = 0; num3 < 6; num3++)
			{
				if (ct.IsCancellationRequested)
				{
					break;
				}
				Thread.Sleep(70);
				double? num4 = NpuLoad(num);
				if (num4.HasValue)
				{
					num2 = num4;
					if (!npuTestResult.PeakLoadPercent.HasValue || num4.Value > npuTestResult.PeakLoadPercent.Value)
					{
						npuTestResult.PeakLoadPercent = num4.Value;
					}
				}
			}
		}
		checks.Add(num2.HasValue ? new NpuCheck("Bộ đếm tải NPU (Task Manager)", NpuCheckState.Pass, "Hoạt động tốt · Tải hiện tại: " + Math.Round(num2.Value).ToString(CultureInfo.InvariantCulture) + " %" + ((npuTestResult.PeakLoadPercent.HasValue && npuTestResult.PeakLoadPercent.Value > 0.0) ? (" (đỉnh trong bài kiểm tra: " + Math.Round(npuTestResult.PeakLoadPercent.Value) + " %)") : "")) : new NpuCheck("Bộ đếm tải NPU (Task Manager)", NpuCheckState.Warn, (Environment.OSVersion.Version.Build >= 26100) ? ("Chưa đọc được tải NPU: " + ((npu.Luid == 0L) ? "chưa ghép được NPU với bộ đếm GPU Engine (thiếu LUID từ DXCore)" : "bộ đếm GPU Engine chưa có engine của LUID NPU") + " - cập nhật driver NPU mới nhất") : "Windows chưa công bố tải NPU - cần Windows 11 24H2 và driver NPU mới để Task Manager hiện cột NPU"));
		ct.ThrowIfCancellationRequested();
		progress?.Invoke(0.88, "Kiểm tra thư viện Runtime AI trên hệ thống...");
		string detail = DetectAiRuntimes();
		checks.Add(new NpuCheck("Thư viện Runtime AI sẵn có trên Windows", NpuCheckState.Info, detail));
		progress?.Invoke(0.94, "Kiểm tra Windows & Studio Effects...");
		int build = Environment.OSVersion.Version.Build;
		List<NpuCheck> list3 = checks;
		NpuCheck item;
		if (build >= 26100)
		{
			item = new NpuCheck("Phiên bản Windows", NpuCheckState.Pass, "Windows 11 bản dựng " + build + " (24H2+) - hỗ trợ đầy đủ NPU (Task Manager, Windows ML, Copilot+)");
		}
		else
		{
			item = ((build >= 22000) ? new NpuCheck("Phiên bản Windows", NpuCheckState.Info, "Windows 11 bản dựng " + build + " - NPU dùng được; nâng lên 24H2 (build 26100+) sẽ mở khóa thêm tính năng AI mới") : new NpuCheck("Phiên bản Windows", NpuCheckState.Warn, "Windows 10 bản dựng " + build + " - NPU chỉ dùng được qua phần mềm riêng của hãng"));
		}
		list3.Add(item);
		bool flag2 = HasStudioEffects();
		checks.Add(new NpuCheck("Windows Studio Effects (Camera / Micro AI trên NPU)", (!flag2) ? NpuCheckState.Info : NpuCheckState.Pass, flag2 ? "Đang bật - xóa phông nền, giao tiếp ánh mắt (Eye Contact), tự đóng khung hình và lọc ồn AI chạy trực tiếp trên NPU" : "Không thấy - dòng máy hoặc webcam không đi kèm gói Studio Effects (không ảnh hưởng hiệu năng NPU)"));
		Finish(npuTestResult, sw, progress);
		return npuTestResult;
	}

	private static void Finish(NpuTestResult r, Stopwatch sw, Action<double, string> progress)
	{
		r.Seconds = sw.Elapsed.TotalSeconds;
		LastNpuTest = r;
		progress?.Invoke(1.0, "Xong");
	}

	private static string VendorRuntimeHint(int ven)
	{
		switch (ven)
		{
		case 32902:
			return "Intel OpenVINO (NPU plugin) — cài “Intel NPU Driver” mới nhất từ intel.com.";
		case 4130:
			return "AMD Ryzen AI Software (ONNX Runtime + Vitis AI) — cài “AMD Ryzen AI / IPU Driver” từ amd.com.";
		case 6091:
		case 19791:
		case 20803:
			return "Qualcomm AI Engine Direct (QNN / ONNX Runtime QNN) — cập nhật driver qua Windows Update / trang hãng máy.";
		default:
			return "runtime AI đi kèm driver của hãng.";
		}
	}

	private static void ProbeLevelZero(NpuDevice npu, NpuTestResult res, List<NpuCheck> C, Action<double, string> progress, CancellationToken ct)
	{
		string text = "";
		try
		{
			text = LevelZeroNpu.FindLoader(npu.LevelZeroDriverPath);
		}
		catch (Exception ex)
		{
			Diag.Silent("AI.Test.L0.Find", ex);
		}
		if (text.Length == 0)
		{
			if (npu.LevelZeroRegistered)
			{
				C.Add(new NpuCheck("Đo NPU qua Intel Level Zero (driver gốc)", NpuCheckState.Skip, "Bỏ qua - driver có đăng ký Level Zero nhưng không thấy ze_loader.dll (System32 / thư mục driver NPU)"));
			}
			return;
		}
		progress?.Invoke(0.6, "DirectX 12 không có trên NPU – đo trực tiếp qua Intel Level Zero (driver gốc)...");
		LevelZeroNpuResult levelZeroNpuResult;
		try
		{
			levelZeroNpuResult = LevelZeroNpu.Run(text, ct, 200, 67108864uL);
		}
		catch (Exception ex2)
		{
			Diag.Silent("AI.Test.L0", ex2);
			return;
		}
		res.LevelZero = levelZeroNpuResult;
		if (ct.IsCancellationRequested)
		{
			return;
		}
		if (!levelZeroNpuResult.Ok)
		{
			C.Add(new NpuCheck("Đo NPU qua Intel Level Zero (driver gốc)", npu.LevelZeroRegistered ? NpuCheckState.Warn : NpuCheckState.Skip, "Không đo được qua Level Zero: " + levelZeroNpuResult.Error + " · ze_loader " + levelZeroNpuResult.LoaderVersion + " (" + levelZeroNpuResult.LoaderPath + ")"));
			return;
		}
		CultureInfo invariantCulture = CultureInfo.InvariantCulture;
		res.DeviceInitMs = levelZeroNpuResult.InitMs;
		res.DispatchLatencyUs = levelZeroNpuResult.LatencyMeanUs;
		res.LatencyMedianUs = levelZeroNpuResult.LatencyMedianUs;
		res.LatencyP50Us = levelZeroNpuResult.LatencyMedianUs;
		res.LatencyP95Us = levelZeroNpuResult.LatencyP95Us;
		res.LatencyMinUs = levelZeroNpuResult.LatencyMinUs;
		res.LatencyMaxUs = levelZeroNpuResult.LatencyMaxUs;
		res.LatencyFailedRounds = levelZeroNpuResult.LatencyTimeouts;
		res.CommandRateOps = levelZeroNpuResult.CommandRateOps;
		if (levelZeroNpuResult.CopyOk)
		{
			res.MemoryAllocMb = levelZeroNpuResult.CopyMb;
			res.MemoryBandwidthGbs = levelZeroNpuResult.CopyH2DGbs;
		}
		double num = LevelZeroLogic.ClockMhz(levelZeroNpuResult.CoreClockRaw);
		C.Add(new NpuCheck("Đo NPU qua Intel Level Zero (driver gốc)", NpuCheckState.Pass, "Mở thành công " + ((levelZeroNpuResult.DeviceName.Length > 0) ? levelZeroNpuResult.DeviceName : "NPU") + " (ZE_DEVICE_TYPE_VPU, PCI " + levelZeroNpuResult.VendorId.ToString("X4", invariantCulture) + ":" + levelZeroNpuResult.DeviceId.ToString("X4", invariantCulture) + ") qua Level Zero API " + levelZeroNpuResult.ApiVersion + " · ze_loader " + levelZeroNpuResult.LoaderVersion + ((levelZeroNpuResult.LoaderPath.IndexOf("DriverStore", StringComparison.OrdinalIgnoreCase) >= 0) ? " (của gói driver NPU)" : " (Windows)") + ((levelZeroNpuResult.NumSlices != 0) ? (" · " + levelZeroNpuResult.NumSlices + " tile × " + levelZeroNpuResult.SubslicesPerSlice + " × " + levelZeroNpuResult.EusPerSubslice + " = " + levelZeroNpuResult.TotalEus + " khối tính") : "") + ((num > 0.0) ? string.Format(invariantCulture, " · xung {0:0} MHz", num) : "") + ((levelZeroNpuResult.MaxMemAllocSize != 0) ? (" · cấp phát tối đa " + NpuCatalog.Bytes(levelZeroNpuResult.MaxMemAllocSize)) : "") + ((levelZeroNpuResult.QueueGroups.Length > 0) ? (" · nhóm hàng lệnh " + levelZeroNpuResult.QueueGroups) : "") + string.Format(invariantCulture, " · khởi tạo {0:0.0} ms", levelZeroNpuResult.InitMs), critical: true)
		{
			Ms = levelZeroNpuResult.InitMs
		});
		InlineArray8<object> buffer = default;
		buffer[0] = levelZeroNpuResult.LatencySamples;
		buffer[1] = levelZeroNpuResult.LatencySamples + levelZeroNpuResult.LatencyTimeouts;
		buffer[2] = levelZeroNpuResult.LatencyMedianUs;
		buffer[3] = levelZeroNpuResult.LatencyMeanUs;
		buffer[4] = levelZeroNpuResult.LatencyP95Us;
		buffer[5] = levelZeroNpuResult.LatencyMinUs;
		buffer[6] = levelZeroNpuResult.LatencyMaxUs;
		buffer[7] = levelZeroNpuResult.CommandRateOps;
		C.Add(new NpuCheck("Hàng lệnh NPU qua Level Zero (độ trễ điều phối)", NpuCheckState.Pass, string.Format((IFormatProvider?)invariantCulture, "{0}/{1} vòng zeCommandQueueExecuteCommandLists + zeCommandQueueSynchronize hoàn tất: trung vị {2:0.0} µs · trung bình {3:0.0} µs · p95 {4:0.0} µs · min {5:0.0}–max {6:0.0} µs ({7:N0} lệnh/giây)", (ReadOnlySpan<object?>)buffer) + ((levelZeroNpuResult.LatencyTimeouts > 0) ? (" · " + levelZeroNpuResult.LatencyTimeouts + " vòng chờ quá 2 s (không tính)") : "")));
		string text2 = ((levelZeroNpuResult.MemoryCount == 0 || levelZeroNpuResult.MemoryTotalBytes == 0L) ? " · NPU không có bộ nhớ riêng (Level Zero không báo vùng nhớ thiết bị) – dùng chung RAM hệ thống" : (" · bộ nhớ thiết bị " + NpuCatalog.Bytes(levelZeroNpuResult.MemoryTotalBytes) + ((levelZeroNpuResult.MemoryName.Length > 0) ? (" (" + levelZeroNpuResult.MemoryName + ")") : "")));
		if (levelZeroNpuResult.CopyOk)
		{
			C.Add(new NpuCheck("Bộ nhớ NPU qua Level Zero (cấp phát & sao chép DMA)", NpuCheckState.Pass, string.Format(invariantCulture, "Cấp phát {0:0} MB host ×2 + {0:0} MB thiết bị (zeMemAllocHost / zeMemAllocDevice) · sao chép DMA trên hàng lệnh NPU: host→NPU {1:0.0} GB/s, NPU→host {2:0.0} GB/s · dữ liệu đọc lại khớp từng byte", levelZeroNpuResult.CopyMb, levelZeroNpuResult.CopyH2DGbs, levelZeroNpuResult.CopyD2HGbs) + text2));
		}
		else
		{
			C.Add(new NpuCheck("Bộ nhớ NPU qua Level Zero (cấp phát & sao chép DMA)", (levelZeroNpuResult.CopyH2DGbs > 0.0 && !levelZeroNpuResult.CopyVerified) ? NpuCheckState.Fail : NpuCheckState.Warn, ((levelZeroNpuResult.CopyNote.Length > 0) ? levelZeroNpuResult.CopyNote : "Không đo được sao chép bộ nhớ") + text2));
		}
		NpuCheckState? npuCheckState = LevelZeroLogic.D3D12StateAfterLevelZero(npu.D3D12UmdRegistered, levelZeroNpuResult.Ok);
		int num2 = C.FindIndex((NpuCheck c) => c.Title == "Mở thiết bị DirectX 12 trên NPU");
		if (npuCheckState.HasValue && num2 >= 0 && C[num2].State != NpuCheckState.Pass)
		{
			NpuCheck npuCheck = C[num2];
			C[num2] = new NpuCheck("Mở thiết bị DirectX 12 trên NPU", npuCheckState.Value, LevelZeroLogic.D3D12ByDesignText(npu.DriverVersion, npu.InfSection, res.D3D12OpenHr, levelZeroNpuResult.LatencyMedianUs, levelZeroNpuResult.CopyOk ? levelZeroNpuResult.CopyH2DGbs : 0.0))
			{
				Ms = npuCheck.Ms
			};
		}
	}

	internal static string D3D12OpenFailText(int hr, NpuDevice npu, int osBuild)
	{
		string text = "0x" + hr.ToString("X8", CultureInfo.InvariantCulture) + ((hr == -2005270524) ? " DXGI_ERROR_UNSUPPORTED" : "");
		string text2 = "D3D12CreateDevice từ chối (" + text + ") ở cả mức D3D_FEATURE_LEVEL_1_0_GENERIC và 1_0_CORE";
		string text3 = ((npu != null && npu.DriverVersion.Length > 0) ? ("driver " + npu.DriverVersion) : "driver NPU");
		string text4 = ((npu != null && npu.InfSection.Length > 0) ? (" (mục cài đặt " + npu.InfSection + ((npu.InfPath.Length > 0) ? (" trong " + npu.InfPath) : "") + ")") : "");
		if (npu != null && npu.D3D12UmdRegistered == false)
		{
			return text2 + ". Nguyên nhân: " + text3 + text4 + " KHÔNG đăng ký trình điều khiển DirectX 12 cho NPU (registry driver không có UserModeDriverName)" + ((osBuild >= 26100) ? (" — trên Windows 11 24H2 trở lên gói driver này không cài phần DirectX 12" + ((npu.InfSection.IndexOf("_w11_26100", StringComparison.OrdinalIgnoreCase) >= 0) ? " (chỉ mục cài cho Windows 11 22H2/23H2 mới có)" : "") + "; NPU được mở qua " + (npu.LevelZeroRegistered ? "Level Zero (OpenVINO / Windows ML)" : "runtime riêng của hãng / Windows ML")) : "") + ". Đây là thiết kế của driver, không phải lỗi phần cứng: cài lại driver hay dùng DirectX 12 Agility SDK đều không mở được DirectML trên NPU. Kỹ thuật viên: xác nhận NPU chạy bằng OpenVINO (benchmark_app -d NPU) hoặc ứng dụng Windows ML / AI Dev Gallery; chỉ khi bắt buộc cần DirectML trên NPU mới phải dùng bản driver của hãng có hỗ trợ DirectX 12 cho phiên bản Windows này";
		}
		if (npu != null && npu.D3D12UmdRegistered == true && hr == -2005270524)
		{
			return text2 + ". Driver NPU" + ((npu.DriverVersion.Length > 0) ? (" " + npu.DriverVersion) : "") + text4 + " CÓ đăng ký DirectX 12 nhưng không hỗ trợ mức tính năng ML/Compute" + ((osBuild < 26100) ? " (D3D_FEATURE_LEVEL_1_0_GENERIC cần Windows 11 24H2 trở lên)" : "") + ". Kỹ thuật viên: cập nhật driver NPU bản mới nhất từ trang hãng máy / hãng chip rồi chạy lại";
		}
		return text2 + ". Kỹ thuật viên: kiểm tra driver NPU có hỗ trợ DirectX 12 / DirectML (Device Manager > NPU > Driver) hoặc cập nhật driver bản mới nhất";
	}

	private static void ProbeD3D12AndDml(long luid, NpuTestResult res, List<NpuCheck> C, Action<double, string> progress, CancellationToken ct, bool vendorPathOk = false, string vendorHint = "")
	{
		nint factory = IntPtr.Zero;
		nint list = IntPtr.Zero;
		nint num = IntPtr.Zero;
		nint device = IntPtr.Zero;
		nint queue = IntPtr.Zero;
		nint dml = IntPtr.Zero;
		nint fence = IntPtr.Zero;
		nint alloc = IntPtr.Zero;
		nint list2 = IntPtr.Zero;
		nint resource = IntPtr.Zero;
		nint resource2 = IntPtr.Zero;
		try
		{
			try
			{
				num = OpenDxAdapter(luid, out factory, out list);
			}
			catch (Exception ex)
			{
				Diag.Silent("AI.Test.Open", ex);
			}
			if (num == IntPtr.Zero)
			{
				C.Add(new NpuCheck("Mở thiết bị DirectX 12 trên NPU", vendorPathOk ? NpuCheckState.Warn : NpuCheckState.Fail, "Không mở lại được adapter NPU trong DXCore" + (vendorPathOk ? (" — NPU vẫn dùng được qua " + vendorHint) : ""), !vendorPathOk));
				return;
			}
			Stopwatch stopwatch = Stopwatch.StartNew();
			Guid riid = IID_ID3D12Device;
			int num2 = -1;
			int num3 = 0;
			try
			{
				int[] array = new int[2] { 256, 4096 };
				foreach (int num4 in array)
				{
					num2 = D3D12CreateDevice(num, num4, ref riid, out device);
					if (num2 >= 0 && device != IntPtr.Zero)
					{
						num3 = num4;
						break;
					}
				}
			}
			catch (DllNotFoundException)
			{
				num2 = -2;
			}
			catch (EntryPointNotFoundException)
			{
				num2 = -2;
			}
			catch (Exception ex4)
			{
				Diag.Silent("AI.Test.D3D12", ex4);
			}
			double ms = (res.DeviceInitMs = stopwatch.Elapsed.TotalMilliseconds);
			res.D3D12OpenHr = num2;
			res.D3D12Opened = device != IntPtr.Zero;
			if (device == IntPtr.Zero)
			{
				C.Add(new NpuCheck("Mở thiết bị DirectX 12 trên NPU", vendorPathOk ? NpuCheckState.Warn : NpuCheckState.Fail, ((num2 == -2) ? "Máy không có DirectX 12 (d3d12.dll)" : D3D12OpenFailText(num2, res.Device, Environment.OSVersion.Version.Build)) + (vendorPathOk ? (". NPU vẫn dùng được qua " + vendorHint) : ""), !vendorPathOk)
				{
					Ms = ms
				});
				return;
			}
			C.Add(new NpuCheck("Mở thiết bị DirectX 12 trên NPU", NpuCheckState.Pass, "Mở thành công ở mức " + ((num3 == 256) ? "D3D_FEATURE_LEVEL_1_0_GENERIC (chuẩn NPU/AI chuyên dụng)" : "D3D_FEATURE_LEVEL_1_0_CORE (Compute Core)") + " trong " + ms.ToString("0.0", CultureInfo.InvariantCulture) + " ms", critical: true)
			{
				Ms = ms
			});
			progress?.Invoke(0.45, "Tạo hàng lệnh Compute & đo độ trễ điều phối phần cứng NPU...");
			try
			{
				QueueDesc desc = new QueueDesc
				{
					Type = 2,
					Priority = 0,
					Flags = 0,
					NodeMask = 0u
				};
				Guid riid2 = IID_ID3D12CommandQueue;
				int num5 = Slot<CreateQueueFn>(device, 8)(device, ref desc, ref riid2, out queue);
				if (num5 >= 0 && queue != IntPtr.Zero)
				{
					try
					{
						if (Slot<QueueGetFreqFn>(queue, 16)(queue, out var freq) >= 0 && freq != 0)
						{
							res.TimestampFreqMhz = (double)freq / 1000000.0;
						}
					}
					catch (Exception ex5)
					{
						Diag.Silent("AiHardware.Catch", ex5);
					}
					Guid riid3 = IID_ID3D12Fence;
					if (Slot<CreateFenceFn>(device, 36)(device, 0uL, 0, ref riid3, out fence) >= 0 && fence != IntPtr.Zero)
					{
						using ManualResetEvent manualResetEvent = new ManualResetEvent(initialState: false);
						nint hEvent = manualResetEvent.SafeWaitHandle.DangerousGetHandle();
						QueueSignalFn queueSignalFn = Slot<QueueSignalFn>(queue, 14);
						FenceGetCompletedFn fenceGetCompletedFn = Slot<FenceGetCompletedFn>(fence, 8);
						FenceSetEventFn fenceSetEventFn = Slot<FenceSetEventFn>(fence, 9);
						for (ulong num6 = 1uL; num6 <= 5 && queueSignalFn(queue, fence, num6) >= 0; num6++)
						{
							if (fenceGetCompletedFn(fence) < num6)
							{
								manualResetEvent.Reset();
								if (fenceSetEventFn(fence, num6, hEvent) >= 0)
								{
									manualResetEvent.WaitOne(50);
								}
							}
						}
						List<double> list3 = new List<double>(80);
						int num7 = 0;
						Stopwatch stopwatch2 = Stopwatch.StartNew();
						for (int j = 1; j <= 80; j++)
						{
							if (ct.IsCancellationRequested)
							{
								break;
							}
							ulong num8 = (ulong)(10 + j);
							Stopwatch stopwatch3 = Stopwatch.StartNew();
							if (queueSignalFn(queue, fence, num8) < 0)
							{
								num7++;
								break;
							}
							Stopwatch stopwatch4 = Stopwatch.StartNew();
							while (fenceGetCompletedFn(fence) < num8)
							{
								manualResetEvent.Reset();
								if (fenceSetEventFn(fence, num8, hEvent) < 0)
								{
									break;
								}
								manualResetEvent.WaitOne(20);
								if (stopwatch4.ElapsedMilliseconds > 100)
								{
									break;
								}
							}
							stopwatch3.Stop();
							if (fenceGetCompletedFn(fence) >= num8)
							{
								list3.Add(stopwatch3.Elapsed.TotalMilliseconds * 1000.0);
							}
							else
							{
								num7++;
							}
						}
						stopwatch2.Stop();
						if (list3.Count > 0)
						{
							NpuLatencyStats.Result result = NpuLatencyStats.Compute(list3);
							res.DispatchLatencyUs = result.Mean;
							res.LatencyMedianUs = result.Median;
							res.LatencyP50Us = result.P50;
							res.LatencyP95Us = result.P95;
							res.LatencyMinUs = result.Min;
							res.LatencyMaxUs = result.Max;
							res.LatencyFailedRounds = num7;
							res.CommandRateOps = ((stopwatch2.Elapsed.TotalSeconds > 0.0) ? ((double)list3.Count / stopwatch2.Elapsed.TotalSeconds) : 0.0);
						}
						else
						{
							res.LatencyFailedRounds = num7;
						}
					}
					string text;
					if (!(res.DispatchLatencyUs > 0.0))
					{
						text = "";
					}
					else
					{
						CultureInfo invariantCulture = CultureInfo.InvariantCulture;
						InlineArray6<object> buffer = default;
						buffer[0] = res.DispatchLatencyUs;
						buffer[1] = res.LatencyMedianUs;
						buffer[2] = res.LatencyP95Us;
						buffer[3] = res.LatencyMinUs;
						buffer[4] = res.LatencyMaxUs;
						buffer[5] = res.CommandRateOps;
						text = string.Format((IFormatProvider?)invariantCulture, " · Độ trễ phản hồi: {0:0.0} µs/lệnh (trung bình) · trung vị {1:0.0} µs · p95 {2:0.0} µs · min {3:0.0}–max {4:0.0} µs ({5:N0} lệnh/giây)", (ReadOnlySpan<object?>)buffer);
					}
					string text2 = text;
					if (res.LatencyFailedRounds > 0)
					{
						text2 = text2 + " · " + res.LatencyFailedRounds + " vòng chờ quá 100ms (không tính vào trung bình)";
					}
					string text3 = ((res.TimestampFreqMhz > 0.0) ? string.Format(CultureInfo.InvariantCulture, " · Xung đồng hồ hàng lệnh: {0:0.#} MHz", res.TimestampFreqMhz) : "");
					NpuCheckState npuCheckState = ((res.DispatchLatencyUs <= 0.0 && res.LatencyFailedRounds > 0) ? NpuCheckState.Warn : NpuCheckState.Pass);
					string text4 = ((npuCheckState == NpuCheckState.Warn) ? "Không đo được độ trễ — mọi vòng chờ đều quá 100ms (hàng lệnh phản hồi chậm / driver treo)" : "Hoạt động ổn định");
					C.Add(new NpuCheck("Hàng lệnh tính toán (Compute Queue & Fence)", npuCheckState, text4 + text2 + text3));
				}
				else
				{
					C.Add(new NpuCheck("Hàng lệnh tính toán (Compute Queue)", NpuCheckState.Warn, "Không tạo được (0x" + num5.ToString("X8", CultureInfo.InvariantCulture) + ") - một số phần mềm AI có thể không gửi việc được cho NPU"));
				}
			}
			catch (Exception ex6)
			{
				Diag.Silent("AI.Test.Queue", ex6);
				C.Add(new NpuCheck("Hàng lệnh tính toán (Compute Queue)", NpuCheckState.Skip, "Bỏ qua: " + Diag.Reason(ex6)));
			}
			progress?.Invoke(0.56, "Kiểm tra cấp phát bộ nhớ Tensor & thực thi lệnh trên NPU...");
			try
			{
				D3D12HeapProperties heapProps = new D3D12HeapProperties
				{
					Type = 1,
					CPUPageProperty = 0,
					MemoryPoolPreference = 0,
					CreationNodeMask = 1u,
					VisibleNodeMask = 1u
				};
				D3D12ResourceDesc desc2 = new D3D12ResourceDesc
				{
					Dimension = 1,
					Alignment = 0uL,
					Width = 8388608uL,
					Height = 1u,
					DepthOrArraySize = 1,
					MipLevels = 1,
					Format = 0u,
					SampleCount = 1u,
					SampleQuality = 0u,
					Layout = 1,
					Flags = 4
				};
				Guid riid4 = IID_ID3D12Resource;
				CreateCommittedResFn createCommittedResFn = Slot<CreateCommittedResFn>(device, 27);
				int num9 = createCommittedResFn(device, ref heapProps, 0, ref desc2, 0, IntPtr.Zero, ref riid4, out resource);
				int num10 = createCommittedResFn(device, ref heapProps, 0, ref desc2, 0, IntPtr.Zero, ref riid4, out resource2);
				if (num9 >= 0 && resource != IntPtr.Zero && num10 >= 0 && resource2 != IntPtr.Zero)
				{
					res.MemoryAllocMb = 16.0;
					Guid riid5 = IID_ID3D12CommandAllocator;
					Guid riid6 = IID_ID3D12GraphicsCommandList;
					if (queue != IntPtr.Zero && fence != IntPtr.Zero && Slot<CreateAllocFn>(device, 9)(device, 2, ref riid5, out alloc) >= 0 && alloc != IntPtr.Zero && Slot<CreateCmdListFn>(device, 12)(device, 0u, 2, alloc, IntPtr.Zero, ref riid6, out list2) >= 0 && list2 != IntPtr.Zero)
					{
						CmdListCopyBufferFn cmdListCopyBufferFn = Slot<CmdListCopyBufferFn>(list2, 15);
						CmdListCloseFn cmdListCloseFn = Slot<CmdListCloseFn>(list2, 9);
						CmdListResetFn cmdListResetFn = Slot<CmdListResetFn>(list2, 10);
						CmdAllocResetFn cmdAllocResetFn = Slot<CmdAllocResetFn>(alloc, 8);
						QueueExecFn queueExecFn = Slot<QueueExecFn>(queue, 10);
						QueueSignalFn queueSignalFn2 = Slot<QueueSignalFn>(queue, 14);
						FenceGetCompletedFn fenceGetCompletedFn2 = Slot<FenceGetCompletedFn>(fence, 8);
						FenceSetEventFn fenceSetEventFn2 = Slot<FenceSetEventFn>(fence, 9);
						using ManualResetEvent manualResetEvent2 = new ManualResetEvent(initialState: false);
						nint hEvent2 = manualResetEvent2.SafeWaitHandle.DangerousGetHandle();
						Stopwatch stopwatch5 = Stopwatch.StartNew();
						int num11 = 0;
						for (int k = 0; k < 16; k++)
						{
							if (ct.IsCancellationRequested)
							{
								break;
							}
							if (k > 0)
							{
								cmdAllocResetFn(alloc);
								cmdListResetFn(list2, alloc, IntPtr.Zero);
							}
							for (int l = 0; l < 4; l++)
							{
								cmdListCopyBufferFn(list2, resource2, 0uL, resource, 0uL, 8388608uL);
							}
							if (cmdListCloseFn(list2) < 0)
							{
								break;
							}
							nint cmdList = list2;
							queueExecFn(queue, 1u, ref cmdList);
							ulong num12 = (ulong)(200 + k);
							if (queueSignalFn2(queue, fence, num12) < 0)
							{
								break;
							}
							if (fenceGetCompletedFn2(fence) < num12)
							{
								manualResetEvent2.Reset();
								if (fenceSetEventFn2(fence, num12, hEvent2) >= 0)
								{
									manualResetEvent2.WaitOne(100);
								}
							}
							num11++;
						}
						stopwatch5.Stop();
						if (num11 > 0 && stopwatch5.Elapsed.TotalSeconds > 0.0001)
						{
							double num13 = (double)num11 * 4.0 * 8388608.0 / 1073741824.0;
							res.MemoryBandwidthGbs = num13 / stopwatch5.Elapsed.TotalSeconds;
						}
					}
					double? num14 = NpuLoad(luid);
					if (num14.HasValue)
					{
						res.PeakLoadPercent = num14.Value;
					}
					C.Add(new NpuCheck("Cấp phát bộ nhớ Tensor & Thực thi DMA trên NPU", NpuCheckState.Pass, "Đã cấp phát thử nghiệm 16 MB bộ đệm Tensor (UAV Default Heap) thành công" + ((res.MemoryBandwidthGbs > 0.0) ? string.Format(CultureInfo.InvariantCulture, " · Tốc độ truyền tải hàng lệnh: {0:0.0} GB/s", res.MemoryBandwidthGbs) : "")));
				}
				else
				{
					C.Add(new NpuCheck("Cấp phát bộ nhớ Tensor D3D12", NpuCheckState.Info, "NPU quản lý bộ nhớ Tensor trực tiếp qua trình biên dịch đồ thị DirectML / MCDM"));
				}
			}
			catch (Exception ex7)
			{
				Diag.Silent("AI.Test.Mem", ex7);
			}
			progress?.Invoke(0.68, "Mở DirectML & truy vấn tập kiểu dữ liệu Tensor trên NPU...");
			string text5 = SystemDirectMlVersion();
			nint handle = IntPtr.Zero;
			try
			{
				if (!NativeLibrary.TryLoad("DirectML.dll", typeof(AiHardware).Assembly, DllImportSearchPath.System32, out handle) || !NativeLibrary.TryGetExport(handle, "DMLCreateDevice", out var address))
				{
					C.Add(new NpuCheck("DirectML trên NPU", NpuCheckState.Info, "Windows không kèm DirectML.dll - phần mềm AI sẽ dùng bản DirectML / ONNX Runtime đi kèm của chúng"));
					return;
				}
				Guid riid7 = IID_IDMLDevice;
				int num15 = Marshal.GetDelegateForFunctionPointer<DmlCreateFn>(address)(device, 0, ref riid7, out dml);
				if (num15 < 0 || dml == IntPtr.Zero)
				{
					if (res.Arch != null && res.Arch.Precision.Length > 0)
					{
						res.SupportedDataTypes = res.Arch.Precision;
					}
					C.Add(new NpuCheck("DirectML trên NPU", NpuCheckState.Info, "DirectML tích hợp sẵn của Windows" + ((text5.Length > 0) ? (" (" + text5 + ")") : "") + " chưa mở trực tiếp (0x" + num15.ToString("X8", CultureInfo.InvariantCulture) + ") - bình thường: các ứng dụng AI dùng NPU tự kèm gói DirectML ≥ 1.13 / ONNX Runtime / OpenVINO riêng"));
					return;
				}
				int num16 = DmlMaxFeatureLevel(dml);
				res.DmlFeatureLevel = ((num16 > 0) ? NpuCatalog.DmlLevelText(num16) : "");
				C.Add(new NpuCheck("DirectML trên NPU", NpuCheckState.Pass, "Mở thành công" + ((res.DmlFeatureLevel.Length > 0) ? (", mức tính năng DirectML " + res.DmlFeatureLevel) : "") + ((text5.Length > 0) ? (" · DirectML.dll " + text5) : "")));
				string text6 = QueryDmlTensorDataTypes(dml);
				if (text6.Length > 0)
				{
					res.SupportedDataTypes = text6;
					C.Add(new NpuCheck("Tập kiểu dữ liệu Tensor phần cứng (DirectML)", NpuCheckState.Pass, "Silicon NPU hỗ trợ trực tiếp: " + text6));
				}
				progress?.Invoke(0.76, "Chạy nhân ma trận DirectML & đối chiếu CPU...");
				ProbeDmlMatMul(dml, device, queue, res, C, ct);
			}
			catch (Exception ex8)
			{
				Diag.Silent("AI.Test.DML", ex8);
				C.Add(new NpuCheck("DirectML trên NPU", NpuCheckState.Skip, "Bỏ qua: " + Diag.Reason(ex8)));
			}
		}
		finally
		{
			Release(list2);
			Release(alloc);
			Release(resource2);
			Release(resource);
			Release(fence);
			Release(dml);
			Release(queue);
			Release(device);
			Release(num);
			Release(list);
			Release(factory);
		}
	}

	internal static int DmlMaxFeatureLevel(nint dml)
	{
		int[] dmlLevels = NpuCatalog.DmlLevels;
		nint num = Marshal.AllocHGlobal(dmlLevels.Length * 4);
		nint num2 = Marshal.AllocHGlobal(16);
		nint num3 = Marshal.AllocHGlobal(4);
		try
		{
			for (int i = 0; i < dmlLevels.Length; i++)
			{
				Marshal.WriteInt32(num, i * 4, dmlLevels[i]);
			}
			Marshal.WriteInt64(num2, 0, 0L);
			Marshal.WriteInt32(num2, 0, dmlLevels.Length);
			Marshal.WriteIntPtr(num2, (IntPtr.Size == 8) ? 8 : 4, num);
			Marshal.WriteInt32(num3, 0, 0);
			return (Slot<DmlCheckFn>(dml, 7)(dml, 1, (IntPtr.Size == 8) ? 16u : 8u, num2, 4u, num3) >= 0) ? Marshal.ReadInt32(num3) : 0;
		}
		catch (Exception ex)
		{
			Diag.Silent("AI.Test.DmlFl", ex);
			return 0;
		}
		finally
		{
			Marshal.FreeHGlobal(num);
			Marshal.FreeHGlobal(num2);
			Marshal.FreeHGlobal(num3);
		}
	}

	internal static string QueryDmlTensorDataTypes(nint dml)
	{
		if (dml == IntPtr.Zero)
		{
			return "";
		}
		List<string> list = new List<string>();
		nint num = Marshal.AllocHGlobal(4);
		nint num2 = Marshal.AllocHGlobal(4);
		try
		{
			DmlCheckFn dmlCheckFn = Slot<DmlCheckFn>(dml, 7);
			(int, string)[] array = new (int, string)[9]
			{
				(2, "FP16"),
				(8, "INT8"),
				(5, "UINT8"),
				(13, "INT4"),
				(12, "UINT4"),
				(1, "FP32"),
				(6, "INT32"),
				(7, "INT16"),
				(9, "FP64")
			};
			for (int i = 0; i < array.Length; i++)
			{
				(int, string) tuple = array[i];
				Marshal.WriteInt32(num, 0, tuple.Item1);
				Marshal.WriteInt32(num2, 0, 0);
				if (dmlCheckFn(dml, 0, 4u, num, 4u, num2) >= 0 && Marshal.ReadByte(num2) != 0)
				{
					list.Add(tuple.Item2);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AI.Test.DmlTypes", ex);
		}
		finally
		{
			Marshal.FreeHGlobal(num);
			Marshal.FreeHGlobal(num2);
		}
		return string.Join(" · ", list);
	}

	private static nint DmlCreateBuffer(nint dev, int heapType, int initialState, ulong sizeBytes, int flags)
	{
		D3D12HeapProperties heapProps = new D3D12HeapProperties
		{
			Type = heapType,
			CPUPageProperty = 0,
			MemoryPoolPreference = 0,
			CreationNodeMask = 1u,
			VisibleNodeMask = 1u
		};
		D3D12ResourceDesc desc = new D3D12ResourceDesc
		{
			Dimension = 1,
			Alignment = 0uL,
			Width = sizeBytes,
			Height = 1u,
			DepthOrArraySize = 1,
			MipLevels = 1,
			Format = 0u,
			SampleCount = 1u,
			SampleQuality = 0u,
			Layout = 1,
			Flags = flags
		};
		Guid riid = IID_ID3D12Resource;
		nint resource = IntPtr.Zero;
		if (Slot<CreateCommittedResFn>(dev, 27)(dev, ref heapProps, 0, ref desc, initialState, IntPtr.Zero, ref riid, out resource) < 0)
		{
			return IntPtr.Zero;
		}
		return resource;
	}

	private static bool DmlSignalAndWait(nint queue, nint fence, ulong value, int timeoutMs)
	{
		try
		{
			if (Slot<QueueSignalFn>(queue, 14)(queue, fence, value) < 0)
			{
				return false;
			}
			if (Slot<FenceGetCompletedFn>(fence, 8)(fence) >= value)
			{
				return true;
			}
			using ManualResetEvent manualResetEvent = new ManualResetEvent(initialState: false);
			nint hEvent = manualResetEvent.SafeWaitHandle.DangerousGetHandle();
			FenceSetEventFn fenceSetEventFn = Slot<FenceSetEventFn>(fence, 9);
			FenceGetCompletedFn fenceGetCompletedFn = Slot<FenceGetCompletedFn>(fence, 8);
			Stopwatch stopwatch = Stopwatch.StartNew();
			while (fenceGetCompletedFn(fence) < value)
			{
				manualResetEvent.Reset();
				if (fenceSetEventFn(fence, value, hEvent) < 0)
				{
					return false;
				}
				manualResetEvent.WaitOne(20);
				if (stopwatch.ElapsedMilliseconds > timeoutMs)
				{
					return false;
				}
			}
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("AI.Test.MatMul.Fence", ex);
			return false;
		}
	}

	private static bool DmlExecuteAndWait(nint queue, nint fence, nint list, ulong fenceValue, int timeoutMs)
	{
		nint cmdList = list;
		Slot<QueueExecFn>(queue, 10)(queue, 1u, ref cmdList);
		return DmlSignalAndWait(queue, fence, fenceValue, timeoutMs);
	}

	private static bool DmlBindingPropsSane(DmlMatMulCore.DmlBindingProperties p)
	{
		if (p.RequiredDescriptorCount != 0 && p.RequiredDescriptorCount <= 1048576 && p.TemporaryResourceSize <= 1073741824)
		{
			return p.PersistentResourceSize <= 1073741824;
		}
		return false;
	}

	private static bool DmlUploadFloats(nint uploadBuffer, float[] data)
	{
		nint data2 = IntPtr.Zero;
		if (Slot<ResourceMapFn>(uploadBuffer, 8)(uploadBuffer, 0u, IntPtr.Zero, out data2) < 0 || data2 == IntPtr.Zero)
		{
			return false;
		}
		try
		{
			Marshal.Copy(data, 0, data2, data.Length);
		}
		finally
		{
			Slot<ResourceUnmapFn>(uploadBuffer, 9)(uploadBuffer, 0u, IntPtr.Zero);
		}
		return true;
	}

	private static void ProbeDmlMatMul(nint dml, nint dev, nint queue, NpuTestResult res, List<NpuCheck> C, CancellationToken ct)
	{
		if (ct.IsCancellationRequested)
		{
			return;
		}
		if (queue == IntPtr.Zero)
		{
			DmlMatMulCore.AddDmlSkipText(C, "Bỏ qua - cần hàng lệnh Compute (bước tạo queue trước đó thất bại)");
			return;
		}
		if (!DmlMatMulCore.DmlMatMulIidsReady)
		{
			DmlMatMulCore.AddDmlSkipText(C, "Bỏ qua - IID DirectML/D3D12 chưa sẵn sàng (guard DmlMatMulIidsReady = false — chỉ xảy ra nếu IID bị xóa khỏi code). Chưa gọi bất kỳ lệnh COM MatMul nào.");
			return;
		}
		ulong num = 65536uL;
		ulong num2 = 65536uL;
		ulong num3 = 65536uL;
		ulong num4 = 65536uL;
		nint op = IntPtr.Zero;
		nint compiled = IntPtr.Zero;
		nint init = IntPtr.Zero;
		nint recorder = IntPtr.Zero;
		nint alloc = IntPtr.Zero;
		nint list = IntPtr.Zero;
		nint fence = IntPtr.Zero;
		nint heap = IntPtr.Zero;
		nint table = IntPtr.Zero;
		nint table2 = IntPtr.Zero;
		nint num5 = IntPtr.Zero;
		nint num6 = IntPtr.Zero;
		nint num7 = IntPtr.Zero;
		nint num8 = IntPtr.Zero;
		nint num9 = IntPtr.Zero;
		nint num10 = IntPtr.Zero;
		nint num11 = IntPtr.Zero;
		nint num12 = IntPtr.Zero;
		nint num13 = IntPtr.Zero;
		nint num14 = IntPtr.Zero;
		List<GCHandle> pins = new List<GCHandle>();
		try
		{
			float[] array = new float[16384];
			float[] array2 = new float[16384];
			float[] array3 = new float[16384];
			float[] array4 = new float[16384];
			float[] array5 = new float[16384];
			DmlMatMulCore.MatMulFillInputs(array, array2, array3, 128, 128, 128);
			DmlMatMulCore.CpuGemm(array, array2, array3, array4, 128, 128, 128, 1f, 1f);
			if (ct.IsCancellationRequested)
			{
				return;
			}
			Func<object, nint> func = (object o) =>
			{
				GCHandle item = GCHandle.Alloc(o, GCHandleType.Pinned);
				pins.Add(item);
				return item.AddrOfPinnedObject();
			};
			uint[] arg = new uint[2] { 128u, 128u };
			uint[] arg2 = new uint[2] { 128u, 128u };
			uint[] arg3 = new uint[2] { 128u, 128u };
			uint[] arg4 = new uint[2] { 128u, 128u };
			nint sizes = func(arg);
			nint sizes2 = func(arg2);
			nint sizes3 = func(arg3);
			nint sizes4 = func(arg4);
			DmlMatMulCore.DmlBufferTensorDesc dmlBufferTensorDesc = new DmlMatMulCore.DmlBufferTensorDesc
			{
				DataType = 1,
				Flags = 0,
				DimensionCount = 2u,
				Sizes = sizes,
				Strides = IntPtr.Zero,
				TotalTensorSizeInBytes = num,
				GuaranteedBaseOffsetAlignment = 0u
			};
			DmlMatMulCore.DmlBufferTensorDesc dmlBufferTensorDesc2 = new DmlMatMulCore.DmlBufferTensorDesc
			{
				DataType = 1,
				Flags = 0,
				DimensionCount = 2u,
				Sizes = sizes2,
				Strides = IntPtr.Zero,
				TotalTensorSizeInBytes = num2,
				GuaranteedBaseOffsetAlignment = 0u
			};
			DmlMatMulCore.DmlBufferTensorDesc dmlBufferTensorDesc3 = new DmlMatMulCore.DmlBufferTensorDesc
			{
				DataType = 1,
				Flags = 0,
				DimensionCount = 2u,
				Sizes = sizes3,
				Strides = IntPtr.Zero,
				TotalTensorSizeInBytes = num3,
				GuaranteedBaseOffsetAlignment = 0u
			};
			DmlMatMulCore.DmlBufferTensorDesc dmlBufferTensorDesc4 = new DmlMatMulCore.DmlBufferTensorDesc
			{
				DataType = 1,
				Flags = 0,
				DimensionCount = 2u,
				Sizes = sizes4,
				Strides = IntPtr.Zero,
				TotalTensorSizeInBytes = num4,
				GuaranteedBaseOffsetAlignment = 0u
			};
			nint desc = func(dmlBufferTensorDesc);
			nint desc2 = func(dmlBufferTensorDesc2);
			nint desc3 = func(dmlBufferTensorDesc3);
			nint desc4 = func(dmlBufferTensorDesc4);
			DmlMatMulCore.DmlTensorDesc dmlTensorDesc = new DmlMatMulCore.DmlTensorDesc
			{
				Type = 1,
				Desc = desc
			};
			DmlMatMulCore.DmlTensorDesc dmlTensorDesc2 = new DmlMatMulCore.DmlTensorDesc
			{
				Type = 1,
				Desc = desc2
			};
			DmlMatMulCore.DmlTensorDesc dmlTensorDesc3 = new DmlMatMulCore.DmlTensorDesc
			{
				Type = 1,
				Desc = desc3
			};
			DmlMatMulCore.DmlTensorDesc dmlTensorDesc4 = new DmlMatMulCore.DmlTensorDesc
			{
				Type = 1,
				Desc = desc4
			};
			nint aTensor = func(dmlTensorDesc);
			nint bTensor = func(dmlTensorDesc2);
			nint cTensor = func(dmlTensorDesc3);
			nint outputTensor = func(dmlTensorDesc4);
			DmlMatMulCore.DmlGemmOperatorDesc dmlGemmOperatorDesc = new DmlMatMulCore.DmlGemmOperatorDesc
			{
				ATensor = aTensor,
				BTensor = bTensor,
				CTensor = cTensor,
				OutputTensor = outputTensor,
				TransA = 0,
				TransB = 0,
				Alpha = 1f,
				Beta = 1f,
				FusedActivation = IntPtr.Zero
			};
			nint desc5 = func(dmlGemmOperatorDesc);
			DmlMatMulCore.DmlOperatorDesc desc6 = new DmlMatMulCore.DmlOperatorDesc
			{
				Type = 54,
				Desc = desc5
			};
			Guid riid = DmlMatMulCore.IID_IDMLOperator;
			int num15 = Slot<DmlCreateOperatorFn>(dml, 8)(dml, ref desc6, ref riid, out op);
			if (num15 < 0 || op == IntPtr.Zero)
			{
				DmlMatMulCore.AddDmlSkip(C, "IDMLDevice::CreateOperator(GEMM)", num15);
				return;
			}
			Guid riid2 = DmlMatMulCore.IID_IDMLCompiledOperator;
			num15 = Slot<DmlCompileOperatorFn>(dml, 9)(dml, op, 0, ref riid2, out compiled);
			if (num15 < 0 || compiled == IntPtr.Zero)
			{
				DmlMatMulCore.AddDmlSkip(C, "IDMLDevice::CompileOperator", num15);
				return;
			}
			Guid riid3 = DmlMatMulCore.IID_IDMLOperatorInitializer;
			nint ops = compiled;
			num15 = Slot<DmlCreateOperatorInitializerFn>(dml, 10)(dml, 1u, ref ops, ref riid3, out init);
			if (num15 < 0 || init == IntPtr.Zero)
			{
				DmlMatMulCore.AddDmlSkip(C, "IDMLDevice::CreateOperatorInitializer", num15);
				return;
			}
			Guid riid4 = DmlMatMulCore.IID_IDMLCommandRecorder;
			num15 = Slot<DmlCreateCommandRecorderFn>(dml, 11)(dml, ref riid4, out recorder);
			if (num15 < 0 || recorder == IntPtr.Zero)
			{
				DmlMatMulCore.AddDmlSkip(C, "IDMLDevice::CreateCommandRecorder", num15);
				return;
			}
			DmlMatMulCore.DmlBindingProperties p = Slot<DmlGetBindingPropertiesFn>(init, 8)(init);
			DmlMatMulCore.DmlBindingProperties p2 = Slot<DmlGetBindingPropertiesFn>(compiled, 8)(compiled);
			if (!DmlBindingPropsSane(p) || !DmlBindingPropsSane(p2))
			{
				DmlMatMulCore.AddDmlSkipText(C, "Bỏ qua - IDMLDispatchable::GetBindingProperties trả giá trị không hợp lệ (init: desc=" + p.RequiredDescriptorCount + " temp=" + p.TemporaryResourceSize + "; exec: desc=" + p2.RequiredDescriptorCount + " temp=" + p2.TemporaryResourceSize + " persist=" + p2.PersistentResourceSize + ") — dừng để tránh cấp phát sai");
				return;
			}
			Guid riid5 = IID_ID3D12CommandAllocator;
			num15 = Slot<CreateAllocFn>(dev, 9)(dev, 2, ref riid5, out alloc);
			if (num15 < 0 || alloc == IntPtr.Zero)
			{
				DmlMatMulCore.AddDmlSkip(C, "ID3D12Device::CreateCommandAllocator", num15);
				return;
			}
			Guid riid6 = IID_ID3D12GraphicsCommandList;
			num15 = Slot<CreateCmdListFn>(dev, 12)(dev, 0u, 2, alloc, IntPtr.Zero, ref riid6, out list);
			if (num15 < 0 || list == IntPtr.Zero)
			{
				DmlMatMulCore.AddDmlSkip(C, "ID3D12Device::CreateCommandList", num15);
				return;
			}
			Guid riid7 = IID_ID3D12Fence;
			num15 = Slot<CreateFenceFn>(dev, 36)(dev, 0uL, 0, ref riid7, out fence);
			if (num15 < 0 || fence == IntPtr.Zero)
			{
				DmlMatMulCore.AddDmlSkip(C, "ID3D12Device::CreateFence", num15);
				return;
			}
			uint numDescriptors = Math.Max(p.RequiredDescriptorCount, p2.RequiredDescriptorCount);
			DmlMatMulCore.D3D12DescriptorHeapDesc desc7 = new DmlMatMulCore.D3D12DescriptorHeapDesc
			{
				Type = 0,
				NumDescriptors = numDescriptors,
				Flags = 1,
				NodeMask = 0u
			};
			Guid riid8 = DmlMatMulCore.IID_ID3D12DescriptorHeap;
			num15 = Slot<D3D12CreateDescriptorHeapFn>(dev, 14)(dev, ref desc7, ref riid8, out heap);
			if (num15 < 0 || heap == IntPtr.Zero)
			{
				DmlMatMulCore.AddDmlSkip(C, "ID3D12Device::CreateDescriptorHeap", num15);
				return;
			}
			ulong cpuHandle = Slot<D3D12HeapGetCpuHandleFn>(heap, 9)(heap);
			ulong gpuHandle = Slot<D3D12HeapGetGpuHandleFn>(heap, 10)(heap);
			num5 = DmlCreateBuffer(dev, 1, 0, num, 4);
			num6 = DmlCreateBuffer(dev, 1, 0, num2, 4);
			num7 = DmlCreateBuffer(dev, 1, 0, num3, 4);
			num8 = DmlCreateBuffer(dev, 1, 0, num4, 4);
			ulong num16 = Math.Max(p.TemporaryResourceSize, p2.TemporaryResourceSize);
			ulong persistentResourceSize = p2.PersistentResourceSize;
			if (num16 != 0)
			{
				num13 = DmlCreateBuffer(dev, 1, 0, num16, 4);
			}
			if (persistentResourceSize != 0)
			{
				num14 = DmlCreateBuffer(dev, 1, 0, persistentResourceSize, 4);
			}
			num9 = DmlCreateBuffer(dev, 2, 2755, num, 0);
			num10 = DmlCreateBuffer(dev, 2, 2755, num2, 0);
			num11 = DmlCreateBuffer(dev, 2, 2755, num3, 0);
			num12 = DmlCreateBuffer(dev, 3, 1024, num4, 0);
			if (num5 == IntPtr.Zero || num6 == IntPtr.Zero || num7 == IntPtr.Zero || num8 == IntPtr.Zero || num9 == IntPtr.Zero || num10 == IntPtr.Zero || num11 == IntPtr.Zero || num12 == IntPtr.Zero || (num16 != 0 && num13 == IntPtr.Zero) || (persistentResourceSize != 0 && num14 == IntPtr.Zero))
			{
				DmlMatMulCore.AddDmlSkipText(C, "Bỏ qua - không cấp phát được buffer D3D12 cho MatMul (CreateCommittedResource thất bại)");
				return;
			}
			if (!DmlUploadFloats(num9, array) || !DmlUploadFloats(num10, array2) || !DmlUploadFloats(num11, array3))
			{
				DmlMatMulCore.AddDmlSkipText(C, "Bỏ qua - không ghi được input lên UPLOAD buffer (ID3D12Resource::Map thất bại)");
				return;
			}
			Slot<CmdAllocResetFn>(alloc, 8)(alloc);
			Slot<CmdListResetFn>(list, 10)(list, alloc, IntPtr.Zero);
			CmdListCopyBufferFn cmdListCopyBufferFn = Slot<CmdListCopyBufferFn>(list, 15);
			cmdListCopyBufferFn(list, num5, 0uL, num9, 0uL, num);
			cmdListCopyBufferFn(list, num6, 0uL, num10, 0uL, num2);
			cmdListCopyBufferFn(list, num7, 0uL, num11, 0uL, num3);
			if (Slot<CmdListCloseFn>(list, 9)(list) < 0)
			{
				DmlMatMulCore.AddDmlSkipText(C, "Bỏ qua - ID3D12GraphicsCommandList::Close thất bại (upload)");
			}
			else if (!DmlExecuteAndWait(queue, fence, list, 1uL, 5000))
			{
				DmlMatMulCore.AddDmlSkipText(C, "Bỏ qua - hết thời gian chờ GPU ở bước upload input (fence không tới trong 5000 ms)");
			}
			else
			{
				if (ct.IsCancellationRequested)
				{
					return;
				}
				DmlMatMulCore.DmlBindingTableDesc desc8 = new DmlMatMulCore.DmlBindingTableDesc
				{
					Dispatchable = init,
					CpuHandle = cpuHandle,
					GpuHandle = gpuHandle,
					SizeInDescriptors = p.RequiredDescriptorCount
				};
				Guid riid9 = DmlMatMulCore.IID_IDMLBindingTable;
				num15 = Slot<DmlCreateBindingTableFn>(dml, 12)(dml, ref desc8, ref riid9, out table);
				if (num15 < 0 || table == IntPtr.Zero)
				{
					DmlMatMulCore.AddDmlSkip(C, "IDMLDevice::CreateBindingTable (initializer)", num15);
					return;
				}
				if (persistentResourceSize != 0)
				{
					DmlMatMulCore.DmlBufferBinding dmlBufferBinding = new DmlMatMulCore.DmlBufferBinding
					{
						Buffer = num14,
						Offset = 0uL,
						SizeInBytes = persistentResourceSize
					};
					DmlMatMulCore.DmlBindingDesc bindings = new DmlMatMulCore.DmlBindingDesc
					{
						Type = 1,
						Desc = func(dmlBufferBinding)
					};
					Slot<DmlBindOutputsFn>(table, 9)(table, 1u, ref bindings);
				}
				if (p.TemporaryResourceSize != 0)
				{
					DmlMatMulCore.DmlBufferBinding dmlBufferBinding2 = new DmlMatMulCore.DmlBufferBinding
					{
						Buffer = num13,
						Offset = 0uL,
						SizeInBytes = p.TemporaryResourceSize
					};
					DmlMatMulCore.DmlBindingDesc binding = new DmlMatMulCore.DmlBindingDesc
					{
						Type = 1,
						Desc = func(dmlBufferBinding2)
					};
					Slot<DmlBindTempFn>(table, 10)(table, ref binding);
				}
				else
				{
					DmlMatMulCore.DmlBindingDesc binding2 = new DmlMatMulCore.DmlBindingDesc
					{
						Type = 0,
						Desc = IntPtr.Zero
					};
					Slot<DmlBindTempFn>(table, 10)(table, ref binding2);
				}
				Slot<CmdAllocResetFn>(alloc, 8)(alloc);
				Slot<CmdListResetFn>(list, 10)(list, alloc, IntPtr.Zero);
				Slot<CmdListSetDescriptorHeapsFn>(list, 28)(list, 1u, ref heap);
				Slot<DmlRecordDispatchFn>(recorder, 8)(recorder, list, init, table);
				if (Slot<CmdListCloseFn>(list, 9)(list) < 0)
				{
					DmlMatMulCore.AddDmlSkipText(C, "Bỏ qua - ID3D12GraphicsCommandList::Close thất bại (init)");
				}
				else if (!DmlExecuteAndWait(queue, fence, list, 2uL, 10000))
				{
					DmlMatMulCore.AddDmlSkipText(C, "Bỏ qua - hết thời gian chờ GPU ở bước khởi tạo operator (fence không tới trong 10000 ms)");
				}
				else
				{
					if (ct.IsCancellationRequested)
					{
						return;
					}
					DmlMatMulCore.DmlBindingTableDesc desc9 = new DmlMatMulCore.DmlBindingTableDesc
					{
						Dispatchable = compiled,
						CpuHandle = cpuHandle,
						GpuHandle = gpuHandle,
						SizeInDescriptors = p2.RequiredDescriptorCount
					};
					num15 = Slot<DmlCreateBindingTableFn>(dml, 12)(dml, ref desc9, ref riid9, out table2);
					if (num15 < 0 || table2 == IntPtr.Zero)
					{
						DmlMatMulCore.AddDmlSkip(C, "IDMLDevice::CreateBindingTable (execute)", num15);
						return;
					}
					DmlMatMulCore.DmlBufferBinding[] array6 = new DmlMatMulCore.DmlBufferBinding[3]
					{
						new DmlMatMulCore.DmlBufferBinding
						{
							Buffer = num5,
							Offset = 0uL,
							SizeInBytes = num
						},
						new DmlMatMulCore.DmlBufferBinding
						{
							Buffer = num6,
							Offset = 0uL,
							SizeInBytes = num2
						},
						new DmlMatMulCore.DmlBufferBinding
						{
							Buffer = num7,
							Offset = 0uL,
							SizeInBytes = num3
						}
					};
					DmlMatMulCore.DmlBindingDesc[] array7 = new DmlMatMulCore.DmlBindingDesc[3];
					for (int num17 = 0; num17 < 3; num17++)
					{
						array7[num17] = new DmlMatMulCore.DmlBindingDesc
						{
							Type = 1,
							Desc = func(array6[num17])
						};
					}
					Slot<DmlBindInputsFn>(table2, 8)(table2, 3u, ref array7[0]);
					DmlMatMulCore.DmlBufferBinding dmlBufferBinding3 = new DmlMatMulCore.DmlBufferBinding
					{
						Buffer = num8,
						Offset = 0uL,
						SizeInBytes = num4
					};
					DmlMatMulCore.DmlBindingDesc bindings2 = new DmlMatMulCore.DmlBindingDesc
					{
						Type = 1,
						Desc = func(dmlBufferBinding3)
					};
					Slot<DmlBindOutputsFn>(table2, 9)(table2, 1u, ref bindings2);
					if (p2.TemporaryResourceSize != 0)
					{
						DmlMatMulCore.DmlBufferBinding dmlBufferBinding4 = new DmlMatMulCore.DmlBufferBinding
						{
							Buffer = num13,
							Offset = 0uL,
							SizeInBytes = p2.TemporaryResourceSize
						};
						DmlMatMulCore.DmlBindingDesc binding3 = new DmlMatMulCore.DmlBindingDesc
						{
							Type = 1,
							Desc = func(dmlBufferBinding4)
						};
						Slot<DmlBindTempFn>(table2, 10)(table2, ref binding3);
					}
					else
					{
						DmlMatMulCore.DmlBindingDesc binding4 = new DmlMatMulCore.DmlBindingDesc
						{
							Type = 0,
							Desc = IntPtr.Zero
						};
						Slot<DmlBindTempFn>(table2, 10)(table2, ref binding4);
					}
					if (persistentResourceSize != 0)
					{
						DmlMatMulCore.DmlBufferBinding dmlBufferBinding5 = new DmlMatMulCore.DmlBufferBinding
						{
							Buffer = num14,
							Offset = 0uL,
							SizeInBytes = persistentResourceSize
						};
						DmlMatMulCore.DmlBindingDesc binding5 = new DmlMatMulCore.DmlBindingDesc
						{
							Type = 1,
							Desc = func(dmlBufferBinding5)
						};
						Slot<DmlBindPersistFn>(table2, 11)(table2, ref binding5);
					}
					else
					{
						DmlMatMulCore.DmlBindingDesc binding6 = new DmlMatMulCore.DmlBindingDesc
						{
							Type = 0,
							Desc = IntPtr.Zero
						};
						Slot<DmlBindPersistFn>(table2, 11)(table2, ref binding6);
					}
					Slot<CmdAllocResetFn>(alloc, 8)(alloc);
					Slot<CmdListResetFn>(list, 10)(list, alloc, IntPtr.Zero);
					Slot<CmdListSetDescriptorHeapsFn>(list, 28)(list, 1u, ref heap);
					Slot<DmlRecordDispatchFn>(recorder, 8)(recorder, list, compiled, table2);
					if (Slot<CmdListCloseFn>(list, 9)(list) < 0)
					{
						DmlMatMulCore.AddDmlSkipText(C, "Bỏ qua - ID3D12GraphicsCommandList::Close thất bại (execute)");
						return;
					}
					Stopwatch stopwatch = Stopwatch.StartNew();
					for (int num18 = 0; num18 < 8; num18++)
					{
						if (ct.IsCancellationRequested)
						{
							return;
						}
						if (!DmlExecuteAndWait(queue, fence, list, (ulong)(10 + num18), 10000))
						{
							DmlMatMulCore.AddDmlSkipText(C, "Bỏ qua - hết thời gian chờ GPU ở bước thực thi GEMM (fence không tới trong 10000 ms)");
							return;
						}
					}
					stopwatch.Stop();
					double num19 = 33554432.0 / stopwatch.Elapsed.TotalSeconds / 1000000000.0;
					Slot<CmdAllocResetFn>(alloc, 8)(alloc);
					Slot<CmdListResetFn>(list, 10)(list, alloc, IntPtr.Zero);
					DmlMatMulCore.D3D12ResourceBarrier barriers = new DmlMatMulCore.D3D12ResourceBarrier
					{
						Type = 0,
						Flags = 0,
						Resource = num8,
						Subresource = uint.MaxValue,
						StateBefore = 8,
						StateAfter = 2048
					};
					Slot<CmdListResourceBarrierFn>(list, 26)(list, 1u, ref barriers);
					Slot<CmdListCopyBufferFn>(list, 15)(list, num12, 0uL, num8, 0uL, num4);
					if (Slot<CmdListCloseFn>(list, 9)(list) < 0)
					{
						DmlMatMulCore.AddDmlSkipText(C, "Bỏ qua - ID3D12GraphicsCommandList::Close thất bại (readback)");
						return;
					}
					if (!DmlExecuteAndWait(queue, fence, list, 100uL, 10000))
					{
						DmlMatMulCore.AddDmlSkipText(C, "Bỏ qua - hết thời gian chờ GPU ở bước đọc kết quả (fence không tới trong 10000 ms)");
						return;
					}
					nint data = IntPtr.Zero;
					if (Slot<ResourceMapFn>(num12, 8)(num12, 0u, IntPtr.Zero, out data) < 0 || data == IntPtr.Zero)
					{
						DmlMatMulCore.AddDmlSkipText(C, "Bỏ qua - không Map được READBACK buffer để đọc kết quả");
						return;
					}
					try
					{
						Marshal.Copy(data, array5, 0, array5.Length);
					}
					finally
					{
						Slot<ResourceUnmapFn>(num12, 9)(num12, 0u, IntPtr.Zero);
					}
					bool flag = DmlMatMulCore.MatMulWithinTolerance(array5, array4, out var maxAbsError);
					res.MatMulRan = true;
					res.MatMulGflops = num19;
					res.MatMulMaxAbsError = maxAbsError;
					C.Add(new NpuCheck("Nhân ma trận DirectML (GEMM) đối chiếu CPU", (!flag) ? NpuCheckState.Fail : NpuCheckState.Pass, string.Format(CultureInfo.InvariantCulture, flag ? "ĐẠT — 128×128×128 · {0:0.0} GFLOPS (8 lần dispatch) · sai số tuyệt đối tối đa {1:E2} (dung sai 1e-2 + 1e-2 tương đối)" : "LỆCH — 128×128×128 · {0:0.0} GFLOPS · sai số tuyệt đối tối đa {1:E2} vượt dung sai 1e-2 + 1e-2 tương đối — lỗi tính thật (không phải nhiễu float)", num19, maxAbsError)));
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AI.Test.MatMul", ex);
			DmlMatMulCore.AddDmlSkipText(C, "Bỏ qua: " + Diag.Reason(ex));
		}
		finally
		{
			foreach (GCHandle item2 in pins)
			{
				if (item2.IsAllocated)
				{
					item2.Free();
				}
			}
			Release(table2);
			Release(table);
			Release(heap);
			Release(fence);
			Release(list);
			Release(alloc);
			Release(num12);
			Release(num11);
			Release(num10);
			Release(num9);
			Release(num14);
			Release(num13);
			Release(num8);
			Release(num7);
			Release(num6);
			Release(num5);
			Release(recorder);
			Release(init);
			Release(compiled);
			Release(op);
		}
	}
}
