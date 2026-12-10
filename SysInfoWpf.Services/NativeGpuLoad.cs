using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace SysInfoWpf.Services;

internal sealed class NativeGpuLoad : IDisposable
{
	private struct AdapterDesc1
	{
		public unsafe fixed char Description[128];

		public uint VendorId;

		public uint DeviceId;

		public uint SubSysId;

		public uint Revision;

		public nuint DedicatedVideoMemory;

		public nuint DedicatedSystemMemory;

		public nuint SharedSystemMemory;

		public long AdapterLuid;

		public uint Flags;
	}

	private struct BufferDesc
	{
		public uint ByteWidth;

		public uint Usage;

		public uint BindFlags;

		public uint CpuAccessFlags;

		public uint MiscFlags;

		public uint StructureByteStride;
	}

	private struct UavDesc
	{
		public uint Format;

		public uint ViewDimension;

		public uint FirstElement;

		public uint NumElements;

		public uint Flags;
	}

	private struct QueryDesc
	{
		public uint Query;

		public uint MiscFlags;
	}

	private static readonly Guid IID_IDXGIFactory1 = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");

	private const int DXGI_ERROR_NOT_FOUND = -2005270526;

	private const uint D3D_DRIVER_TYPE_UNKNOWN = 0u;

	private const uint D3D_DRIVER_TYPE_HARDWARE = 1u;

	private const uint D3D_FEATURE_LEVEL_11_0 = 45056u;

	private const uint D3D11_SDK_VERSION = 7u;

	private const uint ADAPTER_FLAG_SOFTWARE = 2u;

	private const int ThreadsPerGroup = 256;

	private const int ShaderLoops = 1024;

	private const int MaxGroups = 65535;

	private static readonly string Hlsl = "RWStructuredBuffer<float4> o : register(u0);\n[numthreads(256,1,1)]\nvoid main(uint3 id : SV_DispatchThreadID)\n{\n  float4 a = float4(frac(id.x * 0.0001f) + 0.5f, 0.9f, 1.1f, 0.7f);\n  float4 b = float4(0.3f, 0.6f, 0.8f, 1.2f);\n  float4 c = float4(0.11f, 0.22f, 0.33f, 0.44f);\n  [loop] for (int i = 0; i < " + 1024 + "; i++)\n  {\n    a = mad(a, b, c);\n    b = mad(b, a, c);\n    a = sin(a);\n    b = cos(b);\n    c = mad(c, 0.999f, a * b * 0.001f);\n  }\n  o[id.x & 1023] = a + b + c;\n}\n";

	private static byte[] _bytecode;

	private static readonly object _bcLock = new object();

	private readonly int _pct;

	private readonly BatteryTestProfile? _profile;

	private readonly ManualResetEventSlim _ready = new ManualResetEventSlim(initialState: false);

	private Thread _thread;

	private volatile bool _stop;

	private string _error;

	private bool _disposed;

	[ThreadStatic]
	private static bool _sawVirtualGpu;

	[DllImport("dxgi.dll")]
	private static extern int CreateDXGIFactory1(ref Guid riid, out nint ppFactory);

	[DllImport("d3d11.dll")]
	private unsafe static extern int D3D11CreateDevice(nint pAdapter, uint driverType, nint software, uint flags, uint* pFeatureLevels, uint featureLevels, uint sdkVersion, out nint ppDevice, out uint pFeatureLevel, out nint ppImmediateContext);

	[DllImport("d3dcompiler_47.dll")]
	private unsafe static extern int D3DCompile(byte* pSrcData, nuint srcDataSize, [MarshalAs(UnmanagedType.LPStr)] string pSourceName, nint pDefines, nint pInclude, [MarshalAs(UnmanagedType.LPStr)] string pEntrypoint, [MarshalAs(UnmanagedType.LPStr)] string pTarget, uint flags1, uint flags2, out nint ppCode, out nint ppErrorMsgs);

	private unsafe static void* VT(nint obj, int index)
	{
		return *(void**)((nint)(*(IntPtr*)((IntPtr)obj).ToPointer()) + (nint)index * (nint)sizeof(void*));
	}

	private unsafe static void Release(ref nint obj)
	{
		if (obj != IntPtr.Zero)
		{
			try
			{
				((delegate* unmanaged[Stdcall]<nint, uint>)VT(obj, 2))(obj);
			}
			catch (Exception ex)
			{
				Diag.Silent("BatteryTestEngine.Catch", ex);
			}
			obj = IntPtr.Zero;
		}
	}

	private NativeGpuLoad(int pct, BatteryTestProfile? profile)
	{
		_pct = Math.Max(1, Math.Min(100, pct));
		_profile = profile;
	}

	public static IDisposable Start(int pct, BatteryTestProfile? profile)
	{
		NativeGpuLoad nativeGpuLoad = new NativeGpuLoad(pct, profile);
		nativeGpuLoad._thread = new Thread(nativeGpuLoad.Run)
		{
			IsBackground = true,
			Name = "BatteryTest-GpuLoad",
			Priority = ThreadPriority.Normal
		};
		nativeGpuLoad._thread.Start();
		if (!nativeGpuLoad._ready.Wait(15000))
		{
			nativeGpuLoad.Dispose();
			throw new TimeoutException("Khởi tạo thiết bị Direct3D 11 quá lâu.");
		}
		if (nativeGpuLoad._error != null)
		{
			string error = nativeGpuLoad._error;
			nativeGpuLoad.Dispose();
			throw new InvalidOperationException(error);
		}
		return nativeGpuLoad;
	}

	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}
		_disposed = true;
		_stop = true;
		try
		{
			_thread?.Join(4000);
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryTestEngine.Catch", ex);
		}
		try
		{
			_ready.Dispose();
		}
		catch (Exception ex2)
		{
			Diag.Silent("BatteryTestEngine.Catch", ex2);
		}
	}

	private unsafe void Run()
	{
		nint factory = IntPtr.Zero;
		nint obj = IntPtr.Zero;
		nint ppDevice = IntPtr.Zero;
		nint ppImmediateContext = IntPtr.Zero;
		nint obj2 = IntPtr.Zero;
		nint obj3 = IntPtr.Zero;
		nint obj4 = IntPtr.Zero;
		nint obj5 = IntPtr.Zero;
		bool flag = false;
		try
		{
			obj = PickHighPerformanceAdapter(out var name, out factory);
			if (obj == IntPtr.Zero && _sawVirtualGpu)
			{
				throw new InvalidOperationException("Card đồ họa ảo (máy ảo): bỏ phần tải GPU để tránh treo máy.");
			}
			uint num = 45056u;
			int num2 = D3D11CreateDevice(obj, (obj == IntPtr.Zero) ? 1u : 0u, IntPtr.Zero, 0u, &num, 1u, 7u, out ppDevice, out var _, out ppImmediateContext);
			if (num2 < 0 || ppDevice == IntPtr.Zero || ppImmediateContext == IntPtr.Zero)
			{
				throw new InvalidOperationException("D3D11CreateDevice lỗi 0x" + num2.ToString("X8") + " (GPU không hỗ trợ Direct3D 11.0 / Compute Shader 5.0).");
			}
			byte[] bytecode = GetBytecode();
			fixed (byte* ptr = bytecode)
			{
				num2 = ((delegate* unmanaged[Stdcall]<nint, byte*, nuint, nint, nint*, int>)VT(ppDevice, 18))(ppDevice, ptr, (uint)bytecode.Length, IntPtr.Zero, &obj2);
			}
			if (num2 < 0)
			{
				throw new InvalidOperationException("CreateComputeShader lỗi 0x" + num2.ToString("X8"));
			}
			BufferDesc bufferDesc = new BufferDesc
			{
				ByteWidth = 16384u,
				Usage = 0u,
				BindFlags = 128u,
				CpuAccessFlags = 0u,
				MiscFlags = 64u,
				StructureByteStride = 16u
			};
			num2 = ((delegate* unmanaged[Stdcall]<nint, BufferDesc*, nint, nint*, int>)VT(ppDevice, 3))(ppDevice, &bufferDesc, IntPtr.Zero, &obj3);
			if (num2 < 0)
			{
				throw new InvalidOperationException("CreateBuffer lỗi 0x" + num2.ToString("X8"));
			}
			UavDesc uavDesc = new UavDesc
			{
				Format = 0u,
				ViewDimension = 1u,
				FirstElement = 0u,
				NumElements = 1024u,
				Flags = 0u
			};
			num2 = ((delegate* unmanaged[Stdcall]<nint, nint, UavDesc*, nint*, int>)VT(ppDevice, 8))(ppDevice, obj3, &uavDesc, &obj4);
			if (num2 < 0)
			{
				throw new InvalidOperationException("CreateUnorderedAccessView lỗi 0x" + num2.ToString("X8"));
			}
			QueryDesc queryDesc = new QueryDesc
			{
				Query = 1u,
				MiscFlags = 0u
			};
			num2 = ((delegate* unmanaged[Stdcall]<nint, QueryDesc*, nint*, int>)VT(ppDevice, 24))(ppDevice, &queryDesc, &obj5);
			if (num2 < 0)
			{
				throw new InvalidOperationException("CreateQuery lỗi 0x" + num2.ToString("X8"));
			}
			((delegate* unmanaged[Stdcall]<nint, nint, nint, uint, void>)VT(ppImmediateContext, 69))(ppImmediateContext, obj2, IntPtr.Zero, 0u);
			uint num3 = uint.MaxValue;
			((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, uint*, void>)VT(ppImmediateContext, 68))(ppImmediateContext, 0u, 1u, &obj4, &num3);
			Diag.Log("BatteryTest", "Info", "Tải GPU Direct3D 11 chạy trên: " + name + " | mức " + _pct + "% | " + (_profile?.ToString() ?? "tùy chỉnh"));
			flag = true;
			_ready.Set();
			RenderLoop(ppImmediateContext, obj5);
		}
		catch (Exception ex)
		{
			_error = Diag.Reason(ex);
		}
		finally
		{
			if (ppImmediateContext != IntPtr.Zero)
			{
				try
				{
					((delegate* unmanaged[Stdcall]<nint, void>)VT(ppImmediateContext, 110))(ppImmediateContext);
					((delegate* unmanaged[Stdcall]<nint, void>)VT(ppImmediateContext, 111))(ppImmediateContext);
				}
				catch (Exception ex2)
				{
					Diag.Silent("BatteryTestEngine.Catch", ex2);
				}
			}
			Release(ref obj5);
			Release(ref obj4);
			Release(ref obj3);
			Release(ref obj2);
			Release(ref ppImmediateContext);
			Release(ref ppDevice);
			Release(ref obj);
			Release(ref factory);
			if (!flag)
			{
				try
				{
					_ready.Set();
				}
				catch (Exception ex3)
				{
					Diag.Silent("BatteryTestEngine.Catch", ex3);
				}
			}
		}
	}

	private unsafe void RenderLoop(nint ctx, nint query)
	{
		delegate* unmanaged[Stdcall]<nint, uint, uint, uint, void> obj = (delegate* unmanaged[Stdcall]<nint, uint, uint, uint, void>)VT(ctx, 41);
		delegate* unmanaged[Stdcall]<nint, nint, void> obj2 = (delegate* unmanaged[Stdcall]<nint, nint, void>)VT(ctx, 28);
		delegate* unmanaged[Stdcall]<nint, nint, nint, uint, uint, int> obj3 = (delegate* unmanaged[Stdcall]<nint, nint, nint, uint, uint, int>)VT(ctx, 29);
		delegate* unmanaged[Stdcall]<nint, void> obj4 = (delegate* unmanaged[Stdcall]<nint, void>)VT(ctx, 111);
		double num = 0.01;
		Stopwatch stopwatch = Stopwatch.StartNew();
		Stopwatch stopwatch2 = Stopwatch.StartNew();
		while (!_stop)
		{
			double totalSeconds = stopwatch.Elapsed.TotalSeconds;
			double num2;
			double num3;
			switch (_profile)
			{
			case BatteryTestProfile.MediaVideo:
				num2 = 16.666666666666668;
				num3 = (double)_pct / 100.0;
				break;
			case BatteryTestProfile.GraphicsCreative:
				num2 = 25.0;
				num3 = ((totalSeconds % 10.0 < 6.0) ? 1.0 : 0.6) * (double)_pct / 100.0;
				break;
			case BatteryTestProfile.GamingMaxLoad:
				num2 = 8.0;
				num3 = 1.0;
				break;
			default:
				num2 = 20.0;
				num3 = (double)_pct / 100.0;
				break;
			}
			if (_pct >= 100)
			{
				num2 = Math.Min(num2, 8.0);
				num3 = 1.0;
			}
			double num4 = Math.Max(0.5, num2 * num3);
			int num5 = (int)Math.Max(1.0, Math.Min(65535.0, Math.Round(num4 / Math.Max(num, 0.0001))));
			stopwatch2.Restart();
			obj(ctx, (uint)num5, 1u, 1u);
			obj2(ctx, query);
			obj4(ctx);
			Stopwatch stopwatch3 = Stopwatch.StartNew();
			while (!_stop && obj3(ctx, query, IntPtr.Zero, 0u, 0u) != 0)
			{
				if (stopwatch3.ElapsedMilliseconds > 1)
				{
					Thread.Sleep(1);
				}
				else
				{
					Thread.Yield();
				}
				if (stopwatch3.ElapsedMilliseconds > 5000)
				{
					throw new InvalidOperationException("GPU không phản hồi (nghi TDR / reset driver).");
				}
			}
			double totalMilliseconds = stopwatch2.Elapsed.TotalMilliseconds;
			if (totalMilliseconds > 0.05)
			{
				double num6 = totalMilliseconds / (double)num5;
				num = num * 0.7 + num6 * 0.3;
			}
			double num7 = num2 - stopwatch2.Elapsed.TotalMilliseconds;
			if (!(num3 < 0.999) || !(num7 >= 1.0))
			{
				continue;
			}
			Stopwatch stopwatch4 = Stopwatch.StartNew();
			while (!_stop && stopwatch4.Elapsed.TotalMilliseconds < Math.Min(num7, 200.0))
			{
				if (Math.Min(num7, 200.0) - stopwatch4.Elapsed.TotalMilliseconds > 2.0)
				{
					Thread.Sleep(1);
				}
				else
				{
					Thread.Yield();
				}
			}
		}
	}

	private unsafe static nint PickHighPerformanceAdapter(out string name, out nint factory)
	{
		name = "adapter mặc định";
		factory = IntPtr.Zero;
		_sawVirtualGpu = false;
		Guid riid = IID_IDXGIFactory1;
		if (CreateDXGIFactory1(ref riid, out factory) < 0 || factory == IntPtr.Zero)
		{
			return IntPtr.Zero;
		}
		nint obj = IntPtr.Zero;
		ulong num = 0uL;
		delegate* unmanaged[Stdcall]<nint, uint, nint*, int> obj2 = (delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)VT(factory, 12);
		AdapterDesc1 adapterDesc = default;
		for (uint num2 = 0u; num2 < 16; num2++)
		{
			nint obj3 = IntPtr.Zero;
			int num3 = obj2(factory, num2, &obj3);
			if (num3 == -2005270526 || num3 < 0 || obj3 == IntPtr.Zero)
			{
				break;
			}
			num3 = ((delegate* unmanaged[Stdcall]<nint, AdapterDesc1*, int>)VT(obj3, 10))(obj3, &adapterDesc);
			if (num3 >= 0 && (adapterDesc.Flags & 2) == 0 && GpuStress.IsVirtualGpuVendor(adapterDesc.VendorId))
			{
				_sawVirtualGpu = true;
			}
			if (num3 < 0 || (adapterDesc.Flags & 2) != 0 || GpuStress.IsVirtualGpuVendor(adapterDesc.VendorId))
			{
				Release(ref obj3);
				continue;
			}
			ulong num4 = (ulong)((long)adapterDesc.DedicatedVideoMemory + (long)((adapterDesc.VendorId == 4318 || adapterDesc.VendorId == 4098) ? 1 : 0) + 1);
			if (obj == IntPtr.Zero || num4 > num)
			{
				Release(ref obj);
				obj = obj3;
				num = num4;
				name = new string(adapterDesc.Description) + " (" + ((ulong)adapterDesc.DedicatedVideoMemory >> 20) + " MB)";
			}
			else
			{
				Release(ref obj3);
			}
		}
		return obj;
	}

	private unsafe static byte[] GetBytecode()
	{
		lock (_bcLock)
		{
			if (_bytecode != null)
			{
				return _bytecode;
			}
			byte[] bytes = Encoding.ASCII.GetBytes(Hlsl);
			nint ppCode = IntPtr.Zero;
			nint ppErrorMsgs = IntPtr.Zero;
			int num;
			fixed (byte* pSrcData = bytes)
			{
				num = D3DCompile(pSrcData, (uint)bytes.Length, "BatteryGpuLoad.hlsl", IntPtr.Zero, IntPtr.Zero, "main", "cs_5_0", 32768u, 0u, out ppCode, out ppErrorMsgs);
			}
			try
			{
				if (num < 0 || ppCode == IntPtr.Zero)
				{
					string text = ((ppErrorMsgs != IntPtr.Zero) ? BlobText(ppErrorMsgs) : "");
					throw new InvalidOperationException("D3DCompile lỗi 0x" + num.ToString("X8") + " " + text);
				}
				byte* source = (byte*)((delegate* unmanaged[Stdcall]<nint, void*>)VT(ppCode, 3))(ppCode);
				int num2 = (int)((delegate* unmanaged[Stdcall]<nint, nuint>)VT(ppCode, 4))(ppCode);
				byte[] array = new byte[num2];
				Marshal.Copy((nint)source, array, 0, num2);
				_bytecode = array;
				return array;
			}
			finally
			{
				Release(ref ppCode);
				Release(ref ppErrorMsgs);
			}
		}
	}

	private unsafe static string BlobText(nint blob)
	{
		try
		{
			void* ptr = ((delegate* unmanaged[Stdcall]<nint, void*>)VT(blob, 3))(blob);
			int len = (int)((delegate* unmanaged[Stdcall]<nint, nuint>)VT(blob, 4))(blob);
			return Marshal.PtrToStringAnsi((nint)ptr, len)?.Trim() ?? "";
		}
		catch (Exception)
		{
			return "";
		}
	}
}
