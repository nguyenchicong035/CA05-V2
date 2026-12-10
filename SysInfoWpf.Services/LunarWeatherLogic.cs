using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace SysInfoWpf.Services;

public static class LunarWeatherLogic
{
	public sealed record Province(string Id, string Vi, string En, double Lat, double Lon);

	public sealed record IqAirPick(int Aqi, string Name, bool City, List<LunarAirStation> Near)
	{
		public string Main { get; set; } = "";

		public IqAirWeather Wx { get; set; }

		public int Local { get; set; }
	}

	public sealed record IqAirWeather(double Temp, int Humidity, double WindKmh, double Pressure, int Code, DateTime Ts);

	public enum WxKind
	{
		Sun,
		SunCloud,
		Cloud,
		Fog,
		Drizzle,
		Rain,
		Snow,
		Thunder,
		Unknown
	}

	public static readonly Province[] Provinces = new Province[34]
	{
		new Province("hn", "Hà Nội", "Ha Noi", 21.03, 105.85),
		new Province("hcm", "TP. Hồ Chí Minh", "Ho Chi Minh City", 10.78, 106.7),
		new Province("hp", "Hải Phòng", "Hai Phong", 20.86, 106.68),
		new Province("dn", "Đà Nẵng", "Da Nang", 16.05, 108.2),
		new Province("hue", "Huế", "Hue", 16.46, 107.59),
		new Province("ct", "Cần Thơ", "Can Tho", 10.03, 105.78),
		new Province("ag", "An Giang", "An Giang", 10.01, 105.08),
		new Province("bn", "Bắc Ninh", "Bac Ninh", 21.27, 106.19),
		new Province("cm", "Cà Mau", "Ca Mau", 9.18, 105.15),
		new Province("cb", "Cao Bằng", "Cao Bang", 22.67, 106.26),
		new Province("dl", "Đắk Lắk", "Dak Lak", 12.67, 108.04),
		new Province("db", "Điện Biên", "Dien Bien", 21.39, 103.02),
		new Province("dna", "Đồng Nai", "Dong Nai", 10.95, 106.82),
		new Province("dt", "Đồng Tháp", "Dong Thap", 10.36, 106.36),
		new Province("gl", "Gia Lai", "Gia Lai", 13.78, 109.22),
		new Province("ht", "Hà Tĩnh", "Ha Tinh", 18.34, 105.91),
		new Province("hy", "Hưng Yên", "Hung Yen", 20.65, 106.05),
		new Province("kh", "Khánh Hòa", "Khanh Hoa", 12.24, 109.19),
		new Province("lc", "Lai Châu", "Lai Chau", 22.4, 103.46),
		new Province("ld", "Lâm Đồng", "Lam Dong", 11.94, 108.44),
		new Province("ls", "Lạng Sơn", "Lang Son", 21.85, 106.76),
		new Province("lca", "Lào Cai", "Lao Cai", 21.72, 104.91),
		new Province("na", "Nghệ An", "Nghe An", 18.68, 105.68),
		new Province("nb", "Ninh Bình", "Ninh Binh", 20.25, 105.97),
		new Province("pt", "Phú Thọ", "Phu Tho", 21.32, 105.4),
		new Province("qng", "Quảng Ngãi", "Quang Ngai", 15.12, 108.8),
		new Province("qn", "Quảng Ninh", "Quang Ninh", 20.95, 107.08),
		new Province("qt", "Quảng Trị", "Quang Tri", 17.47, 106.62),
		new Province("sl", "Sơn La", "Son La", 21.33, 103.91),
		new Province("tn", "Tây Ninh", "Tay Ninh", 10.54, 106.41),
		new Province("tng", "Thái Nguyên", "Thai Nguyen", 21.59, 105.85),
		new Province("th", "Thanh Hóa", "Thanh Hoa", 19.81, 105.78),
		new Province("tq", "Tuyên Quang", "Tuyen Quang", 21.82, 105.21),
		new Province("vl", "Vĩnh Long", "Vinh Long", 10.25, 105.97)
	};

	private static readonly double[] VnOutline = new double[100]
	{
		104.45, 10.4, 105.05, 10.92, 105.85, 10.95, 106.1, 11.0, 105.9, 11.3,
		106.15, 11.85, 106.45, 11.98, 107.4, 12.3, 107.6, 12.7, 107.5, 13.6,
		107.3, 14.2, 107.45, 14.75, 107.3, 15.4, 107.05, 16.2, 106.55, 16.55,
		106.05, 17.2, 105.55, 17.8, 104.95, 18.35, 103.8, 19.2, 103.3, 20.6,
		102.8, 21.2, 101.95, 22.35, 102.4, 22.85, 103.0, 22.55, 103.5, 22.75,
		103.95, 22.6, 104.35, 22.8, 104.8, 22.92, 105.35, 23.45, 105.95, 23.05,
		106.75, 22.95, 106.8, 22.05, 107.4, 21.7, 108.1, 21.55, 108.4, 21.3,
		108.2, 20.0, 106.9, 18.2, 107.4, 17.2, 108.4, 16.2, 109.1, 15.2,
		109.6, 13.6, 109.7, 12.1, 109.4, 11.1, 109.2, 10.2, 107.4, 9.8,
		107.0, 8.4, 104.8, 8.2, 103.3, 9.1, 103.7, 10.35, 104.05, 10.5
	};

	public const string IqAirUrl = "https://air.hoangngocquanganh.com/air.json";

	public const double LocalKm = 15.0;

	public static Province Find(string id)
	{
		return Provinces.FirstOrDefault((Province p) => p.Id == id);
	}

	public static bool InVietnam(double lat, double lon)
	{
		bool flag = false;
		int num = VnOutline.Length / 2;
		int num2 = 0;
		int num3 = num - 1;
		while (num2 < num)
		{
			double num4 = VnOutline[2 * num2];
			double num5 = VnOutline[2 * num2 + 1];
			double num6 = VnOutline[2 * num3];
			double num7 = VnOutline[2 * num3 + 1];
			if (num5 > lat != num7 > lat && lon < (num6 - num4) * (lat - num5) / (num7 - num5) + num4)
			{
				flag = !flag;
			}
			num3 = num2++;
		}
		return flag;
	}

	public static Province Nearest(double lat, double lon)
	{
		if (!InVietnam(lat, lon))
		{
			return null;
		}
		Province result = null;
		double num = double.MaxValue;
		Province[] provinces = Provinces;
		foreach (Province province in provinces)
		{
			double num2 = province.Lat - lat;
			double num3 = (province.Lon - lon) * Math.Cos(lat * Math.PI / 180.0);
			double num4 = num3 * num3 + num2 * num2;
			if (num4 < num)
			{
				num = num4;
				result = province;
			}
		}
		return result;
	}

	public static Province FromGps(double lat, double lon)
	{
		double num = Math.Round(lat, 2);
		double num2 = Math.Round(lon, 2);
		Province province = Nearest(num, num2);
		string id = "gps:" + N(num) + "," + N(num2);
		if (!(province == null))
		{
			return new Province(id, province.Vi + " (vị trí của bạn)", province.En + " (your location)", num, num2);
		}
		return new Province(id, "Vị trí của bạn", "Your location", num, num2);
	}

	private static string N(double v)
	{
		return v.ToString("0.00", CultureInfo.InvariantCulture);
	}

	public static string ForecastUrl(Province p)
	{
		return "https://api.open-meteo.com/v1/forecast?latitude=" + N(p.Lat) + "&longitude=" + N(p.Lon) + "&current=temperature_2m,relative_humidity_2m,apparent_temperature,weather_code,wind_speed_10m,uv_index&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max,precipitation_sum,wind_speed_10m_max,uv_index_max,apparent_temperature_max,apparent_temperature_min,sunrise,sunset&hourly=temperature_2m,weather_code,precipitation_probability&timezone=auto&forecast_days=7";
	}

	public static string AirUrl(Province p)
	{
		return "https://air-quality-api.open-meteo.com/v1/air-quality?latitude=" + N(p.Lat) + "&longitude=" + N(p.Lon) + "&current=us_aqi,pm2_5,pm10&timezone=auto";
	}

	public static LunarWeatherData ParseForecast(string json)
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			JsonElement rootElement = jsonDocument.RootElement;
			LunarWeatherData lunarWeatherData = new LunarWeatherData();
			if (rootElement.TryGetProperty("current", out var value))
			{
				lunarWeatherData.Temp = Num(value, "temperature_2m");
				lunarWeatherData.Feels = Num(value, "apparent_temperature");
				lunarWeatherData.Wind = Num(value, "wind_speed_10m");
				lunarWeatherData.Uv = Num(value, "uv_index");
				double num = Num(value, "relative_humidity_2m");
				lunarWeatherData.Humidity = (double.IsNaN(num) ? (-1) : ((int)Math.Round(num)));
				double num2 = Num(value, "weather_code");
				lunarWeatherData.Code = (double.IsNaN(num2) ? (-1) : ((int)num2));
			}
			if (rootElement.TryGetProperty("daily", out var value2) && value2.TryGetProperty("time", out var value3) && value3.ValueKind == JsonValueKind.Array)
			{
				for (int i = 0; i < value3.GetArrayLength(); i++)
				{
					if (DateTime.TryParseExact(value3[i].GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var result))
					{
						double num3 = At(value2, "weather_code", i);
						double num4 = At(value2, "precipitation_probability_max", i);
						lunarWeatherData.Days.Add(new LunarWeatherDay
						{
							Date = result,
							Code = (double.IsNaN(num3) ? (-1) : ((int)num3)),
							Max = At(value2, "temperature_2m_max", i),
							Min = At(value2, "temperature_2m_min", i),
							Rain = (double.IsNaN(num4) ? (-1) : ((int)Math.Round(num4))),
							RainMm = At(value2, "precipitation_sum", i),
							WindMax = At(value2, "wind_speed_10m_max", i),
							UvMax = At(value2, "uv_index_max", i),
							FeelsMax = At(value2, "apparent_temperature_max", i),
							FeelsMin = At(value2, "apparent_temperature_min", i),
							Sunrise = Clock(value2, "sunrise", i),
							Sunset = Clock(value2, "sunset", i)
						});
					}
				}
			}
			if (rootElement.TryGetProperty("hourly", out var value4) && value4.TryGetProperty("time", out var value5) && value5.ValueKind == JsonValueKind.Array)
			{
				for (int j = 0; j < value5.GetArrayLength(); j++)
				{
					if (DateTime.TryParseExact(value5[j].GetString(), "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) && t.Hour % 3 == 0)
					{
						LunarWeatherDay lunarWeatherDay = lunarWeatherData.Days.Find((LunarWeatherDay x) => x.Date == t.Date);
						if (lunarWeatherDay != null)
						{
							double num5 = At(value4, "weather_code", j);
							double num6 = At(value4, "precipitation_probability", j);
							lunarWeatherDay.Hours.Add(new LunarWeatherHour
							{
								Hour = t.Hour,
								Temp = At(value4, "temperature_2m", j),
								Code = (double.IsNaN(num5) ? (-1) : ((int)num5)),
								Rain = (double.IsNaN(num6) ? (-1) : ((int)Math.Round(num6)))
							});
						}
					}
				}
			}
			return (double.IsNaN(lunarWeatherData.Temp) && lunarWeatherData.Days.Count == 0) ? null : lunarWeatherData;
		}
		catch (JsonException)
		{
			return null;
		}
		catch (InvalidOperationException)
		{
			return null;
		}
	}

	public static void ParseAir(string json, LunarWeatherData w)
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			if (jsonDocument.RootElement.TryGetProperty("current", out var value))
			{
				double num = Num(value, "us_aqi");
				w.Aqi = (double.IsNaN(num) ? (-1) : ((int)Math.Round(num)));
				w.Pm25 = Num(value, "pm2_5");
				w.Pm10 = Num(value, "pm10");
			}
		}
		catch (JsonException)
		{
		}
	}

	public static IqAirPick PickIqAir(string json, string provinceId, double lat, double lon, DateTime nowUtc)
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.ValueKind != JsonValueKind.Object)
			{
				return null;
			}
			bool flag = provinceId?.StartsWith("gps:", StringComparison.Ordinal) ?? false;
			if (flag)
			{
				provinceId = Nearest(lat, lon)?.Id;
			}
			List<(LunarAirStation, double)> list = new List<(LunarAirStation, double)>();
			if (rootElement.TryGetProperty("stations", out var value) && value.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item4 in value.EnumerateArray())
				{
					LunarAirStation lunarAirStation = ReadAirPoint(item4, nowUtc, TimeSpan.FromHours(24));
					if (lunarAirStation != null && !double.IsNaN(lunarAirStation.Lat) && !double.IsNaN(lunarAirStation.Lon))
					{
						list.Add((lunarAirStation, Km(lat, lon, lunarAirStation.Lat, lunarAirStation.Lon)));
					}
				}
			}
			list.Sort(((LunarAirStation S, double Km) a, (LunarAirStation S, double Km) b) => a.Km.CompareTo(b.Km));
			LunarAirStation main = null;
			bool city = false;
			if (provinceId != null && rootElement.TryGetProperty("provinces", out var value2) && value2.ValueKind == JsonValueKind.Object && value2.TryGetProperty(provinceId, out var value3))
			{
				LunarAirStation lunarAirStation2 = ReadAirPoint(value3, nowUtc, TimeSpan.FromHours(6));
				if (lunarAirStation2 != null)
				{
					main = lunarAirStation2;
					city = value3.TryGetProperty("city", out var value4) && value4.ValueKind == JsonValueKind.True;
				}
			}
			if (flag)
			{
				string cityName = main?.Name;
				List<(LunarAirStation, double)> list2 = list.Where(((LunarAirStation S, double Km) x) => x.Km <= 15.0 && nowUtc - x.S.Ts <= TimeSpan.FromHours(3) && x.S.Name != cityName).Take(4).ToList();
				if (list2.Count > 0)
				{
					double num = 0.0;
					double num2 = 0.0;
					foreach (var item5 in list2)
					{
						LunarAirStation item = item5.Item1;
						double item2 = item5.Item2;
						double num3 = 1.0 / Math.Pow(Math.Max(item2, 0.5), 2.0);
						num += num3;
						num2 += num3 * (double)item.Aqi;
					}
					LunarAirStation item3 = list2[0].Item1;
					List<LunarAirStation> near = list.Where(((LunarAirStation S, double Km) x) => x.Km <= 50.0 && x.S.Name != cityName).Take(6).Select(((LunarAirStation S, double Km) x) =>
					{
						x.S.Km = Math.Round(x.Km, 1);
						return x.S;
					})
						.ToList();
					IqAirWeather wx;
					if (item3.Wx != null && nowUtc - item3.Wx.Ts <= TimeSpan.FromHours(3))
					{
						wx = item3.Wx;
					}
					else
					{
						wx = ((main?.Wx != null && nowUtc - main.Wx.Ts <= TimeSpan.FromHours(3)) ? main.Wx : null);
					}
					IqAirPick iqAirPick = new IqAirPick((int)Math.Round(num2 / num), item3.Name, City: false, near);
					string main2 = item3.Main;
					iqAirPick.Main = ((main2 != null && main2.Length > 0) ? item3.Main : (main?.Main ?? ""));
					iqAirPick.Wx = wx;
					iqAirPick.Local = list2.Count;
					return iqAirPick;
				}
			}
			if (main == null)
			{
				foreach (var item6 in list)
				{
					var (lunarAirStation3, _) = item6;
					if (item6.Item2 <= 60.0 && nowUtc - lunarAirStation3.Ts <= TimeSpan.FromHours(6))
					{
						main = lunarAirStation3;
						break;
					}
				}
			}
			List<LunarAirStation> near2 = list.Where(((LunarAirStation S, double Km) x) => x.Km <= 50.0 && (main == null || x.S.Name != main.Name)).Take(6).Select(((LunarAirStation S, double Km) x) =>
			{
				x.S.Km = Math.Round(x.Km, 1);
				return x.S;
			})
				.ToList();
			if (main == null)
			{
				return null;
			}
			IqAirWeather wx2 = ((main.Wx != null && nowUtc - main.Wx.Ts <= TimeSpan.FromHours(3)) ? main.Wx : null);
			return new IqAirPick(main.Aqi, main.Name, city, near2)
			{
				Main = (main.Main ?? ""),
				Wx = wx2
			};
		}
		catch (JsonException)
		{
			return null;
		}
		catch (InvalidOperationException)
		{
			return null;
		}
	}

	private static LunarAirStation ReadAirPoint(JsonElement v, DateTime nowUtc, TimeSpan maxAge)
	{
		if (v.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		double num = Num(v, "aqi");
		if (double.IsNaN(num) || num < 0.0)
		{
			return null;
		}
		if (!v.TryGetProperty("ts", out var value) || value.ValueKind != JsonValueKind.String || !DateTime.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var result) || nowUtc - result > maxAge)
		{
			return null;
		}
		string text = ((v.TryGetProperty("name", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : "");
		string text2 = ((v.TryGetProperty("main", out var value3) && value3.ValueKind == JsonValueKind.String) ? value3.GetString() : "");
		return new LunarAirStation
		{
			Name = (text ?? ""),
			Aqi = (int)Math.Round(num),
			Lat = Num(v, "lat"),
			Lon = Num(v, "lon"),
			Ts = result,
			Main = (text2 ?? ""),
			Wx = ReadIqWeather(v, result)
		};
	}

	private static IqAirWeather ReadIqWeather(JsonElement v, DateTime fallbackTs)
	{
		if (!v.TryGetProperty("w", out var value) || value.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		double num = Num(value, "tp");
		if (double.IsNaN(num) || num < -60.0 || num > 60.0)
		{
			return null;
		}
		double num2 = Num(value, "hu");
		double num3 = Num(value, "ws");
		double num4 = Num(value, "pr");
		DateTime ts = fallbackTs;
		if (value.TryGetProperty("ts", out var value2) && value2.ValueKind == JsonValueKind.String && DateTime.TryParse(value2.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var result))
		{
			ts = result;
		}
		string ic = ((value.TryGetProperty("ic", out var value3) && value3.ValueKind == JsonValueKind.String) ? (value3.GetString() ?? "") : "");
		return new IqAirWeather(num, (double.IsNaN(num2) || num2 < 0.0 || num2 > 100.0) ? (-1) : ((int)Math.Round(num2)), (double.IsNaN(num3) || num3 < 0.0) ? double.NaN : (num3 * 3.6), (double.IsNaN(num4) || num4 < 800.0 || num4 > 1100.0) ? double.NaN : num4, IqIconToCode(ic), ts);
	}

	public static int IqIconToCode(string ic)
	{
		return ((ic != null && ic.Length >= 2) ? ic.Substring(0, 2) : "") switch
		{
			"01" => 0, 
			"02" => 2, 
			"03" => 3, 
			"04" => 3, 
			"09" => 81, 
			"10" => 61, 
			"11" => 95, 
			"13" => 71, 
			"50" => 45, 
			_ => -1, 
		};
	}

	public static int SkyGroup(int code)
	{
		if (code >= 80)
		{
			if (code <= 82)
			{
				goto IL_0058;
			}
			if (code >= 95)
			{
				return 5;
			}
			if ((uint)(code - 85) <= 1u)
			{
				goto IL_005c;
			}
		}
		else if (code >= 71)
		{
			if (code <= 77)
			{
				goto IL_005c;
			}
		}
		else if (code >= 51)
		{
			if (code <= 67)
			{
				goto IL_0058;
			}
		}
		else
		{
			switch (code)
			{
			case 0:
			case 1:
				return 0;
			case 2:
			case 3:
				return 1;
			case 45:
			case 48:
				return 2;
			}
		}
		return -1;
		IL_005c:
		return 4;
		IL_0058:
		return 3;
	}

	public static string PollutantName(string main)
	{
		return main switch
		{
			"p2" => "PM2.5", 
			"p1" => "PM10", 
			"o3" => "O₃", 
			"n2" => "NO₂", 
			"s2" => "SO₂", 
			"co" => "CO", 
			_ => "", 
		};
	}

	public static void ApplyIqWeather(LunarWeatherData w, IqAirWeather q)
	{
		if (w != null && !(q == null))
		{
			if (!double.IsNaN(w.Feels) && !double.IsNaN(w.Temp))
			{
				w.Feels += q.Temp - w.Temp;
			}
			w.Temp = q.Temp;
			if (q.Humidity >= 0)
			{
				w.Humidity = q.Humidity;
			}
			if (!double.IsNaN(q.WindKmh))
			{
				w.Wind = q.WindKmh;
			}
			if (!double.IsNaN(q.Pressure))
			{
				w.Pressure = q.Pressure;
			}
			if (q.Code >= 0 && SkyGroup(q.Code) != SkyGroup(w.Code))
			{
				w.Code = q.Code;
			}
			w.WxSource = "IQAir";
		}
	}

	public static string ReverseUrl(double lat, double lon, bool en)
	{
		return "https://nominatim.openstreetmap.org/reverse?format=jsonv2&zoom=16&addressdetails=1&accept-language=" + (en ? "en,vi" : "vi") + "&lat=" + lat.ToString("0.000", CultureInfo.InvariantCulture) + "&lon=" + lon.ToString("0.000", CultureInfo.InvariantCulture);
	}

	public static string PlaceKey(double lat, double lon, bool en)
	{
		return lat.ToString("0.000", CultureInfo.InvariantCulture) + "," + lon.ToString("0.000", CultureInfo.InvariantCulture) + (en ? "|en" : "|vi");
	}

	public static string ParsePlace(string json)
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			if (!jsonDocument.RootElement.TryGetProperty("address", out var a) || a.ValueKind != JsonValueKind.Object)
			{
				return "";
			}
			string text = Get(new string[6] { "suburb", "quarter", "village", "town", "city_district", "county" });
			string text2 = Get(new string[3] { "city", "state", "province" });
			if (text.Length == 0)
			{
				return text2;
			}
			return (text2.Length == 0 || text == text2) ? text : (text + ", " + text2);
			string Get(params string[] keys)
			{
				foreach (string propertyName in keys)
				{
					if (a.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString()))
					{
						return value.GetString().Trim();
					}
				}
				return "";
			}
		}
		catch (JsonException)
		{
			return "";
		}
	}

	private static double Km(double lat, double lon, double la, double lo)
	{
		double num = (la - lat) * 111.2;
		double num2 = (lo - lon) * 111.2 * Math.Cos(lat * Math.PI / 180.0);
		return Math.Sqrt(num2 * num2 + num * num);
	}

	public static string AqiAdvice(int aqi, bool en)
	{
		if (aqi >= 0)
		{
			if (aqi > 50)
			{
				if (aqi > 100)
				{
					if (aqi > 150)
					{
						if (aqi > 200)
						{
							if (aqi > 300)
							{
								if (!en)
								{
									return "Nguy hại — ở trong nhà, đóng kín cửa.";
								}
								return "Hazardous — stay indoors, keep windows shut.";
							}
							if (!en)
							{
								return "Tránh ra ngoài; dùng máy lọc không khí nếu có.";
							}
							return "Avoid going out; use an air purifier if you have one.";
						}
						if (!en)
						{
							return "Mọi người nên giảm hoạt động ngoài trời, đeo khẩu trang lọc bụi mịn, đóng cửa sổ.";
						}
						return "Everyone should cut outdoor activity, wear an N95-type mask, keep windows closed.";
					}
					if (!en)
					{
						return "Trẻ em, người già, người bệnh hô hấp nên hạn chế ra ngoài, đeo khẩu trang.";
					}
					return "Children, the elderly and people with asthma should limit time outdoors and wear a mask.";
				}
				if (!en)
				{
					return "Chấp nhận được; người rất nhạy cảm nên hạn chế vận động lâu ngoài trời.";
				}
				return "Acceptable; very sensitive people should limit long outdoor exertion.";
			}
			if (!en)
			{
				return "Không khí sạch — thoải mái hoạt động ngoài trời.";
			}
			return "Clean air — good for outdoor activities.";
		}
		return "";
	}

	public static int ParseAqi(string json)
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			if (jsonDocument.RootElement.TryGetProperty("current", out var value))
			{
				double num = Num(value, "us_aqi");
				if (!double.IsNaN(num))
				{
					return (int)Math.Round(num);
				}
			}
		}
		catch (JsonException)
		{
		}
		return -1;
	}

	private static string Clock(JsonElement o, string name, int i)
	{
		if (!o.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array || i >= value.GetArrayLength() || value[i].ValueKind != JsonValueKind.String)
		{
			return "";
		}
		string text = value[i].GetString() ?? "";
		int num = text.IndexOf('T');
		if (num < 0 || text.Length < num + 6)
		{
			return "";
		}
		return text.Substring(num + 1, 5);
	}

	private static double Num(JsonElement o, string name)
	{
		if (!o.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number)
		{
			return double.NaN;
		}
		return value.GetDouble();
	}

	private static double At(JsonElement o, string name, int i)
	{
		if (!o.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array || i >= value.GetArrayLength() || value[i].ValueKind != JsonValueKind.Number)
		{
			return double.NaN;
		}
		return value[i].GetDouble();
	}

	public static (string Icon, string Text) Describe(int code, bool en)
	{
		switch (code)
		{
		case 0:
			return (Icon: "☀\ufe0f", Text: en ? "Clear sky" : "Trời quang");
		case 1:
			return (Icon: "\ud83c\udf24\ufe0f", Text: en ? "Mostly clear" : "Ít mây");
		case 2:
			return (Icon: "⛅", Text: en ? "Partly cloudy" : "Có mây");
		case 3:
			return (Icon: "☁\ufe0f", Text: en ? "Overcast" : "Nhiều mây");
		case 45:
		case 48:
			return (Icon: "\ud83c\udf2b\ufe0f", Text: en ? "Fog" : "Sương mù");
		case 51:
		case 53:
		case 55:
			return (Icon: "\ud83c\udf26\ufe0f", Text: en ? "Drizzle" : "Mưa phùn");
		case 56:
		case 57:
			return (Icon: "\ud83c\udf26\ufe0f", Text: en ? "Freezing drizzle" : "Mưa phùn lạnh");
		case 61:
			return (Icon: "\ud83c\udf27\ufe0f", Text: en ? "Light rain" : "Mưa nhỏ");
		case 63:
			return (Icon: "\ud83c\udf27\ufe0f", Text: en ? "Rain" : "Mưa vừa");
		case 65:
			return (Icon: "\ud83c\udf27\ufe0f", Text: en ? "Heavy rain" : "Mưa to");
		case 66:
		case 67:
			return (Icon: "\ud83c\udf27\ufe0f", Text: en ? "Freezing rain" : "Mưa lạnh");
		case 71:
		case 73:
		case 75:
		case 77:
			return (Icon: "\ud83c\udf28\ufe0f", Text: en ? "Snow" : "Tuyết");
		case 80:
			return (Icon: "\ud83c\udf26\ufe0f", Text: en ? "Light showers" : "Mưa rào nhẹ");
		case 81:
			return (Icon: "\ud83c\udf27\ufe0f", Text: en ? "Showers" : "Mưa rào");
		case 82:
			return (Icon: "\ud83c\udf27\ufe0f", Text: en ? "Violent showers" : "Mưa rào rất to");
		case 85:
		case 86:
			return (Icon: "\ud83c\udf28\ufe0f", Text: en ? "Snow showers" : "Mưa tuyết");
		case 95:
			return (Icon: "⛈\ufe0f", Text: en ? "Thunderstorm" : "Dông");
		case 96:
		case 99:
			return (Icon: "⛈\ufe0f", Text: en ? "Thunderstorm with hail" : "Dông kèm mưa đá");
		default:
			return (Icon: "\ud83c\udf21\ufe0f", Text: en ? "Unknown" : "Không rõ");
		}
	}

	public static WxKind Kind(int code)
	{
		switch (code)
		{
		case 0:
			return WxKind.Sun;
		case 1:
		case 2:
			return WxKind.SunCloud;
		case 3:
			return WxKind.Cloud;
		case 45:
		case 48:
			return WxKind.Fog;
		case 51:
		case 53:
		case 55:
		case 56:
		case 57:
		case 80:
			return WxKind.Drizzle;
		case 61:
		case 63:
		case 65:
		case 66:
		case 67:
		case 81:
		case 82:
			return WxKind.Rain;
		case 71:
		case 73:
		case 75:
		case 77:
		case 85:
		case 86:
			return WxKind.Snow;
		case 95:
		case 96:
		case 99:
			return WxKind.Thunder;
		default:
			return WxKind.Unknown;
		}
	}

	public static string AqiLevel(int aqi, bool en)
	{
		if (aqi >= 0)
		{
			if (aqi > 50)
			{
				if (aqi > 100)
				{
					if (aqi > 150)
					{
						if (aqi > 200)
						{
							if (aqi > 300)
							{
								if (!en)
								{
									return "Nguy hại";
								}
								return "Hazardous";
							}
							if (!en)
							{
								return "Rất xấu";
							}
							return "Very unhealthy";
						}
						if (!en)
						{
							return "Xấu";
						}
						return "Unhealthy";
					}
					if (!en)
					{
						return "Kém (nhóm nhạy cảm)";
					}
					return "Unhealthy for sensitive groups";
				}
				if (!en)
				{
					return "Trung bình";
				}
				return "Moderate";
			}
			if (!en)
			{
				return "Tốt";
			}
			return "Good";
		}
		return "";
	}

	public static string UvLevel(double uv, bool en)
	{
		if (!double.IsNaN(uv))
		{
			if (!(uv < 3.0))
			{
				if (!(uv < 6.0))
				{
					if (!(uv < 8.0))
					{
						if (!(uv < 11.0))
						{
							if (!en)
							{
								return "Cực cao";
							}
							return "Extreme";
						}
						if (!en)
						{
							return "Rất cao";
						}
						return "Very high";
					}
					if (!en)
					{
						return "Cao";
					}
					return "High";
				}
				if (!en)
				{
					return "Trung bình";
				}
				return "Moderate";
			}
			if (!en)
			{
				return "Thấp";
			}
			return "Low";
		}
		return "";
	}

	public static bool IsFresh(LunarWeatherData w, string place, DateTime now)
	{
		if (w != null && w.Place == place && now - w.FetchedAt < TimeSpan.FromMinutes(30L))
		{
			return now >= w.FetchedAt;
		}
		return false;
	}
}
