using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace SysInfoWpf.Services;

public static class GpuVramDevice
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

	private struct Barrier
	{
		public int Type;

		public int Flags;

		public nint Res;

		public uint Sub;

		public int Before;

		public int After;

		public int Pad;
	}

	private sealed class EngineException : Exception
	{
		public readonly bool Lost;

		public EngineException(string m, bool lost = false)
			: base(m)
		{
			Lost = lost;
		}
	}

	private sealed class Engine : IDisposable
	{
		private sealed class Blk : GpuVramAutoMax.IVramBlock, IDisposable
		{
			public nint Res;

			public ulong Va;

			public long Len;

			public long LengthBytes => Len;

			public void Dispose()
			{
				Rel(ref Res);
			}
		}

		private sealed class Tracked : GpuVramAutoMax.IVramBlock, IDisposable
		{
			private readonly Engine _e;

			private readonly Blk _b;

			public long LengthBytes => _b.Len;

			public Tracked(Engine e, Blk b)
			{
				_e = e;
				_b = b;
			}

			public void Dispose()
			{
				int num = _e._blocks.IndexOf(_b);
				if (num >= 0)
				{
					_e._blocks.RemoveAt(num);
				}
				_e._live.BlockCount = _e._blocks.Count;
				if (_e._blocks.Count < _e._live.Cells.Length)
				{
					_e._live.Cells[_e._blocks.Count] = 0;
				}
				Interlocked.Add(ref _e._live.AllocatedBytes, -_b.Len);
				_b.Dispose();
			}
		}

		private readonly GpuVramLive _live;

		private nint _adapter3;

		private nint _dev;

		private nint _queue;

		private nint _rootSig;

		private nint _pso;

		private nint _fence;

		private nint _err;

		private nint _rb;

		private nint _up;

		private nint _event;

		private readonly nint[] _alloc = new nint[3];

		private readonly nint[] _list = new nint[3];

		private readonly ulong[] _slotFence = new ulong[3];

		private int _slot;

		private ulong _fenceVal;

		private unsafe uint* _rbPtr;

		private ulong _errVa;

		private readonly List<Blk> _blocks = new List<Blk>();

		private int _heapFlags = 4096;

		private uint _lastErrWords;

		private uint _lastBits;

		private readonly uint[] _lastBlockErr = new uint[4096];

		private double _readSum;

		private double _readSec;

		private double _writeSum;

		private double _writeSec;

		private double _allSum;

		private double _allSec;

		public Engine(GpuVramLive live)
		{
			_live = live;
		}

		private void Check(int hr, string what)
		{
			if (hr >= 0)
			{
				return;
			}
			if (IsLost(hr))
			{
				throw new EngineException(LostText(hr), lost: true);
			}
			throw new EngineException(L($"{what} lỗi (0x{hr:X8})", $"{what} failed (0x{hr:X8})"));
		}

		private unsafe string LostText(int hr)
		{
			int num = 0;
			try
			{
				if (_dev != IntPtr.Zero)
				{
					num = ((delegate* unmanaged[Stdcall]<nint, int>)V(_dev, 37))(_dev);
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("GpuVramDevice.Reason", ex);
			}
			string text = "0x" + ((num != 0) ? num : hr).ToString("X8");
			return L("Driver GPU bị reset / mất thiết bị (TDR, " + text + "). Đã dừng an toàn.", "GPU driver reset / device removed (TDR, " + text + "). Stopped safely.");
		}

		public unsafe void Open(long preferLuid)
		{
			nint p = GpuStress.PickAdapter(preferLuid, out var name, out var luid);
			if (p == IntPtr.Zero)
			{
				throw new EngineException(L("Không tìm thấy card đồ họa để kiểm tra VRAM.", "No graphics card found for the VRAM test."));
			}
			try
			{
				_live.AdapterName = name;
				foreach (GpuStress.AdapterDesc item in GpuStress.ListAdapters())
				{
					if (item.Luid == luid)
					{
						_live.TotalVramBytes = item.DedicatedVideoMemory;
						break;
					}
				}
				if (_live.TotalVramBytes < 268435456)
				{
					throw new EngineException(L(name + " không có VRAM riêng (card tích hợp) — VRAM Auto-Max chỉ dành cho card rời.", name + " has no dedicated VRAM (integrated GPU) — VRAM Auto-Max is for discrete GPUs only."));
				}
				Guid iID_Adapter = IID_Adapter3;
				nint zero = IntPtr.Zero;
				if (((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)V(p, 0))(p, &iID_Adapter, &zero) >= 0)
				{
					_adapter3 = zero;
				}
				Guid iID_Device = IID_Device;
				nint zero2 = IntPtr.Zero;
				int num;
				try
				{
					num = D3D12CreateDevice(p, 45056, &iID_Device, &zero2);
				}
				catch (Exception ex)
				{
					Diag.Silent("GpuVramDevice.CreateDevice", ex);
					num = -1;
				}
				if (num < 0 || zero2 == IntPtr.Zero)
				{
					throw new EngineException(L($"{name} không hỗ trợ Direct3D 12 (0x{num:X8}) — không chạy được VRAM Auto-Max.", $"{name} does not support Direct3D 12 (0x{num:X8}) — VRAM Auto-Max cannot run."));
				}
				_dev = zero2;
			}
			finally
			{
				Rel(ref p);
			}
			QueueDesc queueDesc = new QueueDesc
			{
				Type = 2
			};
			Guid iID_Queue = IID_Queue;
			nint zero3 = IntPtr.Zero;
			Check(((delegate* unmanaged[Stdcall]<nint, QueueDesc*, Guid*, nint*, int>)V(_dev, 8))(_dev, &queueDesc, &iID_Queue, &zero3), "CreateCommandQueue");
			_queue = zero3;
			for (int i = 0; i < 3; i++)
			{
				Guid iID_Alloc = IID_Alloc;
				nint zero4 = IntPtr.Zero;
				Check(((delegate* unmanaged[Stdcall]<nint, int, Guid*, nint*, int>)V(_dev, 9))(_dev, 2, &iID_Alloc, &zero4), "CreateCommandAllocator");
				_alloc[i] = zero4;
				Guid iID_List = IID_List;
				nint zero5 = IntPtr.Zero;
				Check(((delegate* unmanaged[Stdcall]<nint, uint, int, nint, nint, Guid*, nint*, int>)V(_dev, 12))(_dev, 0u, 2, zero4, IntPtr.Zero, &iID_List, &zero5), "CreateCommandList");
				_list[i] = zero5;
				Check(((delegate* unmanaged[Stdcall]<nint, int>)V(zero5, 9))(zero5), "Close");
			}
			Guid iID_Fence = IID_Fence;
			nint zero6 = IntPtr.Zero;
			Check(((delegate* unmanaged[Stdcall]<nint, ulong, uint, Guid*, nint*, int>)V(_dev, 36))(_dev, 0uL, 0u, &iID_Fence, &zero6), "CreateFence");
			_fence = zero6;
			_event = CreateEventW(IntPtr.Zero, 0, 0, IntPtr.Zero);
			if (_event == IntPtr.Zero)
			{
				throw new EngineException(L("Không tạo được sự kiện chờ GPU.", "Could not create the GPU wait event."));
			}
			CreatePipeline();
			_err = CreateBuffer(1, 32768L, 1024, 4, out var hr);
			Check(hr, "CreateCommittedResource(err)");
			_rb = CreateBuffer(3, 32768L, 1024, 0, out var hr2);
			Check(hr2, "CreateCommittedResource(readback)");
			_up = CreateBuffer(2, 256L, 2755, 0, out var hr3);
			Check(hr3, "CreateCommittedResource(upload)");
			void* rbPtr = null;
			Check(((delegate* unmanaged[Stdcall]<nint, uint, void*, void**, int>)V(_rb, 8))(_rb, 0u, null, &rbPtr), "Map(readback)");
			_rbPtr = (uint*)rbPtr;
			void* ptr = null;
			Check(((delegate* unmanaged[Stdcall]<nint, uint, void*, void**, int>)V(_up, 8))(_up, 0u, null, &ptr), "Map(upload)");
			for (int j = 0; j < 64; j++)
			{
				((int*)ptr)[j] = -559038737 ^ j;
			}
			((delegate* unmanaged[Stdcall]<nint, uint, void*, void>)V(_up, 9))(_up, 0u, null);
			_errVa = ((delegate* unmanaged[Stdcall]<nint, ulong>)V(_err, 11))(_err);
			ZeroErrBuffer();
		}

		private unsafe void CreatePipeline()
		{
			nint p = GpuStress.Compile("\r\nRWByteAddressBuffer Buf : register(u0);\r\nRWByteAddressBuffer Err : register(u1);\r\ncbuffer P : register(b0) { uint Op; uint Kind; uint Seed; uint Inv; uint Key; uint Count4; uint BlockIdx; uint Pad0; };\r\nuint H(uint x) { x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; x ^= x >> 16; return x; }\r\nuint Pat(uint w)\r\n{\r\n    if (Kind == 1u) return ((w + Seed) & 1u) != 0u ? 0xAAAAAAAAu : 0x55555555u;\r\n    if (Kind == 2u) return 1u << ((w + Seed) & 31u);\r\n    return H(w ^ Key);\r\n}\r\nvoid Fault(uint i, uint4 e, uint4 g)\r\n{\r\n    uint4 d = e ^ g;\r\n    uint n = (d.x != 0u ? 1u : 0u) + (d.y != 0u ? 1u : 0u) + (d.z != 0u ? 1u : 0u) + (d.w != 0u ? 1u : 0u);\r\n    uint bits = countbits(d.x) + countbits(d.y) + countbits(d.z) + countbits(d.w);\r\n    uint old;\r\n    Err.InterlockedAdd(0, n, old);\r\n    Err.InterlockedAdd(4, bits);\r\n    Err.InterlockedAdd(256u + BlockIdx * 4u, n);\r\n    if (old < 8u)\r\n    {\r\n        uint c = d.x != 0u ? 0u : (d.y != 0u ? 1u : (d.z != 0u ? 2u : 3u));\r\n        uint ev = c == 0u ? e.x : (c == 1u ? e.y : (c == 2u ? e.z : e.w));\r\n        uint gv = c == 0u ? g.x : (c == 1u ? g.y : (c == 2u ? g.z : g.w));\r\n        Err.Store4(16u + old * 16u, uint4(BlockIdx, i * 16u + c * 4u, ev, gv));\r\n    }\r\n}\r\n[numthreads(256, 1, 1)]\r\nvoid main(uint3 gid : SV_GroupID, uint3 tid : SV_GroupThreadID)\r\n{\r\n    uint inv = Inv != 0u ? 0xFFFFFFFFu : 0u;\r\n    uint b = gid.x * 1024u + tid.x;\r\n    [unroll] for (uint k = 0u; k < 4u; k++)\r\n    {\r\n        uint i = b + k * 256u;\r\n        if (i < Count4)\r\n        {\r\n            uint w = i * 4u;\r\n            uint4 p = uint4(Pat(w), Pat(w + 1u), Pat(w + 2u), Pat(w + 3u)) ^ inv;\r\n            if (Op == 0u) Buf.Store4(i * 16u, p);\r\n            else\r\n            {\r\n                uint4 g = Buf.Load4(i * 16u);\r\n                if (any(g != p)) Fault(i, p, g);\r\n                if (Op == 1u) Buf.Store4(i * 16u, ~p);\r\n            }\r\n        }\r\n    }\r\n}", "main", "cs_5_0", out var error);
			if (p == IntPtr.Zero)
			{
				throw new EngineException(L("Biên dịch shader kiểm VRAM lỗi: " + error, "VRAM test shader failed to compile: " + error));
			}
			nint p2 = IntPtr.Zero;
			nint p3 = IntPtr.Zero;
			try
			{
				byte* ptr = stackalloc byte[96];
				for (int i = 0; i < 96; i++)
				{
					ptr[i] = 0;
				}
				*(int*)ptr = 1;
				((int*)ptr)[2] = 0;
				((int*)ptr)[3] = 0;
				((int*)ptr)[4] = 8;
				((int*)ptr)[8] = 4;
				((int*)ptr)[10] = 0;
				((int*)ptr)[16] = 4;
				((int*)ptr)[18] = 1;
				byte* ptr2 = stackalloc byte[40];
				for (int j = 0; j < 40; j++)
				{
					ptr2[j] = 0;
				}
				*(int*)ptr2 = 3;
				*(byte**)(ptr2 + 8) = ptr;
				int hr = D3D12SerializeRootSignature(ptr2, 1, &p2, &p3);
				Check(hr, "D3D12SerializeRootSignature");
				void* ptr3 = ((delegate* unmanaged[Stdcall]<nint, void*>)V(p2, 3))(p2);
				nuint num = ((delegate* unmanaged[Stdcall]<nint, nuint>)V(p2, 4))(p2);
				Guid iID_RootSig = IID_RootSig;
				nint zero = IntPtr.Zero;
				Check(((delegate* unmanaged[Stdcall]<nint, uint, void*, nuint, Guid*, nint*, int>)V(_dev, 16))(_dev, 0u, ptr3, num, &iID_RootSig, &zero), "CreateRootSignature");
				_rootSig = zero;
				void* ptr4 = ((delegate* unmanaged[Stdcall]<nint, void*>)V(p, 3))(p);
				nuint num2 = ((delegate* unmanaged[Stdcall]<nint, nuint>)V(p, 4))(p);
				byte* ptr5 = stackalloc byte[56];
				for (int k = 0; k < 56; k++)
				{
					ptr5[k] = 0;
				}
				*(nint*)ptr5 = _rootSig;
				*(void**)(ptr5 + 8) = ptr4;
				*(nuint*)(ptr5 + 16) = num2;
				Guid iID_Pso = IID_Pso;
				nint zero2 = IntPtr.Zero;
				Check(((delegate* unmanaged[Stdcall]<nint, void*, Guid*, nint*, int>)V(_dev, 11))(_dev, ptr5, &iID_Pso, &zero2), "CreateComputePipelineState");
				_pso = zero2;
			}
			finally
			{
				Rel(ref p);
				Rel(ref p2);
				Rel(ref p3);
			}
		}

		private unsafe nint CreateBuffer(int heap, long bytes, int state, int resFlags, out int hr)
		{
			HeapProps heapProps = new HeapProps
			{
				Type = heap,
				CreationNode = 1u,
				VisibleNode = 1u
			};
			ResDesc resDesc = new ResDesc
			{
				Dimension = 1,
				Width = (ulong)bytes,
				Height = 1u,
				DepthOrArraySize = 1,
				MipLevels = 1,
				SampleCount = 1u,
				Layout = 1,
				Flags = resFlags
			};
			Guid iID_Res = IID_Res;
			nint zero = IntPtr.Zero;
			int num = ((heap == 1) ? _heapFlags : 0);
			hr = ((delegate* unmanaged[Stdcall]<nint, HeapProps*, int, ResDesc*, int, nint, Guid*, nint*, int>)V(_dev, 27))(_dev, &heapProps, num, &resDesc, state, IntPtr.Zero, &iID_Res, &zero);
			if (hr == -2147024809 && num != 0)
			{
				_heapFlags = 0;
				zero = IntPtr.Zero;
				hr = ((delegate* unmanaged[Stdcall]<nint, HeapProps*, int, ResDesc*, int, nint, Guid*, nint*, int>)V(_dev, 27))(_dev, &heapProps, 0, &resDesc, state, IntPtr.Zero, &iID_Res, &zero);
			}
			if (hr < 0)
			{
				return IntPtr.Zero;
			}
			return zero;
		}

		private unsafe bool QueryMem(out long budget, out long usage)
		{
			budget = (usage = 0L);
			if (_adapter3 == IntPtr.Zero)
			{
				return false;
			}
			try
			{
				ulong* ptr = stackalloc ulong[4];
				if (((delegate* unmanaged[Stdcall]<nint, uint, int, ulong*, int>)V(_adapter3, 14))(_adapter3, 0u, 0, ptr) < 0)
				{
					return false;
				}
				budget = (long)Math.Min(*ptr, 9223372036854775807uL);
				usage = (long)Math.Min(ptr[1], 9223372036854775807uL);
				return budget > 0;
			}
			catch (Exception ex)
			{
				Diag.Silent("GpuVramDevice.QueryMem", ex);
				return false;
			}
		}

		public void Allocate(CancellationToken ct)
		{
			_live.Phase = GpuVramLive.Stage.Allocating;
			bool haveBudget = QueryMem(out var budget, out var usage);
			if (!haveBudget)
			{
				budget = _live.TotalVramBytes;
				usage = 0L;
			}
			long num = Math.Max(0L, budget - usage);
			_live.BudgetBytes = budget;
			_live.FreeBytesAtStart = num;
			long limitBytes = budget - GpuVramAutoMax.ReserveBytes(num);
			int lostHr = 0;
			GpuVramAutoMax.AllocResult allocResult = GpuVramAutoMax.AllocateUntilRefused(AllocOne, haveBudget ? new Func<long>(Used) : null, limitBytes, 67108864L, ct);
			if (lostHr != 0)
			{
				throw new EngineException(LostText(lostHr), lost: true);
			}
			if (allocResult.Blocks.Count == 0 && !ct.IsCancellationRequested)
			{
				throw new EngineException(L("Driver không cho cấp phát VRAM (card đang bận hoặc hết bộ nhớ).", "The driver refused to allocate VRAM (card busy or out of memory)."));
			}
			unsafe GpuVramAutoMax.IVramBlock AllocOne(long bytes)
			{
				nint num2 = CreateBuffer(1, bytes, 8, 4, out var hr);
				if (num2 == IntPtr.Zero)
				{
					if (IsLost(hr))
					{
						lostHr = hr;
					}
					return null;
				}
				Blk blk = new Blk
				{
					Res = num2,
					Len = bytes,
					Va = ((delegate* unmanaged[Stdcall]<nint, ulong>)V(num2, 11))(num2)
				};
				int count = _blocks.Count;
				_blocks.Add(blk);
				if (count < _live.Cells.Length)
				{
					_live.Cells[count] = 1;
				}
				_live.BlockCount = _blocks.Count;
				Interlocked.Add(ref _live.AllocatedBytes, bytes);
				return new Tracked(this, blk);
			}
			long Used()
			{
				if (!haveBudget || !QueryMem(out var _, out var usage2))
				{
					return -1L;
				}
				return usage2;
			}
		}

		private unsafe delegate* unmanaged[Stdcall]<nint, int> FnClose(nint l)
		{
			return (delegate* unmanaged[Stdcall]<nint, int>)V(l, 9);
		}

		private unsafe nint BeginList()
		{
			int slot = _slot;
			WaitFence(_slotFence[slot]);
			nint num = _alloc[slot];
			nint num2 = _list[slot];
			Check(((delegate* unmanaged[Stdcall]<nint, int>)V(num, 8))(num), "CommandAllocator.Reset");
			Check(((delegate* unmanaged[Stdcall]<nint, nint, nint, int>)V(num2, 10))(num2, num, _pso), "CommandList.Reset");
			((delegate* unmanaged[Stdcall]<nint, nint, void>)V(num2, 29))(num2, _rootSig);
			((delegate* unmanaged[Stdcall]<nint, uint, ulong, void>)V(num2, 41))(num2, 2u, _errVa);
			return num2;
		}

		private unsafe ulong Submit(nint l)
		{
			Check(FnClose(l)(l), "CommandList.Close");
			nint num = l;
			((delegate* unmanaged[Stdcall]<nint, uint, nint*, void>)V(_queue, 10))(_queue, 1u, &num);
			ulong num2 = ++_fenceVal;
			Check(((delegate* unmanaged[Stdcall]<nint, nint, ulong, int>)V(_queue, 14))(_queue, _fence, num2), "Signal");
			_slotFence[_slot] = num2;
			_slot = (_slot + 1) % 3;
			return num2;
		}

		private unsafe ulong Completed()
		{
			ulong num = ((delegate* unmanaged[Stdcall]<nint, ulong>)V(_fence, 8))(_fence);
			if (num == ulong.MaxValue)
			{
				throw new EngineException(LostText(-2005270523), lost: true);
			}
			return num;
		}

		private unsafe void WaitFence(ulong v)
		{
			if (v == 0L || Completed() >= v)
			{
				return;
			}
			long num = Environment.TickCount64 + 10000;
			while (Completed() < v)
			{
				int num2 = ((delegate* unmanaged[Stdcall]<nint, ulong, nint, int>)V(_fence, 9))(_fence, v, _event);
				if (num2 < 0)
				{
					Check(num2, "SetEventOnCompletion");
					Thread.Sleep(1);
				}
				else
				{
					WaitForSingleObject(_event, 200u);
				}
				if (Environment.TickCount64 > num)
				{
					throw new EngineException(L("GPU không phản hồi quá 10 giây (treo / TDR). Đã dừng an toàn.", "The GPU did not respond for 10 seconds (hang / TDR). Stopped safely."), lost: true);
				}
			}
		}

		private unsafe void Transition(nint l, nint res, int before, int after)
		{
			Barrier barrier = new Barrier
			{
				Type = 0,
				Res = res,
				Sub = uint.MaxValue,
				Before = before,
				After = after
			};
			((delegate* unmanaged[Stdcall]<nint, uint, Barrier*, void>)V(l, 26))(l, 1u, &barrier);
		}

		private unsafe void UavBarrier(nint l)
		{
			Barrier barrier = new Barrier
			{
				Type = 2,
				Res = IntPtr.Zero
			};
			((delegate* unmanaged[Stdcall]<nint, uint, Barrier*, void>)V(l, 26))(l, 1u, &barrier);
		}

		private unsafe void Copy(nint l, nint dst, ulong dOff, nint src, ulong sOff, ulong n)
		{
			((delegate* unmanaged[Stdcall]<nint, nint, ulong, nint, ulong, ulong, void>)V(l, 15))(l, dst, dOff, src, sOff, n);
		}

		private unsafe void ZeroErrBuffer()
		{
			nint p = CreateBuffer(2, 32768L, 2755, 0, out var hr);
			Check(hr, "CreateCommittedResource(zero)");
			try
			{
				void* pointer = null;
				Check(((delegate* unmanaged[Stdcall]<nint, uint, void*, void**, int>)V(p, 8))(p, 0u, null, &pointer), "Map(zero)");
				new Span<byte>(pointer, 32768).Clear();
				((delegate* unmanaged[Stdcall]<nint, uint, void*, void>)V(p, 9))(p, 0u, null);
				nint l = BeginList();
				Copy(l, _err, 0uL, p, 0uL, 32768uL);
				Transition(l, _err, 1024, 8);
				WaitFence(Submit(l));
			}
			finally
			{
				Rel(ref p);
			}
		}

		public void TestLoop(TimeSpan duration, CancellationToken ct, bool injectFault)
		{
			_live.Phase = GpuVramLive.Stage.Testing;
			_live.Clock.Restart();
			int count = _blocks.Count;
			long len = _blocks[0].Len;
			int perBatch = (int)Math.Max(1L, 1073741824 / len);
			int num = 0;
			while (true)
			{
				_live.Round = num;
				GpuVramAutoMax.PassSpec[] array = GpuVramAutoMax.RoundPasses(num);
				for (int i = 0; i < array.Length; i++)
				{
					if (ct.IsCancellationRequested || _live.Clock.Elapsed >= duration)
					{
						return;
					}
					RunPass(array[i], count, perBatch);
					if (injectFault && num == 0 && i == 0)
					{
						InjectFault();
					}
				}
				_live.RoundsDone = num + 1;
				num++;
			}
		}

		private unsafe void RunPass(GpuVramAutoMax.PassSpec ps, int nBlocks, int perBatch)
		{
			_live.Pass = ps;
			byte b = (byte)((ps.Op == GpuVramAutoMax.PassOp.Write) ? 2 : 3);
			Queue<(ulong, int, int, long)> queue = new Queue<(ulong, int, int, long)>();
			Stopwatch stopwatch = Stopwatch.StartNew();
			long num = 0L;
			uint* ptr = stackalloc uint[8];
			for (int i = 0; i < nBlocks; i += perBatch)
			{
				int num2 = Math.Min(perBatch, nBlocks - i);
				bool flag = i + num2 >= nBlocks;
				nint num3 = BeginList();
				if (i == 0)
				{
					UavBarrier(num3);
				}
				long num4 = 0L;
				for (int j = i; j < i + num2; j++)
				{
					Blk blk = _blocks[j];
					uint num5 = (uint)(blk.Len / 16);
					*ptr = (uint)ps.Op;
					ptr[1] = (uint)ps.Kind;
					ptr[2] = ps.Seed;
					ptr[3] = (ps.Invert ? 1u : 0u);
					ptr[4] = GpuVramAutoMax.BlockKey((uint)j, ps.Seed);
					ptr[5] = num5;
					ptr[6] = (uint)j;
					ptr[7] = 0u;
					((delegate* unmanaged[Stdcall]<nint, uint, uint, void*, uint, void>)V(num3, 35))(num3, 0u, 8u, ptr, 0u);
					((delegate* unmanaged[Stdcall]<nint, uint, ulong, void>)V(num3, 41))(num3, 1u, blk.Va);
					uint num6 = (num5 + 1024 - 1) / 1024;
					((delegate* unmanaged[Stdcall]<nint, uint, uint, uint, void>)V(num3, 14))(num3, num6, 1u, 1u);
					num4 += blk.Len * ps.Traffic;
					if (j < _live.Cells.Length && _live.Cells[j] != 5)
					{
						_live.Cells[j] = b;
					}
				}
				if (flag)
				{
					Transition(num3, _err, 8, 2048);
					Copy(num3, _rb, 0uL, _err, 0uL, 32768uL);
					Transition(num3, _err, 2048, 8);
				}
				ulong item = Submit(num3);
				queue.Enqueue((item, i, num2, num4));
				num += num4;
				Retire(queue, all: false);
			}
			Retire(queue, all: true);
			double totalSeconds = stopwatch.Elapsed.TotalSeconds;
			ReadErrors(nBlocks);
			Interlocked.Increment(ref _live.PassesDone);
			if (totalSeconds > 0.0)
			{
				_ = (double)num / totalSeconds / 1000000000.0;
				if (ps.Op == GpuVramAutoMax.PassOp.Write)
				{
					_writeSum += num;
					_writeSec += totalSeconds;
					_live.WriteGBs = _writeSum / _writeSec / 1000000000.0;
				}
				else if (ps.Op == GpuVramAutoMax.PassOp.Verify)
				{
					_readSum += num;
					_readSec += totalSeconds;
					_live.ReadGBs = _readSum / _readSec / 1000000000.0;
				}
				_allSum += num;
				_allSec += totalSeconds;
				_live.AvgGBs = _allSum / _allSec / 1000000000.0;
			}
		}

		private void Retire(Queue<(ulong fence, int start, int count, long bytes)> q, bool all)
		{
			while (q.Count > 0)
			{
				(ulong, int, int, long) tuple = q.Peek();
				if (all)
				{
					WaitFence(tuple.Item1);
				}
				else if (Completed() < tuple.Item1)
				{
					break;
				}
				q.Dequeue();
				for (int i = tuple.Item2; i < tuple.Item2 + tuple.Item3 && i < _live.Cells.Length; i++)
				{
					if (_live.Cells[i] != 5)
					{
						_live.Cells[i] = 4;
					}
				}
				Interlocked.Add(ref _live.BytesMoved, tuple.Item4);
			}
		}

		private unsafe void ReadErrors(int nBlocks)
		{
			uint rbPtr = *_rbPtr;
			uint num = _rbPtr[1];
			uint num2 = rbPtr - _lastErrWords;
			uint num3 = num - _lastBits;
			_lastErrWords = rbPtr;
			_lastBits = num;
			if (num2 == 0 && num3 == 0)
			{
				return;
			}
			Interlocked.Add(ref _live.ErrorWords, num2);
			Interlocked.Add(ref _live.BitErrors, num3);
			for (int i = 0; i < nBlocks && i < _live.Cells.Length; i++)
			{
				uint num4 = _rbPtr[64 + i];
				if (num4 != _lastBlockErr[i])
				{
					_lastBlockErr[i] = num4;
					_live.Cells[i] = 5;
				}
			}
			if (_live.FirstFault.Length == 0)
			{
				uint* num5 = _rbPtr + 4;
				uint num6 = *num5;
				uint num7 = num5[1];
				uint value = num5[2];
				uint value2 = num5[3];
				_live.FirstFault = L($"khối {num6} (+0x{num7:X}, địa chỉ ~0x{(ulong)((long)num6 * 67108864L + num7):X}): kỳ vọng 0x{value:X8}, đọc 0x{value2:X8}", $"block {num6} (+0x{num7:X}, address ~0x{(ulong)((long)num6 * 67108864L + num7):X}): expected 0x{value:X8}, read 0x{value2:X8}");
			}
		}

		private void InjectFault()
		{
			nint l = BeginList();
			nint res = _blocks[0].Res;
			Transition(l, res, 8, 1024);
			Copy(l, res, 4096uL, _up, 0uL, 16uL);
			Transition(l, res, 1024, 8);
			WaitFence(Submit(l));
		}

		public unsafe void Dispose()
		{
			try
			{
				if (_fence != IntPtr.Zero && _fenceVal != 0 && !_live.DeviceLost)
				{
					WaitFence(_fenceVal);
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("GpuVramDevice.Drain", ex);
			}
			foreach (Blk block in _blocks)
			{
				block.Dispose();
			}
			_blocks.Clear();
			Interlocked.Exchange(ref _live.AllocatedBytes, 0L);
			try
			{
				if (_rb != IntPtr.Zero && _rbPtr != null)
				{
					((delegate* unmanaged[Stdcall]<nint, uint, void*, void>)V(_rb, 9))(_rb, 0u, null);
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("GpuVramDevice.Unmap", ex2);
			}
			_rbPtr = null;
			Rel(ref _up);
			Rel(ref _rb);
			Rel(ref _err);
			for (int i = 0; i < 3; i++)
			{
				Rel(ref _list[i]);
				Rel(ref _alloc[i]);
			}
			Rel(ref _pso);
			Rel(ref _rootSig);
			Rel(ref _fence);
			Rel(ref _queue);
			Rel(ref _dev);
			Rel(ref _adapter3);
			if (_event != IntPtr.Zero)
			{
				CloseHandle(_event);
				_event = IntPtr.Zero;
			}
		}
	}

	private const int FL_11_0 = 45056;

	private static readonly Guid IID_Device = new Guid("189819f1-1db6-4b57-be54-1821339b85f7");

	private static readonly Guid IID_Queue = new Guid("0ec870a6-5d7e-4c22-8cfc-5baae07616ed");

	private static readonly Guid IID_Alloc = new Guid("6102dee4-af59-4b09-b999-b44d73f09b24");

	private static readonly Guid IID_List = new Guid("5b160d0f-ac1b-4185-8ba8-b3ae42a5a455");

	private static readonly Guid IID_Res = new Guid("696442be-a72e-4059-bc79-5b5c98040fad");

	private static readonly Guid IID_Fence = new Guid("0a753dcf-c4d8-4b91-adf6-be5a60d95a76");

	private static readonly Guid IID_RootSig = new Guid("c54a6b66-72df-4ee8-8be5-a946a1429214");

	private static readonly Guid IID_Pso = new Guid("765a30f3-f624-4c6f-a828-ace948622445");

	private static readonly Guid IID_Adapter3 = new Guid("645967A4-1392-4310-A798-8053CE3E93FD");

	private const int STATE_UAV = 8;

	private const int STATE_COPY_DEST = 1024;

	private const int STATE_COPY_SOURCE = 2048;

	private const int STATE_GENERIC_READ = 2755;

	private const int HEAP_DEFAULT = 1;

	private const int HEAP_UPLOAD = 2;

	private const int HEAP_READBACK = 3;

	private const int HEAP_FLAG_CREATE_NOT_ZEROED = 4096;

	private const int RES_FLAG_UAV = 4;

	internal const int VtCopyBufferRegion = 15;

	private const int E_OUTOFMEMORY = -2147024882;

	private const int E_INVALIDARG = -2147024809;

	internal const int DXGI_ERROR_DEVICE_REMOVED = -2005270523;

	private const int DXGI_ERROR_DEVICE_HUNG = -2005270522;

	private const int DXGI_ERROR_DEVICE_RESET = -2005270521;

	private const int Threads = 256;

	private const int Items = 4;

	private const int ErrBufBytes = 32768;

	private const int ErrRecords = 8;

	private const long BatchBytes = 1073741824L;

	private const int Ring = 3;

	private const string Hlsl = "\r\nRWByteAddressBuffer Buf : register(u0);\r\nRWByteAddressBuffer Err : register(u1);\r\ncbuffer P : register(b0) { uint Op; uint Kind; uint Seed; uint Inv; uint Key; uint Count4; uint BlockIdx; uint Pad0; };\r\nuint H(uint x) { x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; x ^= x >> 16; return x; }\r\nuint Pat(uint w)\r\n{\r\n    if (Kind == 1u) return ((w + Seed) & 1u) != 0u ? 0xAAAAAAAAu : 0x55555555u;\r\n    if (Kind == 2u) return 1u << ((w + Seed) & 31u);\r\n    return H(w ^ Key);\r\n}\r\nvoid Fault(uint i, uint4 e, uint4 g)\r\n{\r\n    uint4 d = e ^ g;\r\n    uint n = (d.x != 0u ? 1u : 0u) + (d.y != 0u ? 1u : 0u) + (d.z != 0u ? 1u : 0u) + (d.w != 0u ? 1u : 0u);\r\n    uint bits = countbits(d.x) + countbits(d.y) + countbits(d.z) + countbits(d.w);\r\n    uint old;\r\n    Err.InterlockedAdd(0, n, old);\r\n    Err.InterlockedAdd(4, bits);\r\n    Err.InterlockedAdd(256u + BlockIdx * 4u, n);\r\n    if (old < 8u)\r\n    {\r\n        uint c = d.x != 0u ? 0u : (d.y != 0u ? 1u : (d.z != 0u ? 2u : 3u));\r\n        uint ev = c == 0u ? e.x : (c == 1u ? e.y : (c == 2u ? e.z : e.w));\r\n        uint gv = c == 0u ? g.x : (c == 1u ? g.y : (c == 2u ? g.z : g.w));\r\n        Err.Store4(16u + old * 16u, uint4(BlockIdx, i * 16u + c * 4u, ev, gv));\r\n    }\r\n}\r\n[numthreads(256, 1, 1)]\r\nvoid main(uint3 gid : SV_GroupID, uint3 tid : SV_GroupThreadID)\r\n{\r\n    uint inv = Inv != 0u ? 0xFFFFFFFFu : 0u;\r\n    uint b = gid.x * 1024u + tid.x;\r\n    [unroll] for (uint k = 0u; k < 4u; k++)\r\n    {\r\n        uint i = b + k * 256u;\r\n        if (i < Count4)\r\n        {\r\n            uint w = i * 4u;\r\n            uint4 p = uint4(Pat(w), Pat(w + 1u), Pat(w + 2u), Pat(w + 3u)) ^ inv;\r\n            if (Op == 0u) Buf.Store4(i * 16u, p);\r\n            else\r\n            {\r\n                uint4 g = Buf.Load4(i * 16u);\r\n                if (any(g != p)) Fault(i, p, g);\r\n                if (Op == 1u) Buf.Store4(i * 16u, ~p);\r\n            }\r\n        }\r\n    }\r\n}";

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	[DllImport("d3d12.dll", ExactSpelling = true)]
	private unsafe static extern int D3D12CreateDevice(nint pAdapter, int minimumFeatureLevel, Guid* riid, nint* ppDevice);

	[DllImport("d3d12.dll", ExactSpelling = true)]
	private unsafe static extern int D3D12SerializeRootSignature(void* pDesc, int version, nint* ppBlob, nint* ppError);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
	private static extern nint CreateEventW(nint attr, int manualReset, int initialState, nint name);

	[DllImport("kernel32.dll", ExactSpelling = true)]
	private static extern uint WaitForSingleObject(nint h, uint ms);

	[DllImport("kernel32.dll", ExactSpelling = true)]
	private static extern int CloseHandle(nint h);

	private unsafe static void* V(nint o, int i)
	{
		return GpuStress.VFn(o, i);
	}

	private static void Rel(ref nint p)
	{
		GpuStress.ReleaseCom(ref p);
	}

	private static bool IsLost(int hr)
	{
		if (hr != -2005270523 && hr != -2005270522)
		{
			return hr == -2005270521;
		}
		return true;
	}

	public static GpuVramAutoMax.RunStats Run(long preferLuid, TimeSpan duration, CancellationToken ct, GpuVramLive live, bool injectFault = false)
	{
		if (live == null)
		{
			live = new GpuVramLive();
		}
		live.Duration = duration;
		GpuVramAutoMax.RunStats runStats = new GpuVramAutoMax.RunStats();
		Engine engine = null;
		try
		{
			if (IntPtr.Size != 8)
			{
				throw new EngineException(L("VRAM Auto-Max chỉ chạy ở bản 64-bit.", "VRAM Auto-Max runs on 64-bit builds only."));
			}
			engine = new Engine(live);
			engine.Open(preferLuid);
			runStats.AdapterName = live.AdapterName;
			runStats.TotalVramBytes = live.TotalVramBytes;
			engine.Allocate(ct);
			runStats.FreeBytesAtStart = live.FreeBytesAtStart;
			runStats.AllocatedBytes = Interlocked.Read(in live.AllocatedBytes);
			runStats.Blocks = live.BlockCount;
			if (runStats.AllocatedBytes > 0 && !ct.IsCancellationRequested)
			{
				engine.TestLoop(duration, ct, injectFault);
			}
		}
		catch (EngineException ex)
		{
			live.Error = ex.Message;
			if (ex.Lost)
			{
				live.DeviceLost = true;
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("GpuVramDevice.Run", ex2);
			live.Error = ex2.Message;
		}
		finally
		{
			live.Phase = GpuVramLive.Stage.Releasing;
			try
			{
				engine?.Dispose();
			}
			catch (Exception ex3)
			{
				Diag.Silent("GpuVramDevice.Dispose", ex3);
			}
			live.Clock.Stop();
		}
		runStats.RoundsDone = live.RoundsDone;
		runStats.PassesDone = Interlocked.Read(in live.PassesDone);
		runStats.ErrorWords = Interlocked.Read(in live.ErrorWords);
		runStats.BitErrors = Interlocked.Read(in live.BitErrors);
		runStats.DeviceLost = live.DeviceLost;
		runStats.DeviceError = (live.DeviceLost ? live.Error : "");
		runStats.FirstFault = live.FirstFault;
		runStats.Error = live.Error ?? "";
		runStats.ReadGBs = (double.IsNaN(live.ReadGBs) ? 0.0 : live.ReadGBs);
		runStats.WriteGBs = (double.IsNaN(live.WriteGBs) ? 0.0 : live.WriteGBs);
		runStats.AvgGBs = (double.IsNaN(live.AvgGBs) ? 0.0 : live.AvgGBs);
		runStats.Elapsed = live.Clock.Elapsed;
		runStats.StoppedByUser = ct.IsCancellationRequested;
		if (runStats.FreeBytesAtStart == 0L)
		{
			runStats.FreeBytesAtStart = live.FreeBytesAtStart;
		}
		if (runStats.AllocatedBytes == 0L)
		{
			runStats.AllocatedBytes = Interlocked.Read(in live.AllocatedBytes);
		}
		live.Phase = GpuVramLive.Stage.Done;
		return runStats;
	}
}
