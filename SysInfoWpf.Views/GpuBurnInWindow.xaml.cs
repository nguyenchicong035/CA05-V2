using System;
using System.CodeDom.Compiler;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Licensing;

namespace SysInfoWpf.Views;

public sealed partial class GpuBurnInWindow : Window, IComponentConnector
{
	private sealed class Body
	{
		public double Period;

		public double Phase;

		public AxisAngleRotation3D OrbitRot;

		public TranslateTransform3D Offset;

		public Body Parent;

		public readonly List<(AxisAngleRotation3D Rot, double Period)> Spins = new List<(AxisAngleRotation3D, double)>();

		public readonly List<AxisAngleRotation3D> Counters = new List<AxisAngleRotation3D>();
	}

	private enum Mode
	{
		Quick,
		BurnIn,
		Max
	}

	private sealed class SensorSample
	{
		public double? Temp;

		public double? Load;

		public double? Power;

		public double? CpuTemp;

		public double? CpuLoad;

		public double? CoreMhz;

		public double? MemMhz;

		public double? WinLoad;

		public bool LoadIsNvml;

		public GpuVendorTelemetry.Source LoadSrc;

		public GpuVendorTelemetry.Source PowerSrc;

		public GpuBurnInCore.GpuVendor Vendor;

		public double? VramUsed;

		public double? VramTotal;

		public ulong? Throttle;

		public bool PowerRejected;

		public string TempSrc = "cảm biến GPU";
	}

	private SolarPreviewRenderer _cine;

	private WriteableBitmap _cineBmp;

	private bool _cineOn;

	private int _shown;

	private bool _tickHooked;

	private bool _wpfScene;

	private bool _sizeHooked;

	private bool _showLoad = true;

	private readonly List<Body> _bodies = new List<Body>();

	private readonly List<Model3D> _late = new List<Model3D>();

	private AxisAngleRotation3D _beltRot;

	private Ellipse _corona;

	private Canvas _stars;

	private bool _sceneDecorDone;

	private int _seg = 48;

	private const double SunR = 0.7;

	private const double MaxOrbit = 7.0;

	private const double CamElevDeg = 12.0;

	private static readonly Dictionary<string, ImageBrush> TexCache = new Dictionary<string, ImageBrush>();

	private static readonly Dictionary<int, (Vector3D C, double R)[]> CraterSets = new Dictionary<int, (Vector3D, double)[]>();

	private static readonly Color[] JupiterBands = new Color[5]
	{
		Color.FromRgb(230, 204, 164),
		Color.FromRgb(168, 112, 68),
		Color.FromRgb(244, 230, 204),
		Color.FromRgb(148, 90, 54),
		Color.FromRgb(216, 180, 138)
	};

	private static readonly Color[] SaturnBands = new Color[4]
	{
		Color.FromRgb(232, 214, 168),
		Color.FromRgb(207, 178, 124),
		Color.FromRgb(243, 230, 196),
		Color.FromRgb(192, 158, 106)
	};

	private static readonly Color[] NeptuneBands = new Color[4]
	{
		Color.FromRgb(42, 80, 200),
		Color.FromRgb(60, 108, 232),
		Color.FromRgb(32, 64, 168),
		Color.FromRgb(72, 124, 240)
	};

	private static GpuBurnInWindow _open;

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private static bool _opening;

	private List<GpuBurnInCore.GpuInfo> _gpus = new List<GpuBurnInCore.GpuInfo>();

	private GpuBurnInCore.GpuInfo _selectedGpu;

	private GpuBurnInCore.LoadScale _scale = GpuBurnInCore.LoadScaleForTier(GpuBurnInCore.GpuTier.Unknown);

	private readonly AxisAngleRotation3D _rotY = new AxisAngleRotation3D(new Vector3D(0.0, 1.0, 0.0), 0.0);

	private readonly AxisAngleRotation3D _rotX = new AxisAngleRotation3D(new Vector3D(1.0, 0.0, 0.0), 6.0);

	private readonly Transform3DGroup _rot = new Transform3DGroup();

	private Model3DGroup _torusGroup;

	private bool _running;

	private Mode _mode;

	private double _durationSeconds = 60.0;

	private double _tempThreshold = 90.0;

	private DateTime _startedUtc;

	private TimeSpan _lastRender = TimeSpan.Zero;

	private DateTime _lastFrameUtc = DateTime.MinValue;

	private double _frameMs;

	private int _framesThisSecond;

	private double _previewFps;

	private DateTime _secondStart = DateTime.UtcNow;

	private readonly List<double> _fpsHist = new List<double>();

	private GpuBurnInCore.FpsStats _fps = new GpuBurnInCore.FpsStats
	{
		WarmupSeconds = 4.0
	};

	private readonly List<GpuBurnInCore.BurnSample> _samples = new List<GpuBurnInCore.BurnSample>();

	private double _maxVramUsed = double.NaN;

	private double _vramTotalAtMax = double.NaN;

	private PdhGpuMemoryCounter _vramPdh;

	private bool _vramPdhTried;

	private double _maxTemp = double.NaN;

	private double _maxPower = double.NaN;

	private bool _tdr;

	private DispatcherTimer _statTimer;

	private CancellationTokenSource _computeCts;

	private bool _computeStartedByUs;

	private bool _computePending;

	private CancellationTokenSource _copyCts;

	private Thread _copyThread;

	private CancellationTokenSource _renderCts;

	private Thread _renderThread;

	private bool _renderEverActive;

	private double _loadSum;

	private int _loadN;

	private bool _powerRejected;

	private GpuEngineUtil _gpuEng;

	private const string SerTemp = "Nhiệt GPU (°C)";

	private const string SerLoad = "Tải GPU (%)";

	private const string SerCpuTemp = "Nhiệt CPU (°C)";

	private const string SerCpuLoad = "Tải CPU (%)";

	private string _tempSource = "";

	private string _lblLoadKindVi = "";

	private string _lblLoadKindEn = "";

	private GpuVendorTelemetry.Source _lblLoadSrc = (GpuVendorTelemetry.Source)(-1);

	private string _testRes = "";

	private const string StopByUser = "Người dùng bấm Dừng";

	private const uint ES_CONTINUOUS = 2147483648u;

	private const uint ES_SYSTEM_REQUIRED = 1u;

	private const uint ES_DISPLAY_REQUIRED = 2u;

	private volatile SensorSample _sensor;

	private volatile bool _sensorStop;

	private NvmlTelemetryService _nvmlOwn;

	private string _nvmlPci;

	private long _nvmlWarnTick = -30000L;

	private long _slowWarnTick = -30000L;

	private long _nvmlInitFailTick;

	private IDisposable _sensorFast;

	private volatile string _lastReadBreakdown = "";

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private void EnableWpfScene()
	{
		if (!_wpfScene)
		{
			_wpfScene = true;
			RebuildScene();
		}
	}

	private void ShowStaticPreview()
	{
		try
		{
			BitmapImage bitmapImage = new BitmapImage();
			bitmapImage.BeginInit();
			bitmapImage.UriSource = new Uri("pack://application:,,,/CA05;component/Assets/GpuPreview.jpg");
			bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
			bitmapImage.EndInit();
			bitmapImage.Freeze();
			ImgSolar.Stretch = Stretch.UniformToFill;
			ImgSolar.Source = bitmapImage;
			_cineBmp = null;
			SetCineVisible(on: true);
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuBurnIn.StaticPreview", ex);
		}
	}

	private void StartCinematic()
	{
		if (_cine != null)
		{
			return;
		}
		try
		{
			_cine = new SolarPreviewRenderer();
			if (!_sizeHooked && View3D.Parent is FrameworkElement frameworkElement)
			{
				_sizeHooked = true;
				frameworkElement.SizeChanged += (object s, SizeChangedEventArgs e) =>
				{
					UpdateCineSize();
				};
			}
			UpdateCineSize();
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuBurnIn.StartCinematic", ex);
			_cine = null;
		}
	}

	private void StopCinematic()
	{
		HookCineTick(on: false);
		DisposePreview();
	}

	private void HookCineTick(bool on)
	{
		if (on != _tickHooked)
		{
			_tickHooked = on;
			if (on)
			{
				CompositionTarget.Rendering += CineTick;
			}
			else
			{
				CompositionTarget.Rendering -= CineTick;
			}
		}
	}

	private void OnTestStarted()
	{
		StartCinematic();
		if (_cine == null)
		{
			EnableWpfScene();
		}
		HookCineTick(on: true);
	}

	private void OnTestStopped()
	{
		StopCinematic();
	}

	private void DisposePreview()
	{
		try
		{
			_cine?.Dispose();
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuBurnIn.StopCinematic", ex);
		}
		_cine = null;
	}

	private (int, int) PreviewPixelSize()
	{
		if (!(View3D.Parent is FrameworkElement { ActualWidth: not (<10.0) } frameworkElement))
		{
			return (1280, 460);
		}
		DpiScale dpi = VisualTreeHelper.GetDpi(this);
		return ((int)(frameworkElement.ActualWidth * dpi.DpiScaleX), (int)(frameworkElement.ActualHeight * dpi.DpiScaleY));
	}

	private void UpdateCineSize()
	{
		var (w, h) = PreviewPixelSize();
		_cine?.SetSize(w, h);
	}

	private void CineTick(object sender, EventArgs e)
	{
		if (WindowState == WindowState.Minimized)
		{
			return;
		}
		if (_running && GpuRender3D.Active && !GpuRender3D.SharesDisplay && LoadSmoothEnough())
		{
			GpuRender3D.RequestDisplayFrame();
			GpuRender3D.TryUseDisplayFrame(ShowFrame);
			return;
		}
		SolarPreviewRenderer cine = _cine;
		if (cine == null)
		{
			EnableWpfScene();
			if (!_running)
			{
				HookCineTick(on: false);
			}
		}
		else if (cine.Error.Length > 0)
		{
			DisposePreview();
			if (_cineOn)
			{
				SetCineVisible(on: false);
			}
			EnableWpfScene();
			if (!_running)
			{
				HookCineTick(on: false);
			}
		}
		else if (!_running)
		{
			HookCineTick(on: false);
		}
		else
		{
			cine.Busy = _running;
			cine.RequestFrame();
			cine.TryUseLatest(ShowFrame);
		}
	}

	private bool LoadSmoothEnough()
	{
		double currentFps = GpuRender3D.GetSnapshot().CurrentFps;
		if (currentFps <= 0.0)
		{
			return _showLoad;
		}
		if (_showLoad && currentFps < 35.0)
		{
			_showLoad = false;
		}
		else if (!_showLoad && currentFps >= 45.0)
		{
			_showLoad = true;
		}
		return _showLoad;
	}

	private void ShowFrame(byte[] px, int w, int h)
	{
		if (_cineBmp == null || _cineBmp.PixelWidth != w || _cineBmp.PixelHeight != h)
		{
			_cineBmp = new WriteableBitmap(w, h, 96.0, 96.0, PixelFormats.Bgr32, null);
			ImgSolar.Stretch = Stretch.Fill;
			ImgSolar.Source = _cineBmp;
		}
		_cineBmp.WritePixels(new Int32Rect(0, 0, w, h), px, w * 4, 0);
		_shown++;
		if (!_cineOn)
		{
			SetCineVisible(on: true);
		}
	}

	private void SetCineVisible(bool on)
	{
		_cineOn = on;
		ImgSolar.Visibility = ((!on) ? Visibility.Collapsed : Visibility.Visible);
		Visibility visibility = (on ? Visibility.Collapsed : Visibility.Visible);
		View3D.Visibility = visibility;
		if (_corona != null)
		{
			_corona.Visibility = visibility;
		}
		if (_stars != null)
		{
			_stars.Visibility = visibility;
		}
		ChkHeavyEffect.Visibility = visibility;
	}

	private void RebuildScene()
	{
		try
		{
			if (_torusGroup != null)
			{
				SceneGroup.Children.Remove(_torusGroup);
			}
			_bodies.Clear();
			_late.Clear();
			EnsureSceneDecor();
			_torusGroup = new Model3DGroup
			{
				Transform = _rot
			};
			_seg = Math.Max(32, Math.Min(96, _scale.TorusU / 2 * 2));
			int seg = _seg;
			Body b = AddBody(0.0, 1.0, 0.0, null);
			AddLayer(b, 0.7, Glowing(TextureBrush("sun", 512, 256, SunColor)), 40.0, 0.0, transparent: false, seg + 16);
			AddLayer(b, 0.7244999999999999, Emissive(TextureBrush("sunflare", 512, 256, SunFlareColor)), -26.0, 0.0, transparent: true, seg + 16);
			Body b2 = AddBody(1.35, 6.0, 0.3, null);
			AddLayer(b2, 0.11, Diffuse(TextureBrush("mercury", 256, 128, MercuryColor)), 20.0, 2.0, transparent: false, seg);
			Body b3 = AddBody(1.8, 9.0, 2.1, null);
			AddLayer(b3, 0.19, Diffuse(TextureBrush("venus", 256, 128, VenusColor)), -40.0, 3.0, transparent: false, seg);
			AddLayer(b3, 0.2033, Emissive(new SolidColorBrush(Color.FromArgb(44, byte.MaxValue, 216, 144))), 0.0, 0.0, transparent: true, seg);
			Body body = AddBody(2.3, 12.0, 4.0, null);
			MaterialGroup materialGroup = new MaterialGroup();
			materialGroup.Children.Add(Diffuse(TextureBrush("earth", 512, 256, EarthColor)));
			materialGroup.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromRgb(112, 136, 168)), 40.0));
			AddLayer(body, 0.2, materialGroup, 5.0, 23.4, transparent: false, seg);
			AddLayer(body, 0.205, Diffuse(TextureBrush("clouds", 512, 256, CloudColor)), 3.6, 23.4, transparent: true, seg);
			AddLayer(body, 0.21800000000000003, Emissive(new SolidColorBrush(Color.FromArgb(52, 74, 156, byte.MaxValue))), 0.0, 0.0, transparent: true, seg);
			Body b4 = AddBody(0.36, 3.0, 1.0, body);
			AddLayer(b4, 0.05, Diffuse(TextureBrush("moon", 256, 128, MoonColor)), 3.0, 0.0, transparent: false, Math.Max(16, seg / 2));
			Body b5 = AddBody(2.8, 16.0, 1.2, null);
			AddLayer(b5, 0.14, Diffuse(TextureBrush("mars", 256, 128, MarsColor)), 5.2, 25.0, transparent: false, seg);
			AddLayer(b5, 0.14700000000000002, Emissive(new SolidColorBrush(Color.FromArgb(30, byte.MaxValue, 154, 112))), 0.0, 0.0, transparent: true, seg);
			_beltRot = new AxisAngleRotation3D(new Vector3D(0.0, 1.0, 0.0), 0.0);
			Material material = Diffuse(TextureBrush("belt", 2048, 48, (double u, double v, double _) => BeltColor(u, v), raw: true));
			_late.Add(new GeometryModel3D(Annulus(3.15, 3.55, 192), material)
			{
				BackMaterial = material,
				Transform = new RotateTransform3D(_beltRot)
			});
			Body body2 = AddBody(4.1, 24.0, 5.3, null);
			MaterialGroup materialGroup2 = new MaterialGroup();
			materialGroup2.Children.Add(Diffuse(TextureBrush("jupiter", 512, 256, JupiterColor)));
			materialGroup2.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromRgb(48, 42, 36)), 12.0));
			AddLayer(body2, 0.46, materialGroup2, 2.4, 3.0, transparent: false, seg + 16);
			double[] array = new double[4] { 0.62, 0.74, 0.9, 1.08 };
			Color[] array2 = new Color[4]
			{
				Color.FromRgb(232, 200, 90),
				Color.FromRgb(216, 204, 184),
				Color.FromRgb(154, 144, 132),
				Color.FromRgb(110, 102, 94)
			};
			for (int num = 0; num < 4; num++)
			{
				Body b6 = AddBody(array[num], 1.6 + (double)num * 1.3, (double)num * 1.7, body2);
				AddLayer(b6, 0.03 + 0.004 * (double)num, Diffuse(new SolidColorBrush(array2[num])), 0.0, 0.0, transparent: false, 16);
			}
			Body body3 = AddBody(5.25, 32.0, 0.7, null);
			AddLayer(body3, 0.38, Diffuse(TextureBrush("saturn", 512, 256, SaturnColor)), 2.6, 26.7, transparent: false, seg + 16);
			AddRing(body3, 0.4712, 0.8739999999999999, TextureBrush("saturnring", 4, 256, (double u, double v, double _) => SaturnRingColor(v), raw: true), 26.7);
			Body body4 = AddBody(6.15, 40.0, 3.3, null);
			AddLayer(body4, 0.26, Diffuse(TextureBrush("uranus", 256, 128, UranusColor)), -3.5, 97.8, transparent: false, seg);
			AddLayer(body4, 0.2756, Emissive(new SolidColorBrush(Color.FromArgb(38, 156, 240, 240))), 0.0, 0.0, transparent: true, seg);
			AddRing(body4, 0.403, 0.455, TextureBrush("uranusring", 4, 64, (double u, double v, double _) => UranusRingColor(v), raw: true), 97.8);
			Body b7 = AddBody(6.75, 48.0, 2.4, null);
			AddLayer(b7, 0.25, Diffuse(TextureBrush("neptune", 256, 128, NeptuneColor)), 3.2, 28.0, transparent: false, seg);
			AddLayer(b7, 0.265, Emissive(new SolidColorBrush(Color.FromArgb(42, 64, 124, byte.MaxValue))), 0.0, 0.0, transparent: true, seg);
			foreach (Body body5 in _bodies)
			{
				if (body5.Parent == null && !(body5.Offset.OffsetX <= 0.0))
				{
					double offsetX = body5.Offset.OffsetX;
					Material material2 = Emissive(new SolidColorBrush(Color.FromArgb(56, 159, 180, 216)));
					_late.Insert(0, new GeometryModel3D(Annulus(offsetX - 0.01, offsetX + 0.01, 160), material2)
					{
						BackMaterial = material2
					});
				}
			}
			foreach (Model3D item in _late)
			{
				_torusGroup.Children.Add(item);
			}
			SceneGroup.Children.Add(_torusGroup);
			UpdateSolar(0.0);
			FitCamera();
			ApplyHeavyEffect();
		}
		catch (Exception ex)
		{
			TxtStatus.Text = L("Lỗi dựng scene 3D: ", "Could not build the 3D scene: ") + Diag.UserReason(ex);
		}
	}

	private static Material Diffuse(Brush b)
	{
		DiffuseMaterial diffuseMaterial = new DiffuseMaterial(b);
		diffuseMaterial.Freeze();
		return diffuseMaterial;
	}

	private static Material Glowing(Brush b)
	{
		MaterialGroup materialGroup = new MaterialGroup();
		materialGroup.Children.Add(new DiffuseMaterial(Brushes.Black));
		materialGroup.Children.Add(new EmissiveMaterial(b));
		materialGroup.Freeze();
		return materialGroup;
	}

	private static Material Emissive(Brush b)
	{
		EmissiveMaterial emissiveMaterial = new EmissiveMaterial(b);
		emissiveMaterial.Freeze();
		return emissiveMaterial;
	}

	private Body AddBody(double orbit, double period, double phase, Body parent)
	{
		Body body = new Body
		{
			Period = period,
			Phase = phase,
			Parent = parent,
			OrbitRot = new AxisAngleRotation3D(new Vector3D(0.0, 1.0, 0.0), 0.0),
			Offset = new TranslateTransform3D(orbit, 0.0, 0.0)
		};
		_bodies.Add(body);
		return body;
	}

	private static Transform3DGroup BodyTransform(Body b, AxisAngleRotation3D spin, double tiltDeg)
	{
		Transform3DGroup transform3DGroup = new Transform3DGroup();
		if (spin != null)
		{
			transform3DGroup.Children.Add(new RotateTransform3D(spin));
		}
		if (tiltDeg != 0.0)
		{
			transform3DGroup.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1.0, 0.0, 0.0), tiltDeg)));
			AxisAngleRotation3D axisAngleRotation3D = new AxisAngleRotation3D(new Vector3D(0.0, 1.0, 0.0), 0.0);
			b.Counters.Add(axisAngleRotation3D);
			transform3DGroup.Children.Add(new RotateTransform3D(axisAngleRotation3D));
		}
		transform3DGroup.Children.Add(b.Offset);
		transform3DGroup.Children.Add(new RotateTransform3D(b.OrbitRot));
		if (b.Parent != null)
		{
			transform3DGroup.Children.Add(b.Parent.Offset);
			transform3DGroup.Children.Add(new RotateTransform3D(b.Parent.OrbitRot));
		}
		return transform3DGroup;
	}

	private void AddLayer(Body b, double radius, Material mat, double spinPeriod, double tiltDeg, bool transparent, int seg)
	{
		AxisAngleRotation3D axisAngleRotation3D = null;
		if (spinPeriod != 0.0)
		{
			axisAngleRotation3D = new AxisAngleRotation3D(new Vector3D(0.0, 1.0, 0.0), 0.0);
			b.Spins.Add((axisAngleRotation3D, spinPeriod));
		}
		GeometryModel3D geometryModel3D = new GeometryModel3D(Sphere(radius, seg, seg / 2), mat)
		{
			Transform = BodyTransform(b, axisAngleRotation3D, tiltDeg)
		};
		if (transparent)
		{
			_late.Add(geometryModel3D);
		}
		else
		{
			_torusGroup.Children.Add(geometryModel3D);
		}
	}

	private void AddRing(Body planet, double inner, double outer, Brush brush, double tiltDeg)
	{
		Material material = Diffuse(brush);
		_late.Add(new GeometryModel3D(Annulus(inner, outer, 128), material)
		{
			BackMaterial = material,
			Transform = BodyTransform(planet, null, tiltDeg)
		});
	}

	private void UpdateSolar(double t)
	{
		foreach (Body body in _bodies)
		{
			body.OrbitRot.Angle = (body.Phase * 57.3 + t * 360.0 / body.Period) % 360.0;
			foreach (var spin in body.Spins)
			{
				spin.Rot.Angle = t * 360.0 / spin.Period % 360.0;
			}
			foreach (AxisAngleRotation3D counter in body.Counters)
			{
				counter.Angle = 0.0 - body.OrbitRot.Angle;
			}
		}
		if (_beltRot != null)
		{
			_beltRot.Angle = t * 4.0 % 360.0;
		}
		if (_corona != null)
		{
			double num = 1.0 + 0.06 * Math.Sin(t * 2.1) + 0.03 * Math.Sin(t * 5.3);
			_corona.RenderTransform = new ScaleTransform(num, num);
			_corona.Opacity = 0.8 + 0.15 * Math.Sin(t * 1.7);
		}
	}

	private void FitCamera()
	{
		if (View3D.Camera is PerspectiveCamera perspectiveCamera)
		{
			double num = View3D.ActualWidth;
			double num2 = View3D.ActualHeight;
			if (num < 50.0 || num2 < 50.0)
			{
				num = 1400.0;
				num2 = 520.0;
			}
			double num3 = Math.Tan(perspectiveCamera.FieldOfView * Math.PI / 360.0);
			double num4 = num3 * num2 / num;
			double num5 = (12.0 + _rotX.Angle) * Math.PI / 180.0;
			double num6 = 7.35;
			double num7 = 0.94;
			double val = num6 * Math.Cos(num5) + num6 * Math.Sin(num5) / (num4 * num7);
			double val2 = Math.Sqrt(Math.Pow(num6 / (num3 * num7), 2.0) + Math.Pow(num6 * Math.Cos(num5), 2.0));
			double num8 = Math.Max(val, val2);
			double num9 = Math.PI / 15.0;
			perspectiveCamera.Position = new Point3D(0.0, num8 * Math.Sin(num9), num8 * Math.Cos(num9));
			perspectiveCamera.LookDirection = new Vector3D(0.0, (0.0 - num8) * Math.Sin(num9), (0.0 - num8) * Math.Cos(num9));
			perspectiveCamera.NearPlaneDistance = 0.5;
			perspectiveCamera.FarPlaneDistance = num8 * 3.0;
			if (_corona != null)
			{
				double num10 = 0.7 / (num8 * num3) * (num / 2.0);
				Ellipse corona = _corona;
				double width = (_corona.Height = Math.Max(60.0, num10 * 2.0 * 3.0));
				corona.Width = width;
			}
		}
	}

	private void EnsureSceneDecor()
	{
		if (_sceneDecorDone)
		{
			return;
		}
		_sceneDecorDone = true;
		for (int num = SceneGroup.Children.Count - 1; num >= 0; num--)
		{
			if (SceneGroup.Children[num] is Light)
			{
				SceneGroup.Children.RemoveAt(num);
			}
		}
		SceneGroup.Children.Insert(0, new AmbientLight(Color.FromRgb(68, 72, 86)));
		SceneGroup.Children.Insert(1, new DirectionalLight(Color.FromRgb(56, 58, 68), new Vector3D(0.0, -0.35, -1.0)));
		SceneGroup.Children.Insert(1, new PointLight(Color.FromRgb(byte.MaxValue, 242, 216), new Point3D(0.0, 0.0, 0.0))
		{
			Range = 100.0
		});
		View3D.SizeChanged += (object s, SizeChangedEventArgs e) =>
		{
			FitCamera();
		};
		if (!(View3D.Parent is Grid grid))
		{
			return;
		}
		Canvas canvas = new Canvas
		{
			IsHitTestVisible = false,
			ClipToBounds = true
		};
		Canvas canvas2 = canvas;
		_stars = canvas;
		Canvas stars = canvas2;
		Random random = new Random(7);
		for (int num2 = 0; num2 < 220; num2++)
		{
			double num3;
			if (random.NextDouble() < 0.1)
			{
				num3 = 2.2;
			}
			else
			{
				num3 = ((random.NextDouble() < 0.5) ? 1.4 : 1.0);
			}
			byte a = (byte)(70 + random.Next(170));
			Color color;
			if (random.NextDouble() < 0.2)
			{
				color = Color.FromArgb(a, 200, 216, byte.MaxValue);
			}
			else
			{
				color = ((random.NextDouble() < 0.15) ? Color.FromArgb(a, byte.MaxValue, 224, 184) : Color.FromArgb(a, byte.MaxValue, byte.MaxValue, byte.MaxValue));
			}
			Ellipse ellipse = new Ellipse
			{
				Width = num3,
				Height = num3,
				Fill = new SolidColorBrush(color)
			};
			ellipse.Tag = new Point(random.NextDouble(), random.NextDouble());
			stars.Children.Add(ellipse);
		}
		stars.SizeChanged += (object s, SizeChangedEventArgs e) =>
		{
			foreach (Ellipse child in stars.Children)
			{
				Point point = (Point)child.Tag;
				Canvas.SetLeft(child, point.X * e.NewSize.Width);
				Canvas.SetTop(child, point.Y * e.NewSize.Height);
			}
		};
		_corona = new Ellipse
		{
			IsHitTestVisible = false,
			RenderTransformOrigin = new Point(0.5, 0.5),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		RadialGradientBrush radialGradientBrush = new RadialGradientBrush();
		radialGradientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(200, byte.MaxValue, 192, 72), 0.0));
		radialGradientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(128, byte.MaxValue, 120, 24), 0.3));
		radialGradientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(40, byte.MaxValue, 72, 8), 0.6));
		radialGradientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, byte.MaxValue, 48, 0), 1.0));
		radialGradientBrush.Freeze();
		_corona.Fill = radialGradientBrush;
		Ellipse corona = _corona;
		double width = (_corona.Height = 200.0);
		corona.Width = width;
		int index = grid.Children.IndexOf(View3D);
		grid.Children.Insert(index, _corona);
		grid.Children.Insert(index, stars);
	}

	private static MeshGeometry3D Sphere(double r, int lonSegs, int latSegs)
	{
		MeshGeometry3D meshGeometry3D = new MeshGeometry3D();
		Point3DCollection point3DCollection = new Point3DCollection((lonSegs + 1) * (latSegs + 1));
		Vector3DCollection vector3DCollection = new Vector3DCollection((lonSegs + 1) * (latSegs + 1));
		PointCollection pointCollection = new PointCollection((lonSegs + 1) * (latSegs + 1));
		for (int i = 0; i <= latSegs; i++)
		{
			double num = Math.PI * (double)i / (double)latSegs;
			for (int j = 0; j <= lonSegs; j++)
			{
				double num2 = Math.PI * 2.0 * (double)j / (double)lonSegs;
				Vector3D value = new Vector3D(Math.Sin(num) * Math.Cos(num2), Math.Cos(num), Math.Sin(num) * Math.Sin(num2));
				point3DCollection.Add(new Point3D(value.X * r, value.Y * r, value.Z * r));
				vector3DCollection.Add(value);
				pointCollection.Add(new Point(1.0 - (double)j / (double)lonSegs, (double)i / (double)latSegs));
			}
		}
		Int32Collection int32Collection = new Int32Collection(lonSegs * latSegs * 6);
		for (int k = 0; k < latSegs; k++)
		{
			for (int l = 0; l < lonSegs; l++)
			{
				int num3 = k * (lonSegs + 1) + l;
				int num4 = num3 + lonSegs + 1;
				int32Collection.Add(num3);
				int32Collection.Add(num3 + 1);
				int32Collection.Add(num4);
				int32Collection.Add(num3 + 1);
				int32Collection.Add(num4 + 1);
				int32Collection.Add(num4);
			}
		}
		meshGeometry3D.Positions = point3DCollection;
		meshGeometry3D.Normals = vector3DCollection;
		meshGeometry3D.TextureCoordinates = pointCollection;
		meshGeometry3D.TriangleIndices = int32Collection;
		meshGeometry3D.Freeze();
		return meshGeometry3D;
	}

	private static MeshGeometry3D Annulus(double inner, double outer, int segs)
	{
		MeshGeometry3D meshGeometry3D = new MeshGeometry3D();
		Point3DCollection point3DCollection = new Point3DCollection();
		PointCollection pointCollection = new PointCollection();
		Vector3DCollection vector3DCollection = new Vector3DCollection();
		Int32Collection int32Collection = new Int32Collection();
		for (int i = 0; i <= segs; i++)
		{
			double num = Math.PI * 2.0 * (double)i / (double)segs;
			double num2 = Math.Cos(num);
			double num3 = Math.Sin(num);
			double x = (double)i / (double)segs;
			point3DCollection.Add(new Point3D(inner * num2, 0.0, inner * num3));
			pointCollection.Add(new Point(x, 0.0));
			vector3DCollection.Add(new Vector3D(0.0, 1.0, 0.0));
			point3DCollection.Add(new Point3D(outer * num2, 0.0, outer * num3));
			pointCollection.Add(new Point(x, 1.0));
			vector3DCollection.Add(new Vector3D(0.0, 1.0, 0.0));
			if (i < segs)
			{
				int num4 = i * 2;
				int32Collection.Add(num4);
				int32Collection.Add(num4 + 2);
				int32Collection.Add(num4 + 1);
				int32Collection.Add(num4 + 1);
				int32Collection.Add(num4 + 2);
				int32Collection.Add(num4 + 3);
			}
		}
		meshGeometry3D.Positions = point3DCollection;
		meshGeometry3D.TextureCoordinates = pointCollection;
		meshGeometry3D.Normals = vector3DCollection;
		meshGeometry3D.TriangleIndices = int32Collection;
		meshGeometry3D.Freeze();
		return meshGeometry3D;
	}

	private static ImageBrush TextureBrush(string key, int w, int h, Func<double, double, double, Color> color, bool raw = false)
	{
		if (TexCache.TryGetValue(key, out var value))
		{
			return value;
		}
		byte[] array = new byte[w * h * 4];
		for (int i = 0; i < h; i++)
		{
			double num = Math.PI * ((double)i + 0.5) / (double)h;
			for (int j = 0; j < w; j++)
			{
				Color color2;
				if (raw)
				{
					color2 = color(((double)j + 0.5) / (double)w, ((double)i + 0.5) / (double)h, 0.0);
				}
				else
				{
					double num2 = Math.PI * 2.0 * (1.0 - ((double)j + 0.5) / (double)w);
					color2 = color(Math.Sin(num) * Math.Cos(num2), Math.Cos(num), Math.Sin(num) * Math.Sin(num2));
				}
				int num3 = (i * w + j) * 4;
				array[num3] = color2.B;
				array[num3 + 1] = color2.G;
				array[num3 + 2] = color2.R;
				array[num3 + 3] = color2.A;
			}
		}
		BitmapSource bitmapSource = BitmapSource.Create(w, h, 96.0, 96.0, PixelFormats.Bgra32, null, array, w * 4);
		bitmapSource.Freeze();
		ImageBrush imageBrush = new ImageBrush(bitmapSource);
		imageBrush.Freeze();
		TexCache[key] = imageBrush;
		return imageBrush;
	}

	private static double Hash(int x, int y, int z)
	{
		int num = x * 374761393 + y * 668265263 + z * 1274126177;
		int num2 = (num ^ (num >>> 13)) * 1274126177;
		return (double)(uint)((num2 ^ (num2 >>> 16)) & 0xFFFFFF) / 16777215.0;
	}

	private static double Noise(double x, double y, double z)
	{
		int num = (int)Math.Floor(x);
		int num2 = (int)Math.Floor(y);
		int num3 = (int)Math.Floor(z);
		double num4 = x - (double)num;
		double num5 = y - (double)num2;
		double num6 = z - (double)num3;
		double t = num4 * num4 * (3.0 - 2.0 * num4);
		double t2 = num5 * num5 * (3.0 - 2.0 * num5);
		double t3 = num6 * num6 * (3.0 - 2.0 * num6);
		double a = L(Hash(num, num2, num3), Hash(num + 1, num2, num3), t);
		double b = L(Hash(num, num2 + 1, num3), Hash(num + 1, num2 + 1, num3), t);
		double a2 = L(Hash(num, num2, num3 + 1), Hash(num + 1, num2, num3 + 1), t);
		return L(L(a2, L(Hash(num, num2 + 1, num3 + 1), Hash(num + 1, num2 + 1, num3 + 1), t), t2), L(a, b, t2), t3);
		static double L(double num7, double num8, double num9)
		{
			return num7 + (num8 - num7) * num9;
		}
	}

	private static double Fbm(double x, double y, double z, double freq, int oct, int seed)
	{
		double num = 0.0;
		double num2 = 0.5;
		double num3 = 0.0;
		for (int i = 0; i < oct; i++)
		{
			num += num2 * Noise(x * freq + (double)seed * 17.3, y * freq + (double)seed * 3.1, z * freq + (double)seed * 9.7);
			num3 += num2;
			num2 *= 0.5;
			freq *= 2.03;
		}
		return num / num3;
	}

	private static Color Mix(Color a, Color b, double t)
	{
		t = Math.Max(0.0, Math.Min(1.0, t));
		return Color.FromArgb((byte)((double)(int)a.A + (double)(b.A - a.A) * t), (byte)((double)(int)a.R + (double)(b.R - a.R) * t), (byte)((double)(int)a.G + (double)(b.G - a.G) * t), (byte)((double)(int)a.B + (double)(b.B - a.B) * t));
	}

	private static Color Shade(Color c, double k)
	{
		return Color.FromArgb(c.A, (byte)Math.Max(0.0, Math.Min(255.0, (double)(int)c.R * k)), (byte)Math.Max(0.0, Math.Min(255.0, (double)(int)c.G * k)), (byte)Math.Max(0.0, Math.Min(255.0, (double)(int)c.B * k)));
	}

	private static double Clamp01(double v)
	{
		if (!(v < 0.0))
		{
			if (!(v > 1.0))
			{
				return v;
			}
			return 1.0;
		}
		return 0.0;
	}

	private static Color SunColor(double x, double y, double z)
	{
		double num = Fbm(x, y, z, 3.0, 5, 1);
		double num2 = Fbm(x + num, y + num, z, 7.0, 4, 2);
		double num3 = Fbm(x, y, z, 28.0, 2, 3);
		double num4 = 0.5 * num + 0.42 * num2 + 0.12 * num3 - 0.03;
		if (!(num4 < 0.45))
		{
			if (!(num4 < 0.62))
			{
				return Mix(Color.FromRgb(byte.MaxValue, 184, 32), Color.FromRgb(byte.MaxValue, 244, 200), (num4 - 0.62) / 0.25);
			}
			return Mix(Color.FromRgb(byte.MaxValue, 102, 0), Color.FromRgb(byte.MaxValue, 184, 32), (num4 - 0.45) / 0.17);
		}
		return Mix(Color.FromRgb(160, 24, 0), Color.FromRgb(byte.MaxValue, 102, 0), num4 / 0.45);
	}

	private static Color SunFlareColor(double x, double y, double z)
	{
		double num = Clamp01((Fbm(x, y, z, 5.0, 5, 77) - 0.52) / 0.2);
		return Color.FromArgb((byte)(num * 170.0), byte.MaxValue, (byte)(144.0 + 80.0 * num), 32);
	}

	private static double Craters(double x, double y, double z, int seed, int count)
	{
		if (!CraterSets.TryGetValue(seed, out (Vector3D, double)[] value))
		{
			Random random = new Random(seed);
			value = new (Vector3D, double)[count];
			for (int i = 0; i < count; i++)
			{
				Vector3D item = new Vector3D(random.NextDouble() * 2.0 - 1.0, random.NextDouble() * 2.0 - 1.0, random.NextDouble() * 2.0 - 1.0);
				if (item.Length < 0.01)
				{
					item = new Vector3D(1.0, 0.0, 0.0);
				}
				item.Normalize();
				value[i] = (item, 0.04 + Math.Pow(random.NextDouble(), 3.0) * 0.22);
			}
			CraterSets[seed] = value;
		}
		double num = 1.0;
		(Vector3D, double)[] array = value;
		for (int j = 0; j < array.Length; j++)
		{
			(Vector3D, double) tuple = array[j];
			Vector3D item2 = tuple.Item1;
			double item3 = tuple.Item2;
			double num2 = x - item2.X;
			double num3 = y - item2.Y;
			double num4 = z - item2.Z;
			double num5 = Math.Sqrt(num2 * num2 + num3 * num3 + num4 * num4) / item3;
			if (num5 < 1.0)
			{
				num *= 0.72 + 0.28 * num5 * num5;
			}
			else if (num5 < 1.25)
			{
				num *= 1.12;
			}
		}
		return num;
	}

	private static Color MercuryColor(double x, double y, double z)
	{
		double t = Fbm(x, y, z, 5.0, 5, 5);
		return Shade(Mix(Color.FromRgb(110, 102, 96), Color.FromRgb(180, 172, 162), t), Craters(x, y, z, 51, 70));
	}

	private static Color MoonColor(double x, double y, double z)
	{
		double num = Fbm(x, y, z, 2.0, 4, 61);
		return Shade(Mix(Color.FromRgb(196, 194, 188), Color.FromRgb(106, 104, 102), Clamp01((num - 0.5) / 0.12)), Craters(x, y, z, 62, 50) * (0.85 + 0.3 * Fbm(x, y, z, 9.0, 3, 63)));
	}

	private static Color VenusColor(double x, double y, double z)
	{
		double num = Fbm(x, y, z, 2.0, 3, 9);
		double t = Fbm(x * 0.6 + num, y * 3.0, z * 0.6, 3.0, 5, 8);
		return Mix(Color.FromRgb(194, 150, 82), Color.FromRgb(246, 230, 188), t);
	}

	private static Color EarthColor(double x, double y, double z)
	{
		double num = Fbm(x, y, z, 2.2, 6, 21);
		double num2 = Math.Abs(y);
		Color color;
		if (num < 0.52)
		{
			color = Mix(Color.FromRgb(6, 30, 88), Color.FromRgb(30, 106, 184), Math.Pow(num / 0.52, 2.0));
		}
		else
		{
			double t = (num - 0.52) / 0.3;
			color = ((num2 > 0.55) ? Mix(Color.FromRgb(78, 94, 52), Color.FromRgb(140, 122, 82), t) : Mix(Color.FromRgb(42, 118, 46), Color.FromRgb(200, 166, 102), t));
		}
		if (num2 > 0.84)
		{
			color = Mix(color, Colors.White, (num2 - 0.84) / 0.06);
		}
		return color;
	}

	private static Color CloudColor(double x, double y, double z)
	{
		double num = Fbm(x, y, z, 1.5, 3, 34);
		return Color.FromArgb((byte)(Clamp01((Fbm(x * 1.3 + num, y * 2.6, z * 1.3, 3.0, 6, 33) - 0.5) / 0.2) * 235.0), byte.MaxValue, byte.MaxValue, byte.MaxValue);
	}

	private static Color MarsColor(double x, double y, double z)
	{
		double t = Fbm(x, y, z, 4.0, 5, 11);
		double num = Fbm(x, y, z, 1.8, 4, 12);
		Color color = Mix(Color.FromRgb(142, 52, 24), Color.FromRgb(218, 112, 62), t);
		if (num > 0.55)
		{
			color = Mix(color, Color.FromRgb(90, 38, 22), (num - 0.55) / 0.15);
		}
		double num2 = Math.Abs(y);
		if (!(num2 > 0.9))
		{
			return color;
		}
		return Mix(color, Colors.White, (num2 - 0.9) / 0.05);
	}

	private static Color BandColor(double x, double y, double z, Color[] bands, double freq, int seed, double turbAmp)
	{
		double num = Fbm(x * 0.7, y * 6.0, z * 0.7, 2.5, 5, seed) - 0.5;
		double num2 = (y * freq + num * turbAmp + 10.0) % 1.0;
		int num3 = (int)(num2 * (double)bands.Length) % bands.Length;
		double num4 = num2 * (double)bands.Length - Math.Floor(num2 * (double)bands.Length);
		return Mix(bands[num3], bands[(num3 + 1) % bands.Length], num4 * num4);
	}

	private static Color JupiterColor(double x, double y, double z)
	{
		Color color = BandColor(x, y, z, JupiterBands, 6.5, 41, 0.35);
		double num = x - 0.62;
		double num2 = (y + 0.36) * 2.4;
		double num3 = z - 0.68;
		double num4 = Math.Sqrt(num * num + num2 * num2 + num3 * num3);
		double num5 = Fbm(x, y, z, 14.0, 3, 43) * 0.06;
		if (num4 + num5 < 0.3)
		{
			color = Mix(Color.FromRgb(200, 82, 46), color, Clamp01((num4 + num5 - 0.18) / 0.12));
		}
		return color;
	}

	private static Color SaturnColor(double x, double y, double z)
	{
		return BandColor(x, y, z, SaturnBands, 5.0, 44, 0.15);
	}

	private static Color UranusColor(double x, double y, double z)
	{
		double num = Fbm(x, y * 3.0, z, 2.0, 4, 71);
		return Mix(Color.FromRgb(142, 212, 220), Color.FromRgb(190, 236, 238), num + 0.15 * Math.Sin(y * 9.0));
	}

	private static Color NeptuneColor(double x, double y, double z)
	{
		Color color = BandColor(x, y, z, NeptuneBands, 4.0, 81, 0.5);
		double num = x + 0.5;
		double num2 = (y + 0.3) * 2.2;
		double num3 = z - 0.75;
		if (Math.Sqrt(num * num + num2 * num2 + num3 * num3) < 0.16)
		{
			color = Mix(color, Color.FromRgb(16, 32, 96), 0.75);
		}
		double num4 = Fbm(x * 0.5, y * 12.0, z * 0.5, 3.0, 4, 82);
		if (num4 > 0.68)
		{
			color = Mix(color, Color.FromRgb(232, 240, byte.MaxValue), (num4 - 0.68) / 0.12);
		}
		return color;
	}

	private static Color SaturnRingColor(double v)
	{
		double num = 0.75 + 0.25 * Math.Sin(v * 180.0) * Math.Sin(v * 47.0 + 1.0);
		double num2 = Clamp01(((v < 0.22) ? (0.25 + v) : ((v < 0.6) ? 0.85 : ((v < 0.66) ? 0.06 : ((v < 0.9) ? 0.7 : ((v < 0.92) ? 0.1 : (0.55 * (1.0 - v) / 0.08)))))) * num);
		Color color;
		if (v < 0.22)
		{
			color = Color.FromRgb(140, 124, 108);
		}
		else
		{
			color = ((v < 0.6) ? Color.FromRgb(234, 218, 180) : Color.FromRgb(200, 184, 152));
		}
		return Color.FromArgb((byte)(num2 * 230.0), color.R, color.G, color.B);
	}

	private static Color UranusRingColor(double v)
	{
		return Color.FromArgb((byte)(((v < 0.15 || (v > 0.45 && v < 0.55) || v > 0.85) ? 0.55 : 0.08) * 200.0), 184, 216, 224);
	}

	private static Color BeltColor(double u, double v)
	{
		int x = (int)(u * 2048.0);
		int y = (int)(v * 48.0);
		double num = Hash(x, y, 991);
		double num2 = Math.Exp(0.0 - Math.Pow((v - 0.5) / 0.28, 2.0));
		if (num > 1.0 - 0.09 * num2)
		{
			byte b = (byte)(120.0 + 100.0 * Hash(x, y, 992));
			return Color.FromArgb((byte)(160.0 + 90.0 * Hash(x, y, 993)), b, (byte)((double)(int)b * 0.92), (byte)((double)(int)b * 0.82));
		}
		return Color.FromArgb(0, 0, 0, 0);
	}

	public static async void ShowFor(Window owner)
	{
		if (!ShopLicenseUi.EnsureAllowed(owner, "stress.gpu"))
		{
			return;
		}
		if (_open != null)
		{
			_open.Activate();
		}
		else
		{
			if (_opening)
			{
				return;
			}
			_opening = true;
			List<GpuBurnInCore.GpuInfo> gpus;
			try
			{
				gpus = await Task.Run((Func<List<GpuBurnInCore.GpuInfo>>)GpuInfoService.GetGpus);
			}
			catch
			{
				gpus = new List<GpuBurnInCore.GpuInfo>();
			}
			finally
			{
				_opening = false;
			}
			if (_open != null)
			{
				_open.Activate();
				return;
			}
			GpuBurnInWindow gpuBurnInWindow = new GpuBurnInWindow(gpus);
			if (owner != null && owner.IsLoaded)
			{
				gpuBurnInWindow.Owner = owner;
			}
			_open = gpuBurnInWindow;
			gpuBurnInWindow.Show();
		}
	}

	private GpuBurnInWindow(List<GpuBurnInCore.GpuInfo> gpus)
	{
		GpuBurnInWindow gpuBurnInWindow = this;
		InitializeComponent();
		Ui.FitToWorkArea(this);
		DialogSizing.ClampMaxSize(this);
		_rot.Children.Add(new RotateTransform3D(_rotY));
		_rot.Children.Add(new RotateTransform3D(_rotX));
		_gpus = gpus ?? new List<GpuBurnInCore.GpuInfo>();
		_gpus = GpuVendorTelemetry.OrderForPicker(_gpus);
		foreach (GpuBurnInCore.GpuInfo gpu in _gpus)
		{
			CmbGpu.Items.Add(gpu.Name + (gpu.IsDiscrete ? L("  (rời)", "  (discrete)") : L("  (tích hợp / on)", "  (integrated)")));
		}
		int num = GpuVendorTelemetry.DefaultIndex(_gpus);
		if (num >= 0)
		{
			CmbGpu.SelectedIndex = num;
		}
		string gpuTestRes = AppSettings.GpuTestRes;
		foreach (object item in (IEnumerable)CmbTestRes.Items)
		{
			if (item is ComboBoxItem { Tag: string tag } comboBoxItem && tag == gpuTestRes)
			{
				CmbTestRes.SelectedItem = comboBoxItem;
				break;
			}
		}
		PrefBind.ComboTag(CmbDuration, "gpu.duration");
		PrefBind.ComboTag(CmbTempThreshold, "gpu.temp_limit");
		PrefBind.ComboTag(CmbLod, "gpu.lod");
		PrefBind.Check(ChkHeavyEffect, "gpu.heavy_effect");
		PrefBind.Check(ChkKeepAwake, "gpu.keep_awake");
		RunTempLbl.Text = L("Nhiệt GPU ", "GPU Temp ");
		RunCpuTempLbl.Text = L("Nhiệt CPU ", "CPU Temp ");
		RunLoadLbl.Text = L("Tải GPU ", "GPU Load ");
		RunCpuLoadLbl.Text = L("Tải CPU ", "CPU Load ");
		RunSetupLbl.Text = L("⚙  Setup nâng cao", "⚙  Advanced setup");
		BtnSetup.ToolTip = L("Mở các tùy chọn nâng cao: độ phân giải, GPU, thời gian, ngưỡng nhiệt, toàn màn hình…", "Open advanced options: resolution, GPU, duration, temperature limit, full screen…");
		UpdateGpuInfoText();
		ShowStaticPreview();
		UpdateOptionSummary();
		DispatcherTimer idleSensors = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(500L)
		};
		idleSensors.Tick += IdleSensorTimer_Tick;
		idleSensors.Start();
		try
		{
			_sensorFast = App.Sensors?.AcquireFast();
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuBurnIn.SensorFast", ex);
		}
		Thread thread = new Thread(SensorLoop);
		thread.IsBackground = true;
		thread.Name = "GpuBurnInSensors";
		thread.Priority = ThreadPriority.BelowNormal;
		thread.Start();
		Closed += (object? s, EventArgs e) =>
		{
			idleSensors.Stop();
			try
			{
				gpuBurnInWindow._sensorFast?.Dispose();
				gpuBurnInWindow._sensorFast = null;
			}
			catch
			{
			}
			gpuBurnInWindow.StopCinematic();
			gpuBurnInWindow._sensorStop = true;
			gpuBurnInWindow.StopInternal("Đóng cửa sổ");
			_open = null;
		};
	}

	private void SetLoadLabel(GpuVendorTelemetry.Source src)
	{
		_lblLoadSrc = src;
		string text = GpuVendorTelemetry.SourceTag(src);
		LblLoad.Text = L("TẢI GPU" + _lblLoadKindVi + text, "GPU LOAD" + _lblLoadKindEn + text);
	}

	private GpuBurnInCore.GpuInfo SelectedGpu()
	{
		if (CmbGpu.SelectedIndex >= 0 && CmbGpu.SelectedIndex < _gpus.Count)
		{
			return _gpus[CmbGpu.SelectedIndex];
		}
		return _gpus.FirstOrDefault();
	}

	private void UpdateGpuInfoText()
	{
		try
		{
			_selectedGpu = SelectedGpu();
			bool flag = _selectedGpu != null && _selectedGpu.IsDiscrete;
			string text;
			if (_selectedGpu == null)
			{
				text = "";
			}
			else
			{
				text = (flag ? " (RỜI)" : " (ON)");
			}
			string text2;
			if (_selectedGpu == null)
			{
				text2 = "";
			}
			else
			{
				text2 = (flag ? " (DISCRETE)" : " (INTEGRATED)");
			}
			LblTemp.Text = L("NHIỆT GPU" + text, "GPU TEMP" + text2);
			_lblLoadKindVi = text;
			_lblLoadKindEn = text2;
			GpuVendorTelemetry.Source loadLabel = ((_selectedGpu != null) ? GpuVendorTelemetry.PlanFor(_selectedGpu.Vendor, _selectedGpu.IsDiscrete).Load : GpuVendorTelemetry.Source.None);
			SetLoadLabel(loadLabel);
			LblPower.Text = L("ĐIỆN" + text, "POWER" + text2);
			if (_selectedGpu == null)
			{
				TxtGpuName.Text = L("Không nhận diện được GPU qua WMI — vẫn chạy được với mức tải vừa.", "Could not detect the GPU via WMI — the test still runs at medium load.");
				TxtGpuInfo.Text = "";
				return;
			}
			TxtGpuName.Text = _selectedGpu.Name + " · " + _selectedGpu.KindText + " · VRAM " + _selectedGpu.VramText + ((_running && GpuRender3D.Active && GpuRender3D.AdapterName.Length > 0) ? L("\nĐang vẽ 3D trên: " + GpuRender3D.AdapterName + " · " + GpuRender3D.WorkloadText, "\nRendering 3D on: " + GpuRender3D.AdapterName + " · " + GpuRender3D.WorkloadText) : "");
			string directXVersion = GpuInfoService.GetDirectXVersion();
			bool flag2 = GpuInfoService.IsVulkanRuntimeInstalled();
			string text3 = ((_selectedGpu.Vendor == GpuBurnInCore.GpuVendor.Unknown) ? null : _selectedGpu.Vendor.ToString());
			string text4 = ((_selectedGpu.DriverVersion.Length > 0) ? _selectedGpu.DriverVersion : null);
			string value = LoadScaleText(_scale);
			TxtGpuInfo.Text = L($"Hãng: {text3 ?? "không rõ"} · Driver {text4 ?? "không rõ"} · Mức tải: {value} · DirectX runtime: {((directXVersion.Length > 0) ? directXVersion : "không đọc được")} · Vulkan: {(flag2 ? "đã cài" : "chưa cài")}.", $"Vendor: {text3 ?? "unknown"} · Driver {text4 ?? "unknown"} · Load: {value} · DirectX runtime: {((directXVersion.Length > 0) ? directXVersion : "unreadable")} · Vulkan: {(flag2 ? "installed" : "not installed")}.");
		}
		catch (Exception ex)
		{
			TxtGpuInfo.Text = L("Lỗi nhận diện GPU: ", "Could not detect the GPU: ") + Diag.UserReason(ex);
		}
	}

	private string LoadScaleText(GpuBurnInCore.LoadScale s)
	{
		var (value, value2) = ReadTestRes();
		return L($"Nhanh {value}×{value2} · Burn-in siêu mẫu 1,5× · Cực đại siêu mẫu 2× + Ultra (card mạnh tự thêm lớp vẽ)", $"Quick {value}×{value2} · Burn-in 1.5× supersampling · Maximum 2× supersampling + Ultra (strong cards add draw passes automatically)");
	}

	private (int, int) ReadTestRes()
	{
		if (CmbTestRes?.SelectedItem is ComboBoxItem { Tag: string tag })
		{
			string[] array = tag.Split('x');
			if (array.Length == 2 && int.TryParse(array[0], out var result) && int.TryParse(array[1], out var result2) && result > 0 && result2 > 0)
			{
				return (result, result2);
			}
		}
		return (1280, 720);
	}

	private void ApplyHeavyEffect()
	{
		try
		{
			bool flag = ChkHeavyEffect.IsChecked == true && _scale != null && (_scale.UseBlur || _mode == Mode.Max) && _running && _selectedGpu != null && _selectedGpu.IsDiscrete && !GpuRender3D.SharesDisplay;
			View3D.Effect = (flag ? new BlurEffect
			{
				Radius = 1.5,
				KernelType = KernelType.Gaussian
			} : null);
		}
		catch
		{
		}
	}

	private void BtnModeQuick_Click(object sender, RoutedEventArgs e)
	{
		StartMode(Mode.Quick);
	}

	private void BtnModeBurn_Click(object sender, RoutedEventArgs e)
	{
		StartMode(Mode.BurnIn);
	}

	private void BtnModeMax_Click(object sender, RoutedEventArgs e)
	{
		StartMode(Mode.Max);
	}

	private void BtnModeVram_Click(object sender, RoutedEventArgs e)
	{
		if (ShopLicenseUi.EnsureAllowed(this, "stress.gpu"))
		{
			GpuVramAutoMaxWindow.ConfirmAndRun(this);
		}
	}

	private void BtnRerun_Click(object sender, RoutedEventArgs e)
	{
		StartMode(_mode);
	}

	private void BtnHideResult_Click(object sender, RoutedEventArgs e)
	{
		PnlResult.Visibility = Visibility.Collapsed;
	}

	private void BtnStop_Click(object sender, RoutedEventArgs e)
	{
		StopInternal("Người dùng bấm Dừng");
	}

	private void BtnSetup_Click(object sender, RoutedEventArgs e)
	{
		SetupOverlay.Visibility = Visibility.Visible;
	}

	private void SetupOverlay_Close(object sender, RoutedEventArgs e)
	{
		SetupOverlay.Visibility = Visibility.Collapsed;
	}

	private void SetupOverlay_BackdropDown(object sender, MouseButtonEventArgs e)
	{
		SetupOverlay.Visibility = Visibility.Collapsed;
	}

	private void StartMode(Mode mode)
	{
		if (!ShopLicenseUi.EnsureAllowed(this, "stress.gpu"))
		{
			return;
		}
		try
		{
			if (_running)
			{
				return;
			}
			if ((_renderThread != null && _renderThread.IsAlive) || GpuRender3D.Active)
			{
				TxtStatus.Text = "Tải 3D lần trước đang dừng — đợi 1–2 giây rồi bấm lại.";
			}
			else
			{
				if ((mode == Mode.BurnIn || mode == Mode.Max) && AppDialog.Show(this, "\ud83d\udd34 NGUY HIỂM — chế độ Burn-in / Cực đại ép card đồ họa (và cả CPU) chạy rất nặng, máy RẤT NÓNG. Đây là mức chỉ dành cho KỸ THUẬT, người dùng thông thường không cần chạy.\n\nĐÂY KHÔNG PHẢI bài đo FPS. Mục đích là ép tải tối đa để kiểm tra độ ổn định và nhiệt — nên trong lúc test, FPS thấp và máy chạy chậm là điều BÌNH THƯỜNG. Máy khỏe sẽ chịu tải mượt hơn, máy yếu sẽ chạy chậm hơn, đó là tự nhiên và không có nghĩa là máy kém. Muốn ĐO FPS hãy dùng chế độ “Nhanh · 1 phút”.\n\nTrước khi chạy:\n• Bắt buộc CẮM SẠC.\n• Đặt máy nơi THOÁNG KHÍ, không che quạt / khe tản nhiệt.\n\nChạy nóng kéo dài có thể làm GIẢM TUỔI THỌ linh kiện. CA05 tự dừng khi chạm ngưỡng nhiệt (Esc = dừng ngay). Nếu test bị dừng/treo, đó KHÔNG khẳng định card lỗi — xem ghi chú trong kết quả.\n\nVẫn tiếp tục chạy mức này?", "Cảnh báo — " + ((mode == Mode.Max) ? "Cực đại (chỉ kỹ thuật)" : "Burn-in (chỉ kỹ thuật)"), MessageBoxButton.YesNo, MessageBoxImage.Exclamation) != MessageBoxResult.Yes)
				{
					return;
				}
				try
				{
					if (ChkFullscreen.IsChecked != true)
					{
						ChkFullscreen.IsChecked = true;
					}
				}
				catch
				{
				}
				UpdateLayout();
				_mode = mode;
				_selectedGpu = SelectedGpu();
				if (_selectedGpu != null && GpuBurnInCore.IsVirtualPnp(_selectedGpu.PnpDeviceId))
				{
					TxtStatus.Text = "Card đồ họa ảo (" + _selectedGpu.Name + " - máy ảo): không chạy Burn-in để tránh treo máy. Burn-in chỉ có ý nghĩa trên card thật.";
					Diag.Log("GpuBurnIn", "Warn", TxtStatus.Text);
					return;
				}
				GpuBurnInCore.GpuTier gpuTier = ((_selectedGpu != null) ? _selectedGpu.Tier : GpuBurnInCore.GpuTier.Unknown);
				if (mode == Mode.Max && gpuTier != GpuBurnInCore.GpuTier.HighDiscrete && gpuTier != GpuBurnInCore.GpuTier.Integrated)
				{
					gpuTier++;
				}
				_scale = GpuBurnInCore.LoadScaleForTier(gpuTier);
				if (_wpfScene)
				{
					RebuildScene();
				}
				UpdateGpuInfoText();
				_durationSeconds = ((mode == Mode.Quick) ? 60.0 : ReadDurationSeconds());
				_tempThreshold = ReadTempThreshold();
				_fps = new GpuBurnInCore.FpsStats
				{
					WarmupSeconds = 4.0
				};
				_samples.Clear();
				_maxVramUsed = double.NaN;
				_vramTotalAtMax = double.NaN;
				_fpsHist.Clear();
				_maxTemp = double.NaN;
				_maxPower = double.NaN;
				_tempSource = "";
				_tdr = false;
				_loadSum = 0.0;
				_loadN = 0;
				_powerRejected = false;
				_renderEverActive = false;
				TempChart.HotLine = _tempThreshold;
				TempChart.ShowAll = true;
				LoadChart.ShowAll = true;
				RunTempVal.Text = "— đang chờ số đo nhiệt đầu tiên…";
				RunCpuTempVal.Text = "";
				RunLoadVal.Text = "";
				RunCpuLoadVal.Text = "";
				_startedUtc = DateTime.UtcNow;
				_lastRender = TimeSpan.Zero;
				_lastFrameUtc = DateTime.UtcNow;
				_secondStart = DateTime.UtcNow;
				_framesThisSecond = 0;
				_frameMs = 0.0;
				_running = true;
				KeepAwake(ChkKeepAwake == null || ChkKeepAwake.IsChecked == true);
				OnTestStarted();
				CompositionTarget.Rendering += OnRender;
				_statTimer = new DispatcherTimer
				{
					Interval = TimeSpan.FromMilliseconds(500L)
				};
				_statTimer.Tick += StatTimer_Tick;
				_statTimer.Start();
				PnlCompute.Visibility = ((mode != Mode.Max) ? Visibility.Collapsed : Visibility.Visible);
				StartRender();
				_computePending = mode == Mode.Max;
				TxtCompute.Text = ((mode == Mode.Max) ? L("chờ tải 3D chạy…", "waiting for the 3D load…") : "tắt");
				if (mode == Mode.Max && ChkCopyEngine != null && ChkCopyEngine.IsChecked == true)
				{
					StartCopyEngine();
				}
				ApplyHeavyEffect();
				SetRunningUi(running: true);
				TxtStatus.Text = mode switch
				{
					Mode.BurnIn => "Đang chạy Burn-in…", 
					Mode.Quick => "Đang đo nhanh 60 giây…", 
					_ => "Đang chạy Cực đại (3D + Compute)…", 
				};
				StatusDot.Fill = new SolidColorBrush(Color.FromRgb(34, 197, 94));
			}
		}
		catch (Exception ex)
		{
			TxtStatus.Text = L("Lỗi bắt đầu test: ", "Could not start the test: ") + Diag.UserReason(ex);
		}
	}

	private void StartCompute()
	{
		try
		{
			if (GpuStress.Active)
			{
				_computeStartedByUs = false;
				return;
			}
			_computeCts = new CancellationTokenSource();
			CancellationToken token = _computeCts.Token;
			long luid = ((_selectedGpu != null) ? _selectedGpu.AdapterLuid : 0);
			GpuStress.FineGrainedDispatch = GpuRender3D.SharesDisplay;
			Thread thread = new Thread(() =>
			{
				try
				{
					GpuStress.Run(token, luid);
				}
				catch (Exception ex2)
				{
					Diag.Silent("GpuBurnIn.Compute", ex2);
				}
			}, 4194304);
			thread.IsBackground = true;
			thread.Name = "GpuBurnInCompute";
			thread.Start();
			_computeStartedByUs = true;
		}
		catch (Exception ex)
		{
			TxtCompute.Text = L("không bật được: ", "could not enable: ") + Diag.UserReason(ex);
		}
	}

	private void StartRender()
	{
		try
		{
			_renderCts = new CancellationTokenSource();
			CancellationToken token = _renderCts.Token;
			(int, int) tuple = PreviewPixelSize();
			int item = tuple.Item1;
			double num = (double)tuple.Item2 / (double)Math.Max(1, item);
			bool flag = _mode == Mode.Quick;
			bool flag2 = _mode == Mode.Max;
			double num2;
			if (flag)
			{
				num2 = 1.0;
			}
			else
			{
				num2 = (flag2 ? 2.0 : 1.5);
			}
			(int, int) tuple2 = ReadTestRes();
			int item2 = tuple2.Item1;
			int item3 = tuple2.Item2;
			_testRes = item2 + "×" + item3;
			int num3 = (int)Math.Round(Math.Sqrt((double)item2 * (double)item3 / num) * num2);
			GpuRender3D.Options opt = new GpuRender3D.Options
			{
				PreferLuid = ((_selectedGpu != null) ? _selectedGpu.AdapterLuid : 0),
				Width = num3,
				Height = Math.Max(120, (int)((double)num3 * num)),
				PassesPerFrame = 1,
				FixedWorkload = flag,
				TargetFrameMs = (flag2 ? 20 : 14),
				Lod = LodOverride(flag2 ? 3 : 2),
				DisplayWidth = Math.Min(1920, item),
				DisplayHeight = Math.Max(16, (int)((double)Math.Min(1920, item) * num)),
				SharePriorityWithCompute = flag2
			};
			Thread thread = new Thread(() =>
			{
				try
				{
					GpuRender3D.Run(token, opt);
				}
				catch (Exception ex2)
				{
					Diag.Silent("GpuBurnIn.Render3D", ex2);
				}
			}, 4194304)
			{
				IsBackground = true,
				Name = "GpuBurnInRender3D"
			};
			thread.Start();
			_renderThread = thread;
		}
		catch (Exception ex)
		{
			TxtStatus.Text = L("Không bật được tải 3D Direct3D: ", "Could not start the Direct3D 3D load: ") + Diag.UserReason(ex);
		}
	}

	private void StopRender()
	{
		try
		{
			_renderCts?.Cancel();
		}
		catch
		{
		}
		_renderCts = null;
	}

	private void StopCompute()
	{
		try
		{
			if (_computeStartedByUs)
			{
				_computeCts?.Cancel();
			}
		}
		catch
		{
		}
		_computeStartedByUs = false;
		_computeCts = null;
	}

	private void StartCopyEngine()
	{
		try
		{
			try
			{
				if (_copyThread != null && _copyThread.IsAlive)
				{
					_copyThread.Join(2000);
				}
			}
			catch
			{
			}
			if (GpuCopyStress.Active)
			{
				return;
			}
			_copyCts = new CancellationTokenSource();
			CancellationToken token = _copyCts.Token;
			long luid = ((_selectedGpu != null) ? _selectedGpu.AdapterLuid : 0);
			Thread thread = new Thread(() =>
			{
				try
				{
					GpuCopyStress.Run(token, luid);
				}
				catch (Exception ex2)
				{
					Diag.Silent("GpuBurnIn.CopyEngine", ex2);
				}
			}, 2097152)
			{
				IsBackground = true,
				Name = "GpuBurnInCopy"
			};
			thread.Start();
			_copyThread = thread;
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuBurnIn.StartCopyEngine", ex);
		}
	}

	private void StopCopyEngine()
	{
		try
		{
			_copyCts?.Cancel();
		}
		catch
		{
		}
		_copyCts = null;
	}

	private void SetRunningUi(bool running)
	{
		PnlModes.IsEnabled = !running;
		PnlModes.Opacity = (running ? 0.55 : 1.0);
		BtnStop.Visibility = ((!running) ? Visibility.Collapsed : Visibility.Visible);
		CmbGpu.IsEnabled = !running;
		CmbTestRes.IsEnabled = !running;
		if (running)
		{
			PnlResult.Visibility = Visibility.Collapsed;
		}
	}

	private void StopInternal(string reason)
	{
		if (!_running)
		{
			return;
		}
		_running = false;
		KeepAwake(on: false);
		try
		{
			if (ChkFullscreen.IsChecked == true)
			{
				ChkFullscreen.IsChecked = false;
			}
		}
		catch
		{
		}
		_computePending = false;
		OnTestStopped();
		try
		{
			CompositionTarget.Rendering -= OnRender;
		}
		catch
		{
		}
		try
		{
			_statTimer?.Stop();
			_statTimer = null;
		}
		catch
		{
		}
		if (GpuRender3D.DeviceLost)
		{
			_tdr = true;
		}
		StopCompute();
		StopCopyEngine();
		StopRender();
		ApplyHeavyEffect();
		SetRunningUi(running: false);
		UpdateGpuInfoText();
		TxtStatus.Text = "Đã dừng: " + reason;
		StatusDot.Fill = new SolidColorBrush(_tdr ? Color.FromRgb(239, 68, 68) : Color.FromRgb(100, 116, 139));
		if (reason != "Đóng cửa sổ")
		{
			BuildResultText(reason);
		}
	}

	private int LodOverride(int def)
	{
		if (CmbLod?.SelectedItem is ComboBoxItem { Tag: string tag } && int.TryParse(tag, NumberStyles.Integer, Inv, out var result) && result >= 0)
		{
			return Math.Max(0, Math.Min(3, result));
		}
		return def;
	}

	[DllImport("kernel32.dll")]
	private static extern uint SetThreadExecutionState(uint esFlags);

	private void KeepAwake(bool on)
	{
		try
		{
			SetThreadExecutionState(on ? 2147483651u : 2147483648u);
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuBurnIn.KeepAwake", ex);
		}
	}

	private void BuildResultText(string reason)
	{
		try
		{
			string text;
			if (_mode != Mode.Quick)
			{
				text = ((_mode == Mode.BurnIn) ? "Burn-in" : "Cực đại (3D + Compute)");
			}
			else
			{
				text = "Nhanh 1 phút";
			}
			string text2;
			if (_mode != Mode.Quick)
			{
				text2 = ((_mode == Mode.BurnIn) ? "Burn-in" : "Maximum (3D + Compute)");
			}
			else
			{
				text2 = "Quick 1 min";
			}
			bool flag = !double.IsNaN(_maxTemp) && _maxTemp >= _tempThreshold;
			bool renderEverActive = _renderEverActive;
			double num = ((_loadN > 0) ? (_loadSum / (double)_loadN) : double.NaN);
			bool flag2 = GpuBurnInCore.GpuWasLoaded(num);
			double totalSeconds = (DateTime.UtcNow - _startedUtc).TotalSeconds;
			bool flag3 = reason == "Người dùng bấm Dừng" && _durationSeconds > 0.0 && totalSeconds < _durationSeconds - 1.0;
			TextBlock txtResultTitle = TxtResultTitle;
			string text3;
			if (_tdr)
			{
				text3 = "⚠ GPU / driver mất ổn định dưới tải";
			}
			else if (flag)
			{
				text3 = "⚠ Dừng vì nhiệt cao";
			}
			else if (flag3)
			{
				text3 = L($"■ Đã dừng sớm — {text} (chạy {GpuBurnInCore.FormatDuration(TimeSpan.FromSeconds(totalSeconds))})", $"■ Stopped early — {text2} (ran {GpuBurnInCore.FormatDuration(TimeSpan.FromSeconds(totalSeconds))})");
			}
			else
			{
				text3 = ((!flag2 && !double.IsNaN(num)) ? "⚠ GPU chưa được tải đầy — kết quả chưa đánh giá được" : L("✓ Hoàn tất " + text, "✓ Completed " + text2));
			}
			txtResultTitle.Text = text3;
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.AppendLine((_selectedGpu != null) ? $"GPU: {_selectedGpu.Name} ({_selectedGpu.KindText})" : L("GPU: không rõ", "GPU: unknown"));
			if (renderEverActive && GpuRender3D.AdapterName.Length > 0)
			{
				stringBuilder.AppendLine(L($"Tải 3D vẽ trên: {GpuRender3D.AdapterName} · {GpuRender3D.WorkloadText} (Direct3D 11 offscreen, không VSync)", $"3D load rendered on: {GpuRender3D.AdapterName} · {GpuRender3D.WorkloadText} (Direct3D 11 offscreen, no VSync)"));
			}
			if (_testRes.Length > 0)
			{
				stringBuilder.AppendLine(L($"Độ phân giải test: {_testRes} (vẽ {GpuRender3D.SizeText}, cùng số điểm ảnh theo tỉ lệ khung hiển thị)", $"Test resolution: {_testRes} (rendering {GpuRender3D.SizeText}, same pixel count at the display aspect ratio)"));
			}
			GpuRender3D.Snapshot snapshot = GpuRender3D.GetSnapshot();
			(double, double, double, int, TimeSpan) tuple = (renderEverActive ? FromRender(snapshot) : (_fps.MinFps, _fps.AvgFps, _fps.MaxFps, _fps.FrameCount, _fps.Elapsed));
			string text4 = GpuBurnInCore.FormatDuration(tuple.Item5);
			stringBuilder.AppendLine(L("Chế độ: " + text + " · chạy " + text4, "Mode: " + text2 + " · ran " + text4));
			if (_mode == Mode.BurnIn || _mode == Mode.Max)
			{
				stringBuilder.AppendLine("ℹ Đây là bài ÉP TẢI (độ ổn định + nhiệt), KHÔNG phải đo FPS. FPS thấp và chạy chậm ở mức này là bình thường, nhất là trên card yếu — không có nghĩa máy kém. Muốn ĐO FPS hãy dùng chế độ “Nhanh · 1 phút”.");
			}
			if (renderEverActive)
			{
				string value = Fmt(tuple.Item1);
				string value2 = Fmt(tuple.Item2);
				string value3 = Fmt(tuple.Item3);
				string value4 = Fmt(snapshot.OnePercentLowFps);
				string value5 = tuple.Item4.ToString("N0", Inv);
				string value6 = 4.0.ToString("0", Inv);
				stringBuilder.AppendLine(L($"FPS: min {value} · TB {value2} · max {value3} · 1 % low {value4} · {value5} khung hình (bỏ {value6} giây khởi động)", $"FPS: min {value} · avg {value2} · max {value3} · 1 % low {value4} · {value5} frames ({value6} s warm-up excluded)"));
			}
			else
			{
				stringBuilder.AppendLine(L("FPS: không đo được — tải 3D Direct3D không chạy", "FPS: not measured — the Direct3D 3D load did not run") + ((GpuRender3D.Error.Length > 0) ? (" · " + LanguageManager.Translate(GpuRender3D.Error)) : ""));
			}
			string text5 = num.ToString("0", Inv);
			stringBuilder.AppendLine(double.IsNaN(num) ? L("Tải GPU trung bình: không đọc được", "Average GPU load: not available") : L("Tải GPU trung bình: " + text5 + " %", "Average GPU load: " + text5 + " %"));
			if (!double.IsNaN(num) && !flag2)
			{
				string text6 = 50.0.ToString("0", Inv);
				stringBuilder.AppendLine(L("⚠ GPU chưa được tải đầy (tải TB < " + text6 + " %): không đánh giá độ ổn định khung hình. Nguyên nhân hay gặp: vẽ trên nhầm GPU (laptop Optimus: iGPU), khóa VSync, chế độ tiết kiệm pin / Battery Saver, hoặc driver hạ xung. Cắm sạc, chọn chế độ hiệu năng cao (Windows: Cài đặt › Hệ thống › Màn hình › Đồ họa) rồi chạy lại.", "⚠ GPU was not fully loaded (avg load < " + text6 + " %): frame stability is not evaluated. Common causes: rendering on the wrong GPU (Optimus laptop: iGPU), VSync lock, power saving / Battery Saver, or driver throttling. Plug in the charger, choose high performance (Windows: Settings › System › Display › Graphics) and run again."));
			}
			string value7 = (double.IsNaN(_maxTemp) ? L("không đọc được", "not available") : (_maxTemp.ToString("0.0", Inv) + " °C"));
			string value8 = _tempThreshold.ToString("0", Inv);
			stringBuilder.AppendLine(L($"Nhiệt GPU cao nhất: {value7} (ngưỡng {value8} °C)" + ((_tempSource.Length > 0) ? (" · nguồn: " + _tempSource) : ""), $"Peak GPU temperature: {value7} (limit {value8} °C)" + ((_tempSource.Length > 0) ? (" · source: " + LanguageManager.Translate(_tempSource)) : "")));
			stringBuilder.AppendLine(double.IsNaN(_maxVramUsed) ? L("VRAM tối đa khi test: không đọc được", "Peak VRAM during the test: not available") : L("VRAM tối đa khi test: " + VramText(_maxVramUsed, _vramTotalAtMax), "Peak VRAM during the test: " + VramText(_maxVramUsed, _vramTotalAtMax)));
			GpuBurnInCore.GpuVendor v = ((_selectedGpu != null) ? _selectedGpu.Vendor : GpuBurnInCore.GpuVendor.Unknown);
			stringBuilder.AppendLine(GpuVendorTelemetry.ThrottleResultLine(v, _samples));
			if (!double.IsNaN(_maxPower))
			{
				string text7 = _maxPower.ToString("0.0", Inv);
				stringBuilder.AppendLine(L("Công suất GPU cao nhất: " + text7 + " W", "Peak GPU power: " + text7 + " W"));
			}
			else if (_powerRejected)
			{
				stringBuilder.AppendLine(L("Công suất GPU: — (cảm biến báo số vô lý, đã bỏ)", "GPU power: — (sensor reported an implausible value, discarded)"));
			}
			stringBuilder.AppendLine(L("Mất context render (crash / TDR): " + (_tdr ? "CÓ" : "không"), "Render context lost (crash / TDR): " + (_tdr ? "YES" : "no")));
			stringBuilder.AppendLine(L("Lý do dừng: " + reason, "Stop reason: " + LanguageManager.Translate(reason)));
			GpuBurnInCore.Verdict verdict = GpuBurnInCore.Evaluate(new GpuBurnInCore.VerdictInput
			{
				Samples = _samples.ToArray(),
				Tdr = _tdr,
				LoadError = (!renderEverActive || (GpuRender3D.Error.Length > 0 && !GpuRender3D.Active)),
				TempThresholdC = _tempThreshold,
				RanSeconds = totalSeconds,
				AvgLoadPercent = num,
				NvmlCapable = GpuVendorTelemetry.HasNvml(v)
			});
			stringBuilder.AppendLine();
			string title = verdict.Title;
			stringBuilder.AppendLine((verdict.Reasons.Count == 0) ? L("KẾT LUẬN: " + title, "VERDICT: " + title) : L("KẾT LUẬN: " + title + " — " + string.Join("; ", verdict.Reasons), "VERDICT: " + title + " — " + string.Join("; ", verdict.Reasons)));
			stringBuilder.AppendLine(L("Cách tính:", "How it is decided:"));
			foreach (string item in verdict.Method)
			{
				stringBuilder.AppendLine("• " + item);
			}
			stringBuilder.Append(L("ĐẠT = không TDR, không lỗi tải 3D, nhiệt dưới ngưỡng và ổn định (120 s cuối: độ dốc ≤ 0,5 °C/phút, biên độ ≤ 2 °C), xung 60 s cuối ≥ 85 % 60 s đầu (bỏ qua nếu chỉ do SW power cap). TDR / lỗi tải 3D / chạm ngưỡng nhiệt = KHÔNG ĐẠT; còn lại = CẦN XEM.", "PASS = no TDR, no 3D load error, temperature below the limit and stable (last 120 s: slope ≤ 0.5 °C/min, range ≤ 2 °C), last-60 s clock ≥ 85 % of the first 60 s (ignored if only SW power cap). TDR / 3D load error / temperature limit = FAIL; otherwise = NEEDS REVIEW."));
			TxtResult.Text = stringBuilder.ToString();
			PnlResult.Visibility = Visibility.Visible;
		}
		catch (Exception ex)
		{
			TxtResult.Text = L("Lỗi tổng hợp kết quả: ", "Could not summarize the results: ") + Diag.UserReason(ex);
			PnlResult.Visibility = Visibility.Visible;
		}
	}

	private static string Fmt(double v)
	{
		if (!double.IsNaN(v))
		{
			return v.ToString("0.0", Inv);
		}
		return "—";
	}

	private static string VramText(double usedBytes, double totalBytes)
	{
		string text = (usedBytes / 1073741824.0).ToString("0.0", Inv);
		if (!double.IsNaN(totalBytes) && !(totalBytes <= 0.0))
		{
			return text + " / " + (totalBytes / 1073741824.0).ToString("0.0", Inv) + " GB";
		}
		return text + " GB";
	}

	private static (double, double, double, int, TimeSpan) FromRender(GpuRender3D.Snapshot s)
	{
		return (s.MinFps, (s.FrameCount > 1) ? s.AvgFps : double.NaN, s.MaxFps, s.FrameCount, s.Elapsed);
	}

	private void OnRender(object sender, EventArgs e)
	{
		try
		{
			if (e is RenderingEventArgs e2 && !(e2.RenderingTime == _lastRender))
			{
				double num = ((_lastRender == TimeSpan.Zero) ? 0.0 : (e2.RenderingTime - _lastRender).TotalMilliseconds);
				_lastRender = e2.RenderingTime;
				if (num > 0.0)
				{
					_frameMs = ((_frameMs <= 0.0) ? num : (_frameMs * 0.9 + num * 0.1));
				}
				_lastFrameUtc = DateTime.UtcNow;
				_framesThisSecond++;
				_fps.AddFrame(e2.RenderingTime);
				if (!_cineOn)
				{
					UpdateSolar(e2.RenderingTime.TotalSeconds);
				}
			}
		}
		catch (Exception ex)
		{
			_tdr = true;
			StopInternal(L("Lỗi render (mất context — nghi driver crash/TDR): ", "Render error (context lost — possible driver crash/TDR): ") + Diag.UserReason(ex));
		}
	}

	private void StatTimer_Tick(object sender, EventArgs e)
	{
		try
		{
			if (!_running)
			{
				return;
			}
			if (GpuRender3D.Active && !_renderEverActive)
			{
				_renderEverActive = true;
				UpdateGpuInfoText();
			}
			if (_computePending && (_renderEverActive || GpuRender3D.Error.Length > 0 || (DateTime.UtcNow - _startedUtc).TotalSeconds > 6.0))
			{
				_computePending = false;
				StartCompute();
			}
			GpuRender3D.Snapshot snapshot = GpuRender3D.GetSnapshot();
			double totalSeconds = (DateTime.UtcNow - _secondStart).TotalSeconds;
			if (totalSeconds >= 1.0)
			{
				double num = (double)_framesThisSecond / totalSeconds;
				_previewFps = (_cineOn ? ((double)_shown / totalSeconds) : num);
				_shown = 0;
				_framesThisSecond = 0;
				_secondStart = DateTime.UtcNow;
				if (_renderEverActive)
				{
					num = snapshot.CurrentFps;
					_fpsHist.Add(num);
					if (_fpsHist.Count > 60)
					{
						_fpsHist.RemoveAt(0);
					}
					TxtFps.Text = num.ToString("0", Inv);
				}
				else
				{
					TxtFps.Text = "—";
				}
				DrawSpark();
			}
			if (_renderEverActive)
			{
				string value = ((snapshot.FrameMs > 0.0) ? snapshot.FrameMs.ToString("0.0", Inv) : "—");
				string value2 = _previewFps.ToString("0", Inv);
				TxtFrameMs.Text = L($"{value} ms/khung · {_testRes} · vẽ {GpuRender3D.SizeText} · hiển thị {value2} FPS", $"{value} ms/frame · {_testRes} · rendering {GpuRender3D.SizeText} · displayed {value2} FPS");
				(double, double, double, int, TimeSpan) tuple = FromRender(snapshot);
				string value3 = Fmt(tuple.Item1);
				string value4 = Fmt(tuple.Item2);
				string value5 = Fmt(tuple.Item3);
				string value6 = Fmt(snapshot.OnePercentLowFps);
				TxtFpsMinMax.Text = L($"Min / TB / Max: {value3} / {value4} / {value5} · 1 % low {value6}", $"Min / Avg / Max: {value3} / {value4} / {value5} · 1 % low {value6}");
			}
			else
			{
				TxtFrameMs.Text = ((GpuRender3D.Error.Length > 0) ? L("Tải 3D không chạy — không có số FPS", "3D load not running — no FPS") : L("Đang khởi động tải 3D…", "Starting the 3D load…"));
				TxtFpsMinMax.Text = "Min / TB / Max: — / — / —";
				if (GpuRender3D.Error.Length > 0)
				{
					TxtStatus.Text = "⚠ Tải 3D Direct3D không chạy: " + GpuRender3D.Error;
				}
			}
			TimeSpan timeSpan = DateTime.UtcNow - _startedUtc;
			TxtElapsed.Text = GpuBurnInCore.FormatDuration(timeSpan) + ((_durationSeconds > 0.0) ? (" / " + GpuBurnInCore.FormatDuration(TimeSpan.FromSeconds(_durationSeconds))) : "");
			if (_mode == Mode.Max)
			{
				(double, double, double) fpsStats = GpuStress.FpsStats;
				TextBlock txtCompute = TxtCompute;
				string text;
				if (GpuStress.Active && GpuStress.FramesPerSecond > 0.0)
				{
					text = GpuStress.FramesPerSecond.ToString("N0", Inv) + " lô/s (min " + fpsStats.Item1.ToString("N0", Inv) + ")";
				}
				else
				{
					text = ((GpuStress.Error.Length > 0) ? GpuStress.Error : GpuStress.Status);
				}
				txtCompute.Text = text;
			}
			double? num2 = SampleSensors(running: true, timeSpan);
			if (_renderEverActive && GpuRender3D.DeviceLost)
			{
				_tdr = true;
				StopInternal("Tải 3D Direct3D: " + GpuRender3D.Error);
			}
			else if (_renderEverActive && !GpuRender3D.Active && GpuRender3D.Error.Length > 0)
			{
				StopInternal("Tải 3D Direct3D dừng: " + GpuRender3D.Error);
			}
			else if (WindowState != WindowState.Minimized && _lastFrameUtc != DateTime.MinValue && (DateTime.UtcNow - _lastFrameUtc).TotalSeconds > 5.0)
			{
				_tdr = true;
				StopInternal("Không có khung hình > 5 giây (nghi driver crash / TDR) — GPU/driver không ổn định dưới tải.");
			}
			else if (num2.HasValue && GpuBurnInCore.ShouldAutoStop(num2.Value, _tempThreshold))
			{
				StopInternal("Tự dừng: nhiệt GPU " + num2.Value.ToString("0.0", Inv) + " °C ≥ ngưỡng " + _tempThreshold.ToString("0", Inv) + " °C — kiểm tra tản nhiệt.");
			}
			else if (_durationSeconds > 0.0 && timeSpan.TotalSeconds >= _durationSeconds)
			{
				StopInternal("Hết thời gian (" + GpuBurnInCore.FormatDuration(TimeSpan.FromSeconds(_durationSeconds)) + ").");
			}
		}
		catch (Exception ex)
		{
			TxtStatus.Text = L("Lỗi cập nhật số đo: ", "Could not update the readings: ") + Diag.UserReason(ex);
		}
	}

	private void DrawSpark()
	{
		double num = Math.Max(10.0, FpsSparkHost.ActualWidth);
		double num2 = Math.Max(10.0, FpsSparkHost.ActualHeight);
		double num3 = Math.Max(30.0, _fpsHist.DefaultIfEmpty(0.0).Max() * 1.15);
		PointCollection pointCollection = new PointCollection();
		for (int i = 0; i < _fpsHist.Count; i++)
		{
			pointCollection.Add(new Point(num * (double)i / 59.0, num2 - 3.0 - (num2 - 6.0) * _fpsHist[i] / num3));
		}
		FpsSpark.Points = pointCollection;
	}

	private void SensorLoop()
	{
		while (!_sensorStop)
		{
			long tickCount = Environment.TickCount64;
			try
			{
				_sensor = ReadSensors();
			}
			catch (Exception ex)
			{
				Diag.Silent("GpuBurnIn.SensorLoop", ex);
			}
			long num = Environment.TickCount64 - tickCount;
			if (num > 1500 && Environment.TickCount64 - _slowWarnTick > 30000)
			{
				_slowWarnTick = Environment.TickCount64;
				Diag.Log("GpuBurnIn", "Info", "Vòng đọc cảm biến chậm: " + num + " ms (" + _lastReadBreakdown + ")");
			}
			int num2 = 500 - (int)num;
			if (num2 > 0)
			{
				Thread.Sleep(num2);
			}
		}
		try
		{
			_gpuEng?.Dispose();
			_gpuEng = null;
		}
		catch
		{
		}
		try
		{
			_nvmlOwn?.Dispose();
			_nvmlOwn = null;
		}
		catch
		{
		}
		try
		{
			_vramPdh?.Dispose();
			_vramPdh = null;
		}
		catch
		{
		}
	}

	private static string ReadPnpLocation(string pnp)
	{
		if (string.IsNullOrWhiteSpace(pnp))
		{
			return "";
		}
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Enum\\" + pnp, writable: false);
			return (registryKey?.GetValue("LocationInformation") as string) ?? "";
		}
		catch
		{
			return "";
		}
	}

	private SensorSample ReadSensors()
	{
		GpuBurnInCore.GpuInfo gpu = _selectedGpu;
		long tickCount = Environment.TickCount64;
		NvmlTelemetryData nvmlTelemetryData = null;
		if (gpu != null && gpu.Vendor == GpuBurnInCore.GpuVendor.Nvidia)
		{
			try
			{
				if (_nvmlPci == null)
				{
					_nvmlPci = GpuBurnInCore.NvmlPciBusIdFromLocation(ReadPnpLocation(gpu.PnpDeviceId)) ?? "";
				}
				if (_nvmlPci.Length > 0)
				{
					if (_nvmlOwn == null && GpuVendorTelemetry.NvmlRetryDue(Environment.TickCount64, _nvmlInitFailTick, 30000L))
					{
						NvmlTelemetryService nvmlTelemetryService = new NvmlTelemetryService();
						if (nvmlTelemetryService.Initialize())
						{
							_nvmlOwn = nvmlTelemetryService;
							_nvmlInitFailTick = 0L;
						}
						else
						{
							nvmlTelemetryService.Dispose();
							_nvmlInitFailTick = Environment.TickCount64;
						}
					}
					NvmlTelemetryData nvmlTelemetryData2 = _nvmlOwn?.Read(_nvmlPci);
					if (nvmlTelemetryData2 != null && string.IsNullOrEmpty(nvmlTelemetryData2.Error))
					{
						nvmlTelemetryData = nvmlTelemetryData2;
					}
					else if (Environment.TickCount64 - _nvmlWarnTick > 30000)
					{
						_nvmlWarnTick = Environment.TickCount64;
						Diag.Log("GpuBurnIn", "Info", "NVML đọc lỗi (" + _nvmlPci + "): " + ((nvmlTelemetryData2 == null) ? "chưa khởi tạo" : nvmlTelemetryData2.Error));
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("GpuBurnIn.Nvml", ex);
			}
		}
		long tickCount2 = Environment.TickCount64;
		GpuInfoService.GpuSensorSample gpuSample = GpuInfoService.GetGpuSample((gpu != null) ? gpu.Name : null, (gpu != null) ? gpu.Vendor : GpuBurnInCore.GpuVendor.Unknown);
		long tickCount3 = Environment.TickCount64;
		GpuBurnInCore.GpuVendor gpuVendor = ((gpu != null) ? gpu.Vendor : GpuBurnInCore.GpuVendor.Unknown);
		SensorSample sensorSample = new SensorSample
		{
			Temp = gpuSample.TemperatureC,
			Load = gpuSample.LoadPercent,
			Power = gpuSample.PowerWatts,
			PowerRejected = gpuSample.PowerRejected,
			PowerSrc = GpuVendorTelemetry.PowerSourceFrom(gpuSample.PowerSource),
			Vendor = gpuVendor
		};
		double? nvmlRecent = null;
		if (GpuVendorTelemetry.HasNvml(gpuVendor) && (nvmlTelemetryData == null || !nvmlTelemetryData.TemperatureC.HasValue))
		{
			try
			{
				if (NvmlTelemetryService.TryGetRecent(gpu.Name, out var data) && data != null)
				{
					nvmlRecent = data.TemperatureC;
				}
			}
			catch
			{
			}
		}
		sensorSample.Temp = GpuVendorTelemetry.ResolveTemp(gpuVendor, nvmlTelemetryData?.TemperatureC, nvmlRecent, gpuSample.TemperatureC).Value;
		if (nvmlTelemetryData != null)
		{
			double? currentPowerWatts = nvmlTelemetryData.CurrentPowerWatts;
			if (currentPowerWatts.HasValue)
			{
				double valueOrDefault = currentPowerWatts.GetValueOrDefault();
				if (valueOrDefault >= 0.0 && valueOrDefault < 1000.0)
				{
					sensorSample.Power = valueOrDefault;
					sensorSample.PowerRejected = false;
					sensorSample.PowerSrc = GpuVendorTelemetry.Source.Nvml;
				}
			}
		}
		if (!sensorSample.Power.HasValue)
		{
			sensorSample.PowerSrc = GpuVendorTelemetry.Source.None;
		}
		try
		{
			if (_gpuEng == null)
			{
				_gpuEng = new GpuEngineUtil();
			}
			double num = _gpuEng.Read3D((gpu != null) ? gpu.AdapterLuid : 0);
			if (!double.IsNaN(num))
			{
				sensorSample.WinLoad = num;
			}
		}
		catch
		{
		}
		_lastReadBreakdown = "nvml " + (tickCount2 - tickCount) + " ms, sample " + (tickCount3 - tickCount2) + " ms, engine " + (Environment.TickCount64 - tickCount3) + " ms";
		double? nvmlUtil = null;
		if (GpuVendorTelemetry.HasNvml(gpuVendor))
		{
			try
			{
				NvmlTelemetryData data2;
				if (nvmlTelemetryData != null && nvmlTelemetryData.GpuUtilPercent.HasValue)
				{
					nvmlUtil = nvmlTelemetryData.GpuUtilPercent;
				}
				else if (NvmlTelemetryService.TryGetRecent(gpu.Name, out data2) && data2 != null && data2.GpuUtilPercent.HasValue)
				{
					nvmlUtil = data2.GpuUtilPercent;
				}
			}
			catch
			{
			}
		}
		(double? Value, GpuVendorTelemetry.Source Src) tuple = GpuVendorTelemetry.ResolveLoad(gpuVendor, nvmlUtil, sensorSample.Load, sensorSample.WinLoad);
		double? item = tuple.Value;
		GpuVendorTelemetry.Source item2 = tuple.Src;
		sensorSample.Load = item;
		sensorSample.LoadSrc = item2;
		sensorSample.LoadIsNvml = gpuVendor == GpuBurnInCore.GpuVendor.Nvidia && (item2 == GpuVendorTelemetry.Source.Nvml || item2 == GpuVendorTelemetry.Source.Lhm);
		string source;
		if (!sensorSample.Temp.HasValue || double.IsNaN(sensorSample.Temp.Value))
		{
			sensorSample.Temp = null;
			try
			{
				SensorService sensors = App.Sensors;
				GpuTileResult gpuTileResult = sensors?.GetGpuTileTemperature();
				bool tileAvailable = gpuTileResult != null && gpuTileResult.Available && !gpuTileResult.Asleep && !gpuTileResult.HasLastKnown && gpuTileResult.Celsius > 0.0 && gpuTileResult.Celsius < 150.0;
				switch (GpuVendorTelemetry.ChooseTempFallback(gpu != null && gpu.IsDiscrete, gpu?.Name, tileAvailable, gpuTileResult?.Discrete ?? false, gpuTileResult?.Name))
				{
				case GpuVendorTelemetry.TempFallback.Tile:
				{
					sensorSample.Temp = gpuTileResult.Celsius;
					ref string tempSrc = ref sensorSample.TempSrc;
					string text;
					if ((gpuTileResult.Detail ?? "").StartsWith("≈"))
					{
						text = "≈ CPU Package (iGPU chung chip)";
					}
					else
					{
						text = (string.IsNullOrEmpty(gpuTileResult.Detail) ? "cảm biến GPU" : gpuTileResult.Detail);
					}
					tempSrc = text;
					break;
				}
				case GpuVendorTelemetry.TempFallback.CpuPackage:
				{
					if (gpu != null && sensors != null && sensors.TryGetCpuTemperature(out var celsius, out source) && celsius > 0.0 && celsius < 150.0)
					{
						sensorSample.Temp = celsius;
						sensorSample.TempSrc = "≈ CPU Package (iGPU chung chip)";
					}
					break;
				}
				}
			}
			catch
			{
			}
		}
		try
		{
			SensorReading[] array = App.Sensors?.Latest;
			if (array != null && gpu != null && !string.IsNullOrWhiteSpace(gpu.Name))
			{
				List<SensorReading> source2 = array.Where((SensorReading x) => x != null && x.Kind == SensorKind.Clock && (x.HardwareType ?? "").StartsWith("Gpu", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(x.Hardware) && (x.Hardware.IndexOf(gpu.Name, StringComparison.OrdinalIgnoreCase) >= 0 || gpu.Name.IndexOf(x.Hardware, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
				SensorReading sensorReading = source2.FirstOrDefault((SensorReading x) => string.Equals(x.Name, "GPU Core", StringComparison.OrdinalIgnoreCase));
				SensorReading sensorReading2 = source2.FirstOrDefault((SensorReading x) => string.Equals(x.Name, "GPU Memory", StringComparison.OrdinalIgnoreCase));
				if (sensorReading != null && sensorReading.Value > 0.0 && sensorReading.Value < 10000.0)
				{
					sensorSample.CoreMhz = sensorReading.Value;
				}
				if (sensorReading2 != null && sensorReading2.Value > 0.0 && sensorReading2.Value < 40000.0)
				{
					sensorSample.MemMhz = sensorReading2.Value;
				}
			}
		}
		catch
		{
		}
		try
		{
			if (gpu != null && gpu.Vendor == GpuBurnInCore.GpuVendor.Nvidia && NvmlTelemetryService.TryGetRecent(gpu.Name, out var data3) && data3 != null)
			{
				sensorSample.Throttle = data3.ThrottleReasons;
				if (data3.MemoryUsedBytes.HasValue && data3.MemoryTotalBytes.HasValue)
				{
					sensorSample.VramUsed = data3.MemoryUsedBytes.Value;
					sensorSample.VramTotal = data3.MemoryTotalBytes.Value;
				}
				if (!sensorSample.CoreMhz.HasValue && data3.GraphicsClockMhz.HasValue && data3.GraphicsClockMhz.Value > 0.0 && data3.GraphicsClockMhz.Value < 10000.0)
				{
					sensorSample.CoreMhz = data3.GraphicsClockMhz.Value;
				}
			}
		}
		catch
		{
		}
		try
		{
			if (!sensorSample.VramUsed.HasValue && gpu != null && gpu.AdapterLuid != 0L)
			{
				if (!_vramPdhTried)
				{
					_vramPdhTried = true;
					PdhGpuMemoryCounter pdhGpuMemoryCounter = new PdhGpuMemoryCounter();
					if (pdhGpuMemoryCounter.Initialize())
					{
						_vramPdh = pdhGpuMemoryCounter;
					}
					else
					{
						pdhGpuMemoryCounter.Dispose();
					}
				}
				if (_vramPdh != null && _vramPdh.Sample().TryGetValue(gpu.AdapterLuid, out var value))
				{
					sensorSample.VramUsed = (gpu.IsDiscrete ? ((double)value.DedicatedUsedBytes) : ((double)value.DedicatedUsedBytes + (double)value.SharedUsedBytes));
					if (gpu.IsDiscrete && gpu.VramBytes > 0)
					{
						sensorSample.VramTotal = gpu.VramBytes;
					}
				}
			}
		}
		catch
		{
		}
		try
		{
			SensorService sensors2 = App.Sensors;
			if (sensors2 != null)
			{
				if (sensors2.TryGetCpuTemperature(out var celsius2, out source) && celsius2 > 0.0 && celsius2 < 150.0)
				{
					sensorSample.CpuTemp = celsius2;
				}
				double cpuLoad = sensors2.CpuLoad;
				if (!double.IsNaN(cpuLoad) && cpuLoad >= 0.0)
				{
					sensorSample.CpuLoad = cpuLoad;
				}
			}
		}
		catch
		{
		}
		return sensorSample;
	}

	private double? SampleSensors(bool running, TimeSpan elapsed)
	{
		SensorSample sensor = _sensor;
		if (sensor == null)
		{
			return null;
		}
		double? temp = sensor.Temp;
		double? load = sensor.Load;
		double? power = sensor.Power;
		double? cpuTemp = sensor.CpuTemp;
		double? cpuLoad = sensor.CpuLoad;
		string tempSrc = sensor.TempSrc;
		if (running)
		{
			if (sensor.PowerRejected && !power.HasValue)
			{
				_powerRejected = true;
			}
			if (load.HasValue && !double.IsNaN(load.Value) && (_renderEverActive || elapsed.TotalSeconds >= 5.0))
			{
				_loadSum += Math.Max(0.0, Math.Min(100.0, load.Value));
				_loadN++;
			}
			if (temp.HasValue)
			{
				_tempSource = tempSrc;
			}
			if (temp.HasValue && (double.IsNaN(_maxTemp) || temp.Value > _maxTemp))
			{
				_maxTemp = temp.Value;
			}
			if (power.HasValue && !double.IsNaN(power.Value) && (double.IsNaN(_maxPower) || power.Value > _maxPower))
			{
				_maxPower = power.Value;
			}
			if (sensor.VramUsed.HasValue && (double.IsNaN(_maxVramUsed) || sensor.VramUsed.Value > _maxVramUsed))
			{
				_maxVramUsed = sensor.VramUsed.Value;
				_vramTotalAtMax = sensor.VramTotal ?? double.NaN;
			}
			_samples.Add(new GpuBurnInCore.BurnSample(elapsed.TotalSeconds, temp ?? double.NaN, sensor.CoreMhz ?? double.NaN, sensor.Throttle));
		}
		TxtTemp.Text = ((!temp.HasValue) ? "—" : (temp.Value.ToString("0", Inv) + " °C"));
		TextBlock txtTemp = TxtTemp;
		SolidColorBrush foreground;
		if (temp.HasValue)
		{
			if (temp.Value >= _tempThreshold - 5.0)
			{
				foreground = new SolidColorBrush(Color.FromRgb(248, 113, 113));
			}
			else
			{
				foreground = ((temp.Value >= 75.0) ? new SolidColorBrush(Color.FromRgb(251, 191, 36)) : new SolidColorBrush(Color.FromRgb(74, 222, 128)));
			}
		}
		else
		{
			foreground = Brushes.White;
		}
		txtTemp.Foreground = foreground;
		TxtLoad.Text = ((!load.HasValue) ? "—" : (load.Value.ToString("0", Inv) + " %"));
		TextBlock txtLoad = TxtLoad;
		string toolTip;
		if (sensor.LoadIsNvml)
		{
			toolTip = L("Nguồn: NVML (như nvidia-smi utilization.gpu). Bộ đếm Windows / Task Manager: " + (sensor.WinLoad.HasValue ? (sensor.WinLoad.Value.ToString("0", Inv) + " %") : "—") + " — Windows (HAGS) đếm thiếu khi gói lệnh dài, nên bài ép nặng có thể hiện thấp hơn dù card chạy hết công suất.", "Source: NVML (same as nvidia-smi utilization.gpu). Windows counter / Task Manager: " + (sensor.WinLoad.HasValue ? (sensor.WinLoad.Value.ToString("0", Inv) + " %") : "—") + " — Windows (HAGS) under-counts long command packets, so a heavy stress test can read lower even when the card runs flat out.");
		}
		else
		{
			toolTip = ((sensor.LoadSrc == GpuVendorTelemetry.Source.Lhm) ? L("Nguồn: cảm biến GPU (LHM) — bộ đếm Windows không đọc được.", "Source: GPU sensor (LHM) — the Windows counter is not available.") : L("Nguồn: bộ đếm Windows (như Task Manager).", "Source: Windows counter (same as Task Manager)."));
		}
		txtLoad.ToolTip = toolTip;
		if (sensor.LoadSrc != GpuVendorTelemetry.Source.None && sensor.LoadSrc != _lblLoadSrc)
		{
			SetLoadLabel(sensor.LoadSrc);
		}
		TxtPower.Text = ((!power.HasValue) ? "—" : (power.Value.ToString("0", Inv) + " W"));
		TxtPower.ToolTip = GpuVendorTelemetry.PowerTooltip(sensor.PowerSrc);
		TxtCoreClock.Text = ((!sensor.CoreMhz.HasValue) ? "—" : (sensor.CoreMhz.Value.ToString("0", Inv) + " MHz"));
		TxtMemClock.Text = ((!sensor.MemMhz.HasValue) ? "—" : (sensor.MemMhz.Value.ToString("0", Inv) + " MHz"));
		TxtVram.Text = ((!sensor.VramUsed.HasValue) ? "—" : VramText(sensor.VramUsed.Value, sensor.VramTotal ?? double.NaN));
		string text = GpuVendorTelemetry.DescribeThrottleHud(sensor.Vendor, sensor.Throttle);
		TxtThrottle.Text = L("Giảm xung: " + text, "Clock reduction: " + text);
		AddChartSample(temp, load, tempSrc, cpuTemp, cpuLoad);
		return temp;
	}

	private void IdleSensorTimer_Tick(object sender, EventArgs e)
	{
		if (_running)
		{
			return;
		}
		try
		{
			SampleSensors(running: false, TimeSpan.Zero);
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuBurnIn.IdleSensors", ex);
		}
	}

	private void AddChartSample(double? temp, double? load, string tempSrc, double? cpuTemp, double? cpuLoad)
	{
		try
		{
			if (temp.HasValue)
			{
				TempChart.Add("Nhiệt GPU (°C)", temp.Value, out var created);
				if (created)
				{
					ChartSeries chartSeries = TempChart.Series.First((ChartSeries x) => x.Name == "Nhiệt GPU (°C)");
					chartSeries.Color = (ThemeManager.IsDark ? Color.FromRgb(248, 113, 113) : Color.FromRgb(220, 38, 38));
					chartSeries.Fill = true;
				}
			}
			if (cpuTemp.HasValue && !double.IsNaN(cpuTemp.Value))
			{
				TempChart.Add("Nhiệt CPU (°C)", cpuTemp.Value, out var created2);
				if (created2)
				{
					TempChart.Series.First((ChartSeries x) => x.Name == "Nhiệt CPU (°C)").Color = (ThemeManager.IsDark ? Color.FromRgb(251, 191, 36) : Color.FromRgb(217, 119, 6));
				}
			}
			if (load.HasValue && !double.IsNaN(load.Value))
			{
				LoadChart.Add("Tải GPU (%)", Math.Max(0.0, Math.Min(100.0, load.Value)), out var created3);
				if (created3)
				{
					ChartSeries chartSeries2 = LoadChart.Series.First((ChartSeries x) => x.Name == "Tải GPU (%)");
					chartSeries2.Color = (ThemeManager.IsDark ? Color.FromRgb(96, 165, 250) : Color.FromRgb(37, 99, 235));
					chartSeries2.Fill = true;
				}
			}
			if (cpuLoad.HasValue && !double.IsNaN(cpuLoad.Value))
			{
				LoadChart.Add("Tải CPU (%)", Math.Max(0.0, Math.Min(100.0, cpuLoad.Value)), out var created4);
				if (created4)
				{
					LoadChart.Series.First((ChartSeries x) => x.Name == "Tải CPU (%)").Color = (ThemeManager.IsDark ? Color.FromRgb(52, 211, 153) : Color.FromRgb(5, 150, 105));
				}
			}
			TempChart.InvalidateVisual();
			LoadChart.InvalidateVisual();
			string value = (temp.HasValue ? temp.Value.ToString("0.0", Inv) : "");
			string value2 = Fmt(_maxTemp);
			string value3 = _tempThreshold.ToString("0", Inv);
			Run runTempVal = RunTempVal;
			string text;
			if (temp.HasValue)
			{
				text = (_running ? L($"— {value} °C (cao nhất {value2}) · ngưỡng tự dừng {value3} °C", $"— {value} °C (max {value2}) · auto-stop at {value3} °C") : L($"— {value} °C · ngưỡng tự dừng {value3} °C", $"— {value} °C · auto-stop at {value3} °C"));
			}
			else
			{
				text = L("— không đọc được nhiệt GPU", "— GPU temperature unavailable");
			}
			runTempVal.Text = text;
			RunCpuTempVal.Text = ((cpuTemp.HasValue && !double.IsNaN(cpuTemp.Value)) ? ("— " + cpuTemp.Value.ToString("0.0", Inv) + " °C") : "— n/a");
			RunLoadVal.Text = ((load.HasValue && !double.IsNaN(load.Value)) ? ("— " + Math.Max(0.0, Math.Min(100.0, load.Value)).ToString("0", Inv) + " %") : L("— không đọc được tải GPU", "— GPU load unavailable"));
			RunCpuLoadVal.Text = ((cpuLoad.HasValue && !double.IsNaN(cpuLoad.Value)) ? ("— " + Math.Max(0.0, Math.Min(100.0, cpuLoad.Value)).ToString("0", Inv) + " %") : "— n/a");
		}
		catch
		{
		}
	}

	private double ReadDurationSeconds()
	{
		if (CmbDuration.SelectedItem is ComboBoxItem { Tag: string tag } && double.TryParse(tag, NumberStyles.Float, Inv, out var result))
		{
			return result;
		}
		return 600.0;
	}

	private double ReadTempThreshold()
	{
		if (CmbTempThreshold.SelectedItem is ComboBoxItem { Tag: string tag } && double.TryParse(tag, NumberStyles.Float, Inv, out var result))
		{
			return result;
		}
		return 90.0;
	}

	private void UpdateOptionSummary()
	{
		try
		{
			double num = ReadDurationSeconds();
			string text = (num / 60.0).ToString("0", Inv);
			string text2 = ((num <= 0.0) ? L("đến khi Dừng", "until Stop") : L(text + " phút", text + " min"));
			(int, int) tuple = ReadTestRes();
			int item = tuple.Item1;
			int item2 = tuple.Item2;
			string value = ((_selectedGpu != null) ? _selectedGpu.Name : L("GPU tự chọn", "Auto GPU"));
			string value2 = ReadTempThreshold().ToString("0", Inv);
			RunOptSummary.Text = L($"  ·  {item}×{item2} · {value} · ngưỡng {value2} °C · {text2}", $"  ·  {item}×{item2} · {value} · limit {value2} °C · {text2}");
			TxtBurnSub.Text = ((num <= 0.0) ? L("Chạy đến khi bấm Dừng — kiểm tra nhiệt, hạ xung, treo", "Runs until you press Stop — checks heat, throttling, hangs") : L("Chạy " + text2 + " — kiểm tra nhiệt, hạ xung, treo", "Runs " + text2 + " — checks heat, throttling, hangs"));
		}
		catch
		{
		}
	}

	private void Options_Changed(object sender, SelectionChangedEventArgs e)
	{
		if (!IsLoaded)
		{
			return;
		}
		UpdateOptionSummary();
		if (sender == CmbTestRes)
		{
			UpdateGpuInfoText();
			if (CmbTestRes.SelectedItem is ComboBoxItem { Tag: string tag })
			{
				AppSettings.GpuTestRes = tag;
			}
		}
	}

	private void CmbGpu_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		_nvmlPci = null;
		if (!_running)
		{
			_selectedGpu = SelectedGpu();
			_scale = GpuBurnInCore.LoadScaleForTier((_selectedGpu != null) ? _selectedGpu.Tier : GpuBurnInCore.GpuTier.Unknown);
			UpdateGpuInfoText();
			if (_wpfScene)
			{
				RebuildScene();
			}
			if (IsLoaded)
			{
				UpdateOptionSummary();
			}
		}
	}

	private void CmbResolution_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		try
		{
			if (IsLoaded && ChkFullscreen.IsChecked != true && CmbResolution.SelectedItem is ComboBoxItem { Tag: string tag } && tag.Contains("x"))
			{
				string[] array = tag.Split('x');
				if (double.TryParse(array[0], NumberStyles.Float, Inv, out var result) && double.TryParse(array[1], NumberStyles.Float, Inv, out var result2))
				{
					WindowState = WindowState.Normal;
					Width = result;
					Height = result2;
				}
			}
		}
		catch
		{
		}
	}

	private void ChkFullscreen_Changed(object sender, RoutedEventArgs e)
	{
		try
		{
			if (ChkFullscreen.IsChecked == true)
			{
				WindowStyle = WindowStyle.None;
				WindowState = WindowState.Maximized;
			}
			else
			{
				WindowStyle = WindowStyle.SingleBorderWindow;
				WindowState = WindowState.Normal;
			}
		}
		catch
		{
		}
	}

	private void ChkHeavyEffect_Changed(object sender, RoutedEventArgs e)
	{
		ApplyHeavyEffect();
	}

	private void Window_KeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Escape)
		{
			if (_running)
			{
				StopInternal("Người dùng bấm Esc");
			}
			else if (ChkFullscreen.IsChecked == true)
			{
				ChkFullscreen.IsChecked = false;
			}
			else
			{
				Close();
			}
			e.Handled = true;
		}
		else if (e.Key == Key.F11)
		{
			ChkFullscreen.IsChecked = ChkFullscreen.IsChecked != true;
			e.Handled = true;
		}
		else if (!_running && (e.Key == Key.D1 || e.Key == Key.NumPad1))
		{
			StartMode(Mode.Quick);
			e.Handled = true;
		}
		else if (!_running && (e.Key == Key.D2 || e.Key == Key.NumPad2))
		{
			StartMode(Mode.BurnIn);
			e.Handled = true;
		}
		else if (!_running && (e.Key == Key.D3 || e.Key == Key.NumPad3))
		{
			StartMode(Mode.Max);
			e.Handled = true;
		}
	}

}
