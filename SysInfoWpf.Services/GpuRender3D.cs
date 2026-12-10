using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;

namespace SysInfoWpf.Services;

public static class GpuRender3D
{
	public sealed class Options
	{
		public long PreferLuid;

		public int Width = 1920;

		public int Height = 1080;

		public int PassesPerFrame = 4;

		public double TargetFrameMs = 16.0;

		public bool SharePriorityWithCompute;

		public bool FixedWorkload;

		public int Lod = 2;

		public int DisplayWidth;

		public int DisplayHeight;
	}

	public struct Snapshot
	{
		public double CurrentFps;

		public double FrameMs;

		public double MinFps;

		public double AvgFps;

		public double MaxFps;

		public double OnePercentLowFps;

		public int FrameCount;

		public TimeSpan Elapsed;
	}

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

	private struct BufferDesc
	{
		public uint ByteWidth;

		public uint Usage;

		public uint BindFlags;

		public uint CPUAccessFlags;

		public uint MiscFlags;

		public uint StructureByteStride;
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

	private struct QueryDesc
	{
		public uint Query;

		public uint MiscFlags;
	}

	private struct Mapped
	{
		public unsafe void* Data;

		public uint RowPitch;

		public uint DepthPitch;
	}

	private struct SamplerDesc
	{
		public uint Filter;

		public uint AddressU;

		public uint AddressV;

		public uint AddressW;

		public float MipLODBias;

		public uint MaxAnisotropy;

		public uint ComparisonFunc;

		public float B0;

		public float B1;

		public float B2;

		public float B3;

		public float MinLOD;

		public float MaxLOD;
	}

	private static volatile bool _active;

	private static volatile bool _deviceLost;

	private static volatile string _status = "Chưa chạy";

	private static volatile string _adapterName = "";

	private static volatile string _error = "";

	private static long _adapterLuid;

	private static volatile int _w;

	private static volatile int _h;

	private static volatile int _passes;

	private static long _lastFrameTicks;

	private static readonly object _lock = new object();

	private static GpuBurnInCore.FpsStats _stats = new GpuBurnInCore.FpsStats();

	private static double _frameMs;

	private static double _curFps;

	private static int _framesInSec;

	private static long _secStart;

	public const double WarmupSeconds = 4.0;

	private const uint DXGI_FORMAT_B8G8R8A8_UNORM = 87u;

	private const uint D3D11_BIND_CONSTANT_BUFFER = 4u;

	private const uint D3D11_BIND_RENDER_TARGET = 32u;

	private const uint D3D11_QUERY_EVENT = 0u;

	private const uint D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST = 4u;

	private const int InFlight = 4;

	private const int ProbeW = 640;

	private const int ProbeH = 360;

	private const double ProbeTooSlowMs = 250.0;

	private const int FrameHangTimeoutMs = 3000;

	private static readonly Guid IID_IDXGIDevice = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");

	private static volatile bool _sharesDisplay;

	private const string DownsampleHlsl = "\r\nTexture2D Src : register(t0);\r\nSamplerState S : register(s0);\r\ncbuffer D : register(b0) { float4 d; };   // d.xy = display size\r\nfloat4 main(float4 pos : SV_Position) : SV_Target\r\n{\r\n    float2 uv = pos.xy / d.xy, o = 0.25 / d.xy;\r\n    float3 c = Src.SampleLevel(S, uv + float2(-o.x, -o.y), 0).rgb + Src.SampleLevel(S, uv + float2(o.x, -o.y), 0).rgb\r\n             + Src.SampleLevel(S, uv + float2(-o.x, o.y), 0).rgb + Src.SampleLevel(S, uv + float2(o.x, o.y), 0).rgb;\r\n    return float4(c * 0.25, 1);\r\n}";

	private const int DispRing = 3;

	private const int MinW = 480;

	private const int MaxPasses = 64;

	internal static double HeavyBandMs = EnvD("CA05_GPU_BANDMS", 1.0);

	internal static int FlushEveryBands = (int)EnvD("CA05_GPU_FLUSHN", 1.0);

	internal static volatile bool FlushPerBand;

	private const int MaxBands = 256;

	private static readonly nint[] _dStg = new nint[3];

	private static readonly long[] _dSeq = new long[3];

	private static long _dCount;

	private static nint _loadRtv;

	private static nint _loadSrv;

	private static nint _dispTex;

	private static nint _dispRtv;

	private static nint _dsPs;

	private static nint _dsCb;

	private static nint _dsSmp;

	private static nint _dsBlob;

	private static int _dispW;

	private static int _dispH;

	private static volatile int _bands = 1;

	private static volatile bool _dispWant;

	private static readonly object _dLock = new object();

	private static byte[] _dFront = Array.Empty<byte>();

	private static byte[] _dBack = Array.Empty<byte>();

	private static int _dW;

	private static int _dH;

	private static int _dFrontSeq;

	private static int _dTaken;

	public static bool Active => _active;

	public static bool DeviceLost => _deviceLost;

	public static string Status => _status;

	public static string AdapterName => _adapterName;

	public static long AdapterLuid => Interlocked.Read(in _adapterLuid);

	public static string Error => _error;

	public static string SizeText
	{
		get
		{
			if (_w <= 0)
			{
				return "";
			}
			return _w + "×" + _h;
		}
	}

	public static string WorkloadText
	{
		get
		{
			if (_w <= 0)
			{
				return "";
			}
			if (LanguageManager.IsEnglish)
			{
				return $"{_w}×{_h} × {_passes} passes/frame";
			}
			return $"{_w}×{_h} × {_passes} lớp/khung";
		}
	}

	public static DateTime LastFrameUtc
	{
		get
		{
			long num = Interlocked.Read(in _lastFrameTicks);
			if (num != 0L)
			{
				return new DateTime(num, DateTimeKind.Utc);
			}
			return DateTime.MinValue;
		}
	}

	public static bool SharesDisplay => _sharesDisplay;

	public static Snapshot GetSnapshot()
	{
		lock (_lock)
		{
			return new Snapshot
			{
				CurrentFps = _curFps,
				FrameMs = _frameMs,
				MinFps = _stats.MinFps,
				AvgFps = _stats.AvgFps,
				MaxFps = _stats.MaxFps,
				OnePercentLowFps = _stats.OnePercentLowFps,
				FrameCount = _stats.FrameCount,
				Elapsed = _stats.Elapsed
			};
		}
	}

	private static void ResetStats()
	{
		lock (_lock)
		{
			_stats = new GpuBurnInCore.FpsStats
			{
				WarmupSeconds = 4.0
			};
			_frameMs = 0.0;
			_curFps = 0.0;
			_framesInSec = 0;
			_secStart = Stopwatch.GetTimestamp();
		}
		Interlocked.Exchange(ref _lastFrameTicks, 0L);
	}

	private static void RecordFrame(long startTs, long nowTs, double frameMs)
	{
		lock (_lock)
		{
			_stats.AddFrame(TimeSpan.FromSeconds((double)(nowTs - startTs) / (double)Stopwatch.Frequency), frameMs);
			if (frameMs > 0.0)
			{
				_frameMs = ((_frameMs <= 0.0) ? frameMs : (_frameMs * 0.9 + frameMs * 0.1));
			}
			_framesInSec++;
			double num = (double)(nowTs - _secStart) / (double)Stopwatch.Frequency;
			if (num >= 1.0)
			{
				_curFps = (double)_framesInSec / num;
				_framesInSec = 0;
				_secStart = nowTs;
			}
		}
		Interlocked.Exchange(ref _lastFrameTicks, DateTime.UtcNow.Ticks);
	}

	private unsafe static void* Fn(nint o, int i)
	{
		return GpuStress.VFn(o, i);
	}

	private unsafe static bool AdapterHasOutput(nint adapter)
	{
		nint o = IntPtr.Zero;
		try
		{
			return ((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Fn(adapter, 7))(adapter, 0u, &o) >= 0 && o != IntPtr.Zero;
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuRender3D.AdapterHasOutput", ex);
			return true;
		}
		finally
		{
			Release(ref o);
		}
	}

	private unsafe static void LowerGpuPriority(nint dev)
	{
		nint o = IntPtr.Zero;
		try
		{
			Guid iID_IDXGIDevice = IID_IDXGIDevice;
			if (((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Fn(dev, 0))(dev, &iID_IDXGIDevice, &o) >= 0 && o != IntPtr.Zero)
			{
				((delegate* unmanaged[Stdcall]<nint, int, int>)Fn(o, 10))(o, -7);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuRender3D.LowerGpuPriority", ex);
		}
		finally
		{
			Release(ref o);
		}
	}

	private static void Release(ref nint o)
	{
		GpuStress.ReleaseCom(ref o);
	}

	private static void Fail(string msg, bool lost = false)
	{
		_error = msg;
		_status = "Lỗi: " + msg;
		if (lost)
		{
			_deviceLost = true;
		}
		Diag.Log("GpuRender3D", "Warn", msg);
	}

	public unsafe static void Run(CancellationToken ct, Options o)
	{
		o = o ?? new Options();
		_active = false;
		_deviceLost = false;
		_error = "";
		_adapterName = "";
		_w = (_h = (_passes = 0));
		Interlocked.Exchange(ref _adapterLuid, 0L);
		_status = "Đang khởi tạo Direct3D 11...";
		ResetStats();
		nint o2 = IntPtr.Zero;
		nint dev = IntPtr.Zero;
		nint ctx = IntPtr.Zero;
		nint tex = IntPtr.Zero;
		nint rtv = IntPtr.Zero;
		SolarScene.Gpu gpu = new SolarScene.Gpu();
		nint[] array = new nint[4];
		bool flag = false;
		bool flag2 = false;
		try
		{
			o2 = GpuStress.PickAdapter(o.PreferLuid, out var name, out var luid);
			if (o2 == IntPtr.Zero)
			{
				Fail(GpuStress.NoAdapterMessage("Test GPU 3D"));
				return;
			}
			_adapterName = name;
			Interlocked.Exchange(ref _adapterLuid, luid);
			bool flag3 = (_sharesDisplay = AdapterHasOutput(o2));
			int num = (flag3 ? 1 : 4);
			int hr = GpuStress.CreateDevice(o2, out dev, out var fl, out ctx);
			Release(ref o2);
			if (hr < 0 || dev == IntPtr.Zero || ctx == IntPtr.Zero)
			{
				Fail("Không tạo được thiết bị Direct3D 11 trên " + name + " (0x" + hr.ToString("X8") + ").");
				return;
			}
			if (fl < 40960)
			{
				Fail(name + " chỉ hỗ trợ Direct3D feature level thấp hơn 10_0.");
				return;
			}
			if (!o.SharePriorityWithCompute)
			{
				LowerGpuPriority(dev);
			}
			if (!gpu.Init(dev, ctx))
			{
				Fail("Driver từ chối shader 3D: " + gpu.Error);
				return;
			}
			nint zero = IntPtr.Zero;
			QueryDesc queryDesc = new QueryDesc
			{
				Query = 0u
			};
			for (int i = 0; i < 4; i++)
			{
				zero = IntPtr.Zero;
				hr = ((delegate* unmanaged[Stdcall]<nint, QueryDesc*, nint*, int>)Fn(dev, 24))(dev, &queryDesc, &zero);
				array[i] = zero;
				if (hr < 0 || zero == IntPtr.Zero)
				{
					Fail("Không tạo được bộ đếm hoàn tất (Query).");
					return;
				}
			}
			GpuStress.RaiseTimer(on: true);
			flag = true;
			int lod = Math.Max(0, Math.Min(3, o.Lod));
			_bands = 1;
			_status = "Đang đo thử sức GPU...";
			if (!CreateTarget(dev, ctx, 640, 360, ref tex, ref rtv, out var error))
			{
				Fail(error);
				return;
			}
			double num2 = 0.0;
			for (int j = 0; j < 2; j++)
			{
				long timestamp = Stopwatch.GetTimestamp();
				SubmitFrame(ctx, gpu, array[0], 640, 360, 1, 0f, lod);
				flag2 = true;
				switch (WaitQuery(ctx, array[0], ct, out hr, pollOnce: false, 1000))
				{
				case -1:
					Fail("GPU lỗi ngay khi đo thử (0x" + hr.ToString("X8") + ") - không tạo tải.", lost: true);
					return;
				case -2:
					Fail(name + " quá chậm (lớp vẽ thử rất nhỏ chưa xong) - không tạo tải để tránh treo máy.");
					return;
				case 0:
					return;
				}
				num2 = (double)(Stopwatch.GetTimestamp() - timestamp) * 1000.0 / (double)Stopwatch.Frequency;
			}
			if (num2 > 250.0)
			{
				Fail(name + " quá yếu cho Test GPU 3D (lớp vẽ thử mất " + num2.ToString("0") + " ms) - không tạo tải.");
				return;
			}
			int num3 = Math.Max(1, Math.Min(64, o.PassesPerFrame));
			int num4 = num3;
			int num5 = Math.Max(320, o.Width);
			int num6 = Math.Max(120, o.Height);
			double num7 = Math.Max(num2, 0.05) / 230400.0;
			double num8 = ((o.TargetFrameMs > 0.0) ? o.TargetFrameMs : 16.0);
			while (num7 * (double)num5 * (double)num6 > 1500.0 && num5 > 480)
			{
				num5 = Math.Max(480, num5 * 85 / 100);
				num6 = Math.Max(90, num6 * 85 / 100);
			}
			Release(ref rtv);
			Release(ref tex);
			if (!CreateTarget(dev, ctx, num5, num6, ref tex, ref rtv, out error))
			{
				Fail(error);
				return;
			}
			int num9 = ((o.DisplayWidth > 0) ? Math.Min(o.DisplayWidth, num5) : num5);
			int dh = Math.Max(16, (int)((long)num9 * (long)num6 / num5));
			if (!CreateDisplay(dev, tex, rtv, num9, dh, out error))
			{
				Fail(error);
				return;
			}
			_w = num5;
			_h = num6;
			_passes = num3;
			FlushPerBand = !flag3 && !o.FixedWorkload;
			double num10 = num7 * (double)num5 * (double)num6;
			_bands = Math.Max(1, Math.Min(256, (int)Math.Ceiling(num10 / (flag3 ? 1.0 : (o.FixedWorkload ? 100.0 : HeavyBandMs)))));
			Diag.Log("GpuRender3D", "Info", "Đo thử " + name + ": 640x360 = " + num2.ToString("0.0") + " ms -> khung " + num5 + "x" + num6 + " x " + num3 + " lớp (mục tiêu " + num8.ToString("0") + " ms/khung, feature level 0x" + fl.ToString("X") + ")");
			ResetStats();
			long timestamp2 = Stopwatch.GetTimestamp();
			long num11 = 0L;
			for (int k = 0; k < num; k++)
			{
				SubmitFrame(ctx, gpu, array[k], num5, num6, num3, Seconds(timestamp2), lod);
				num11++;
			}
			_active = true;
			_status = "Đang vẽ 3D offscreen trên " + name;
			int num12 = 0;
			long num13 = Stopwatch.GetTimestamp();
			long num14 = num13;
			double num15 = 0.0;
			int num16 = 0;
			while (!ct.IsCancellationRequested)
			{
				switch (WaitQuery(ctx, array[num12], ct, out hr, pollOnce: false, 3000, _frameMs < 3.0))
				{
				case -1:
					Fail("Bài test 3D phải dừng vì GPU không phản hồi kịp (Windows reset driver, mã 0x" + hr.ToString("X8") + ").\n\nLưu ý quan trọng: việc bài test phải dừng ở mức ÉP CỰC ĐẠI này KHÔNG có nghĩa là card màn hình bị lỗi. Đây là mức tải nặng nhất, chỉ dành cho kỹ thuật kiểm tra — người dùng thông thường không cần chạy. Nguyên nhân thường gặp nhất là do phần mềm CA05 hoặc driver chưa tương thích hoàn toàn, chứ không phải do card. Phần mềm không khẳng định card hỏng; muốn biết chắc, vui lòng hỏi thêm kỹ thuật viên của cửa hàng bán máy.", lost: true);
					return;
				case -2:
					Fail("Bài test 3D phải dừng vì một khung chưa xong sau " + 3 + " giây.\n\nLưu ý quan trọng: việc bài test phải dừng ở mức ÉP CỰC ĐẠI này KHÔNG có nghĩa là card màn hình bị lỗi. Đây là mức tải nặng nhất, chỉ dành cho kỹ thuật kiểm tra — người dùng thông thường không cần chạy. Nguyên nhân thường gặp nhất là do phần mềm CA05 hoặc driver chưa tương thích hoàn toàn, chứ không phải do card. Phần mềm không khẳng định card hỏng; muốn biết chắc, vui lòng hỏi thêm kỹ thuật viên của cửa hàng bán máy.", lost: true);
					return;
				case 0:
					return;
				}
				long timestamp3 = Stopwatch.GetTimestamp();
				double num17 = (double)(timestamp3 - num13) * 1000.0 / (double)Stopwatch.Frequency;
				num13 = timestamp3;
				RecordFrame(timestamp2, timestamp3, num17);
				PollDisplayFrame(ctx, _dispW, _dispH);
				num15 += num17;
				num16++;
				if (timestamp3 - num14 >= Stopwatch.Frequency / 2 && num16 > 0)
				{
					double num18 = num15 / (double)num16;
					_bands = Math.Max(1, Math.Min(256, (int)Math.Ceiling(num18 / (double)num3 / (flag3 ? 1.0 : (o.FixedWorkload ? 100.0 : HeavyBandMs)))));
					if (!o.FixedWorkload)
					{
						if (num18 < num8 * 0.6 && num3 < 64)
						{
							num3 = Math.Min(64, num3 + Math.Max(1, num3 / 4));
						}
						else if (num18 > num8 * 1.12 && num3 > num4)
						{
							num3 = Math.Max(num4, num3 * 4 / 5);
						}
						_passes = num3;
					}
					num15 = 0.0;
					num16 = 0;
					num14 = timestamp3;
				}
				SubmitFrame(ctx, gpu, array[num12], num5, num6, num3, Seconds(timestamp2), lod);
				num11++;
				num12 = (num12 + 1) % num;
			}
		}
		catch (DllNotFoundException ex)
		{
			Fail("Thiếu thư viện hệ thống để vẽ 3D (d3d11 / d3dcompiler_47): " + ex.Message);
		}
		catch (Exception ex2)
		{
			Diag.Log("GpuRender3D", "Warn", "Vẽ 3D offscreen lỗi: " + Diag.Reason(ex2), ex2);
			Fail("Lỗi vẽ 3D: " + Diag.Reason(ex2));
		}
		finally
		{
			_active = false;
			try
			{
				if (ctx != IntPtr.Zero)
				{
					if (flag2)
					{
						long num19 = Stopwatch.GetTimestamp() + 2 * Stopwatch.Frequency;
						nint[] array2 = array;
						foreach (nint num20 in array2)
						{
							if (num20 != IntPtr.Zero)
							{
								int hr2;
								while (Stopwatch.GetTimestamp() < num19 && WaitQuery(ctx, num20, CancellationToken.None, out hr2, pollOnce: true) == 0)
								{
									Thread.Sleep(1);
								}
							}
						}
					}
					((delegate* unmanaged[Stdcall]<nint, void>)Fn(ctx, 110))(ctx);
					((delegate* unmanaged[Stdcall]<nint, void>)Fn(ctx, 111))(ctx);
				}
			}
			catch (Exception ex3)
			{
				Diag.Silent("GpuRender3D.Cleanup", ex3);
			}
			for (int m = 0; m < array.Length; m++)
			{
				Release(ref array[m]);
			}
			Release(ref rtv);
			Release(ref tex);
			gpu.Dispose();
			ReleaseDisplay();
			Release(ref ctx);
			Release(ref dev);
			Release(ref o2);
			if (flag)
			{
				GpuStress.RaiseTimer(on: false);
			}
			if (_error.Length == 0)
			{
				_status = "Đã dừng";
			}
		}
	}

	private static float Seconds(long t0)
	{
		return (float)((double)(Stopwatch.GetTimestamp() - t0) / (double)Stopwatch.Frequency);
	}

	private unsafe static bool CreateTarget(nint dev, nint ctx, int w, int h, ref nint tex, ref nint rtv, out string error)
	{
		error = "";
		Tex2DDesc tex2DDesc = new Tex2DDesc
		{
			Width = (uint)w,
			Height = (uint)h,
			MipLevels = 1u,
			ArraySize = 1u,
			Format = 87u,
			SampleCount = 1u,
			SampleQuality = 0u,
			Usage = 0u,
			BindFlags = 40u
		};
		nint zero = IntPtr.Zero;
		int num = ((delegate* unmanaged[Stdcall]<nint, Tex2DDesc*, nint, nint*, int>)Fn(dev, 5))(dev, &tex2DDesc, IntPtr.Zero, &zero);
		tex = zero;
		if (num < 0 || tex == IntPtr.Zero)
		{
			error = "Không tạo được render target " + w + "x" + h + " (0x" + num.ToString("X8") + ").";
			return false;
		}
		zero = IntPtr.Zero;
		num = ((delegate* unmanaged[Stdcall]<nint, nint, nint, nint*, int>)Fn(dev, 9))(dev, tex, IntPtr.Zero, &zero);
		rtv = zero;
		if (num < 0 || rtv == IntPtr.Zero)
		{
			error = "Không tạo được RenderTargetView (0x" + num.ToString("X8") + ").";
			return false;
		}
		nint num2 = rtv;
		((delegate* unmanaged[Stdcall]<nint, uint, nint*, nint, void>)Fn(ctx, 33))(ctx, 1u, &num2, IntPtr.Zero);
		Viewport viewport = new Viewport
		{
			X = 0f,
			Y = 0f,
			W = w,
			H = h,
			MinDepth = 0f,
			MaxDepth = 1f
		};
		((delegate* unmanaged[Stdcall]<nint, uint, Viewport*, void>)Fn(ctx, 44))(ctx, 1u, &viewport);
		return true;
	}

	private unsafe static void SubmitFrame(nint ctx, SolarScene.Gpu scene, nint query, int w, int h, int passes, float time, int lod)
	{
		scene.Update(ctx, time, w, h, lod);
		int num = Math.Max(1, Math.Min(h / 8, _bands));
		for (int i = 0; i < passes; i++)
		{
			for (int j = 0; j < num; j++)
			{
				int num2 = h * j / num;
				int num3 = h * (j + 1) / num;
				scene.DrawBand(ctx, w, num2, num3 - num2);
				if (FlushPerBand && ((j + 1) % FlushEveryBands == 0 || j == num - 1))
				{
					((delegate* unmanaged[Stdcall]<nint, void>)Fn(ctx, 111))(ctx);
				}
			}
		}
		if (_dispWant && _dispRtv != IntPtr.Zero)
		{
			int num4 = (int)(++_dCount % 3);
			if (_dSeq[num4] == 0L && _dStg[num4] != IntPtr.Zero)
			{
				DownsampleForDisplay(ctx, scene);
				((delegate* unmanaged[Stdcall]<nint, nint, nint, void>)Fn(ctx, 47))(ctx, _dStg[num4], _dispTex);
				_dSeq[num4] = _dCount;
				_dispWant = false;
			}
		}
		((delegate* unmanaged[Stdcall]<nint, nint, void>)Fn(ctx, 28))(ctx, query);
		((delegate* unmanaged[Stdcall]<nint, void>)Fn(ctx, 111))(ctx);
	}

	private unsafe static void DownsampleForDisplay(nint ctx, SolarScene.Gpu scene)
	{
		delegate* unmanaged[Stdcall]<nint, uint, nint*, nint, void> obj = (delegate* unmanaged[Stdcall]<nint, uint, nint*, nint, void>)Fn(ctx, 33);
		nint dispRtv = _dispRtv;
		obj(ctx, 1u, &dispRtv, IntPtr.Zero);
		Viewport viewport = new Viewport
		{
			W = _dispW,
			H = _dispH,
			MaxDepth = 1f
		};
		((delegate* unmanaged[Stdcall]<nint, uint, Viewport*, void>)Fn(ctx, 44))(ctx, 1u, &viewport);
		((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void>)Fn(ctx, 9))(ctx, _dsPs, null, 0u);
		nint loadSrv = _loadSrv;
		nint dsSmp = _dsSmp;
		nint dsCb = _dsCb;
		((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)Fn(ctx, 8))(ctx, 0u, 1u, &loadSrv);
		((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)Fn(ctx, 10))(ctx, 0u, 1u, &dsSmp);
		float* ptr = stackalloc float[4];
		*ptr = _dispW;
		ptr[1] = _dispH;
		ptr[2] = (ptr[3] = 0f);
		((delegate* unmanaged[Stdcall]<nint, nint, uint, nint, void*, uint, uint, void>)Fn(ctx, 48))(ctx, dsCb, 0u, IntPtr.Zero, ptr, 0u, 0u);
		((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)Fn(ctx, 16))(ctx, 0u, 1u, &dsCb);
		((delegate* unmanaged[Stdcall]<nint, uint, uint, void>)Fn(ctx, 13))(ctx, 3u, 0u);
		scene.Bind(ctx);
		nint loadRtv = _loadRtv;
		obj(ctx, 1u, &loadRtv, IntPtr.Zero);
	}

	private static double EnvD(string n, double d)
	{
		try
		{
			double result;
			return (double.TryParse(Environment.GetEnvironmentVariable(n), NumberStyles.Float, CultureInfo.InvariantCulture, out result) && result > 0.0) ? result : d;
		}
		catch
		{
			return d;
		}
	}

	public static void RequestDisplayFrame()
	{
		_dispWant = true;
	}

	public static bool TryUseDisplayFrame(Action<byte[], int, int> use)
	{
		lock (_dLock)
		{
			if (_dFrontSeq == _dTaken || _dW == 0)
			{
				return false;
			}
			_dTaken = _dFrontSeq;
			use(_dFront, _dW, _dH);
			return true;
		}
	}

	private unsafe static bool CreateDisplay(nint dev, nint loadTex, nint loadRtv, int dw, int dh, out string error)
	{
		error = "";
		_loadRtv = loadRtv;
		_dispW = dw;
		_dispH = dh;
		nint zero = IntPtr.Zero;
		int num = ((delegate* unmanaged[Stdcall]<nint, nint, nint, nint*, int>)Fn(dev, 7))(dev, loadTex, IntPtr.Zero, &zero);
		_loadSrv = zero;
		if (num < 0)
		{
			error = "Không tạo được bộ đệm hiển thị (0x" + num.ToString("X8") + ").";
			return false;
		}
		Tex2DDesc tex2DDesc = new Tex2DDesc
		{
			Width = (uint)dw,
			Height = (uint)dh,
			MipLevels = 1u,
			ArraySize = 1u,
			Format = 87u,
			SampleCount = 1u,
			BindFlags = 32u
		};
		zero = IntPtr.Zero;
		num = ((delegate* unmanaged[Stdcall]<nint, Tex2DDesc*, nint, nint*, int>)Fn(dev, 5))(dev, &tex2DDesc, IntPtr.Zero, &zero);
		_dispTex = zero;
		if (num < 0)
		{
			error = "Không tạo được bộ đệm hiển thị (0x" + num.ToString("X8") + ").";
			return false;
		}
		zero = IntPtr.Zero;
		num = ((delegate* unmanaged[Stdcall]<nint, nint, nint, nint*, int>)Fn(dev, 9))(dev, _dispTex, IntPtr.Zero, &zero);
		_dispRtv = zero;
		if (num < 0)
		{
			error = "Không tạo được bộ đệm hiển thị (0x" + num.ToString("X8") + ").";
			return false;
		}
		tex2DDesc.BindFlags = 0u;
		tex2DDesc.Usage = 3u;
		tex2DDesc.CPUAccessFlags = 131072u;
		for (int i = 0; i < 3; i++)
		{
			zero = IntPtr.Zero;
			num = ((delegate* unmanaged[Stdcall]<nint, Tex2DDesc*, nint, nint*, int>)Fn(dev, 5))(dev, &tex2DDesc, IntPtr.Zero, &zero);
			_dStg[i] = zero;
			_dSeq[i] = 0L;
			if (num < 0)
			{
				error = "Không tạo được bộ đệm hiển thị (0x" + num.ToString("X8") + ").";
				return false;
			}
		}
		_dBack = new byte[dw * dh * 4];
		_dsBlob = GpuStress.Compile("\r\nTexture2D Src : register(t0);\r\nSamplerState S : register(s0);\r\ncbuffer D : register(b0) { float4 d; };   // d.xy = display size\r\nfloat4 main(float4 pos : SV_Position) : SV_Target\r\n{\r\n    float2 uv = pos.xy / d.xy, o = 0.25 / d.xy;\r\n    float3 c = Src.SampleLevel(S, uv + float2(-o.x, -o.y), 0).rgb + Src.SampleLevel(S, uv + float2(o.x, -o.y), 0).rgb\r\n             + Src.SampleLevel(S, uv + float2(-o.x, o.y), 0).rgb + Src.SampleLevel(S, uv + float2(o.x, o.y), 0).rgb;\r\n    return float4(c * 0.25, 1);\r\n}", "main", "ps_4_0", out var error2);
		if (_dsBlob == IntPtr.Zero)
		{
			error = error2;
			return false;
		}
		zero = IntPtr.Zero;
		num = ((delegate* unmanaged[Stdcall]<nint, void*, nuint, nint, nint*, int>)Fn(dev, 15))(dev, ((delegate* unmanaged[Stdcall]<nint, void*>)Fn(_dsBlob, 3))(_dsBlob), ((delegate* unmanaged[Stdcall]<nint, nuint>)Fn(_dsBlob, 4))(_dsBlob), IntPtr.Zero, &zero);
		_dsPs = zero;
		if (num < 0)
		{
			error = "Driver từ chối shader thu nhỏ ảnh (0x" + num.ToString("X8") + ").";
			return false;
		}
		BufferDesc bufferDesc = new BufferDesc
		{
			ByteWidth = 16u,
			BindFlags = 4u
		};
		zero = IntPtr.Zero;
		num = ((delegate* unmanaged[Stdcall]<nint, BufferDesc*, nint, nint*, int>)Fn(dev, 3))(dev, &bufferDesc, IntPtr.Zero, &zero);
		_dsCb = zero;
		if (num < 0)
		{
			error = "Không tạo được bộ đệm hiển thị (0x" + num.ToString("X8") + ").";
			return false;
		}
		SamplerDesc samplerDesc = new SamplerDesc
		{
			Filter = 21u,
			AddressU = 3u,
			AddressV = 3u,
			AddressW = 3u,
			MaxAnisotropy = 1u,
			ComparisonFunc = 1u,
			MaxLOD = float.MaxValue
		};
		zero = IntPtr.Zero;
		num = ((delegate* unmanaged[Stdcall]<nint, SamplerDesc*, nint*, int>)Fn(dev, 23))(dev, &samplerDesc, &zero);
		_dsSmp = zero;
		if (num < 0)
		{
			error = "Không tạo được bộ đệm hiển thị (0x" + num.ToString("X8") + ").";
			return false;
		}
		return true;
	}

	private unsafe static void PollDisplayFrame(nint ctx, int w, int h)
	{
		if (w <= 0 || h <= 0)
		{
			return;
		}
		delegate* unmanaged[Stdcall]<nint, nint, uint, uint, uint, Mapped*, int> obj = (delegate* unmanaged[Stdcall]<nint, nint, uint, uint, uint, Mapped*, int>)Fn(ctx, 14);
		Mapped mapped = default;
		for (int i = 0; i < 3; i++)
		{
			if (_dSeq[i] == 0L || obj(ctx, _dStg[i], 0u, 1u, 1048576u, &mapped) < 0)
			{
				continue;
			}
			int num = w * 4;
			if (_dBack.Length != num * h)
			{
				_dBack = new byte[num * h];
			}
			fixed (byte* dBack = _dBack)
			{
				for (int j = 0; j < h; j++)
				{
					Buffer.MemoryCopy((byte*)mapped.Data + j * mapped.RowPitch, dBack + j * num, num, num);
				}
			}
			((delegate* unmanaged[Stdcall]<nint, nint, uint, void>)Fn(ctx, 15))(ctx, _dStg[i], 0u);
			_dSeq[i] = 0L;
			lock (_dLock)
			{
				byte[] dFront = _dFront;
				_dFront = _dBack;
				_dBack = ((dFront.Length == _dFront.Length) ? dFront : new byte[_dFront.Length]);
				_dW = w;
				_dH = h;
				_dFrontSeq++;
			}
		}
	}

	private static void ReleaseDisplay()
	{
		for (int i = 0; i < 3; i++)
		{
			Release(ref _dStg[i]);
			_dSeq[i] = 0L;
		}
		Release(ref _loadSrv);
		Release(ref _dispRtv);
		Release(ref _dispTex);
		Release(ref _dsSmp);
		Release(ref _dsCb);
		Release(ref _dsPs);
		Release(ref _dsBlob);
		_loadRtv = IntPtr.Zero;
		_dispW = (_dispH = 0);
		_dispWant = false;
	}

	private unsafe static int WaitQuery(nint ctx, nint query, CancellationToken ct, out int hr, bool pollOnce = false, int timeoutMs = 0, bool spin = false)
	{
		delegate* unmanaged[Stdcall]<nint, nint, void*, uint, uint, int> obj = (delegate* unmanaged[Stdcall]<nint, nint, void*, uint, uint, int>)Fn(ctx, 29);
		uint num = 0u;
		long num2 = ((timeoutMs > 0) ? (Stopwatch.GetTimestamp() + timeoutMs * Stopwatch.Frequency / 1000) : long.MaxValue);
		while (true)
		{
			num = 0u;
			hr = obj(ctx, query, &num, 4u, 0u);
			if (hr == 0 && num != 0)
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
			if (Stopwatch.GetTimestamp() > num2)
			{
				break;
			}
			if (spin)
			{
				Thread.Yield();
			}
			else
			{
				Thread.Sleep(1);
			}
		}
		return -2;
	}
}
