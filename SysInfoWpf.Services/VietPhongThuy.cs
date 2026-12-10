using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace SysInfoWpf.Services;

public static class VietPhongThuy
{
	public readonly struct Truc(string name, int rating, string good, string avoid)
	{
		public readonly string Name = name;

		public readonly string Good = good;

		public readonly string Avoid = avoid;

		public readonly int Rating = rating;
	}

	public sealed record AgeInfo(int Age, string CanChi, string Animal, string Element, string KimLau, string HoangOc, bool HoangOcGood, bool TamTai, string TamTaiYears, bool GoodForBuilding, bool GoodForWedding);

	public enum GoodDayActivity
	{
		Wedding,
		Opening,
		Groundbreaking,
		MoveIn,
		Travel,
		Contract,
		Burial
	}

	public sealed record GoodDayResult(DateTime Date, string Lunar, string Truc, string Star, bool StarGood, string GoodHours, string Reason, int Score);

	public sealed record CoupleItem(string Label, string Verdict, int Points);

	public sealed record CoupleInfo(string A, string B, List<CoupleItem> Items, int Score, string Summary);

	public sealed record PersonInfo(int LunarYear, string YearName, int Element, int Cung);

	public sealed record CoupleFull(PersonInfo Male, PersonInfo Female, List<CoupleItem> Items, int Score, string Summary);

	private static readonly (string Vi, string En, int Rating, string GoodVi, string GoodEn, string AvoidVi, string AvoidEn)[] Trucs = new (string, string, int, string, string, string, string)[12]
	{
		("Kiến", "Kien (Establish)", 1, "xuất hành, khai trương, nhậm chức", "travel, openings, taking office", "động thổ, đào giếng", "groundbreaking, digging wells"),
		("Trừ", "Tru (Remove)", 1, "chữa bệnh, dọn dẹp, cúng giải hạn", "medical care, cleaning, purification rites", "cưới hỏi, khai trương", "weddings, openings"),
		("Mãn", "Man (Full)", 1, "cầu tài, cúng tế, mở kho", "seeking wealth, offerings, opening storage", "kiện tụng, nhậm chức", "lawsuits, taking office"),
		("Bình", "Binh (Balance)", 0, "sửa đường, trát tường, việc thường ngày", "road repair, plastering, routine work", "đào đất, khai trương lớn", "digging, big openings"),
		("Định", "Dinh (Stable)", 1, "cưới hỏi, hội họp, ký kết, nhập học", "weddings, meetings, contracts, enrolment", "kiện tụng, đi xa", "lawsuits, long trips"),
		("Chấp", "Chap (Hold)", 0, "xây đắp, trồng cây, nhận người làm", "building, planting, hiring", "xuất hành, chuyển nhà, mở kho", "travel, moving house, opening storage"),
		("Phá", "Pha (Break)", -1, "phá dỡ nhà cũ, chữa bệnh", "demolition, medical care", "cưới hỏi, khai trương, ký kết, xuất hành", "weddings, openings, contracts, travel"),
		("Nguy", "Nguy (Danger)", -1, "cúng lễ, việc nhỏ làm cẩn thận", "offerings, small careful tasks", "leo cao, đi sông nước, việc lớn", "climbing, water travel, big plans"),
		("Thành", "Thanh (Success)", 1, "khai trương, cưới hỏi, nhập trạch, ký kết", "openings, weddings, moving in, contracts", "kiện tụng", "lawsuits"),
		("Thu", "Thu (Receive)", 0, "thu nợ, nhập kho, thu hoạch", "collecting debts, stocking up, harvesting", "an táng, xuất hành, khai trương", "burials, travel, openings"),
		("Khai", "Khai (Open)", 1, "khai trương, động thổ, nhập học, cưới hỏi", "openings, groundbreaking, enrolment, weddings", "an táng, đào huyệt", "burials, digging graves"),
		("Bế", "Be (Close)", -1, "đắp đê, lấp hố, xây tường", "dikes, filling holes, walls", "khai trương, chữa mắt, việc lớn", "openings, eye treatment, big plans")
	};

	private static readonly (string Vi, string En, bool Good)[] Stars = new (string, string, bool)[28]
	{
		("Giác", "Giac", true),
		("Cang", "Cang", false),
		("Đê", "De", false),
		("Phòng", "Phong", true),
		("Tâm", "Tam", false),
		("Vĩ", "Vi", true),
		("Cơ", "Co", true),
		("Đẩu", "Dau", true),
		("Ngưu", "Nguu", false),
		("Nữ", "Nu", false),
		("Hư", "Hu", false),
		("Nguy", "Nguy", false),
		("Thất", "That", true),
		("Bích", "Bich", true),
		("Khuê", "Khue", false),
		("Lâu", "Lau", true),
		("Vị", "Vi (Stomach)", true),
		("Mão", "Mao", false),
		("Tất", "Tat", true),
		("Chủy", "Chuy", false),
		("Sâm", "Sam", true),
		("Tỉnh", "Tinh (Well)", true),
		("Quỷ", "Quy", false),
		("Liễu", "Lieu", false),
		("Tinh", "Tinh (Star)", false),
		("Trương", "Truong", true),
		("Dực", "Duc", false),
		("Chẩn", "Chan", true)
	};

	private static readonly (string Vi, string En)[] Dirs = new (string, string)[8]
	{
		("Bắc", "North"),
		("Đông Bắc", "Northeast"),
		("Đông", "East"),
		("Đông Nam", "Southeast"),
		("Nam", "South"),
		("Tây Nam", "Southwest"),
		("Tây", "West"),
		("Tây Bắc", "Northwest")
	};

	private static readonly int[] HyThan = new int[10] { 1, 7, 5, 4, 3, 1, 7, 5, 4, 3 };

	private static readonly int[] TaiThan = new int[10] { 3, 3, 2, 2, 0, 4, 5, 5, 6, 7 };

	private static readonly (int Day, int Month)[] DuongCong = new (int, int)[13]
	{
		(13, 1),
		(11, 2),
		(9, 3),
		(7, 4),
		(5, 5),
		(3, 6),
		(8, 7),
		(29, 7),
		(27, 8),
		(25, 9),
		(23, 10),
		(21, 11),
		(19, 12)
	};

	private static readonly int[] SatChuChi = new int[12]
	{
		5, 0, 7, 3, 8, 10, 11, 1, 6, 9,
		2, 4
	};

	private static readonly int[] ThuTuChi = new int[12]
	{
		10, 4, 11, 5, 0, 6, 1, 7, 2, 8,
		3, 9
	};

	private static readonly (string Vi, string En, bool Good)[] LucNham = new (string, string, bool)[6]
	{
		("Đại an", "Dai An (Great Peace)", true),
		("Lưu niên", "Luu Nien (Delay)", false),
		("Tốc hỷ", "Toc Hy (Quick Joy)", true),
		("Xích khẩu", "Xich Khau (Quarrel)", false),
		("Tiểu cát", "Tieu Cat (Small Luck)", true),
		("Không vong", "Khong Vong (Void)", false)
	};

	private static readonly (string Vi, string En, bool Good)[] HoangOcs = new (string, string, bool)[6]
	{
		("Nhất cát", "Nhat Cat (Good luck)", true),
		("Nhì nghi", "Nhi Nghi (Favourable)", true),
		("Tam địa sát", "Tam Dia Sat (Earth curse)", false),
		("Tứ tấn tài", "Tu Tan Tai (Wealth)", true),
		("Ngũ thọ tử", "Ngu Tho Tu (Death)", false),
		("Lục hoang ốc", "Luc Hoang Oc (Empty house)", false)
	};

	private static readonly (string Vi, string En, bool Good)[] CuuTrachs = new (string, string, bool)[9]
	{
		("Trạch Lộc", "Trach Loc (Prosperity)", true),
		("Trạch Phúc", "Trach Phuc (Blessing)", true),
		("Trạch Đức", "Trach Duc (Virtue)", true),
		("Trạch Bại", "Trach Bai (Ruin)", false),
		("Trạch Hư", "Trach Hu (Decay)", false),
		("Trạch Khốc", "Trach Khoc (Grief)", false),
		("Trạch Quỷ", "Trach Quy (Ghost)", false),
		("Trạch Tử", "Trach Tu (Death)", false),
		("Trạch Bảo", "Trach Bao (Treasure)", true)
	};

	private static readonly int[] TamTaiStart = new int[4] { 2, 11, 8, 5 };

	private static readonly (string Vi, string En)[] Activities = new (string, string)[7]
	{
		("Cưới hỏi", "Wedding"),
		("Khai trương", "Opening"),
		("Động thổ", "Groundbreaking"),
		("Nhập trạch", "Moving In"),
		("Xuất hành", "Travel"),
		("Ký kết", "Signing Contracts"),
		("An táng", "Burial")
	};

	private static readonly int[][] ActivityTrucs = new int[7][]
	{
		new int[4] { 4, 8, 10, 2 },
		new int[4] { 0, 2, 8, 10 },
		new int[3] { 4, 8, 10 },
		new int[4] { 4, 8, 10, 2 },
		new int[4] { 0, 4, 8, 10 },
		new int[3] { 4, 8, 10 },
		new int[3] { 1, 4, 8 }
	};

	private static readonly string[][] ActivityCodes = new string[7][]
	{
		new string[1] { "嫁娶" },
		new string[1] { "开市" },
		new string[1] { "动土" },
		new string[2] { "入宅", "移徙" },
		new string[1] { "出行" },
		new string[2] { "立券", "交易" },
		new string[1] { "安葬" }
	};

	private static readonly int[] NapAmElement = new int[30]
	{
		0, 3, 2, 4, 0, 3, 1, 4, 0, 2,
		1, 4, 3, 2, 1, 0, 3, 2, 4, 0,
		3, 1, 4, 0, 2, 1, 4, 3, 2, 1
	};

	private static readonly (string Vi, string En)[] Elements = new (string, string)[5]
	{
		("Kim", "Metal"),
		("Thủy", "Water"),
		("Mộc", "Wood"),
		("Hỏa", "Fire"),
		("Thổ", "Earth")
	};

	private static readonly (string Vi, string En, int Element, bool East)[] Trigrams = new (string, string, int, bool)[10]
	{
		default,
		("Khảm", "Kan", 1, true),
		("Khôn", "Kun", 4, false),
		("Chấn", "Zhen", 2, true),
		("Tốn", "Xun", 2, true),
		default,
		("Càn", "Qian", 0, false),
		("Đoài", "Dui", 0, false),
		("Cấn", "Gen", 4, false),
		("Ly", "Li", 3, true)
	};

	private static readonly (int A, int B, int Kind)[] DuNien = new (int, int, int)[28]
	{
		(1, 4, 1),
		(9, 3, 1),
		(6, 7, 1),
		(2, 8, 1),
		(1, 3, 2),
		(9, 4, 2),
		(6, 8, 2),
		(2, 7, 2),
		(1, 9, 3),
		(3, 4, 3),
		(6, 2, 3),
		(8, 7, 3),
		(1, 2, 4),
		(9, 6, 4),
		(3, 7, 4),
		(4, 8, 4),
		(1, 8, 5),
		(9, 7, 5),
		(3, 6, 5),
		(4, 2, 5),
		(1, 6, 6),
		(9, 2, 6),
		(3, 8, 6),
		(4, 7, 6),
		(1, 7, 7),
		(9, 8, 7),
		(3, 2, 7),
		(4, 6, 7)
	};

	private static readonly (string Vi, string En, int Points)[] DuNienNames = new (string, string, int)[8]
	{
		("Phục vị (tốt)", "Stability (good)", 3),
		("Sinh khí (rất tốt)", "Prosperity (very good)", 4),
		("Thiên y (rất tốt)", "Heavenly doctor (very good)", 4),
		("Diên niên (rất tốt)", "Longevity (very good)", 4),
		("Tuyệt mệnh (rất xấu)", "Total loss (very bad)", 0),
		("Ngũ quỷ (xấu)", "Five ghosts (bad)", 0),
		("Lục sát (xấu)", "Six killings (bad)", 1),
		("Họa hại (xấu)", "Mishap (bad)", 1)
	};

	public static int TrucIndex(DateTime solar, LunarDate l)
	{
		int num = HoangLich.ZhiXingIndex(solar);
		if (num >= 0)
		{
			return num;
		}
		int num2 = (l.Month + 1) % 12;
		return ((VietLunarCalendar.DayChiIndex(solar) - num2) % 12 + 12) % 12;
	}

	public static Truc TrucOf(DateTime solar, LunarDate l, bool en = false)
	{
		(string, string, int, string, string, string, string) tuple = Trucs[TrucIndex(solar, l)];
		if (!en)
		{
			return new Truc(tuple.Item1, tuple.Item3, tuple.Item4, tuple.Item6);
		}
		return new Truc(tuple.Item2, tuple.Item3, tuple.Item5, tuple.Item7);
	}

	public static int StarIndex(DateTime solar)
	{
		return (VietLunarCalendar.Jd(solar) + 11) % 28;
	}

	public static (string Name, bool Good) StarOf(DateTime solar, bool en = false)
	{
		(string, string, bool) tuple = Stars[StarIndex(solar)];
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

	public static (string Joy, string Wealth) Directions(DateTime solar, bool en = false)
	{
		int num = VietLunarCalendar.DayCanIndex(solar);
		(string, string) tuple = Dirs[HyThan[num]];
		(string, string) tuple2 = Dirs[TaiThan[num]];
		if (!en)
		{
			return (Joy: tuple.Item1, Wealth: tuple2.Item1);
		}
		return (Joy: tuple.Item2, Wealth: tuple2.Item2);
	}

	public static (List<string> Match, string Clash) Ages(DateTime solar, bool en = false)
	{
		int num = VietLunarCalendar.DayChiIndex(solar);
		return (Match: new List<string>
		{
			VietLunarCalendar.ChiName((num + 4) % 12, en),
			VietLunarCalendar.ChiName((num + 8) % 12, en),
			VietLunarCalendar.ChiName((13 - num) % 12, en)
		}, Clash: VietLunarCalendar.ChiName((num + 6) % 12, en));
	}

	public static bool IsTamNuong(LunarDate l)
	{
		switch (l.Day)
		{
		case 3:
		case 7:
		case 13:
		case 18:
		case 22:
		case 27:
			return true;
		default:
			return false;
		}
	}

	public static bool IsNguyetKy(LunarDate l)
	{
		int day = l.Day;
		if (day == 5 || day == 14 || day == 23)
		{
			return true;
		}
		return false;
	}

	public static bool DuongCongKy(LunarDate l)
	{
		return Array.IndexOf(DuongCong, (l.Day, l.Month)) >= 0;
	}

	public static bool SatChu(DateTime solar, LunarDate l)
	{
		return VietLunarCalendar.DayChiIndex(solar) == SatChuChi[l.Month - 1];
	}

	public static bool ThuTu(DateTime solar, LunarDate l)
	{
		return VietLunarCalendar.DayChiIndex(solar) == ThuTuChi[l.Month - 1];
	}

	public static List<string> BadDayNotes(DateTime solar, LunarDate l, bool en = false)
	{
		List<string> list = new List<string>();
		if (IsTamNuong(l))
		{
			list.Add(en ? "Tam Nuong day" : "Tam nương");
		}
		if (IsNguyetKy(l))
		{
			list.Add(en ? "Nguyet Ky day" : "Nguyệt kỵ");
		}
		if (DuongCongKy(l))
		{
			list.Add(en ? "Duong Cong Ky day" : "Dương công kỵ");
		}
		if (SatChu(solar, l))
		{
			list.Add(en ? "Sat Chu day" : "Sát chủ");
		}
		if (ThuTu(solar, l))
		{
			list.Add(en ? "Thu Tu day" : "Thụ tử");
		}
		return list;
	}

	public static List<(string Chi, int From, int To, string Name, bool Good)> LyThuanPhong(LunarDate l, bool en = false)
	{
		List<(string, int, int, string, bool)> list = new List<(string, int, int, string, bool)>();
		for (int i = 0; i < 12; i++)
		{
			(string, string, bool) tuple = LucNham[(l.Month + l.Day + i + 1 - 3) % 6];
			string item = VietLunarCalendar.ChiName(i, en);
			int item2 = (i * 2 + 23) % 24;
			int item3 = (i * 2 + 1) % 24;
			string item4;
			if (!en)
			{
				(item4, _, _) = tuple;
			}
			else
			{
				item4 = tuple.Item2;
			}
			list.Add((item, item2, item3, item4, tuple.Item3));
		}
		return list;
	}

	public static (string Name, bool Good) CuuTrach(int lunarAge, bool en = false)
	{
		(string, string, bool) tuple = CuuTrachs[(lunarAge % 9 + 9) % 9];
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

	public static AgeInfo AgeReport(int birthYearLunar, int forLunarYear, bool en = false)
	{
		int num = forLunarYear - birthYearLunar + 1;
		int can = VietLunarCalendar.YearCanIndex(birthYearLunar);
		int num2 = VietLunarCalendar.YearChiIndex(birthYearLunar);
		string text = (num % 9) switch
		{
			1 => en ? "Kim Lau Than (self)" : "Kim lâu thân", 
			3 => en ? "Kim Lau The (spouse)" : "Kim lâu thê", 
			6 => en ? "Kim Lau Tu (children)" : "Kim lâu tử", 
			8 => en ? "Kim Lau Luc Suc (livestock)" : "Kim lâu lục súc", 
			_ => null, 
		};
		(string, string, bool) tuple = HoangOcs[(num / 10 + num % 10 + 5) % 6];
		string text2;
		if (!en)
		{
			(text2, _, _) = tuple;
		}
		else
		{
			text2 = tuple.Item2;
		}
		string hoangOc = text2;
		bool item = tuple.Item3;
		int num3 = TamTaiStart[num2 % 4];
		bool flag = (VietLunarCalendar.YearChiIndex(forLunarYear) - num3 + 12) % 12 < 3;
		InlineArray3<string> buffer = default;
		buffer[0] = VietLunarCalendar.ChiName(num3, en);
		buffer[1] = VietLunarCalendar.ChiName((num3 + 1) % 12, en);
		buffer[2] = VietLunarCalendar.ChiName((num3 + 2) % 12, en);
		string tamTaiYears = string.Join(", ", (ReadOnlySpan<string?>)buffer);
		return new AgeInfo(num, VietLunarCalendar.YearName(birthYearLunar, en), VietLunarCalendar.YearAnimal(birthYearLunar, en), VietLunarCalendar.NapAmName(can, num2, en), text, hoangOc, item, flag, tamTaiYears, ((text == null) & item) && !flag, text == null);
	}

	public static int[] BorrowYears(int forLunarYear, int minAge = 20, int maxAge = 70)
	{
		List<int> list = new List<int>();
		for (int i = forLunarYear - maxAge + 1; i <= forLunarYear - minAge + 1; i++)
		{
			if (AgeReport(i, forLunarYear).GoodForBuilding)
			{
				list.Add(i);
			}
		}
		return list.ToArray();
	}

	public static string ActivityName(GoodDayActivity a, bool en = false)
	{
		if (!en)
		{
			return Activities[(int)a].Vi;
		}
		return Activities[(int)a].En;
	}

	public static List<GoodDayResult> FindGoodDays(int year, int month, GoodDayActivity a, int? birthYearLunar, bool en = false)
	{
		List<GoodDayResult> list = new List<GoodDayResult>();
		int num;
		if (birthYearLunar.HasValue)
		{
			int valueOrDefault = birthYearLunar.GetValueOrDefault();
			num = (VietLunarCalendar.YearChiIndex(valueOrDefault) + 6) % 12;
		}
		else
		{
			num = -1;
		}
		int num2 = num;
		DateTime dateTime = new DateTime(year, month, 1);
		while (dateTime.Month == month)
		{
			LunarDate l = VietLunarCalendar.ToLunar(dateTime);
			(string, bool) tuple = VietLunarCalendar.DayGod(dateTime, l, en);
			if (tuple.Item2 && BadDayNotes(dateTime, l).Count <= 0 && VietLunarCalendar.DayChiIndex(dateTime) != num2)
			{
				(IReadOnlyList<string> Yi, IReadOnlyList<string> Ji) tuple2 = HoangLich.Raw(dateTime);
				IReadOnlyList<string> item = tuple2.Yi;
				IReadOnlyList<string> item2 = tuple2.Ji;
				string[] source = ActivityCodes[(int)a];
				if (!source.Any(item2.Contains) && !item.Contains("诸事不宜"))
				{
					bool flag = source.Any(item.Contains);
					if (flag || Array.IndexOf(ActivityTrucs[(int)a], TrucIndex(dateTime, l)) >= 0)
					{
						string name = TrucOf(dateTime, l, en).Name;
						(string, bool) tuple3 = StarOf(dateTime, en);
						string text;
						if (en)
						{
							text = (tuple3.Item2 ? $"Auspicious day ({tuple.Item1}), {name} day, good star {tuple3.Item1}" : $"Auspicious day ({tuple.Item1}), {name} day");
						}
						else
						{
							text = (tuple3.Item2 ? $"Ngày hoàng đạo ({tuple.Item1}), trực {name}, sao tốt {tuple3.Item1}" : ("Ngày hoàng đạo (" + tuple.Item1 + "), trực " + name));
						}
						if (flag)
						{
							text += (en ? (", almanac lists " + ActivityName(a, en: true).ToLowerInvariant()) : (", hoàng lịch ghi nên " + ActivityName(a).ToLowerInvariant()));
						}
						list.Add(new GoodDayResult(dateTime, VietLunarCalendar.LongLunar(l, en), name, tuple3.Item1, tuple3.Item2, VietLunarCalendar.GoodHoursText(dateTime, en), text, (flag ? 2 : 0) + (tuple3.Item2 ? 1 : 0)));
					}
				}
			}
			dateTime = dateTime.AddDays(1.0);
		}
		return list;
	}

	public static int YearElement(int lunarYear)
	{
		int num = VietLunarCalendar.YearCanIndex(lunarYear);
		int num2 = VietLunarCalendar.YearChiIndex(lunarYear);
		return NapAmElement[((6 * num - 5 * num2) % 60 + 60) % 60 / 2];
	}

	public static string ElementName(int e, bool en = false)
	{
		if (!en)
		{
			return Elements[e].Vi;
		}
		return Elements[e].En;
	}

	public static CoupleInfo Couple(int yearA, int yearB, bool en = false)
	{
		List<CoupleItem> list = new List<CoupleItem>();
		int num = YearElement(yearA);
		int num2 = YearElement(yearB);
		int num3;
		string verdict;
		if ((num + 1) % 5 == num2 || (num2 + 1) % 5 == num)
		{
			num3 = 4;
			verdict = (en ? "generating (very good)" : "tương sinh (rất tốt)");
		}
		else if (num == num2)
		{
			num3 = 2;
			verdict = (en ? "same element (fair)" : "bình hòa (khá)");
		}
		else
		{
			num3 = 0;
			verdict = (en ? "conflicting (bad)" : "tương khắc (xấu)");
		}
		list.Add(new CoupleItem(en ? ("Element " + ElementName(num, en: true) + " – " + ElementName(num2, en: true)) : ("Mệnh " + ElementName(num) + " – " + ElementName(num2)), verdict, num3));
		int num4 = VietLunarCalendar.YearChiIndex(yearA);
		int num5 = VietLunarCalendar.YearChiIndex(yearB);
		int num6 = (num5 - num4 + 12) % 12;
		int num7;
		string verdict2;
		if (num6 == 4 || num6 == 8)
		{
			num7 = 4;
			verdict2 = (en ? "triple harmony (very good)" : "tam hợp (rất tốt)");
		}
		else if ((num4 + num5) % 12 == 1)
		{
			num7 = 4;
			verdict2 = (en ? "six harmony (very good)" : "lục hợp (rất tốt)");
		}
		else
		{
			switch (num6)
			{
			case 6:
				num7 = 0;
				verdict2 = (en ? "direct clash (bad)" : "lục xung (xấu)");
				break;
			case 3:
			case 9:
				num7 = 1;
				verdict2 = (en ? "four-way clash (not good)" : "tứ hành xung (không tốt)");
				break;
			case 0:
				num7 = 2;
				verdict2 = (en ? "same sign (fair)" : "cùng tuổi (khá)");
				break;
			default:
				num7 = 2;
				verdict2 = (en ? "neutral" : "bình thường");
				break;
			}
		}
		list.Add(new CoupleItem(en ? ("Branch " + VietLunarCalendar.ChiName(num4, en: true) + " – " + VietLunarCalendar.ChiName(num5, en: true)) : ("Chi " + VietLunarCalendar.ChiName(num4) + " – " + VietLunarCalendar.ChiName(num5)), verdict2, num7));
		int num8 = VietLunarCalendar.YearCanIndex(yearA);
		int num9 = (VietLunarCalendar.YearCanIndex(yearB) - num8 + 10) % 10;
		int num10;
		switch (num9)
		{
		default:
			num10 = 1;
			break;
		case 4:
		case 6:
			num10 = 0;
			break;
		case 5:
			num10 = 2;
			break;
		}
		int num11 = num10;
		string verdict3;
		if (num9 != 5)
		{
			if (num11 != 0)
			{
				verdict3 = (en ? "neutral" : "bình thường");
			}
			else
			{
				verdict3 = (en ? "clashing (bad)" : "tương xung (xấu)");
			}
		}
		else
		{
			verdict3 = (en ? "harmonious (good)" : "tương hợp (tốt)");
		}
		list.Add(new CoupleItem(en ? ("Stem " + sName(yearA) + " – " + sName(yearB)) : ("Can " + sName(yearA) + " – " + sName(yearB)), verdict3, num11));
		int num12 = num3 + num7 + num11;
		string summary;
		if (num12 < 8)
		{
			if (num12 < 6)
			{
				if (num12 < 4)
				{
					summary = (en ? "Not compatible (folk remedies exist)" : "Không hợp (dân gian có cách hóa giải)");
				}
				else
				{
					summary = (en ? "Average" : "Trung bình");
				}
			}
			else
			{
				summary = (en ? "Compatible" : "Hợp");
			}
		}
		else
		{
			summary = (en ? "Very compatible" : "Rất hợp");
		}
		return new CoupleInfo(VietLunarCalendar.YearName(yearA, en), VietLunarCalendar.YearName(yearB, en), list, num12, summary);
		string sName(int y)
		{
			return VietLunarCalendar.YearName(y, en).Split(' ')[0];
		}
	}

	public static int CungPhi(int lunarYear, bool male)
	{
		int num = (lunarYear % 9 + 9) % 9;
		int num2 = (male ? ((11 - num) % 9) : ((num + 4) % 9));
		if (num2 == 0)
		{
			num2 = 9;
		}
		if (num2 == 5)
		{
			num2 = (male ? 2 : 8);
		}
		return num2;
	}

	public static string CungName(int n, bool en = false)
	{
		if (!en)
		{
			return Trigrams[n].Vi;
		}
		return Trigrams[n].En;
	}

	public static int CungElement(int n)
	{
		return Trigrams[n].Element;
	}

	public static bool CungEast(int n)
	{
		return Trigrams[n].East;
	}

	public static int DuNienKind(int a, int b)
	{
		if (a == b)
		{
			return 0;
		}
		(int, int, int)[] duNien = DuNien;
		for (int i = 0; i < duNien.Length; i++)
		{
			(int, int, int) tuple = duNien[i];
			if ((tuple.Item1 == a && tuple.Item2 == b) || (tuple.Item1 == b && tuple.Item2 == a))
			{
				return tuple.Item3;
			}
		}
		return 0;
	}

	public static PersonInfo Person(DateTime birth, bool male, bool en = false)
	{
		int year = VietLunarCalendar.ToLunar(birth.Date).Year;
		return new PersonInfo(year, VietLunarCalendar.YearName(year, en), YearElement(year), CungPhi(year, male));
	}

	public static CoupleFull CoupleByBirth(DateTime maleBirth, DateTime femaleBirth, bool en = false)
	{
		PersonInfo personInfo = Person(maleBirth, male: true, en);
		PersonInfo personInfo2 = Person(femaleBirth, male: false, en);
		List<CoupleItem> list = new List<CoupleItem>(Couple(personInfo.LunarYear, personInfo2.LunarYear, en).Items);
		int num = DuNienKind(personInfo.Cung, personInfo2.Cung);
		list.Add(new CoupleItem(en ? ("Life palace " + CungName(personInfo.Cung, en: true) + " – " + CungName(personInfo2.Cung, en: true)) : ("Cung " + CungName(personInfo.Cung) + " – " + CungName(personInfo2.Cung)), en ? DuNienNames[num].En : DuNienNames[num].Vi, DuNienNames[num].Points));
		int num2 = CungElement(personInfo.Cung);
		int num3 = CungElement(personInfo2.Cung);
		int points;
		string verdict;
		if ((num2 + 1) % 5 == num3 || (num3 + 1) % 5 == num2)
		{
			points = 2;
			verdict = (en ? "generating (good)" : "tương sinh (tốt)");
		}
		else if (num2 == num3)
		{
			points = 1;
			verdict = (en ? "same element (fair)" : "bình hòa (khá)");
		}
		else
		{
			points = 0;
			verdict = (en ? "conflicting (bad)" : "tương khắc (xấu)");
		}
		list.Add(new CoupleItem(en ? ("Palace element " + ElementName(num2, en: true) + " – " + ElementName(num3, en: true)) : ("Thiên mệnh " + ElementName(num2) + " – " + ElementName(num3)), verdict, points));
		int num4 = (int)Math.Round((double)list.Sum((CoupleItem i) => i.Points) * 10.0 / 16.0, MidpointRounding.AwayFromZero);
		string summary;
		if (num4 < 8)
		{
			if (num4 < 6)
			{
				if (num4 < 4)
				{
					summary = (en ? "Not compatible (folk remedies exist)" : "Không hợp (dân gian có cách hóa giải)");
				}
				else
				{
					summary = (en ? "Average" : "Trung bình");
				}
			}
			else
			{
				summary = (en ? "Compatible" : "Hợp");
			}
		}
		else
		{
			summary = (en ? "Very compatible" : "Rất hợp");
		}
		return new CoupleFull(personInfo, personInfo2, list, num4, summary);
	}
}
