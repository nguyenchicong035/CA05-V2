using System;
using System.Collections.Generic;
using System.Globalization;

namespace SysInfoWpf.Services;

public static class VietLunarCalendar
{
	public const int MinYear = 1900;

	public const int MaxYear = 2199;

	public const double TimeZone = 7.0;

	private static readonly DateTime JdEpoch = new DateTime(2000, 1, 1);

	private const int JdOfEpoch = 2451545;

	private static readonly Dictionary<int, int> _m11Cache = new Dictionary<int, int>();

	private static readonly object _gate = new object();

	private static readonly (string Vi, string En)[] Can = new (string, string)[10]
	{
		("Giáp", "Giap"),
		("Ất", "At"),
		("Bính", "Binh"),
		("Đinh", "Dinh"),
		("Mậu", "Mau"),
		("Kỷ", "Ky"),
		("Canh", "Canh"),
		("Tân", "Tan"),
		("Nhâm", "Nham"),
		("Quý", "Quy")
	};

	private static readonly (string Vi, string En)[] Chi = new (string, string)[12]
	{
		("Tý", "Ty"),
		("Sửu", "Suu"),
		("Dần", "Dan"),
		("Mão", "Mao"),
		("Thìn", "Thin"),
		("Tỵ", "Ti"),
		("Ngọ", "Ngo"),
		("Mùi", "Mui"),
		("Thân", "Than"),
		("Dậu", "Dau"),
		("Tuất", "Tuat"),
		("Hợi", "Hoi")
	};

	private static readonly (string Vi, string En)[] Animal = new (string, string)[12]
	{
		("Chuột", "Rat"),
		("Trâu", "Buffalo"),
		("Hổ", "Tiger"),
		("Mèo", "Cat"),
		("Rồng", "Dragon"),
		("Rắn", "Snake"),
		("Ngựa", "Horse"),
		("Dê", "Goat"),
		("Khỉ", "Monkey"),
		("Gà", "Rooster"),
		("Chó", "Dog"),
		("Lợn", "Pig")
	};

	private static readonly (string Vi, string En)[] NapAm = new (string, string)[30]
	{
		("Hải trung kim", "Metal (Hai trung kim)"),
		("Lư trung hỏa", "Fire (Lu trung hoa)"),
		("Đại lâm mộc", "Wood (Dai lam moc)"),
		("Lộ bàng thổ", "Earth (Lo bang tho)"),
		("Kiếm phong kim", "Metal (Kiem phong kim)"),
		("Sơn đầu hỏa", "Fire (Son dau hoa)"),
		("Giản hạ thủy", "Water (Gian ha thuy)"),
		("Thành đầu thổ", "Earth (Thanh dau tho)"),
		("Bạch lạp kim", "Metal (Bach lap kim)"),
		("Dương liễu mộc", "Wood (Duong lieu moc)"),
		("Tuyền trung thủy", "Water (Tuyen trung thuy)"),
		("Ốc thượng thổ", "Earth (Oc thuong tho)"),
		("Tích lịch hỏa", "Fire (Tich lich hoa)"),
		("Tùng bách mộc", "Wood (Tung bach moc)"),
		("Trường lưu thủy", "Water (Truong luu thuy)"),
		("Sa trung kim", "Metal (Sa trung kim)"),
		("Sơn hạ hỏa", "Fire (Son ha hoa)"),
		("Bình địa mộc", "Wood (Binh dia moc)"),
		("Bích thượng thổ", "Earth (Bich thuong tho)"),
		("Kim bạc kim", "Metal (Kim bac kim)"),
		("Phú đăng hỏa", "Fire (Phu dang hoa)"),
		("Thiên hà thủy", "Water (Thien ha thuy)"),
		("Đại dịch thổ", "Earth (Dai dich tho)"),
		("Thoa xuyến kim", "Metal (Thoa xuyen kim)"),
		("Tang đố mộc", "Wood (Tang do moc)"),
		("Đại khê thủy", "Water (Dai khe thuy)"),
		("Sa trung thổ", "Earth (Sa trung tho)"),
		("Thiên thượng hỏa", "Fire (Thien thuong hoa)"),
		("Thạch lựu mộc", "Wood (Thach luu moc)"),
		("Đại hải thủy", "Water (Dai hai thuy)")
	};

	private static readonly (string Vi, string En, bool Good)[] DayGods = new (string, string, bool)[12]
	{
		("Thanh Long", "Thanh Long (Azure Dragon)", true),
		("Minh Đường", "Minh Duong (Bright Hall)", true),
		("Thiên Hình", "Thien Hinh (Heavenly Punishment)", false),
		("Chu Tước", "Chu Tuoc (Vermilion Bird)", false),
		("Kim Quỹ", "Kim Quy (Golden Coffer)", true),
		("Kim Đường", "Kim Duong (Golden Hall)", true),
		("Bạch Hổ", "Bach Ho (White Tiger)", false),
		("Ngọc Đường", "Ngoc Duong (Jade Hall)", true),
		("Thiên Lao", "Thien Lao (Heavenly Prison)", false),
		("Huyền Vũ", "Huyen Vu (Black Tortoise)", false),
		("Tư Mệnh", "Tu Menh (Life Keeper)", true),
		("Câu Trận", "Cau Tran (Hooked Array)", false)
	};

	private static readonly string[] GioHoangDaoMask = new string[6] { "110100101100", "001101001011", "110011010010", "101100110100", "001011001101", "010010110011" };

	private static readonly (string Vi, string En)[] SolarTerms = new (string, string)[24]
	{
		("Xuân phân", "Spring Equinox"),
		("Thanh minh", "Clear and Bright"),
		("Cốc vũ", "Grain Rain"),
		("Lập hạ", "Start of Summer"),
		("Tiểu mãn", "Grain Buds"),
		("Mang chủng", "Grain in Ear"),
		("Hạ chí", "Summer Solstice"),
		("Tiểu thử", "Minor Heat"),
		("Đại thử", "Major Heat"),
		("Lập thu", "Start of Autumn"),
		("Xử thử", "End of Heat"),
		("Bạch lộ", "White Dew"),
		("Thu phân", "Autumn Equinox"),
		("Hàn lộ", "Cold Dew"),
		("Sương giáng", "Frost Descent"),
		("Lập đông", "Start of Winter"),
		("Tiểu tuyết", "Minor Snow"),
		("Đại tuyết", "Major Snow"),
		("Đông chí", "Winter Solstice"),
		("Tiểu hàn", "Minor Cold"),
		("Đại hàn", "Major Cold"),
		("Lập xuân", "Start of Spring"),
		("Vũ thủy", "Rain Water"),
		("Kinh trập", "Awakening of Insects")
	};

	private static readonly (int D, int M, string Vi, string En, bool Major)[] LunarHolidays = new (int, int, string, string, bool)[19]
	{
		(1, 1, "Tết Nguyên Đán", "Lunar New Year (Tet)", true),
		(2, 1, "Mùng 2 Tết", "2nd day of Tet", true),
		(3, 1, "Mùng 3 Tết", "3rd day of Tet", true),
		(4, 1, "Mùng 4 Tết", "4th day of Tet", false),
		(7, 1, "Khai hạ, hạ cây nêu", "Khai Ha (Tet pole comes down)", false),
		(9, 1, "Vía Ngọc Hoàng", "Jade Emperor's Day", false),
		(10, 1, "Vía Thần Tài", "God of Wealth Day", false),
		(15, 1, "Rằm tháng Giêng (Tết Nguyên Tiêu)", "Lantern Festival", false),
		(3, 3, "Tết Hàn thực", "Cold Food Festival", false),
		(10, 3, "Giỗ Tổ Hùng Vương", "Hung Kings' Commemoration", true),
		(15, 4, "Lễ Phật Đản", "Buddha's Birthday", false),
		(5, 5, "Tết Đoan Ngọ", "Dragon Boat Festival", false),
		(7, 7, "Tết Thất Tịch", "Qixi (Double Seventh) Festival", false),
		(15, 7, "Lễ Vu Lan", "Vu Lan (Ghost Festival)", false),
		(15, 8, "Tết Trung Thu", "Mid-Autumn Festival", true),
		(9, 9, "Tết Trùng Cửu", "Double Ninth Festival", false),
		(10, 10, "Lễ cơm mới", "New Rice Festival", false),
		(15, 10, "Tết Hạ Nguyên", "Ha Nguyen Festival", false),
		(23, 12, "Ông Công Ông Táo", "Kitchen Gods' Day", false)
	};

	private static readonly (int D, int M, string Vi, string En, bool Major)[] SolarHolidays = new (int, int, string, string, bool)[23]
	{
		(1, 1, "Tết Dương lịch", "New Year's Day", true),
		(3, 2, "Ngày thành lập Đảng Cộng sản Việt Nam", "Communist Party of Vietnam Founding Day", false),
		(14, 2, "Lễ Tình nhân", "Valentine's Day", false),
		(27, 2, "Ngày Thầy thuốc Việt Nam", "Vietnamese Doctors' Day", false),
		(8, 3, "Quốc tế Phụ nữ", "International Women's Day", false),
		(26, 3, "Ngày thành lập Đoàn TNCS Hồ Chí Minh", "Ho Chi Minh Communist Youth Union Day", false),
		(30, 4, "Ngày Giải phóng miền Nam", "Reunification Day", true),
		(1, 5, "Quốc tế Lao động", "International Labour Day", true),
		(7, 5, "Chiến thắng Điện Biên Phủ", "Dien Bien Phu Victory Day", false),
		(19, 5, "Ngày sinh Chủ tịch Hồ Chí Minh", "President Ho Chi Minh's Birthday", false),
		(1, 6, "Quốc tế Thiếu nhi", "International Children's Day", false),
		(21, 6, "Ngày Báo chí Cách mạng Việt Nam", "Vietnam Revolutionary Press Day", false),
		(28, 6, "Ngày Gia đình Việt Nam", "Vietnamese Family Day", false),
		(27, 7, "Ngày Thương binh Liệt sĩ", "War Invalids and Martyrs' Day", false),
		(19, 8, "Cách mạng Tháng Tám", "August Revolution Day", false),
		(2, 9, "Quốc khánh", "National Day", true),
		(10, 10, "Ngày Giải phóng Thủ đô", "Capital Liberation Day", false),
		(13, 10, "Ngày Doanh nhân Việt Nam", "Vietnamese Entrepreneurs' Day", false),
		(20, 10, "Ngày Phụ nữ Việt Nam", "Vietnamese Women's Day", false),
		(20, 11, "Ngày Nhà giáo Việt Nam", "Vietnamese Teachers' Day", false),
		(22, 12, "Ngày thành lập Quân đội Nhân dân Việt Nam", "Vietnam People's Army Day", false),
		(24, 12, "Đêm Giáng sinh", "Christmas Eve", false),
		(25, 12, "Lễ Giáng sinh", "Christmas Day", false)
	};

	public static double UtcOffsetOf(int solarYear)
	{
		if (solarYear >= 1968)
		{
			return 7.0;
		}
		return 8.0;
	}

	public static int Jd(DateTime d)
	{
		return (int)(d.Date - JdEpoch).TotalDays + 2451545;
	}

	public static DateTime FromJd(int jd)
	{
		return JdEpoch.AddDays(jd - 2451545);
	}

	private static int Int(double d)
	{
		return (int)Math.Floor(d);
	}

	private static double ConjunctionJd(int k)
	{
		double num = (double)k / 1236.85;
		double num2 = num * num;
		double num3 = num2 * num;
		double num4 = Math.PI / 180.0;
		double num5 = 2415020.75933 + 29.53058868 * (double)k + 0.0001178 * num2 - 1.55E-07 * num3 + 0.00033 * Math.Sin((166.56 + 132.87 * num - 0.009173 * num2) * num4);
		double num6 = 359.2242 + 29.10535608 * (double)k - 3.33E-05 * num2 - 3.47E-06 * num3;
		double num7 = 306.0253 + 385.81691806 * (double)k + 0.0107306 * num2 + 1.236E-05 * num3;
		double num8 = 21.2964 + 390.67050646 * (double)k - 0.0016528 * num2 - 2.39E-06 * num3;
		double num9 = (0.1734 - 0.000393 * num) * Math.Sin(num6 * num4) + 0.0021 * Math.Sin(2.0 * num4 * num6);
		num9 = num9 - 0.4068 * Math.Sin(num7 * num4) + 0.0161 * Math.Sin(num4 * 2.0 * num7);
		num9 -= 0.0004 * Math.Sin(num4 * 3.0 * num7);
		num9 = num9 + 0.0104 * Math.Sin(num4 * 2.0 * num8) - 0.0051 * Math.Sin(num4 * (num6 + num7));
		num9 = num9 - 0.0074 * Math.Sin(num4 * (num6 - num7)) + 0.0004 * Math.Sin(num4 * (2.0 * num8 + num6));
		num9 = num9 - 0.0004 * Math.Sin(num4 * (2.0 * num8 - num6)) - 0.0006 * Math.Sin(num4 * (2.0 * num8 + num7));
		num9 = num9 + 0.001 * Math.Sin(num4 * (2.0 * num8 - num7)) + 0.0005 * Math.Sin(num4 * (2.0 * num7 + num6));
		double num10 = ((num < -11.0) ? (0.001 + 0.000839 * num + 0.0002261 * num2 - 8.45E-06 * num3 - 8.1E-08 * num * num3) : (-0.000278 + 0.000265 * num + 0.000262 * num2));
		return num5 + num9 - num10;
	}

	private static double SolarLongitude(double jdn)
	{
		double num = (jdn - 2451545.0) / 36525.0;
		double num2 = num * num;
		double num3 = Math.PI / 180.0;
		double num4 = 357.5291 + 35999.0503 * num - 0.0001559 * num2 - 4.8E-07 * num * num2;
		double num5 = 280.46645 + 36000.76983 * num + 0.0003032 * num2;
		double num6 = (1.9146 - 0.004817 * num - 1.4E-05 * num2) * Math.Sin(num3 * num4);
		num6 += (0.019993 - 0.000101 * num) * Math.Sin(num3 * 2.0 * num4) + 0.00029 * Math.Sin(num3 * 3.0 * num4);
		double num7 = (num5 + num6) * num3;
		return num7 - Math.PI * 2.0 * (double)Int(num7 / (Math.PI * 2.0));
	}

	private static int ConjunctionDay(int k, double tz)
	{
		return Int(ConjunctionJd(k) + 0.5 + tz / 24.0);
	}

	private static int SunSector12(int dayNumber, double tz)
	{
		return Int(SolarLongitude((double)dayNumber - 0.5 - tz / 24.0) / Math.PI * 6.0);
	}

	private static int SunSector24(int dayNumber, double tz)
	{
		return Int(SolarLongitude((double)dayNumber - 0.5 - tz / 24.0) / Math.PI * 12.0);
	}

	private static int SolsticeMonthStart(int yy, double tz)
	{
		int num = Int((double)(Jd(new DateTime(yy, 12, 31)) - 2415021) / 29.530588853);
		int num2 = ConjunctionDay(num, tz);
		if (SunSector12(num2, tz) >= 9)
		{
			num2 = ConjunctionDay(num - 1, tz);
		}
		return num2;
	}

	private static int LeapIndexAfterSolstice(int a11, double tz)
	{
		int num = Int(((double)a11 - 2415021.076998695) / 29.530588853 + 0.5);
		int num2 = 1;
		int num3 = SunSector12(ConjunctionDay(num + num2, tz), tz);
		int num4;
		do
		{
			num4 = num3;
			num2++;
			num3 = SunSector12(ConjunctionDay(num + num2, tz), tz);
		}
		while (num3 != num4 && num2 < 14);
		return num2 - 1;
	}

	private static int Month11Cached(int yy, double tz)
	{
		int key = yy * 10 + (int)tz;
		lock (_gate)
		{
			if (_m11Cache.TryGetValue(key, out var value))
			{
				return value;
			}
			int num = SolsticeMonthStart(yy, tz);
			if (_m11Cache.Count > 1024)
			{
				_m11Cache.Clear();
			}
			_m11Cache[key] = num;
			return num;
		}
	}

	public static LunarDate ToLunar(DateTime solar)
	{
		int num = Jd(solar);
		int year = solar.Year;
		double tz = UtcOffsetOf(year);
		int num2 = MonthStartK(num, tz, out var _);
		int num3 = Month11Cached(year, tz);
		int num4;
		int num5;
		if (num3 >= num2)
		{
			num4 = year;
			num5 = num3;
			num3 = Month11Cached(year - 1, tz);
		}
		else
		{
			num4 = year + 1;
			num5 = Month11Cached(year + 1, tz);
		}
		int day = num - num2 + 1;
		int num6 = Int((double)(num2 - num3) / 29.0);
		bool leap = false;
		int num7 = num6 + 11;
		if (num5 - num3 > 365)
		{
			int num8 = LeapIndexAfterSolstice(num3, tz);
			if (num6 >= num8)
			{
				num7 = num6 + 10;
				if (num6 == num8)
				{
					leap = true;
				}
			}
		}
		if (num7 > 12)
		{
			num7 -= 12;
		}
		if (num7 >= 11 && num6 < 4)
		{
			num4--;
		}
		return new LunarDate(day, num7, num4, leap);
	}

	public static DateTime? ToSolar(int lunarDay, int lunarMonth, int lunarYear, bool leap)
	{
		if (lunarMonth < 1 || lunarMonth > 12 || lunarDay < 1 || lunarDay > 30)
		{
			return null;
		}
		double num = UtcOffsetOf(lunarYear);
		DateTime? result = ToSolarTz(lunarDay, lunarMonth, lunarYear, leap, num);
		if (!result.HasValue || UtcOffsetOf(result.Value.Year) == num)
		{
			return result;
		}
		DateTime? result2 = ToSolarTz(lunarDay, lunarMonth, lunarYear, leap, UtcOffsetOf(result.Value.Year));
		if (!result2.HasValue || UtcOffsetOf(result2.Value.Year) == num)
		{
			return result;
		}
		return result2;
	}

	private static DateTime? ToSolarTz(int lunarDay, int lunarMonth, int lunarYear, bool leap, double tz)
	{
		int num;
		int num2;
		if (lunarMonth < 11)
		{
			num = Month11Cached(lunarYear - 1, tz);
			num2 = Month11Cached(lunarYear, tz);
		}
		else
		{
			num = Month11Cached(lunarYear, tz);
			num2 = Month11Cached(lunarYear + 1, tz);
		}
		int num3 = Int(0.5 + ((double)num - 2415021.076998695) / 29.530588853);
		int num4 = lunarMonth - 11;
		if (num4 < 0)
		{
			num4 += 12;
		}
		if (num2 - num > 365)
		{
			int num5 = LeapIndexAfterSolstice(num, tz);
			int num6 = num5 - 2;
			if (num6 <= 0)
			{
				num6 += 12;
			}
			if (leap && lunarMonth != num6)
			{
				return null;
			}
			if (leap || num4 >= num5)
			{
				num4++;
			}
		}
		else if (leap)
		{
			return null;
		}
		int num7 = ConjunctionDay(num3 + num4, tz);
		int num8 = ConjunctionDay(num3 + num4 + 1, tz);
		if (lunarDay > num8 - num7)
		{
			return null;
		}
		return FromJd(num7 + lunarDay - 1);
	}

	public static DateTime? ToSolar(LunarDate d)
	{
		return ToSolar(d.Day, d.Month, d.Year, d.Leap);
	}

	public static int MonthLength(DateTime solar)
	{
		double tz = UtcOffsetOf(solar.Year);
		int num = MonthStartK(Jd(solar), tz, out var k);
		return ConjunctionDay(k + 1, tz) - num;
	}

	private static int MonthStartK(int dayNumber, double tz, out int k)
	{
		k = Int(((double)dayNumber - 2415021.076998695) / 29.530588853) + 1;
		int num;
		for (num = ConjunctionDay(k, tz); num > dayNumber; num = ConjunctionDay(k, tz))
		{
			k--;
		}
		while (ConjunctionDay(k + 1, tz) <= dayNumber)
		{
			k++;
			num = ConjunctionDay(k, tz);
		}
		return num;
	}

	public static int LeapMonthOf(int lunarYear)
	{
		int num = LeapInInterval(lunarYear - 1);
		if (num >= 1 && num <= 10)
		{
			return num;
		}
		num = LeapInInterval(lunarYear);
		if (num < 11)
		{
			return 0;
		}
		return num;
	}

	private static int LeapInInterval(int yy)
	{
		double tz = UtcOffsetOf(yy + 1);
		int num = Month11Cached(yy, tz);
		if (Month11Cached(yy + 1, tz) - num <= 365)
		{
			return 0;
		}
		int num2 = LeapIndexAfterSolstice(num, tz) - 2;
		if (num2 <= 0)
		{
			num2 += 12;
		}
		return num2;
	}

	public static DateTime TetOf(int lunarYear)
	{
		return ToSolar(1, 1, lunarYear, leap: false).Value;
	}

	private static string CanChi(int can, int chi, bool en)
	{
		if (!en)
		{
			return Can[can].Vi + " " + Chi[chi].Vi;
		}
		return Can[can].En + " " + Chi[chi].En;
	}

	public static int YearCanIndex(int lunarYear)
	{
		return ((lunarYear + 6) % 10 + 10) % 10;
	}

	public static int YearChiIndex(int lunarYear)
	{
		return ((lunarYear + 8) % 12 + 12) % 12;
	}

	public static string YearName(int lunarYear, bool en = false)
	{
		return CanChi(YearCanIndex(lunarYear), YearChiIndex(lunarYear), en);
	}

	public static string YearAnimal(int lunarYear, bool en = false)
	{
		if (!en)
		{
			return Animal[YearChiIndex(lunarYear)].Vi;
		}
		return Animal[YearChiIndex(lunarYear)].En;
	}

	public static string MonthName(int lunarMonth, int lunarYear, bool en = false)
	{
		return CanChi((lunarYear * 12 + lunarMonth + 3) % 10, (lunarMonth + 1) % 12, en);
	}

	public static int DayCanIndex(DateTime solar)
	{
		return (Jd(solar) + 9) % 10;
	}

	public static int DayChiIndex(DateTime solar)
	{
		return (Jd(solar) + 1) % 12;
	}

	public static string ChiName(int chi, bool en = false)
	{
		if (!en)
		{
			return Chi[chi].Vi;
		}
		return Chi[chi].En;
	}

	public static string DayName(DateTime solar, bool en = false)
	{
		int num = Jd(solar);
		return CanChi((num + 9) % 10, (num + 1) % 12, en);
	}

	public static string DayElement(DateTime solar, bool en = false)
	{
		int num = Jd(solar);
		int can = (num + 9) % 10;
		int chi = (num + 1) % 12;
		return NapAmName(can, chi, en);
	}

	public static int DayNapAmIndex(DateTime solar)
	{
		int num = Jd(solar);
		int num2 = (num + 9) % 10;
		int num3 = (num + 1) % 12;
		return ((6 * num2 - 5 * num3) % 60 + 60) % 60 / 2;
	}

	public static string NapAmNameAt(int index, bool en = false)
	{
		(string, string) tuple = NapAm[(index % 30 + 30) % 30];
		if (!en)
		{
			return tuple.Item1;
		}
		return tuple.Item2;
	}

	public static string NapAmName(int can, int chi, bool en = false)
	{
		int num = ((6 * can - 5 * chi) % 60 + 60) % 60;
		(string, string) tuple = NapAm[num / 2];
		if (!en)
		{
			return tuple.Item1;
		}
		return tuple.Item2;
	}

	public static (string Name, bool Good) DayGod(DateTime solar, LunarDate l, bool en = false)
	{
		int num = (l.Month - 1) % 6 * 2;
		int num2 = (Jd(solar) + 1) % 12;
		(string, string, bool) tuple = DayGods[(num2 - num + 12) % 12];
		string item;
		if (!en)
		{
			(item, _, _) = tuple;
		}
		else
		{
			item = tuple.Item2;
		}
		return (Name: item, Good: tuple.Item3);
	}

	public static (string Name, bool Good) DayGod(DateTime solar, bool en = false)
	{
		return DayGod(solar, ToLunar(solar), en);
	}

	public static (string Name, string Chi, int ChiIndex) HourName(DateTime now, bool en = false)
	{
		int num = (now.Hour + 1) / 2 % 12;
		return (Name: CanChi(((Jd((now.Hour >= 23) ? now.Date.AddDays(1.0) : now.Date) + 9) % 10 * 2 + num) % 10, num, en), Chi: en ? Chi[num].En : Chi[num].Vi, ChiIndex: num);
	}

	public static bool IsGoodHour(DateTime now)
	{
		int num = (Jd((now.Hour >= 23) ? now.Date.AddDays(1.0) : now.Date) + 1) % 12;
		return GioHoangDaoMask[num % 6][(now.Hour + 1) / 2 % 12] == '1';
	}

	public static string MonthWord(int lunarMonth, bool en = false)
	{
		string text = lunarMonth.ToString(CultureInfo.InvariantCulture);
		if (!en)
		{
			return lunarMonth switch
			{
				12 => "Chạp", 
				1 => "Giêng", 
				_ => text, 
			};
		}
		return text;
	}

	public static List<(string Name, int From, int To)> GoodHours(DateTime solar, bool en = false)
	{
		int num = (Jd(solar) + 1) % 12;
		string text = GioHoangDaoMask[num % 6];
		List<(string, int, int)> list = new List<(string, int, int)>();
		for (int i = 0; i < 12; i++)
		{
			if (text[i] == '1')
			{
				list.Add((en ? Chi[i].En : Chi[i].Vi, (i * 2 + 23) % 24, (i * 2 + 1) % 24));
			}
		}
		return list;
	}

	public static string GoodHoursText(DateTime solar, bool en = false)
	{
		List<string> list = new List<string>();
		foreach (var item in GoodHours(solar, en))
		{
			list.Add(item.Name + " (" + item.From + "-" + item.To + ")");
		}
		return string.Join(", ", list);
	}

	public static int SolarTermIndex(DateTime solar)
	{
		return SunSector24(Jd(solar) + 1, UtcOffsetOf(solar.Year));
	}

	public static string SolarTermName(int index, bool en = false)
	{
		(string, string) tuple = SolarTerms[(index % 24 + 24) % 24];
		if (!en)
		{
			return tuple.Item1;
		}
		return tuple.Item2;
	}

	public static string SolarTerm(DateTime solar, bool en = false)
	{
		return SolarTermName(SolarTermIndex(solar), en);
	}

	public static bool IsSolarTermStart(DateTime solar)
	{
		return SolarTermIndex(solar) != SolarTermIndex(solar.AddDays(-1.0));
	}

	public static List<VietHoliday> Holidays(DateTime solar)
	{
		return Holidays(solar, ToLunar(solar));
	}

	public static List<VietHoliday> Holidays(DateTime solar, LunarDate l)
	{
		List<VietHoliday> list = new List<VietHoliday>();
		(int, int, string, string, bool)[] lunarHolidays;
		if (!l.Leap)
		{
			if (l.Month == 12 && l.Day >= 29 && ToLunar(solar.AddDays(1.0)).Day == 1)
			{
				list.Add(new VietHoliday
				{
					Vi = "Giao thừa",
					En = "Lunar New Year's Eve",
					Lunar = true,
					Major = true,
					Day = l.Day,
					Month = 12
				});
			}
			lunarHolidays = LunarHolidays;
			for (int i = 0; i < lunarHolidays.Length; i++)
			{
				(int, int, string, string, bool) tuple = lunarHolidays[i];
				if (tuple.Item1 == l.Day && tuple.Item2 == l.Month)
				{
					VietHoliday vietHoliday = new VietHoliday
					{
						Vi = tuple.Item3,
						En = tuple.Item4,
						Lunar = true,
						Major = tuple.Item5
					};
					(vietHoliday.Day, vietHoliday.Month, _, _, _) = tuple;
					list.Add(vietHoliday);
				}
			}
		}
		lunarHolidays = SolarHolidays;
		for (int i = 0; i < lunarHolidays.Length; i++)
		{
			(int, int, string, string, bool) tuple3 = lunarHolidays[i];
			if (tuple3.Item1 == solar.Day && tuple3.Item2 == solar.Month)
			{
				VietHoliday vietHoliday2 = new VietHoliday
				{
					Vi = tuple3.Item3,
					En = tuple3.Item4,
					Lunar = false,
					Major = tuple3.Item5
				};
				(vietHoliday2.Day, vietHoliday2.Month, _, _, _) = tuple3;
				list.Add(vietHoliday2);
			}
		}
		if (solar.Day == 24 && solar.Month == 11 && solar.Year >= 2026)
		{
			list.Add(new VietHoliday
			{
				Vi = "Ngày Văn hóa Việt Nam",
				En = "Vietnam Culture Day",
				Lunar = false,
				Major = true,
				Day = 24,
				Month = 11
			});
		}
		return list;
	}

	public static (VietHoliday Holiday, DateTime Date)? NextMajorHoliday(DateTime from)
	{
		DateTime dateTime = from.Date.AddDays(1.0);
		while (dateTime <= from.Date.AddDays(400.0))
		{
			foreach (VietHoliday item in Holidays(dateTime))
			{
				if (item.Major)
				{
					return (item, dateTime);
				}
			}
			dateTime = dateTime.AddDays(1.0);
		}
		return null;
	}

	public static bool IsNewOrFullMoonDay(LunarDate l)
	{
		if (l.Day != 1)
		{
			return l.Day == 15;
		}
		return true;
	}

	public static string TrayText(LunarDate l, bool withMonth)
	{
		if (!withMonth)
		{
			return l.Day.ToString(CultureInfo.InvariantCulture);
		}
		return l.Day.ToString(CultureInfo.InvariantCulture) + "/" + l.Month.ToString(CultureInfo.InvariantCulture) + (l.Leap ? "n" : "");
	}

	public static (string Top, string Bottom) TrayLines(LunarDate l, LunarTrayFormat f, bool en)
	{
		string item = l.Day.ToString(CultureInfo.InvariantCulture) + "/" + l.Month.ToString(CultureInfo.InvariantCulture) + (l.Leap ? "n" : "");
		string item2 = (en ? "Lunar" : "Âm lịch");
		return f switch
		{
			LunarTrayFormat.DayMonthYearNumber => (Top: l.Day.ToString(CultureInfo.InvariantCulture) + "/" + l.Month.ToString(CultureInfo.InvariantCulture) + (l.Leap ? "n" : "") + "/" + l.Year.ToString(CultureInfo.InvariantCulture), Bottom: item2), 
			LunarTrayFormat.DayMonth => (Top: item, Bottom: item2), 
			LunarTrayFormat.DayOnly => (Top: l.Day.ToString(CultureInfo.InvariantCulture), Bottom: item2), 
			_ => (Top: item, Bottom: YearName(l.Year, en)), 
		};
	}

	public static string TrayOneLine(LunarDate l, LunarTrayFormat f, bool en)
	{
		var (text, text2) = TrayLines(l, f, en);
		if (f != LunarTrayFormat.DayMonthYearName)
		{
			return text + (en ? " (lunar)" : " (ÂL)");
		}
		return text + " " + text2;
	}

	public static string Describe(DateTime solar, bool en)
	{
		LunarDate l = ToLunar(solar);
		string text = l.Day + "/" + l.Month;
		string text2 = DayName(solar, en);
		string text3 = MonthName(l.Month, l.Year, en);
		string text4 = SolarTerm(solar, en);
		string text5 = (en ? ("Lunar: " + text + (l.Leap ? " (leap month)" : "") + ", Year of the " + YearAnimal(l.Year, en: true) + " (" + YearName(l.Year, en: true) + ")") : ("Âm lịch: " + text + (l.Leap ? " (tháng nhuận)" : "") + " năm " + YearName(l.Year)));
		string text6 = text5 + " · " + (en ? ("Day " + text2 + ", month " + text3) : ("Ngày " + text2 + ", tháng " + text3)) + " · " + (en ? ("Solar term: " + text4) : ("Tiết " + text4));
		foreach (VietHoliday item in Holidays(solar, l))
		{
			text6 = text6 + " · " + item.Label(en);
		}
		return text6;
	}

	public static string LongLunar(LunarDate l, bool en)
	{
		if (!en)
		{
			return "Ngày " + l.Day + " tháng " + MonthWord(l.Month) + (l.Leap ? " (nhuận)" : "") + " năm " + YearName(l.Year);
		}
		return "Day " + l.Day + ", month " + l.Month + (l.Leap ? " (leap)" : "") + ", Year of the " + YearAnimal(l.Year, en: true) + " (" + YearName(l.Year, en: true) + ")";
	}
}
