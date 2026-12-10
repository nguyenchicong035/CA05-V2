using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace SysInfoWpf.Services;

public static class GpuCopyStress
{
	private struct QueueDesc
	{
		public int Type;

		public int Priority;

		public uint Flags;

		public uint NodeMask;
	}

	private struct HeapProps
	{
		public int Type;

		public int CpuPage;

		public int MemPool;

		public uint CreationNode;

		public uint VisibleNode;
	}

	private struct ResDesc
	{
		public int Dimension;

		public ulong Alignment;

		public ulong Width;

		public uint Height;

		public ushort DepthOrArraySize;

		public ushort MipLevels;

		public int Format;

		public uint SampleCount;

		public uint SampleQuality;

		public int Layout;

		public int Flags;
	}

	private static volatile bool _active;

	private static volatile string _status = "";

	private const int FL_11_0 = 45056;

	private static Guid IID_Device = new Guid("189819f1-1db6-4b57-be54-1821339b85f7");

	private static Guid IID_Queue = new Guid("0ec870a6-5d7e-4c22-8cfc-5baae07616ed");

	private static Guid IID_Alloc = new Guid("6102dee4-af59-4b09-b999-b44d73f09b24");

	private static Guid IID_List = new Guid("5b160d0f-ac1b-4185-8ba8-b3ae42a5a455");

	private static Guid IID_Res = new Guid("696442be-a72e-4059-bc79-5b5c98040fad");

	private static Guid IID_Fence = new Guid("0a753dcf-c4d8-4b91-adf6-be5a60d95a76");

	public static bool Active => _active;

	public static string Status => _status;

	[DllImport("d3d12.dll", ExactSpelling = true)]
	private static extern int D3D12CreateDevice(nint pAdapter, int minimumFeatureLevel, ref Guid riid, out nint ppDevice);

	private unsafe static void Rel(ref nint p)
	{
		if (p != IntPtr.Zero)
		{
			try
			{
				((delegate* unmanaged[Stdcall]<nint, int>)GpuStress.VFn(p, 2))(p);
			}
			catch
			{
			}
			p = IntPtr.Zero;
		}
	}

	public unsafe static void Run(CancellationToken ct, long preferLuid)
	{
		_active = false;
		_status = "Khởi tạo D3D12 Copy…";
		nint p = IntPtr.Zero;
		nint ppDevice = IntPtr.Zero;
		nint p2 = IntPtr.Zero;
		nint p3 = IntPtr.Zero;
		nint p4 = IntPtr.Zero;
		nint res = IntPtr.Zero;
		nint res2 = IntPtr.Zero;
		nint p5 = IntPtr.Zero;
		try
		{
			p = GpuStress.PickAdapter(preferLuid, out var name, out var _);
			if (p == IntPtr.Zero)
			{
				_status = "Không tìm thấy GPU cho tải Copy.";
				return;
			}
			Guid riid = IID_Device;
			int num = D3D12CreateDevice(p, 45056, ref riid, out ppDevice);
			Rel(ref p);
			if (num < 0 || ppDevice == IntPtr.Zero)
			{
				_status = "GPU không hỗ trợ D3D12 — bỏ qua tải Copy.";
				return;
			}
			QueueDesc queueDesc = new QueueDesc
			{
				Type = 3,
				Priority = 0,
				Flags = 0u,
				NodeMask = 0u
			};
			Guid g = IID_Queue;
			if (((delegate* unmanaged[Stdcall]<nint, QueueDesc*, Guid*, nint*, int>)GpuStress.VFn(ppDevice, 8))(ppDevice, &queueDesc, AsPtr(ref g), AsOut(ref p2)) < 0 || p2 == IntPtr.Zero)
			{
				_status = "Không tạo được hàng đợi Copy.";
				return;
			}
			Guid g2 = IID_Alloc;
			if (((delegate* unmanaged[Stdcall]<nint, int, Guid*, nint*, int>)GpuStress.VFn(ppDevice, 9))(ppDevice, 3, AsPtr(ref g2), AsOut(ref p3)) < 0 || p3 == IntPtr.Zero)
			{
				_status = "Không tạo được command allocator.";
				return;
			}
			Guid g3 = IID_List;
			if (((delegate* unmanaged[Stdcall]<nint, uint, int, nint, nint, Guid*, nint*, int>)GpuStress.VFn(ppDevice, 12))(ppDevice, 0u, 3, p3, IntPtr.Zero, AsPtr(ref g3), AsOut(ref p4)) < 0 || p4 == IntPtr.Zero)
			{
				_status = "Không tạo được command list.";
				return;
			}
			ulong bytes = 134217728uL;
			if (!CreateBuffer(ppDevice, bytes, out res))
			{
				_status = "Không cấp phát được bộ đệm nguồn.";
				return;
			}
			if (!CreateBuffer(ppDevice, bytes, out res2))
			{
				_status = "Không cấp phát được bộ đệm đích.";
				return;
			}
			Guid g4 = IID_Fence;
			if (((delegate* unmanaged[Stdcall]<nint, ulong, uint, Guid*, nint*, int>)GpuStress.VFn(ppDevice, 36))(ppDevice, 0uL, 0u, AsPtr(ref g4), AsOut(ref p5)) < 0 || p5 == IntPtr.Zero)
			{
				_status = "Không tạo được fence.";
				return;
			}
			delegate* unmanaged[Stdcall]<nint, int> obj = (delegate* unmanaged[Stdcall]<nint, int>)GpuStress.VFn(p4, 9);
			delegate* unmanaged[Stdcall]<nint, nint, nint, int> obj2 = (delegate* unmanaged[Stdcall]<nint, nint, nint, int>)GpuStress.VFn(p4, 10);
			delegate* unmanaged[Stdcall]<nint, nint, nint, void> obj3 = (delegate* unmanaged[Stdcall]<nint, nint, nint, void>)GpuStress.VFn(p4, 17);
			delegate* unmanaged[Stdcall]<nint, int> obj4 = (delegate* unmanaged[Stdcall]<nint, int>)GpuStress.VFn(p3, 8);
			delegate* unmanaged[Stdcall]<nint, uint, nint*, void> obj5 = (delegate* unmanaged[Stdcall]<nint, uint, nint*, void>)GpuStress.VFn(p2, 10);
			delegate* unmanaged[Stdcall]<nint, nint, ulong, int> obj6 = (delegate* unmanaged[Stdcall]<nint, nint, ulong, int>)GpuStress.VFn(p2, 14);
			delegate* unmanaged[Stdcall]<nint, ulong> obj7 = (delegate* unmanaged[Stdcall]<nint, ulong>)GpuStress.VFn(p5, 8);
			Marshal.ThrowExceptionForHR(obj(p4));
			ulong num2 = 0uL;
			_active = true;
			_status = "Đang tải khối Copy (D3D12) trên " + name;
			while (!ct.IsCancellationRequested)
			{
				Marshal.ThrowExceptionForHR(obj4(p3));
				Marshal.ThrowExceptionForHR(obj2(p4, p3, IntPtr.Zero));
				for (int i = 0; i < 8; i++)
				{
					obj3(p4, res2, res);
				}
				Marshal.ThrowExceptionForHR(obj(p4));
				nint num3 = p4;
				obj5(p2, 1u, &num3);
				num2++;
				Marshal.ThrowExceptionForHR(obj6(p2, p5, num2));
				long num4 = Environment.TickCount64 + 3000;
				while (obj7(p5) < num2)
				{
					if (ct.IsCancellationRequested)
					{
						_active = false;
						return;
					}
					if (Environment.TickCount64 > num4)
					{
						_status = "Khối Copy không phản hồi — đã dừng.";
						_active = false;
						return;
					}
					Thread.Sleep(1);
				}
			}
		}
		catch (Exception ex)
		{
			_status = (LanguageManager.IsEnglish ? "Copy load failed: " : "Tải Copy lỗi: ") + ex.Message;
			Diag.Silent("GpuCopyStress.Run", ex);
		}
		finally
		{
			_active = false;
			Rel(ref p5);
			Rel(ref res2);
			Rel(ref res);
			Rel(ref p4);
			Rel(ref p3);
			Rel(ref p2);
			Rel(ref ppDevice);
			Rel(ref p);
		}
	}

	private unsafe static bool CreateBuffer(nint dev, ulong bytes, out nint res)
	{
		res = IntPtr.Zero;
		HeapProps heapProps = new HeapProps
		{
			Type = 1,
			CpuPage = 0,
			MemPool = 0,
			CreationNode = 1u,
			VisibleNode = 1u
		};
		ResDesc resDesc = new ResDesc
		{
			Dimension = 1,
			Alignment = 0uL,
			Width = bytes,
			Height = 1u,
			DepthOrArraySize = 1,
			MipLevels = 1,
			Format = 0,
			SampleCount = 1u,
			SampleQuality = 0u,
			Layout = 1,
			Flags = 0
		};
		Guid iID_Res = IID_Res;
		if (((delegate* unmanaged[Stdcall]<nint, HeapProps*, uint, ResDesc*, int, nint, Guid*, nint*, int>)GpuStress.VFn(dev, 27))(dev, &heapProps, 0u, &resDesc, 0, IntPtr.Zero, &iID_Res, (nint*)Unsafe.AsPointer(in res)) >= 0)
		{
			return res != IntPtr.Zero;
		}
		return false;
	}

	private unsafe static Guid* AsPtr(ref Guid g)
	{
		return (Guid*)Unsafe.AsPointer(in g);
	}

	private unsafe static nint* AsOut(ref nint p)
	{
		return (nint*)Unsafe.AsPointer(in p);
	}
}
