using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services;

public static class LunarExtras
{
	private static readonly Dictionary<string, (string Vi, string En)> Short = new Dictionary<string, (string, string)>
	{
		["Ngày thành lập Quân đội Nhân dân Việt Nam"] = ("Ngày Quân đội Nhân dân", "People's Army Day"),
		["Ngày thành lập Đảng Cộng sản Việt Nam"] = ("Ngày thành lập Đảng", "Party Founding Day"),
		["Ngày thành lập Đoàn TNCS Hồ Chí Minh"] = ("Ngày thành lập Đoàn", "Youth Union Day"),
		["Ngày Báo chí Cách mạng Việt Nam"] = ("Ngày Báo chí Việt Nam", "Press Day"),
		["Ngày sinh Chủ tịch Hồ Chí Minh"] = ("Sinh nhật Bác Hồ", "Ho Chi Minh's Birthday"),
		["Rằm tháng Giêng (Tết Nguyên Tiêu)"] = ("Rằm tháng Giêng", "Lantern Festival"),
		["Ngày Giải phóng miền Nam"] = ("Giải phóng miền Nam", "Reunification Day"),
		["Ngày Thương binh Liệt sĩ"] = ("Thương binh Liệt sĩ", "Martyrs' Day")
	};

	private static readonly (string EatVi, string LiveVi, string EatEn, string LiveEn)[] Seasonal = new (string, string, string, string)[24]
	{
		("Rau xanh, đậu, cá; bớt đồ chiên rán.", "Ngủ sớm dậy sớm, đi bộ nhẹ buổi sáng.", "Greens, beans, fish; less fried food.", "Early to bed, early to rise, light morning walks."),
		("Ăn thanh đạm, nhiều rau mầm, trái cây.", "Dọn dẹp, phơi nắng sớm, giữ ấm khi trời ẩm.", "Light meals, sprouts and fruit.", "Tidy up, get early sun, keep warm in damp weather."),
		("Ý dĩ, đậu đỏ giúp bớt ẩm; hạn chế đồ ngọt.", "Giữ nhà khô thoáng, tránh ngồi lâu chỗ ẩm.", "Barley and red beans against damp; limit sweets.", "Keep the house dry and airy; avoid sitting in damp spots."),
		("Uống đủ nước, ăn rau má, bí xanh.", "Ngủ trưa ngắn, tránh nắng gắt 11–15 giờ.", "Drink enough water; pennywort, winter melon.", "Short naps; avoid harsh sun 11 am–3 pm."),
		("Canh chua, rau đắng, dưa hấu vừa phải.", "Tập nhẹ sáng sớm, mặc đồ thoáng.", "Sour soups, bitter greens, some watermelon.", "Light exercise at dawn; wear airy clothes."),
		("Ăn nhạt, nhiều rau; bổ sung điện giải khi ra mồ hôi.", "Giữ phòng thoáng, ngủ đủ giấc.", "Less salt, more greens; electrolytes when sweating.", "Ventilate rooms; get enough sleep."),
		("Chè đậu xanh, nước sắn, trái cây mát.", "Hạn chế ra nắng trưa; nghỉ ngơi xen kẽ.", "Mung bean soup, cooling fruit.", "Limit midday sun; take regular breaks."),
		("Uống nước thường xuyên, ăn cháo loãng khi mệt.", "Tránh máy lạnh quá lạnh, chênh nhiệt lớn.", "Drink often; thin porridge when tired.", "Avoid very cold air-con and big temperature swings."),
		("Thực phẩm mát, ít dầu mỡ, ít rượu bia.", "Nghỉ trưa, tránh vận động mạnh lúc nóng nhất.", "Cooling food, less grease and alcohol.", "Rest at noon; no heavy exercise at peak heat."),
		("Lê, mật ong, củ sen giúp nhuận phổi.", "Đi ngủ sớm hơn, giữ ấm cổ họng buổi tối.", "Pear, honey, lotus root for the lungs.", "Sleep a bit earlier; keep the throat warm at night."),
		("Bớt cay nóng, thêm rau củ, khoai.", "Tập hít thở sâu, đi bộ chiều mát.", "Less spicy food, more vegetables and sweet potato.", "Deep breathing; evening walks."),
		("Ăn ấm, uống nước ấm; hạn chế đồ lạnh.", "Mặc thêm áo sáng sớm, giữ ấm chân.", "Warm food and drinks; fewer cold items.", "Add a layer at dawn; keep feet warm."),
		("Ngũ cốc, hạt, bí đỏ; ăn đủ bữa.", "Ngủ sớm dậy sớm, giữ tinh thần thư thái.", "Grains, nuts, pumpkin; regular meals.", "Early to bed and rise; stay calm."),
		("Canh nóng, gừng nhẹ; giữ ấm bụng.", "Giữ ấm cổ, ngực khi ra ngoài sáng sớm.", "Hot soups, a little ginger; keep the belly warm.", "Keep neck and chest warm early in the day."),
		("Bổ sung đạm vừa phải, khoai, củ cải.", "Dưỡng da, uống đủ nước vì hanh khô.", "Moderate protein, sweet potato, radish.", "Moisturise and drink water in dry air."),
		("Ăn ấm nóng, thêm thịt nạc, đậu.", "Ngủ đủ, tập nhẹ trong nhà khi lạnh.", "Warm food, lean meat, beans.", "Sleep well; light indoor exercise when cold."),
		("Súp nóng, gừng, hành; bớt đồ sống lạnh.", "Giữ ấm đầu, cổ, chân; tránh gió lạnh.", "Hot soup, ginger, scallion; fewer raw cold foods.", "Keep head, neck and feet warm; avoid cold wind."),
		("Ăn ấm, đủ chất; uống nước ấm.", "Khởi động kỹ trước khi tập; ngủ sớm.", "Warm, nourishing food; warm drinks.", "Warm up well before exercise; sleep early."),
		("Bữa ăn ấm, thêm ngũ cốc nguyên hạt.", "Nghỉ ngơi nhiều, tránh thức khuya.", "Warm meals, whole grains.", "Rest more; avoid late nights."),
		("Canh xương, gừng, quế vừa phải.", "Giữ ấm khi ra ngoài; ngâm chân nước ấm.", "Bone broth, some ginger and cinnamon.", "Bundle up outdoors; warm foot soaks."),
		("Ăn nóng, đủ năng lượng; hạn chế rượu.", "Giữ ấm tối đa, cẩn thận rét đậm với người già.", "Hot, filling food; limit alcohol.", "Stay warm; take extra care of the elderly in deep cold."),
		("Rau xuân, hẹ, giá; ăn nhẹ sau Tết.", "Vận động lại từ từ, ngủ đúng giờ.", "Spring greens, chives, sprouts; light meals after Tet.", "Ease back into exercise; keep regular sleep."),
		("Ăn ấm, bớt ngọt béo; uống trà gừng.", "Giữ ấm khi mưa phùn, phòng cảm cúm.", "Warm food, fewer sweets and fats; ginger tea.", "Stay warm in drizzle; guard against flu."),
		("Rau xanh, trái cây giàu vitamin C.", "Mở cửa thoáng khi trời khô, tập thể dục đều.", "Greens and vitamin C fruit.", "Air the house on dry days; exercise regularly.")
	};

	private static string L(bool en, string vi, string e)
	{
		if (!en)
		{
			return vi;
		}
		return e;
	}

	public static List<LunarCountdownCard> Cards(DateTime from, LunarReminderData mine, bool en)
	{
		from = from.Date;
		List<LunarCountdownCard> list = new List<LunarCountdownCard>();
		DateTime dateTime = new DateTime(from.Year + 1, 1, 1);
		list.Add(new LunarCountdownCard(L(en, "Tết Dương lịch", "New Year's Day"), L(en, "Tết Dương lịch", "New Year's Day"), dateTime, (dateTime - from).Days, Mine: false, "\ud83c\udf86"));
		int year = VietLunarCalendar.ToLunar(from).Year;
		DateTime dateTime2 = VietLunarCalendar.TetOf(year);
		if (dateTime2 <= from)
		{
			dateTime2 = VietLunarCalendar.TetOf(year + 1);
		}
		string text = VietLunarCalendar.YearName(VietLunarCalendar.ToLunar(dateTime2).Year, en);
		list.Add(new LunarCountdownCard(L(en, "Tết Âm lịch", "Lunar New Year"), L(en, "Tết " + text, "Tet " + text), dateTime2, (dateTime2 - from).Days, Mine: false, "\ud83c\udfee"));
		DateTime dateTime3 = from.AddDays(1.0);
		while (dateTime3 <= from.AddDays(400.0))
		{
			VietHoliday vietHoliday = null;
			foreach (VietHoliday item in VietLunarCalendar.Holidays(dateTime3))
			{
				bool num = !item.Lunar && item.Day == 1 && item.Month == 1;
				bool flag = item.Lunar && item.Month == 1 && item.Day <= 4;
				bool flag2 = item.Lunar && item.Month == 12 && item.Day >= 29;
				if (!num && !flag && !flag2)
				{
					vietHoliday = item;
					break;
				}
			}
			if (vietHoliday != null)
			{
				list.Add(new LunarCountdownCard(L(en, "Ngày lễ gần nhất", "Next holiday"), ShortName(vietHoliday, en), dateTime3, (dateTime3 - from).Days, Mine: false, vietHoliday.Lunar ? "\ud83e\udeb7" : "\ud83c\udf89"));
				break;
			}
			dateTime3 = dateTime3.AddDays(1.0);
		}
		(LunarReminder, DateTime)? tuple = LunarReminderLogic.Next(mine, from.AddDays(1.0), 400);
		if (tuple.HasValue)
		{
			list.Add(new LunarCountdownCard(L(en, "Nhắc nhở sắp tới", "Next reminder"), tuple.Value.Item1.Title, tuple.Value.Item2, (tuple.Value.Item2 - from).Days, Mine: true, LunarReminderLogic.KindIcon(tuple.Value.Item1.Kind)));
		}
		return list;
	}

	public static string ShortName(VietHoliday h, bool en)
	{
		if (!Short.TryGetValue(h.Vi, out (string, string) value))
		{
			if (!en)
			{
				return h.Vi;
			}
			return h.En;
		}
		if (!en)
		{
			return value.Item1;
		}
		return value.Item2;
	}

	public static (string Eat, string Live) Seasonal24(int termIndex, bool en)
	{
		(string, string, string, string) tuple = Seasonal[(termIndex % 24 + 24) % 24];
		if (!en)
		{
			return (Eat: tuple.Item1, Live: tuple.Item2);
		}
		return (Eat: tuple.Item3, Live: tuple.Item4);
	}

	public static string Zodiac(DateTime d, bool en)
	{
		int num = d.Month * 100 + d.Day;
		(int, string, string)[] array = new (int, string, string)[12]
		{
			(120, "Bảo Bình", "Aquarius"),
			(219, "Song Ngư", "Pisces"),
			(321, "Bạch Dương", "Aries"),
			(420, "Kim Ngưu", "Taurus"),
			(521, "Song Tử", "Gemini"),
			(621, "Cự Giải", "Cancer"),
			(723, "Sư Tử", "Leo"),
			(823, "Xử Nữ", "Virgo"),
			(923, "Thiên Bình", "Libra"),
			(1023, "Thiên Yết", "Scorpio"),
			(1122, "Nhân Mã", "Sagittarius"),
			(1222, "Ma Kết", "Capricorn")
		};
		(int, string, string) tuple = array[11];
		(int, string, string)[] array2 = array;
		for (int i = 0; i < array2.Length; i++)
		{
			(int, string, string) tuple2 = array2[i];
			if (num >= tuple2.Item1)
			{
				tuple = tuple2;
			}
		}
		if (!en)
		{
			return tuple.Item2;
		}
		return tuple.Item3;
	}
}
