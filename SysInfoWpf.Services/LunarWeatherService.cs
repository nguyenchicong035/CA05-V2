using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Geolocation;

namespace SysInfoWpf.Services;

public static class LunarWeatherService
{
	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = false
	};

	private static readonly HttpClient Http = MakeHttp();

	private static readonly object _gate = new object();

	private static LunarWeatherFile _file;

	private static int _busy;

	private static LunarWeatherLogic.Province _gps;

	private static DateTime _gpsTried = DateTime.MinValue;

	private static double _gpsLat = double.NaN;

	private static double _gpsLon = double.NaN;

	private static string FilePath => Path.Combine(AppPaths.Local, "lunar_weather.json");

	public static bool Busy => Volatile.Read(in _busy) == 1;

	public static bool LastFailed { get; private set; }

	public static bool LocationDenied { get; private set; }

	public static bool UsingGps => string.IsNullOrEmpty(State.Province);

	public static LunarWeatherFile State
	{
		get
		{
			lock (_gate)
			{
				if (_file != null)
				{
					return _file;
				}
				try
				{
					if (File.Exists(FilePath))
					{
						_file = JsonSerializer.Deserialize<LunarWeatherFile>(File.ReadAllText(FilePath));
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("LunarWeather.Load", ex);
				}
				return _file ?? (_file = new LunarWeatherFile());
			}
		}
	}

	public static LunarWeatherLogic.Province Current
	{
		get
		{
			if (!string.IsNullOrEmpty(State.Province))
			{
				return LunarWeatherLogic.Find(State.Province);
			}
			return _gps;
		}
	}

	public static event Action Updated;

	private static HttpClient MakeHttp()
	{
		HttpClient httpClient = new HttpClient(new SocketsHttpHandler
		{
			AllowAutoRedirect = false,
			ConnectTimeout = TimeSpan.FromSeconds(5L)
		});
		httpClient.Timeout = TimeSpan.FromSeconds(5L);
		httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("CA05-LunarCalendar");
		return httpClient;
	}

	private static void Save()
	{
		try
		{
			Directory.CreateDirectory(AppPaths.Local);
			string text = FilePath + ".tmp";
			lock (_gate)
			{
				File.WriteAllText(text, JsonSerializer.Serialize(_file ?? new LunarWeatherFile(), Json));
				File.Move(text, FilePath, overwrite: true);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarWeather.Save", ex);
		}
	}

	public static void SetProvince(string id)
	{
		State.Province = id ?? "";
		State.Enabled = true;
		Save();
		RefreshAsync(force: true);
	}

	public static void SetEnabled(bool on)
	{
		State.Enabled = on;
		Save();
		if (on)
		{
			RefreshAsync(force: true);
		}
		else
		{
			Updated?.Invoke();
		}
	}

	public static void RefreshAsync(bool force = false)
	{
		LunarWeatherFile st = State;
		if (!st.Enabled || Interlocked.Exchange(ref _busy, 1) != 0)
		{
			return;
		}
		if (force)
		{
			Updated?.Invoke();
		}
		Task.Run(async () =>
		{
			_ = 3;
			try
			{
				if (string.IsNullOrEmpty(st.Province) && (force || DateTime.Now - _gpsTried > TimeSpan.FromMinutes(10L)))
				{
					_gpsTried = DateTime.Now;
					bool denied = LocationDenied;
					LunarWeatherLogic.Province province = await TryGps(force);
					bool num = denied != LocationDenied || (province != null && (province.Id != _gps?.Id || province.Vi != _gps?.Vi));
					if (province != null)
					{
						_gps = province;
					}
					if (num)
					{
						Updated?.Invoke();
					}
				}
				LunarWeatherLogic.Province p = Current;
				if (!(p == null) && (force || !LunarWeatherLogic.IsFresh(st.Cache, p.Id, DateTime.Now)))
				{
					bool flag = p.Id.StartsWith("gps:", StringComparison.Ordinal) && !double.IsNaN(_gpsLat);
					double qLat = (flag ? _gpsLat : p.Lat);
					double qLon = (flag ? _gpsLon : p.Lon);
					LunarWeatherData w = LunarWeatherLogic.ParseForecast(await Http.GetStringAsync(LunarWeatherLogic.ForecastUrl(p)));
					if (w != null)
					{
						try
						{
							LunarWeatherLogic.ParseAir(await Http.GetStringAsync(LunarWeatherLogic.AirUrl(p)), w);
						}
						catch (Exception ex) when ((ex is HttpRequestException || ex is TaskCanceledException) ? true : false)
						{
						}
						try
						{
							if (!string.IsNullOrEmpty(LunarWeatherLogic.IqAirUrl))
							{
								LunarWeatherLogic.IqAirPick iqAirPick = LunarWeatherLogic.PickIqAir(await Http.GetStringAsync(LunarWeatherLogic.IqAirUrl), p.Id, qLat, qLon, DateTime.UtcNow);
								if (iqAirPick != null)
								{
									w.Aqi = iqAirPick.Aqi;
									w.AqiSource = "IQAir";
									w.AqiStation = iqAirPick.Name ?? "";
									w.AqiCity = iqAirPick.City;
									w.AqiNear = iqAirPick.Near;
									w.AqiMain = iqAirPick.Main;
									w.AqiLocal = iqAirPick.Local;
									LunarWeatherLogic.ApplyIqWeather(w, iqAirPick.Wx);
								}
							}
						}
						catch (Exception ex2) when ((ex2 is HttpRequestException || ex2 is TaskCanceledException) ? true : false)
						{
						}
						w.Place = p.Id;
						w.FetchedAt = DateTime.Now;
						lock (_gate)
						{
							st.Cache = w;
						}
						LastFailed = false;
						Save();
						Updated?.Invoke();
					}
				}
			}
			catch (Exception ex3) when ((ex3 is HttpRequestException || ex3 is TaskCanceledException) ? true : false)
			{
				LastFailed = true;
				Diag.Log("LunarWeather", "Info", "Chưa tải được thời tiết: " + Diag.Reason(ex3));
			}
			catch (Exception ex4)
			{
				Diag.Silent("LunarWeather.Refresh", ex4);
			}
			finally
			{
				Interlocked.Exchange(ref _busy, 0);
				if (force)
				{
					Updated?.Invoke();
				}
			}
		});
	}

	private static async Task<LunarWeatherLogic.Province> TryGps(bool fresh)
	{
		_ = 2;
		try
		{
			LocationDenied = await Geolocator.RequestAccessAsync() != GeolocationAccessStatus.Allowed;
			if (LocationDenied)
			{
				return null;
			}
			BasicGeoposition? basicGeoposition = (await new Geolocator
			{
				DesiredAccuracy = PositionAccuracy.High
			}.GetGeopositionAsync(fresh ? TimeSpan.Zero : TimeSpan.FromMinutes(10L), TimeSpan.FromSeconds(15L)))?.Coordinate?.Point?.Position;
			if (!basicGeoposition.HasValue)
			{
				return null;
			}
			double latitude = basicGeoposition.Value.Latitude;
			double longitude = basicGeoposition.Value.Longitude;
			_gpsLat = latitude;
			_gpsLon = longitude;
			LunarWeatherLogic.Province prov = LunarWeatherLogic.FromGps(latitude, longitude);
			string text = await PlaceName(latitude, longitude);
			return (text.Length == 0) ? prov : prov with
			{
				Vi = text,
				En = text
			};
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarWeather.Location", ex);
			return null;
		}
	}

	private static async Task<string> PlaceName(double lat, double lon)
	{
		LunarWeatherFile st = State;
		bool isEnglish = LanguageManager.IsEnglish;
		string key = LunarWeatherLogic.PlaceKey(lat, lon, isEnglish);
		if (st.GpsPlaceKey == key && !string.IsNullOrEmpty(st.GpsPlace))
		{
			return st.GpsPlace;
		}
		try
		{
			string text = LunarWeatherLogic.ParsePlace(await Http.GetStringAsync(LunarWeatherLogic.ReverseUrl(lat, lon, isEnglish)));
			if (text.Length == 0)
			{
				return "";
			}
			st.GpsPlace = text;
			st.GpsPlaceKey = key;
			Save();
			return text;
		}
		catch (Exception ex) when ((ex is HttpRequestException || ex is TaskCanceledException) ? true : false)
		{
			return "";
		}
	}
}
