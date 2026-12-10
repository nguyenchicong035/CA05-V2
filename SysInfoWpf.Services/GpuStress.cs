using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace SysInfoWpf.Services;

public static class GpuStress
{
	private struct BufferDesc
	{
		public uint ByteWidth;

		public uint Usage;

		public uint BindFlags;

		public uint CPUAccessFlags;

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

	public struct AdapterDesc
	{
		public string Name;

		public uint VendorId;

		public uint DeviceId;

		public uint SubSysId;

		public long DedicatedVideoMemory;

		public long SharedSystemMemory;

		public long Luid;

		public uint Flags;

		public bool IsSoftware => (Flags & 2) != 0;
	}

	private static volatile bool _active;

	private static volatile string _status = "Chưa chạy";

	private static volatile string _adapterName = "";

	private static volatile string _error = "";

	private static long _batches;

	private static volatile int _perBatchNow;

	private static double _fps;

	private static double _frameMs;

	private static double _fpsMin = double.MaxValue;

	private static double _fpsMax;

	private static double _fpsSum;

	private static long _fpsN;

	private static long _fpsCounted;

	private static readonly object _fpsLock = new object();

	private const int D3D_DRIVER_TYPE_UNKNOWN = 0;

	private const uint D3D11_SDK_VERSION = 7u;

	private const uint D3D11_BIND_UNORDERED_ACCESS = 128u;

	private const uint D3D11_RESOURCE_MISC_BUFFER_STRUCTURED = 64u;

	private const uint D3D11_UAV_DIMENSION_BUFFER = 1u;

	private const uint D3D11_QUERY_EVENT = 0u;

	private const uint D3DCOMPILE_OPTIMIZATION_LEVEL3 = 32768u;

	private const int DXGI_ERROR_NOT_FOUND = -2005270526;

	private const uint DXGI_ADAPTER_FLAG_SOFTWARE = 2u;

	private const uint VendorMicrosoft = 5140u;

	private const int OutSlots = 1024;

	private const int MaxGroupsPerDispatch = 2048;

	private const int ProbeGroups = 8;

	private const double TargetDispatchMs = 4.0;

	private const double FineDispatchMs = 1.5;

	public static volatile bool FineGrainedDispatch;

	private const double ProbeTooSlowMs = 250.0;

	private const int GpuHangTimeoutMs = 1500;

	private const double TargetBatchMs = 30.0;

	private const int MaxDispatchPerBatch = 4096;

	private static int _groups = 2048;

	private static readonly uint[] VirtualGpuVendors = new uint[7] { 5549u, 33006u, 6900u, 6966u, 4660u, 6840u, 22611u };

	private const string Hlsl = "RWStructuredBuffer<uint> g_out : register(u0);\n[numthreads(256,1,1)]\nvoid main(uint3 id : SV_DispatchThreadID)\n{\n    float a = (float)id.x * 1e-6f + 0.5f;\n    float b = 0.7f, c = 1.3f, d = 0.1f;\n    [loop] for (uint i = 0; i < 512; i++)\n    {\n        a = mad(a, b, c);\n        b = mad(b, c, d);\n        c = mad(c, d, a) * 0.5f;\n        d = mad(d, a, b) * 0.25f;\n        a = sin(a) + cos(b);\n    }\n    g_out[id.x & 1023] = asuint(a + b + c + d);\n}\n";

	private static string _skippedVirtual = "";

	private static readonly ConcurrentDictionary<string, byte[]> _shaderMem = new ConcurrentDictionary<string, byte[]>();

	private static readonly string ShaderCacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SysInfo", "shadercache");

	private static volatile bool _errorPermanent;

	public static bool Active => _active;

	public static string Status => _status;

	public static string AdapterName => _adapterName;

	public static string Error => _error;

	public static int DispatchPerBatch => _perBatchNow;

	public static double FramesPerSecond
	{
		get
		{
			lock (_fpsLock)
			{
				return _fps;
			}
		}
	}

	public static double FrameTimeMs
	{
		get
		{
			lock (_fpsLock)
			{
				return _frameMs;
			}
		}
	}

	public static (double Min, double Max, double Avg) FpsStats
	{
		get
		{
			lock (_fpsLock)
			{
				return (Min: (_fpsCounted > 0) ? _fpsMin : 0.0, Max: _fpsMax, Avg: (_fpsCounted > 0) ? (_fpsSum / (double)_fpsCounted) : 0.0);
			}
		}
	}

	public static long Batches => Interlocked.Read(in _batches);

	public static bool ErrorIsPermanent => _errorPermanent;

	private static void RecordFrames(int count, double ms)
	{
		if (count <= 0 || ms <= 0.0)
		{
			return;
		}
		double num = ms / (double)count;
		double num2 = 1000.0 / num;
		lock (_fpsLock)
		{
			_fps = ((_fps <= 0.0) ? num2 : (_fps * 0.8 + num2 * 0.2));
			_frameMs = ((_frameMs <= 0.0) ? num : (_frameMs * 0.8 + num * 0.2));
			_fpsN++;
			if (_fpsN > 3)
			{
				_fpsMin = Math.Min(_fpsMin, num2);
				_fpsMax = Math.Max(_fpsMax, num2);
				_fpsSum += num2;
				_fpsCounted++;
			}
		}
	}

	private static void ResetFrames()
	{
		lock (_fpsLock)
		{
			_fps = (_frameMs = (_fpsMax = (_fpsSum = 0.0)));
			_fpsMin = double.MaxValue;
			_fpsN = (_fpsCounted = 0L);
		}
	}

	internal static bool IsVirtualGpuVendor(uint vendor)
	{
		if (vendor != 5140)
		{
			return Array.IndexOf(VirtualGpuVendors, vendor) >= 0;
		}
		return true;
	}

	internal static int GroupsForTarget(double probeMs, int probeGroups, double targetMs, int maxGroups)
	{
		if (probeGroups <= 0)
		{
			probeGroups = 1;
		}
		if (double.IsNaN(probeMs) || double.IsInfinity(probeMs) || probeMs <= 0.0)
		{
			return probeGroups;
		}
		double num = (double)probeGroups * (targetMs / probeMs);
		if (double.IsNaN(num) || num < (double)probeGroups)
		{
			return probeGroups;
		}
		if (!(num >= (double)maxGroups))
		{
			return (int)num;
		}
		return maxGroups;
	}

	[DllImport("dxgi.dll", ExactSpelling = true)]
	private static extern int CreateDXGIFactory1(ref Guid riid, out nint ppFactory);

	[DllImport("d3d11.dll", ExactSpelling = true)]
	private static extern int D3D11CreateDevice(nint pAdapter, int driverType, nint software, uint flags, nint pFeatureLevels, uint featureLevels, uint sdkVersion, out nint ppDevice, out int pFeatureLevel, out nint ppImmediateContext);

	[DllImport("d3dcompiler_47.dll", ExactSpelling = true)]
	private static extern int D3DCompile(nint pSrcData, nuint srcDataSize, nint pSourceName, nint pDefines, nint pInclude, [MarshalAs(UnmanagedType.LPStr)] string pEntrypoint, [MarshalAs(UnmanagedType.LPStr)] string pTarget, uint flags1, uint flags2, out nint ppCode, out nint ppErrorMsgs);

	[DllImport("d3dcompiler_47.dll", ExactSpelling = true)]
	private static extern int D3DCreateBlob(nuint size, out nint ppBlob);

	[DllImport("winmm.dll", ExactSpelling = true)]
	private static extern uint timeBeginPeriod(uint uPeriod);

	[DllImport("winmm.dll", ExactSpelling = true)]
	private static extern uint timeEndPeriod(uint uPeriod);

	private unsafe static void* Fn(nint obj, int index)
	{
		return ((IntPtr*)((nint)(*(IntPtr*)((IntPtr)obj).ToPointer()) + (nint)index * (nint)sizeof(nint)))->ToPointer();
	}

	private unsafe static void Release(ref nint obj)
	{
		if (obj != IntPtr.Zero)
		{
			try
			{
				((delegate* unmanaged[Stdcall]<nint, int>)Fn(obj, 2))(obj);
			}
			catch (Exception ex)
			{
				Diag.Silent("GpuStress.Release", ex);
			}
			obj = IntPtr.Zero;
		}
	}

	private unsafe static AdapterDesc ReadDesc(byte* desc)
	{
		AdapterDesc result = new AdapterDesc
		{
			Name = (Marshal.PtrToStringUni((nint)desc) ?? ""),
			VendorId = ((uint*)desc)[64],
			DeviceId = ((uint*)desc)[65],
			SubSysId = ((uint*)desc)[66]
		};
		bool flag = IntPtr.Size == 8;
		result.DedicatedVideoMemory = (flag ? ((long*)desc)[34] : ((uint)((int*)desc)[68]));
		result.SharedSystemMemory = (flag ? ((long*)desc)[36] : ((uint)((int*)desc)[70]));
		int num = (flag ? 296 : 284);
		result.Luid = ((long)((int*)(desc + num))[1] << 32) | (uint)(*(int*)(desc + num));
		result.Flags = (flag ? ((uint*)desc)[76] : ((uint*)desc)[73]);
		return result;
	}

	private unsafe static bool GetDesc(nint adapter, out AdapterDesc d)
	{
		d = default;
		byte* ptr = stackalloc byte[320];
		for (int i = 0; i < 320; i++)
		{
			ptr[i] = 0;
		}
		if (((delegate* unmanaged[Stdcall]<nint, byte*, int>)Fn(adapter, 10))(adapter, ptr) < 0)
		{
			return false;
		}
		d = ReadDesc(ptr);
		return true;
	}

	public unsafe static List<AdapterDesc> ListAdapters()
	{
		List<AdapterDesc> list = new List<AdapterDesc>();
		nint ppFactory = IntPtr.Zero;
		try
		{
			Guid riid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
			if (CreateDXGIFactory1(ref riid, out ppFactory) < 0 || ppFactory == IntPtr.Zero)
			{
				return list;
			}
			for (uint num = 0u; num < 32; num++)
			{
				nint obj = IntPtr.Zero;
				int num2 = ((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Fn(ppFactory, 12))(ppFactory, num, &obj);
				if (num2 != -2005270526 && num2 >= 0 && obj != IntPtr.Zero)
				{
					if (GetDesc(obj, out var d))
					{
						list.Add(d);
					}
					Release(ref obj);
					continue;
				}
				break;
			}
		}
		catch (Exception ex)
		{
			Diag.Log("GpuStress", "Warn", "Liệt kê adapter DXGI lỗi: " + ex.Message, ex);
		}
		finally
		{
			Release(ref ppFactory);
		}
		return list;
	}

	private static bool Usable(AdapterDesc d)
	{
		bool flag = IsVirtualGpuVendor(d.VendorId);
		if (flag && d.VendorId != 5140 && _skippedVirtual.Length == 0)
		{
			_skippedVirtual = d.Name ?? "";
		}
		if (!flag)
		{
			return !d.IsSoftware;
		}
		return false;
	}

	internal unsafe static nint PickAdapter(long preferLuid, out string name, out long luid)
	{
		name = "";
		luid = 0L;
		_skippedVirtual = "";
		nint ppFactory = IntPtr.Zero;
		nint obj = IntPtr.Zero;
		long num = -1L;
		try
		{
			Guid riid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
			if (CreateDXGIFactory1(ref riid, out ppFactory) < 0 || ppFactory == IntPtr.Zero)
			{
				return IntPtr.Zero;
			}
			if (preferLuid != 0L)
			{
				for (uint num2 = 0u; num2 < 32; num2++)
				{
					nint obj2 = IntPtr.Zero;
					int num3 = ((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Fn(ppFactory, 12))(ppFactory, num2, &obj2);
					if (num3 == -2005270526 || num3 < 0 || obj2 == IntPtr.Zero)
					{
						break;
					}
					if (GetDesc(obj2, out var d) && d.Luid == preferLuid && Usable(d))
					{
						name = d.Name;
						luid = d.Luid;
						return obj2;
					}
					Release(ref obj2);
				}
				Diag.Log("GpuStress", "Warn", "Không thấy adapter DXGI có LUID 0x" + preferLuid.ToString("X") + " - chọn theo ưu tiên hiệu năng cao.");
			}
			nint obj3 = IntPtr.Zero;
			Guid guid = new Guid("c1b6694f-ff09-44a9-b03c-77900a0a1d17");
			if (((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Fn(ppFactory, 0))(ppFactory, &guid, &obj3) >= 0 && obj3 != IntPtr.Zero)
			{
				try
				{
					Guid guid2 = new Guid("29038f61-3839-4626-91fd-086879011a05");
					for (uint num4 = 0u; num4 < 32; num4++)
					{
						nint obj4 = IntPtr.Zero;
						int num5 = ((delegate* unmanaged[Stdcall]<nint, uint, int, Guid*, nint*, int>)Fn(obj3, 29))(obj3, num4, 2, &guid2, &obj4);
						if (num5 != -2005270526 && num5 >= 0 && obj4 != IntPtr.Zero)
						{
							if (GetDesc(obj4, out var d2) && Usable(d2))
							{
								name = d2.Name;
								luid = d2.Luid;
								return obj4;
							}
							Release(ref obj4);
							continue;
						}
						break;
					}
				}
				finally
				{
					Release(ref obj3);
				}
			}
			for (uint num6 = 0u; num6 < 32; num6++)
			{
				nint obj5 = IntPtr.Zero;
				int num7 = ((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Fn(ppFactory, 12))(ppFactory, num6, &obj5);
				if (num7 != -2005270526 && num7 >= 0 && obj5 != IntPtr.Zero)
				{
					if (GetDesc(obj5, out var d3) && Usable(d3) && d3.DedicatedVideoMemory >= num)
					{
						Release(ref obj);
						obj = obj5;
						num = d3.DedicatedVideoMemory;
						name = d3.Name;
						luid = d3.Luid;
					}
					else
					{
						Release(ref obj5);
					}
					continue;
				}
				break;
			}
		}
		catch (Exception ex)
		{
			Diag.Log("GpuStress", "Warn", "Liệt kê adapter lỗi: " + ex.Message, ex);
			Release(ref obj);
		}
		finally
		{
			Release(ref ppFactory);
		}
		return obj;
	}

	internal static string NoAdapterMessage(string what)
	{
		if (_skippedVirtual.Length <= 0)
		{
			return "Không tìm thấy card đồ họa (DXGI) để tạo tải.";
		}
		return "Card đồ họa ảo (" + _skippedVirtual + " - máy ảo): không tạo tải GPU để tránh treo máy. " + what + " chỉ có ý nghĩa trên card thật.";
	}

	internal unsafe static void* VFn(nint obj, int index)
	{
		return Fn(obj, index);
	}

	internal static void ReleaseCom(ref nint obj)
	{
		Release(ref obj);
	}

	internal static nint Compile(string hlsl, string entry, string target, out string error)
	{
		return CompileShader(hlsl, entry, target, out error);
	}

	internal static int CreateDevice(nint adapter, out nint dev, out int fl, out nint ctx)
	{
		return D3D11CreateDevice(adapter, 0, IntPtr.Zero, 0u, IntPtr.Zero, 0u, 7u, out dev, out fl, out ctx);
	}

	internal static void RaiseTimer(bool on)
	{
		try
		{
			if (on)
			{
				timeBeginPeriod(1u);
			}
			else
			{
				timeEndPeriod(1u);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuStress.Timer", ex);
		}
	}

	private static nint CompileShader(out string error)
	{
		return CompileShader("RWStructuredBuffer<uint> g_out : register(u0);\n[numthreads(256,1,1)]\nvoid main(uint3 id : SV_DispatchThreadID)\n{\n    float a = (float)id.x * 1e-6f + 0.5f;\n    float b = 0.7f, c = 1.3f, d = 0.1f;\n    [loop] for (uint i = 0; i < 512; i++)\n    {\n        a = mad(a, b, c);\n        b = mad(b, c, d);\n        c = mad(c, d, a) * 0.5f;\n        d = mad(d, a, b) * 0.25f;\n        a = sin(a) + cos(b);\n    }\n    g_out[id.x & 1023] = asuint(a + b + c + d);\n}\n", "main", "cs_5_0", out error);
	}

	private static string ShaderKey(string hlsl, string entry, string target)
	{
		using SHA256 sHA = SHA256.Create();
		return BitConverter.ToString(sHA.ComputeHash(Encoding.UTF8.GetBytes(target + "|" + entry + "|" + 32768u + "|" + hlsl)), 0, 16).Replace("-", "");
	}

	private unsafe static nint BlobFromBytes(byte[] b)
	{
		if (D3DCreateBlob((uint)b.Length, out var ppBlob) < 0 || ppBlob == IntPtr.Zero)
		{
			return IntPtr.Zero;
		}
		void* destination = ((delegate* unmanaged[Stdcall]<nint, void*>)Fn(ppBlob, 3))(ppBlob);
		Marshal.Copy(b, 0, (nint)destination, b.Length);
		return ppBlob;
	}

	private unsafe static byte[] BytesFromBlob(nint blob)
	{
		void* source = ((delegate* unmanaged[Stdcall]<nint, void*>)Fn(blob, 3))(blob);
		byte[] array = new byte[(uint)((delegate* unmanaged[Stdcall]<nint, nuint>)Fn(blob, 4))(blob)];
		Marshal.Copy((nint)source, array, 0, array.Length);
		return array;
	}

	private static bool IsDxbc(byte[] b)
	{
		if (b != null && b.Length > 32 && b[0] == 68 && b[1] == 88 && b[2] == 66)
		{
			return b[3] == 67;
		}
		return false;
	}

	private static nint CompileShader(string hlsl, string entry, string target, out string error)
	{
		error = "";
		string text = null;
		try
		{
			text = ShaderKey(hlsl, entry, target);
			if (!_shaderMem.TryGetValue(text, out var value))
			{
				string path = Path.Combine(ShaderCacheDir, text + ".dxbc");
				if (File.Exists(path))
				{
					value = File.ReadAllBytes(path);
					if (IsDxbc(value))
					{
						_shaderMem[text] = value;
					}
					else
					{
						value = null;
					}
				}
			}
			if (value != null)
			{
				nint num = BlobFromBytes(value);
				if (num != IntPtr.Zero)
				{
					return num;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuStress.ShaderCache", ex);
		}
		nint num2 = CompileShaderNoCache(hlsl, entry, target, out error);
		if (num2 != IntPtr.Zero && text != null)
		{
			try
			{
				byte[] array = BytesFromBlob(num2);
				if (IsDxbc(array))
				{
					_shaderMem[text] = array;
					Directory.CreateDirectory(ShaderCacheDir);
					string text2 = Path.Combine(ShaderCacheDir, text + ".dxbc");
					string text3 = text2 + "." + Environment.ProcessId + ".tmp";
					File.WriteAllBytes(text3, array);
					File.Move(text3, text2, overwrite: true);
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("GpuStress.ShaderCache", ex2);
			}
		}
		return num2;
	}

	internal static void CompileToCache(string hlsl, string entry, string target)
	{
		nint obj = CompileShader(hlsl, entry, target, out var _);
		Release(ref obj);
	}

	private unsafe static nint CompileShaderNoCache(string hlsl, string entry, string target, out string error)
	{
		error = "";
		nint num = Marshal.StringToHGlobalAnsi(hlsl);
		nint ppCode = IntPtr.Zero;
		nint ppErrorMsgs = IntPtr.Zero;
		try
		{
			int num2 = D3DCompile(num, (uint)Encoding.ASCII.GetByteCount(hlsl), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, entry, target, 32768u, 0u, out ppCode, out ppErrorMsgs);
			if (num2 < 0 || ppCode == IntPtr.Zero)
			{
				string text = "";
				if (ppErrorMsgs != IntPtr.Zero)
				{
					void* ptr = ((delegate* unmanaged[Stdcall]<nint, void*>)Fn(ppErrorMsgs, 3))(ppErrorMsgs);
					nuint num3 = ((delegate* unmanaged[Stdcall]<nint, nuint>)Fn(ppErrorMsgs, 4))(ppErrorMsgs);
					if (ptr != null && (ulong)num3 != 0 && (ulong)num3 < 4096uL)
					{
						text = Marshal.PtrToStringAnsi((nint)ptr, (int)num3).Trim();
					}
				}
				error = "Biên dịch shader " + target + " lỗi (0x" + num2.ToString("X8") + ")" + ((text.Length > 0) ? (": " + text) : "");
				Release(ref ppCode);
				return IntPtr.Zero;
			}
			return ppCode;
		}
		finally
		{
			Marshal.FreeHGlobal(num);
			Release(ref ppErrorMsgs);
		}
	}

	public static void Run(CancellationToken ct)
	{
		Run(ct, 0L);
	}

	public unsafe static void Run(CancellationToken ct, long preferLuid)
	{
		_active = false;
		_error = "";
		_errorPermanent = false;
		_adapterName = "";
		Interlocked.Exchange(ref _batches, 0L);
		_status = "Đang khởi tạo GPU...";
		nint obj = IntPtr.Zero;
		nint ppDevice = IntPtr.Zero;
		nint ppImmediateContext = IntPtr.Zero;
		nint obj2 = IntPtr.Zero;
		nint obj3 = IntPtr.Zero;
		nint obj4 = IntPtr.Zero;
		nint obj5 = IntPtr.Zero;
		nint obj6 = IntPtr.Zero;
		nint obj7 = IntPtr.Zero;
		bool flag = false;
		bool flag2 = false;
		try
		{
			obj = PickAdapter(preferLuid, out var name, out var _);
			if (obj == IntPtr.Zero)
			{
				Fail(NoAdapterMessage("Stress GPU"), permanent: true);
				return;
			}
			_adapterName = name;
			int num = D3D11CreateDevice(obj, 0, IntPtr.Zero, 0u, IntPtr.Zero, 0u, 7u, out ppDevice, out var pFeatureLevel, out ppImmediateContext);
			Release(ref obj);
			if (num < 0 || ppDevice == IntPtr.Zero || ppImmediateContext == IntPtr.Zero)
			{
				Fail("Không tạo được thiết bị Direct3D 11 trên " + name + " (0x" + num.ToString("X8") + ").");
				return;
			}
			if (pFeatureLevel < 45056)
			{
				Fail(name + " chỉ hỗ trợ Direct3D feature level thấp hơn 11_0, không chạy được compute shader.");
				return;
			}
			obj2 = CompileShader(out var error);
			if (obj2 == IntPtr.Zero)
			{
				Fail(error);
				return;
			}
			void* ptr = ((delegate* unmanaged[Stdcall]<nint, void*>)Fn(obj2, 3))(obj2);
			nuint num2 = ((delegate* unmanaged[Stdcall]<nint, nuint>)Fn(obj2, 4))(obj2);
			nint zero = IntPtr.Zero;
			num = ((delegate* unmanaged[Stdcall]<nint, nint, nuint, nint, nint*, int>)Fn(ppDevice, 18))(ppDevice, (nint)ptr, num2, IntPtr.Zero, &zero);
			obj3 = zero;
			if (num < 0 || obj3 == IntPtr.Zero)
			{
				Fail("Driver từ chối compute shader (0x" + num.ToString("X8") + ").");
				return;
			}
			BufferDesc bufferDesc = new BufferDesc
			{
				ByteWidth = 4096u,
				Usage = 0u,
				BindFlags = 128u,
				CPUAccessFlags = 0u,
				MiscFlags = 64u,
				StructureByteStride = 4u
			};
			zero = IntPtr.Zero;
			num = ((delegate* unmanaged[Stdcall]<nint, BufferDesc*, nint, nint*, int>)Fn(ppDevice, 3))(ppDevice, &bufferDesc, IntPtr.Zero, &zero);
			obj4 = zero;
			if (num < 0 || obj4 == IntPtr.Zero)
			{
				Fail("Không tạo được buffer UAV (0x" + num.ToString("X8") + ").");
				return;
			}
			UavDesc uavDesc = new UavDesc
			{
				Format = 0u,
				ViewDimension = 1u,
				FirstElement = 0u,
				NumElements = 1024u,
				Flags = 0u
			};
			zero = IntPtr.Zero;
			num = ((delegate* unmanaged[Stdcall]<nint, nint, UavDesc*, nint*, int>)Fn(ppDevice, 8))(ppDevice, obj4, &uavDesc, &zero);
			obj5 = zero;
			if (num < 0 || obj5 == IntPtr.Zero)
			{
				Fail("Không tạo được UAV (0x" + num.ToString("X8") + ").");
				return;
			}
			QueryDesc queryDesc = new QueryDesc
			{
				Query = 0u,
				MiscFlags = 0u
			};
			zero = IntPtr.Zero;
			num = ((delegate* unmanaged[Stdcall]<nint, QueryDesc*, nint*, int>)Fn(ppDevice, 24))(ppDevice, &queryDesc, &zero);
			obj6 = zero;
			zero = IntPtr.Zero;
			int num3 = ((delegate* unmanaged[Stdcall]<nint, QueryDesc*, nint*, int>)Fn(ppDevice, 24))(ppDevice, &queryDesc, &zero);
			obj7 = zero;
			if (num < 0 || num3 < 0 || obj6 == IntPtr.Zero || obj7 == IntPtr.Zero)
			{
				Fail("Không tạo được bộ đếm hoàn tất (Query).");
				return;
			}
			((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void>)Fn(ppImmediateContext, 69))(ppImmediateContext, obj3, null, 0u);
			nint num4 = obj5;
			((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, uint*, void>)Fn(ppImmediateContext, 68))(ppImmediateContext, 0u, 1u, &num4, null);
			try
			{
				timeBeginPeriod(1u);
				flag = true;
			}
			catch (Exception ex)
			{
				Diag.Silent("GpuStress.Catch", ex);
			}
			_status = "Đang đo thử sức GPU...";
			double num5 = 0.0;
			for (int i = 0; i < 2; i++)
			{
				_groups = 8;
				long timestamp = Stopwatch.GetTimestamp();
				Submit(ppImmediateContext, obj6, 1);
				flag2 = true;
				switch (WaitQuery(ppImmediateContext, obj6, ct, out num, pollOnce: false, 1500))
				{
				case -1:
					Fail("GPU lỗi ngay khi đo thử (0x" + num.ToString("X8") + ") - không tạo tải.");
					return;
				case -2:
					Fail(name + " quá chậm (lệnh đo thử rất nhỏ chưa xong sau " + 1500 + " ms) - không tạo tải để tránh treo máy.", permanent: true);
					return;
				case 0:
					return;
				}
				num5 = (double)(Stopwatch.GetTimestamp() - timestamp) * 1000.0 / (double)Stopwatch.Frequency;
			}
			if (num5 > 250.0)
			{
				Fail(name + " quá yếu cho stress GPU (lệnh đo thử mất " + num5.ToString("0") + " ms) - không tạo tải để tránh treo máy.", permanent: true);
				return;
			}
			double targetMs = (FineGrainedDispatch ? 1.5 : 4.0);
			FineGrainedDispatch = false;
			_groups = GroupsForTarget(num5, 8, targetMs, 2048);
			Diag.Log("GpuStress", "Info", "Đo thử " + name + ": " + 8 + " nhóm = " + num5.ToString("0.0") + " ms -> " + _groups + " nhóm / Dispatch (~" + targetMs + " ms)");
			int num6 = 1;
			int[] array = new int[2] { num6, num6 };
			ResetFrames();
			Submit(ppImmediateContext, obj6, num6);
			Submit(ppImmediateContext, obj7, num6);
			flag2 = true;
			_active = true;
			_status = "Đang tạo tải trên " + name;
			_perBatchNow = num6;
			Diag.Log("GpuStress", "Info", "Bắt đầu tạo tải GPU trên " + name + " (feature level 0x" + pFeatureLevel.ToString("X") + ")");
			nint[] array2 = new nint[2] { obj6, obj7 };
			int num7 = 0;
			long num8 = Stopwatch.GetTimestamp();
			double num9 = 30.0;
			while (!ct.IsCancellationRequested)
			{
				int num10 = WaitQuery(ppImmediateContext, array2[num7], ct, out num, pollOnce: false, 1500);
				if (num10 == -2)
				{
					Fail("Bài tải tính toán phải dừng vì GPU chưa hoàn tất một lô sau " + 1500 + " ms.\n\nLưu ý quan trọng: việc bài test phải dừng ở mức ÉP CỰC ĐẠI này KHÔNG có nghĩa là card màn hình bị lỗi. Đây là mức tải nặng nhất, chỉ dành cho kỹ thuật kiểm tra — người dùng thông thường không cần chạy. Nguyên nhân thường gặp nhất là do phần mềm CA05 hoặc driver chưa tương thích hoàn toàn, chứ không phải do card. Phần mềm không khẳng định card hỏng; muốn biết chắc, vui lòng hỏi thêm kỹ thuật viên của cửa hàng bán máy.", permanent: true);
					break;
				}
				if (num10 < 0)
				{
					Fail("Bài tải tính toán phải dừng vì GPU không phản hồi kịp (Windows reset driver, mã 0x" + num.ToString("X8") + ").\n\nLưu ý quan trọng: việc bài test phải dừng ở mức ÉP CỰC ĐẠI này KHÔNG có nghĩa là card màn hình bị lỗi. Đây là mức tải nặng nhất, chỉ dành cho kỹ thuật kiểm tra — người dùng thông thường không cần chạy. Nguyên nhân thường gặp nhất là do phần mềm CA05 hoặc driver chưa tương thích hoàn toàn, chứ không phải do card. Phần mềm không khẳng định card hỏng; muốn biết chắc, vui lòng hỏi thêm kỹ thuật viên của cửa hàng bán máy.");
					break;
				}
				if (num10 != 0)
				{
					long timestamp2 = Stopwatch.GetTimestamp();
					double num11 = (double)(timestamp2 - num8) * 1000.0 / (double)Stopwatch.Frequency;
					num8 = timestamp2;
					Interlocked.Increment(ref _batches);
					RecordFrames(array[num7], num11);
					num9 = num9 * 0.7 + Math.Max(1.0, num11) * 0.3;
					double val = 30.0 / num9;
					int val2 = (int)Math.Round((double)num6 * Math.Max(0.5, Math.Min(2.0, val)));
					num6 = (_perBatchNow = Math.Max(1, Math.Min(4096, val2)));
					Submit(ppImmediateContext, array2[num7], num6);
					array[num7] = num6;
					num7 ^= 1;
					continue;
				}
				break;
			}
		}
		catch (DllNotFoundException ex2)
		{
			Fail("Thiếu thư viện hệ thống để tạo tải GPU: " + ex2.Message);
		}
		catch (Exception ex3)
		{
			Diag.Log("GpuStress", "Warn", "Tạo tải GPU lỗi: " + Diag.Reason(ex3), ex3);
			Fail("Lỗi tạo tải GPU: " + Diag.Reason(ex3));
		}
		finally
		{
			_active = false;
			try
			{
				if (ppImmediateContext != IntPtr.Zero)
				{
					if (flag2)
					{
						long num12 = Stopwatch.GetTimestamp() + 2 * Stopwatch.Frequency;
						nint[] array3 = new nint[2] { obj6, obj7 };
						foreach (nint num13 in array3)
						{
							if (num13 != IntPtr.Zero)
							{
								int hr;
								while (Stopwatch.GetTimestamp() < num12 && WaitQuery(ppImmediateContext, num13, CancellationToken.None, out hr, pollOnce: true) == 0)
								{
									Thread.Sleep(1);
								}
							}
						}
					}
					((delegate* unmanaged[Stdcall]<nint, void>)Fn(ppImmediateContext, 110))(ppImmediateContext);
					((delegate* unmanaged[Stdcall]<nint, void>)Fn(ppImmediateContext, 111))(ppImmediateContext);
				}
			}
			catch (Exception ex4)
			{
				Diag.Silent("GpuStress.Cleanup", ex4);
			}
			Release(ref obj6);
			Release(ref obj7);
			Release(ref obj5);
			Release(ref obj4);
			Release(ref obj3);
			Release(ref obj2);
			Release(ref ppImmediateContext);
			Release(ref ppDevice);
			Release(ref obj);
			if (flag)
			{
				try
				{
					timeEndPeriod(1u);
				}
				catch (Exception ex5)
				{
					Diag.Silent("GpuStress.Catch", ex5);
				}
			}
			if (_error.Length == 0)
			{
				_status = "Đã dừng";
			}
		}
	}

	private static void Fail(string message, bool permanent = false)
	{
		_errorPermanent = permanent;
		_error = message;
		_status = "Lỗi: " + message;
		Diag.Log("GpuStress", "Warn", message);
	}

	private unsafe static void Submit(nint ctx, nint query, int n)
	{
		delegate* unmanaged[Stdcall]<nint, uint, uint, uint, void> obj = (delegate* unmanaged[Stdcall]<nint, uint, uint, uint, void>)Fn(ctx, 41);
		uint num = (uint)Math.Max(1, _groups);
		for (int i = 0; i < n; i++)
		{
			obj(ctx, num, 1u, 1u);
		}
		((delegate* unmanaged[Stdcall]<nint, nint, void>)Fn(ctx, 28))(ctx, query);
		((delegate* unmanaged[Stdcall]<nint, void>)Fn(ctx, 111))(ctx);
	}

	private unsafe static int WaitQuery(nint ctx, nint query, CancellationToken ct, out int hr, bool pollOnce = false, int timeoutMs = 0)
	{
		delegate* unmanaged[Stdcall]<nint, nint, void*, uint, uint, int> obj = (delegate* unmanaged[Stdcall]<nint, nint, void*, uint, uint, int>)Fn(ctx, 29);
		ulong* ptr = stackalloc ulong[2];
		long num = ((timeoutMs > 0) ? (Stopwatch.GetTimestamp() + timeoutMs * Stopwatch.Frequency / 1000) : long.MaxValue);
		while (true)
		{
			*ptr = 0uL;
			ptr[1] = 0uL;
			hr = obj(ctx, query, ptr, 4u, 0u);
			if (hr == 0 && *(uint*)ptr != 0)
			{
				return 1;
			}
			if (hr < 0)
			{
				return -1;
			}
			if (pollOnce || ct.IsCancellationRequested)
			{
				return 0;
			}
			if (Stopwatch.GetTimestamp() > num)
			{
				break;
			}
			Thread.Sleep(1);
		}
		return -2;
	}
}
