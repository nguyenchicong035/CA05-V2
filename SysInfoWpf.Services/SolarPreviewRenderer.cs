using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace SysInfoWpf.Services;

public sealed class SolarPreviewRenderer : IDisposable
{
	private struct Tex2DDesc
	{
		public uint Width;

		public uint Height;

		public uint MipLevels;

		public uint ArraySize;

		public uint Format;

		public uint SampleCount;

		public uint SampleQuality;

		public uint Usage;

		public uint BindFlags;

		public uint CPUAccessFlags;

		public uint MiscFlags;
	}

	private struct Viewport
	{
		public float X;

		public float Y;

		public float W;

		public float H;

		public float MinDepth;

		public float MaxDepth;
	}

	private struct Mapped
	{
		public unsafe void* Data;

		public uint RowPitch;

		public uint DepthPitch;
	}

	private struct QueryDesc
	{
		public uint Query;

		public uint MiscFlags;
	}

	private struct Disjoint
	{
		public ulong Frequency;

		public int IsDisjoint;

		public int Pad;
	}

	private const uint FormatBgra = 87u;

	private const int Ring = 3;

	private const int QRing = 4;

	private static readonly float[] LvScale = new float[7] { 1f, 1f, 0.9f, 0.9f, 0.8f, 0.7f, 0.6f };

	private static readonly int[] LvLod = new int[7] { 2, 1, 1, 0, 0, 0, 0 };

	private const double ShareIdle = 0.5;

	private const double ShareBusy = 0.3;

	private readonly Thread _thread;

	private readonly AutoResetEvent _tick = new AutoResetEvent(initialState: false);

	private readonly object _lock = new object();

	private volatile bool _stop;

	private volatile int _reqW;

	private volatile int _reqH;

	private byte[] _front = Array.Empty<byte>();

	private int _frontW;

	private int _frontH;

	private int _frontSeq;

	private int _takenSeq;

	public volatile string Error = "";

	public volatile bool Busy;

	public volatile int Fps;

	private volatile float _gpuMs = -1f;

	private volatile int _level = 2;

	private volatile bool _still;

	public double GpuMs => _gpuMs;

	public int Level => _level;

	[DllImport("d3d11.dll")]
	private static extern int D3D11CreateDevice(nint adapter, int driverType, nint software, uint flags, nint featureLevels, uint numLevels, uint sdkVersion, out nint device, out int featureLevel, out nint context);

	public SolarPreviewRenderer()
	{
		_thread = new Thread(Run, 2097152)
		{
			IsBackground = true,
			Name = "SolarPreview"
		};
		_thread.Start();
	}

	public void SetSize(int w, int h)
	{
		_reqW = Math.Max(16, w);
		_reqH = Math.Max(16, h);
	}

	public void RequestFrame()
	{
		_tick.Set();
	}

	public void RequestStill()
	{
		_still = true;
		_tick.Set();
	}

	public bool TryUseLatest(Action<byte[], int, int> use)
	{
		lock (_lock)
		{
			if (_frontSeq == _takenSeq || _frontW == 0)
			{
				return false;
			}
			_takenSeq = _frontSeq;
			use(_front, _frontW, _frontH);
			return true;
		}
	}

	public void Dispose()
	{
		_stop = true;
		_tick.Set();
		try
		{
			_thread.Join(1500);
		}
		catch (Exception ex)
		{
			Diag.Silent("SolarPreview.Join", ex);
		}
	}

	private unsafe static void* Fn(nint o, int i)
	{
		return GpuStress.VFn(o, i);
	}

	private static void Release(ref nint o)
	{
		GpuStress.ReleaseCom(ref o);
	}

	private unsafe void Run()
	{
		nint device = IntPtr.Zero;
		nint context = IntPtr.Zero;
		nint o = IntPtr.Zero;
		nint o2 = IntPtr.Zero;
		nint[] array = new nint[3];
		long[] array2 = new long[3];
		nint[] array3 = new nint[4];
		nint[] array4 = new nint[4];
		nint[] array5 = new nint[4];
		bool[] array6 = new bool[4];
		SolarScene.Gpu gpu = new SolarScene.Gpu();
		int num = 0;
		int num2 = 0;
		try
		{
			int num3 = D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0u, IntPtr.Zero, 0u, 7u, out device, out var featureLevel, out context);
			if (num3 < 0 || device == IntPtr.Zero)
			{
				Error = "D3D11CreateDevice 0x" + num3.ToString("X8");
				return;
			}
			if (featureLevel < 40960)
			{
				Error = "feature level < 10_0";
				return;
			}
			if (!gpu.Init(device, context))
			{
				Error = gpu.Error;
				return;
			}
			delegate* unmanaged[Stdcall]<nint, QueryDesc*, nint*, int> obj = (delegate* unmanaged[Stdcall]<nint, QueryDesc*, nint*, int>)Fn(device, 24);
			for (int i = 0; i < 4; i++)
			{
				nint zero = IntPtr.Zero;
				nint zero2 = IntPtr.Zero;
				nint zero3 = IntPtr.Zero;
				QueryDesc queryDesc = new QueryDesc
				{
					Query = 3u
				};
				obj(device, &queryDesc, &zero3);
				queryDesc.Query = 2u;
				obj(device, &queryDesc, &zero);
				obj(device, &queryDesc, &zero2);
				array3[i] = zero3;
				array4[i] = zero;
				array5[i] = zero2;
			}
			delegate* unmanaged[Stdcall]<nint, nint, nint, void> obj2 = (delegate* unmanaged[Stdcall]<nint, nint, nint, void>)Fn(context, 47);
			delegate* unmanaged[Stdcall]<nint, nint, uint, uint, uint, Mapped*, int> obj3 = (delegate* unmanaged[Stdcall]<nint, nint, uint, uint, uint, Mapped*, int>)Fn(context, 14);
			delegate* unmanaged[Stdcall]<nint, nint, uint, void> obj4 = (delegate* unmanaged[Stdcall]<nint, nint, uint, void>)Fn(context, 15);
			delegate* unmanaged[Stdcall]<nint, nint, void> obj5 = (delegate* unmanaged[Stdcall]<nint, nint, void>)Fn(context, 27);
			delegate* unmanaged[Stdcall]<nint, nint, void> obj6 = (delegate* unmanaged[Stdcall]<nint, nint, void>)Fn(context, 28);
			delegate* unmanaged[Stdcall]<nint, nint, void*, uint, uint, int> obj7 = (delegate* unmanaged[Stdcall]<nint, nint, void*, uint, uint, int>)Fn(context, 29);
			long timestamp = Stopwatch.GetTimestamp();
			long num4 = timestamp;
			long num5 = 0L;
			int num6 = 0;
			int num7 = 0;
			int num8 = 0;
			int num9 = 0;
			double num10 = 0.0;
			int num11 = 0;
			byte[] array7 = Array.Empty<byte>();
			Mapped mapped = default;
			Mapped mapped2 = default;
			Disjoint disjoint = default;
			ulong num23 = default;
			ulong num24 = default;
			while (!_stop)
			{
				if (!_tick.WaitOne(250))
				{
					continue;
				}
				if (_stop)
				{
					break;
				}
				bool still = _still;
				if (still)
				{
					_still = false;
				}
				num7++;
				int num12 = _level;
				if (still)
				{
					num12 = 0;
				}
				int num13 = Math.Max(16, (int)((float)_reqW * LvScale[num12]));
				int num14 = Math.Max(16, (int)((float)_reqH * LvScale[num12]));
				if (num13 > 1920)
				{
					num14 = num14 * 1920 / num13;
					num13 = 1920;
				}
				if (num13 != num || num14 != num2)
				{
					Release(ref o2);
					Release(ref o);
					for (int j = 0; j < 3; j++)
					{
						Release(ref array[j]);
						array2[j] = 0L;
					}
					num = num13;
					num2 = num14;
					Tex2DDesc tex2DDesc = new Tex2DDesc
					{
						Width = (uint)num,
						Height = (uint)num2,
						MipLevels = 1u,
						ArraySize = 1u,
						Format = 87u,
						SampleCount = 1u,
						BindFlags = 32u
					};
					nint zero4 = IntPtr.Zero;
					num3 = ((delegate* unmanaged[Stdcall]<nint, Tex2DDesc*, nint, nint*, int>)Fn(device, 5))(device, &tex2DDesc, IntPtr.Zero, &zero4);
					o = zero4;
					if (num3 < 0)
					{
						Error = "CreateTexture2D 0x" + num3.ToString("X8");
						break;
					}
					zero4 = IntPtr.Zero;
					num3 = ((delegate* unmanaged[Stdcall]<nint, nint, nint, nint*, int>)Fn(device, 9))(device, o, IntPtr.Zero, &zero4);
					o2 = zero4;
					if (num3 < 0)
					{
						Error = "CreateRenderTargetView 0x" + num3.ToString("X8");
						break;
					}
					tex2DDesc.BindFlags = 0u;
					tex2DDesc.Usage = 3u;
					tex2DDesc.CPUAccessFlags = 131072u;
					for (int k = 0; k < 3; k++)
					{
						zero4 = IntPtr.Zero;
						num3 = ((delegate* unmanaged[Stdcall]<nint, Tex2DDesc*, nint, nint*, int>)Fn(device, 5))(device, &tex2DDesc, IntPtr.Zero, &zero4);
						array[k] = zero4;
						if (num3 < 0)
						{
							Error = "CreateTexture2D staging 0x" + num3.ToString("X8");
							return;
						}
					}
					nint num15 = o2;
					((delegate* unmanaged[Stdcall]<nint, uint, nint*, nint, void>)Fn(context, 33))(context, 1u, &num15, IntPtr.Zero);
					Viewport viewport = new Viewport
					{
						W = num,
						H = num2,
						MaxDepth = 1f
					};
					((delegate* unmanaged[Stdcall]<nint, uint, Viewport*, void>)Fn(context, 44))(context, 1u, &viewport);
					array7 = new byte[num * num2 * 4];
				}
				int num16 = (int)(num5 % 4);
				int num17;
				if (array3[num16] != IntPtr.Zero && array4[num16] != IntPtr.Zero && array5[num16] != IntPtr.Zero)
				{
					num17 = ((!array6[num16]) ? 1 : 0);
					if (num17 != 0)
					{
						obj5(context, array3[num16]);
						obj6(context, array4[num16]);
					}
				}
				else
				{
					num17 = 0;
				}
				gpu.Frame(context, (float)((double)(Stopwatch.GetTimestamp() - timestamp) / (double)Stopwatch.Frequency), num, num2, LvLod[num12]);
				if (num17 != 0)
				{
					obj6(context, array5[num16]);
					obj6(context, array3[num16]);
					array6[num16] = true;
				}
				num5++;
				int num18 = (int)(num5 % 3);
				obj2(context, array[num18], o);
				array2[num18] = num5;
				((delegate* unmanaged[Stdcall]<nint, void>)Fn(context, 111))(context);
				if (still)
				{
					if (obj3(context, array[num18], 0u, 1u, 0u, &mapped) >= 0)
					{
						int num19 = num * 4;
						fixed (byte* ptr = array7)
						{
							for (int l = 0; l < num2; l++)
							{
								Buffer.MemoryCopy((byte*)mapped.Data + l * mapped.RowPitch, ptr + l * num19, num19, num19);
							}
						}
						obj4(context, array[num18], 0u);
						array2[num18] = 0L;
						lock (_lock)
						{
							byte[] front = _front;
							_front = array7;
							array7 = ((front.Length == _front.Length) ? front : new byte[_front.Length]);
							_frontW = num;
							_frontH = num2;
							_frontSeq++;
						}
					}
					num7--;
					continue;
				}
				for (int num20 = 2; num20 >= 1; num20--)
				{
					int num21 = (int)((num5 - num20) % 3);
					if (num5 - num20 > 0 && array2[num21] == num5 - num20)
					{
						num3 = obj3(context, array[num21], 0u, 1u, 1048576u, &mapped2);
						if (num3 >= 0)
						{
							int num22 = num * 4;
							fixed (byte* ptr2 = array7)
							{
								for (int m = 0; m < num2; m++)
								{
									Buffer.MemoryCopy((byte*)mapped2.Data + m * mapped2.RowPitch, ptr2 + m * num22, num22, num22);
								}
							}
							obj4(context, array[num21], 0u);
							array2[num21] = 0L;
							lock (_lock)
							{
								byte[] front2 = _front;
								_front = array7;
								array7 = ((front2.Length == _front.Length) ? front2 : new byte[_front.Length]);
								_frontW = num;
								_frontH = num2;
								_frontSeq++;
							}
							num6++;
							break;
						}
					}
				}
				for (int n = 0; n < 4; n++)
				{
					if (array6[n] && obj7(context, array3[n], &disjoint, (uint)sizeof(Disjoint), 1u) == 0 && obj7(context, array4[n], &num23, 8u, 1u) == 0 && obj7(context, array5[n], &num24, 8u, 1u) == 0)
					{
						array6[n] = false;
						double num25 = ((disjoint.Frequency != 0 && num24 > num23) ? ((double)(num24 - num23) * 1000.0 / (double)disjoint.Frequency) : (-1.0));
						if (num25 > 0.0 && num25 < 200.0)
						{
							num10 += num25;
							num11++;
						}
					}
				}
				long timestamp2 = Stopwatch.GetTimestamp();
				double num26 = (double)(timestamp2 - num4) / (double)Stopwatch.Frequency;
				if (!(num26 >= 0.5))
				{
					continue;
				}
				double val = (double)num7 / num26;
				Fps = (int)Math.Round((double)num6 / num26);
				double num27 = ((num11 > 0) ? (num10 / (double)num11) : (-1.0));
				_gpuMs = (float)num27;
				double num28 = (Busy ? 0.3 : 0.5) * 1000.0 / Math.Max(30.0, val);
				bool flag = num7 >= 10 && (double)num6 < (double)num7 * 0.85;
				bool flag2 = (num27 > 0.0 && num27 > num28) | flag;
				num8 = (flag2 ? (num8 + 1) : 0);
				if (num8 >= 2 && num12 < LvScale.Length - 1)
				{
					_level = num12 + 1;
					num8 = 0;
					num9 = 0;
				}
				else if (!flag2 && num27 > 0.0 && num12 > 0)
				{
					double num29 = LvScale[num12];
					double num30 = LvScale[num12 - 1];
					num9 = ((num27 * (num30 * num30) / (num29 * num29) * ((LvLod[num12 - 1] > LvLod[num12]) ? 1.35 : 1.0) < num28 * 0.8) ? (num9 + 1) : 0);
					if (num9 >= 4)
					{
						_level = num12 - 1;
						num9 = 0;
					}
				}
				num6 = (num7 = 0);
				num10 = 0.0;
				num11 = 0;
				num4 = timestamp2;
			}
		}
		catch (Exception ex)
		{
			Error = Diag.Reason(ex);
			Diag.Log("SolarPreview", "Warn", "Hình xem trước shader lỗi: " + Error, ex);
		}
		finally
		{
			if (Error.Length > 0)
			{
				Diag.Log("SolarPreview", "Warn", "Hình xem trước shader không chạy: " + Error);
			}
			for (int num31 = 0; num31 < 3; num31++)
			{
				Release(ref array[num31]);
			}
			for (int num32 = 0; num32 < 4; num32++)
			{
				Release(ref array3[num32]);
				Release(ref array4[num32]);
				Release(ref array5[num32]);
			}
			gpu.Dispose();
			Release(ref o2);
			Release(ref o);
			Release(ref context);
			Release(ref device);
		}
	}
}
