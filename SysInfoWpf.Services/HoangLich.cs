using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Lunar;

namespace SysInfoWpf.Services;

public static class HoangLich
{
	public sealed record DayAlmanac(IReadOnlyList<string> Good, IReadOnlyList<string> Avoid, IReadOnlyList<string> GoodGods, IReadOnlyList<string> BadGods, string PengZu, string ShaDirection);

	private static readonly Dictionary<string, (string Vi, string En)> Acts = new Dictionary<string, (string, string)>
	{
		["祭祀"] = ("Cúng tế", "Worship"),
		["安葬"] = ("An táng", "Burial"),
		["嫁娶"] = ("Cưới hỏi", "Wedding"),
		["出行"] = ("Xuất hành", "Travel"),
		["祈福"] = ("Cầu phúc", "Pray for blessings"),
		["动土"] = ("Động thổ", "Groundbreaking"),
		["安床"] = ("Kê giường", "Set up a bed"),
		["开光"] = ("Khai quang (an vị tượng)", "Consecrate statues"),
		["纳采"] = ("Ăn hỏi", "Betrothal gifts"),
		["入殓"] = ("Nhập liệm", "Encoffining"),
		["移徙"] = ("Chuyển chỗ ở", "Relocate"),
		["破土"] = ("Phá thổ (đào huyệt)", "Break ground for a grave"),
		["解除"] = ("Giải trừ (tẩy uế)", "Cleansing rites"),
		["入宅"] = ("Nhập trạch", "Move into a new home"),
		["修造"] = ("Sửa chữa / xây dựng", "Repair and build"),
		["馀事勿取"] = ("Việc khác không nên làm", "Avoid anything else"),
		["开市"] = ("Khai trương", "Open a business"),
		["移柩"] = ("Di quan", "Move a coffin"),
		["订盟"] = ("Đính ước", "Engagement"),
		["立券"] = ("Ký kết giấy tờ", "Sign contracts"),
		["拆卸"] = ("Tháo dỡ nhà", "Demolish"),
		["交易"] = ("Mua bán", "Trade"),
		["求嗣"] = ("Cầu con", "Pray for children"),
		["启钻"] = ("Cải táng (bốc mộ)", "Exhume for reburial"),
		["会亲友"] = ("Gặp họ hàng / bạn bè", "Meet relatives and friends"),
		["除服"] = ("Mãn tang", "End mourning"),
		["成服"] = ("Mặc tang phục", "Wear mourning clothes"),
		["出火"] = ("Dời bếp / bàn thờ", "Move the stove or altar"),
		["上梁"] = ("Cất nóc", "Raise the ridge beam"),
		["栽种"] = ("Trồng cây", "Planting"),
		["纳畜"] = ("Mua gia súc", "Acquire livestock"),
		["沐浴"] = ("Tắm gội", "Bathing"),
		["冠笄"] = ("Lễ trưởng thành", "Coming-of-age rite"),
		["纳财"] = ("Thu tiền", "Receive money"),
		["起基"] = ("Đổ móng", "Lay foundations"),
		["进人口"] = ("Nhận người vào nhà", "Take in family members"),
		["裁衣"] = ("Cắt may áo", "Tailor clothes"),
		["斋醮"] = ("Lập đàn cúng chay", "Fasting rites"),
		["牧养"] = ("Chăn nuôi", "Raise livestock"),
		["安门"] = ("Lắp cửa", "Install doors"),
		["扫舍"] = ("Quét dọn nhà", "Clean the house"),
		["结网"] = ("Đan lưới", "Weave nets"),
		["竖柱"] = ("Dựng cột", "Erect pillars"),
		["理发"] = ("Cắt tóc", "Haircut"),
		["治病"] = ("Chữa bệnh", "Medical treatment"),
		["塑绘"] = ("Đắp tượng / vẽ tranh", "Sculpt and paint"),
		["挂匾"] = ("Treo biển hiệu", "Hang signboards"),
		["坏垣"] = ("Phá tường", "Knock down walls"),
		["作灶"] = ("Làm bếp", "Build a stove"),
		["谢土"] = ("Lễ tạ đất", "Thank the earth god"),
		["立碑"] = ("Dựng bia", "Erect a tombstone"),
		["安机械"] = ("Lắp máy móc", "Install machinery"),
		["破屋"] = ("Phá nhà cũ", "Tear down a house"),
		["安香"] = ("Đặt bàn thờ", "Set up an altar"),
		["伐木"] = ("Chặt cây", "Fell trees"),
		["捕捉"] = ("Săn bắt", "Catch pests and animals"),
		["塞穴"] = ("Lấp hang hốc", "Seal holes"),
		["造畜稠"] = ("Làm chuồng trại", "Build animal pens"),
		["畋猎"] = ("Đi săn", "Hunting"),
		["开池"] = ("Đào ao", "Dig ponds"),
		["盖屋"] = ("Lợp nhà", "Roof a house"),
		["求医"] = ("Đi khám bệnh", "See a doctor"),
		["平治道涂"] = ("Sửa đường", "Repair roads"),
		["修坟"] = ("Sửa mộ", "Repair graves"),
		["经络"] = ("Dệt vải", "Weaving"),
		["放水"] = ("Tháo nước", "Drain water"),
		["合帐"] = ("Treo màn", "Hang bed curtains"),
		["修饰垣墙"] = ("Sửa sang tường rào", "Renovate walls"),
		["补垣"] = ("Vá tường", "Patch walls"),
		["掘井"] = ("Đào giếng", "Dig wells"),
		["定磉"] = ("Đặt chân cột", "Set pillar bases"),
		["入学"] = ("Nhập học", "Start school"),
		["教牛马"] = ("Luyện trâu ngựa", "Train cattle and horses"),
		["作梁"] = ("Làm xà nhà", "Make beams"),
		["造车器"] = ("Đóng xe cộ", "Build vehicles"),
		["造仓"] = ("Làm kho", "Build storehouses"),
		["取渔"] = ("Đánh cá", "Fishing"),
		["整手足甲"] = ("Cắt móng tay chân", "Trim nails"),
		["开厕"] = ("Làm nhà vệ sinh", "Build a toilet"),
		["赴任"] = ("Nhậm chức", "Take office"),
		["开生坟"] = ("Xây sinh phần", "Build a tomb in advance"),
		["置产"] = ("Mua nhà đất", "Buy property"),
		["架马"] = ("Dựng giàn giáo", "Set up scaffolding"),
		["开仓"] = ("Mở kho", "Open storehouses"),
		["开柱眼"] = ("Đục lỗ cột", "Drill pillar holes"),
		["造庙"] = ("Xây đền chùa", "Build temples"),
		["安碓磑"] = ("Đặt cối xay", "Install mills"),
		["筑堤"] = ("Đắp đê", "Build dikes"),
		["合寿木"] = ("Đóng thọ mộc", "Make a coffin in advance"),
		["合脊"] = ("Lợp nóc", "Close the roof ridge"),
		["造船"] = ("Đóng thuyền", "Build boats"),
		["雕刻"] = ("Chạm khắc", "Carving"),
		["出货财"] = ("Xuất hàng / chi tiền", "Ship goods / pay out"),
		["普渡"] = ("Cúng cô hồn", "Rite for wandering souls"),
		["诸事不宜"] = ("Mọi việc đều không nên", "Nothing is advisable"),
		["针灸"] = ("Châm cứu", "Acupuncture"),
		["断蚁"] = ("Diệt mối", "Exterminate termites"),
		["习艺"] = ("Học nghề", "Learn a craft"),
		["纳婿"] = ("Đón rể", "Take in a son-in-law"),
		["造桥"] = ("Làm cầu", "Build bridges"),
		["开渠"] = ("Đào mương", "Dig channels"),
		["酬神"] = ("Lễ tạ thần", "Thank the gods"),
		["问名"] = ("Dạm ngõ", "Marriage inquiry"),
		["割蜜"] = ("Lấy mật ong", "Harvest honey"),
		["归岫"] = ("Quy ẩn", "Retreat to seclusion"),
		["分居"] = ("Ra ở riêng", "Move out"),
		["修门"] = ("Sửa cửa", "Repair doors"),
		["雇佣"] = ("Thuê người làm", "Hire workers"),
		["归宁"] = ("Về thăm nhà ngoại", "Visit the bride's family"),
		["行丧"] = ("Đưa tang", "Hold a funeral"),
		["探病"] = ("Thăm người ốm", "Visit the sick"),
		["词讼"] = ("Kiện tụng", "Lawsuits"),
		["乘船"] = ("Đi thuyền", "Travel by boat")
	};

	private static readonly Dictionary<string, (string Vi, string En)> Gods = new Dictionary<string, (string, string)>
	{
		["天恩"] = ("Thiên ân", "Thien an"),
		["鸣吠"] = ("Minh phệ", "Minh phe"),
		["母仓"] = ("Mẫu thương", "Mau thuong"),
		["不将"] = ("Bất tương", "Bat tuong"),
		["四相"] = ("Tứ tướng", "Tu tuong"),
		["鸣吠对"] = ("Minh phệ đối", "Minh phe doi"),
		["五合"] = ("Ngũ hợp", "Ngu hop"),
		["三合"] = ("Tam hợp", "Tam hop"),
		["除神"] = ("Trừ thần", "Tru than"),
		["月德"] = ("Nguyệt đức", "Nguyet duc"),
		["月空"] = ("Nguyệt không", "Nguyet khong"),
		["月德合"] = ("Nguyệt đức hợp", "Nguyet duc hop"),
		["月恩"] = ("Nguyệt ân", "Nguyet an"),
		["时阴"] = ("Thời âm", "Thoi am"),
		["五富"] = ("Ngũ phú", "Ngu phu"),
		["六合"] = ("Lục hợp", "Luc hop"),
		["阴德"] = ("Âm đức", "Am duc"),
		["金匮"] = ("Kim quỹ", "Kim quy"),
		["相日"] = ("Tướng nhật", "Tuong nhat"),
		["生气"] = ("Sinh khí", "Sinh khi"),
		["圣心"] = ("Thánh tâm", "Thanh tam"),
		["宝光"] = ("Bảo quang", "Bao quang"),
		["要安"] = ("Yếu an", "Yeu an"),
		["福德"] = ("Phúc đức", "Phuc duc"),
		["驿马"] = ("Dịch mã", "Dich ma"),
		["天后"] = ("Thiên hậu", "Thien hau"),
		["天喜"] = ("Thiên hỷ", "Thien hy"),
		["天医"] = ("Thiên y", "Thien y"),
		["明堂"] = ("Minh đường", "Minh duong"),
		["官日"] = ("Quan nhật", "Quan nhat"),
		["敬安"] = ("Kính an", "Kinh an"),
		["天马"] = ("Thiên mã", "Thien ma"),
		["临日"] = ("Lâm nhật", "Lam nhat"),
		["王日"] = ("Vương nhật", "Vuong nhat"),
		["吉期"] = ("Cát kỳ", "Cat ky"),
		["六仪"] = ("Lục nghi", "Luc nghi"),
		["续世"] = ("Tục thế", "Tuc the"),
		["青龙"] = ("Thanh long", "Thanh long"),
		["民日"] = ("Dân nhật", "Dan nhat"),
		["阳德"] = ("Dương đức", "Duong duc"),
		["益后"] = ("Ích hậu", "Ich hau"),
		["金堂"] = ("Kim đường", "Kim duong"),
		["司命"] = ("Tư mệnh", "Tu menh"),
		["普护"] = ("Phổ hộ", "Pho ho"),
		["玉宇"] = ("Ngọc vũ", "Ngoc vu"),
		["守日"] = ("Thủ nhật", "Thu nhat"),
		["解神"] = ("Giải thần", "Giai than"),
		["时德"] = ("Thời đức", "Thoi duc"),
		["天仓"] = ("Thiên thương", "Thien thuong"),
		["福生"] = ("Phúc sinh", "Phuc sinh"),
		["时阳"] = ("Thời dương", "Thoi duong"),
		["天巫"] = ("Thiên vu", "Thien vu"),
		["玉堂"] = ("Ngọc đường", "Ngoc duong"),
		["天德"] = ("Thiên đức", "Thien duc"),
		["天德合"] = ("Thiên đức hợp", "Thien duc hop"),
		["天愿"] = ("Thiên nguyện", "Thien nguyen"),
		["天赦"] = ("Thiên xá", "Thien xa"),
		["天符"] = ("Thiên phù", "Thien phu"),
		["阴神"] = ("Âm thần", "Am than"),
		["解除"] = ("Giải trừ", "Giai tru"),
		["五虚"] = ("Ngũ hư", "Ngu hu"),
		["五离"] = ("Ngũ ly", "Ngu ly"),
		["重日"] = ("Trùng nhật", "Trung nhat"),
		["复日"] = ("Phục nhật", "Phuc nhat"),
		["河魁"] = ("Hà khôi", "Ha khoi"),
		["劫煞"] = ("Kiếp sát", "Kiep sat"),
		["白虎"] = ("Bạch hổ", "Bach ho"),
		["土符"] = ("Thổ phù", "Tho phu"),
		["致死"] = ("Trí tử", "Tri tu"),
		["小耗"] = ("Tiểu hao", "Tieu hao"),
		["游祸"] = ("Du họa", "Du hoa"),
		["天贼"] = ("Thiên tặc", "Thien tac"),
		["血支"] = ("Huyết chi", "Huyet chi"),
		["往亡"] = ("Vãng vong", "Vang vong"),
		["月建"] = ("Nguyệt kiến", "Nguyet kien"),
		["大时"] = ("Đại thời", "Dai thoi"),
		["大败"] = ("Đại bại", "Dai bai"),
		["咸池"] = ("Hàm trì", "Ham tri"),
		["天牢"] = ("Thiên lao", "Thien lao"),
		["月破"] = ("Nguyệt phá", "Nguyet pha"),
		["大耗"] = ("Đại hao", "Dai hao"),
		["九坎"] = ("Cửu khảm", "Cuu kham"),
		["九焦"] = ("Cửu tiêu", "Cuu tieu"),
		["死神"] = ("Tử thần", "Tu than"),
		["月害"] = ("Nguyệt hại", "Nguyet hai"),
		["天罡"] = ("Thiên cương", "Thien cuong"),
		["厌对"] = ("Yếm đối", "Yem doi"),
		["招摇"] = ("Chiêu dao", "Chieu dao"),
		["月厌"] = ("Nguyệt yếm", "Nguyet yem"),
		["元武"] = ("Huyền vũ", "Huyen vu"),
		["玄武"] = ("Huyền vũ", "Huyen vu"),
		["月煞"] = ("Nguyệt sát", "Nguyet sat"),
		["死气"] = ("Tử khí", "Tu khi"),
		["小时"] = ("Tiểu thời", "Tieu thoi"),
		["九空"] = ("Cửu không", "Cuu khong"),
		["天吏"] = ("Thiên lại", "Thien lai"),
		["天刑"] = ("Thiên hình", "Thien hinh"),
		["勾陈"] = ("Câu trần", "Cau tran"),
		["大煞"] = ("Đại sát", "Dai sat"),
		["八专"] = ("Bát chuyên", "Bat chuyen"),
		["朱雀"] = ("Chu tước", "Chu tuoc"),
		["归忌"] = ("Quy kỵ", "Quy ky"),
		["地火"] = ("Địa hỏa", "Dia hoa"),
		["月虚"] = ("Nguyệt hư", "Nguyet hu"),
		["四击"] = ("Tứ kích", "Tu kich"),
		["土府"] = ("Thổ phủ", "Tho phu"),
		["月刑"] = ("Nguyệt hình", "Nguyet hinh"),
		["血忌"] = ("Huyết kỵ", "Huyet ky"),
		["灾煞"] = ("Tai sát", "Tai sat"),
		["天火"] = ("Thiên hỏa", "Thien hoa"),
		["触水龙"] = ("Xúc thủy long", "Xuc thuy long"),
		["地囊"] = ("Địa nang", "Dia nang"),
		["八风"] = ("Bát phong", "Bat phong"),
		["四废"] = ("Tứ phế", "Tu phe"),
		["阳错"] = ("Dương thác", "Duong thac"),
		["阴错"] = ("Âm thác", "Am thac"),
		["四忌"] = ("Tứ kỵ", "Tu ky"),
		["四穷"] = ("Tứ cùng", "Tu cung"),
		["四耗"] = ("Tứ hao", "Tu hao"),
		["五墓"] = ("Ngũ mộ", "Ngu mo"),
		["孤辰"] = ("Cô thần", "Co than"),
		["小会"] = ("Tiểu hội", "Tieu hoi"),
		["大会"] = ("Đại hội", "Dai hoi"),
		["七鸟"] = ("Thất điểu", "That dieu"),
		["九虎"] = ("Cửu hổ", "Cuu ho"),
		["八龙"] = ("Bát long", "Bat long"),
		["六蛇"] = ("Lục xà", "Luc xa"),
		["天狗"] = ("Thiên cẩu", "Thien cau"),
		["了戾"] = ("Liễu lệ", "Lieu le"),
		["逐阵"] = ("Trục trận", "Truc tran"),
		["岁薄"] = ("Tuế bạc", "Tue bac"),
		["行狠"] = ("Hành ngận", "Hanh ngan"),
		["三丧"] = ("Tam tang", "Tam tang"),
		["阴道冲阳"] = ("Âm đạo xung dương", "Am dao xung duong"),
		["阴阳交破"] = ("Âm dương giao phá", "Am duong giao pha"),
		["阴位"] = ("Âm vị", "Am vi"),
		["阴阳击冲"] = ("Âm dương kích xung", "Am duong kich xung"),
		["三阴"] = ("Tam âm", "Tam am"),
		["阴阳俱错"] = ("Âm dương câu thác", "Am duong cau thac"),
		["鬼哭"] = ("Quỷ khốc", "Quy khoc"),
		["绝阴"] = ("Tuyệt âm", "Tuyet am"),
		["纯阳"] = ("Thuần dương", "Thuan duong"),
		["阳错阴冲"] = ("Dương thác âm xung", "Duong thac am xung"),
		["七符"] = ("Thất phù", "That phu"),
		["成日"] = ("Thành nhật", "Thanh nhat"),
		["孤阳"] = ("Cô dương", "Co duong"),
		["单阴"] = ("Đơn âm", "Don am"),
		["阳破阴冲"] = ("Dương phá âm xung", "Duong pha am xung"),
		["四离"] = ("Tứ ly", "Tu ly"),
		["纯阴"] = ("Thuần âm", "Thuan am"),
		["大退"] = ("Đại thoái", "Dai thoai"),
		["绝阳"] = ("Tuyệt dương", "Tuyet duong")
	};

	private static readonly Dictionary<string, (string Vi, string En)> PengZus = new Dictionary<string, (string, string)>
	{
		["甲不开仓财物耗散"] = ("Giáp không mở kho, tiền của hao tán", "Jia: don't open storehouses, wealth drains away"),
		["乙不栽植千株不长"] = ("Ất không trồng cây, ngàn gốc chẳng lên", "Yi: don't plant, nothing will grow"),
		["丙不修灶必见灾殃"] = ("Bính không sửa bếp, ắt gặp tai ương", "Bing: don't repair the stove, disaster follows"),
		["丁不剃头头必生疮"] = ("Đinh không cắt tóc, đầu sinh mụn nhọt", "Ding: don't cut hair, sores appear"),
		["戊不受田田主不祥"] = ("Mậu không nhận ruộng, chủ ruộng chẳng lành", "Wu: don't take land, the owner meets ill luck"),
		["己不破券二比并亡"] = ("Kỷ không phá khế ước, hai bên đều thiệt", "Ji: don't break contracts, both sides lose"),
		["庚不经络织机虚张"] = ("Canh không dệt cửi, khung cửi bỏ không", "Geng: don't weave, the loom sits idle"),
		["辛不合酱主人不尝"] = ("Tân không làm tương, chủ nhà chẳng được nếm", "Xin: don't make sauce, the host won't taste it"),
		["壬不泱水更难提防"] = ("Nhâm không tháo nước, khó bề đề phòng", "Ren: don't release water, it is hard to contain"),
		["癸不词讼理弱敌强"] = ("Quý không kiện tụng, lý yếu địch mạnh", "Gui: no lawsuits, your case is weak and the rival strong"),
		["子不问卜自惹祸殃"] = ("Tý không xem bói, tự rước tai ương", "Zi: don't consult fortune tellers, you invite trouble"),
		["丑不冠带主不还乡"] = ("Sửu không đội mũ cài đai, chủ chẳng về quê", "Chou: no coming-of-age rites, or you won't return home"),
		["寅不祭祀神鬼不尝"] = ("Dần không cúng tế, thần linh chẳng hưởng", "Yin: no worship, the spirits won't accept it"),
		["卯不穿井水泉不香"] = ("Mão không đào giếng, nước chẳng trong lành", "Mao: don't dig wells, the water won't be sweet"),
		["辰不哭泣必主重丧"] = ("Thìn không khóc lóc, kẻo lại có tang", "Chen: don't weep, another mourning may follow"),
		["巳不远行财物伏藏"] = ("Tỵ không đi xa, tiền của mất mát", "Si: don't travel far, wealth is lost"),
		["午不苫盖屋主更张"] = ("Ngọ không lợp nhà, chủ nhà phải đổi dời", "Wu: don't thatch the roof, the owner must move"),
		["未不服药毒气入肠"] = ("Mùi không uống thuốc, độc khí vào ruột", "Wei: don't take medicine, toxins enter the body"),
		["申不安床鬼祟入房"] = ("Thân không kê giường, ma quỷ vào phòng", "Shen: don't set up beds, spirits enter the room"),
		["酉不会客醉坐颠狂"] = ("Dậu không tiếp khách, say sưa điên đảo", "You: don't host guests, drunken chaos follows"),
		["戌不吃犬作怪上床"] = ("Tuất không ăn thịt chó, quái lạ lên giường", "Xu: don't eat dog meat, strange things happen"),
		["亥不嫁娶不利新郎"] = ("Hợi không cưới gả, bất lợi chú rể", "Hai: no weddings, bad for the groom")
	};

	private static readonly Dictionary<string, (string Vi, string En)> Dirs = new Dictionary<string, (string, string)>
	{
		["东"] = ("Đông", "East"),
		["南"] = ("Nam", "South"),
		["西"] = ("Tây", "West"),
		["北"] = ("Bắc", "North")
	};

	private const string ZhiXings = "建除满平定执破危成收开闭";

	private const string Xius = "角亢氐房心尾箕斗牛女虚危室壁奎娄胃昴毕觜参井鬼柳星张翼轸";

	private static global::Lunar.Lunar Day(DateTime solar)
	{
		return Solar.FromYmdHms(solar.Year, solar.Month, solar.Day, 12).Lunar;
	}

	public static string ActivityName(string zh, bool en = false)
	{
		if (!Acts.TryGetValue(zh, out (string, string) value))
		{
			return null;
		}
		if (!en)
		{
			return value.Item1;
		}
		return value.Item2;
	}

	public static string GodName(string zh, bool en = false)
	{
		if (!Gods.TryGetValue(zh, out (string, string) value))
		{
			return null;
		}
		if (!en)
		{
			return value.Item1;
		}
		return value.Item2;
	}

	public static string StripMarks(string s)
	{
		StringBuilder stringBuilder = new StringBuilder(s.Length);
		string text = s.Normalize(NormalizationForm.FormD);
		foreach (char c in text)
		{
			if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
			{
				stringBuilder.Append(c);
			}
		}
		return stringBuilder.ToString().Normalize(NormalizationForm.FormC).Replace('đ', 'd')
			.Replace('Đ', 'D')
			.Replace('ư', 'u')
			.Replace('Ư', 'U')
			.Replace('ơ', 'o')
			.Replace('Ơ', 'O');
	}

	private static List<string> Names(IEnumerable<string> zh, Func<string, string> map)
	{
		return (from x in zh.Where((string x) => x != "无").Select(map)
			where x != null
			select x).Distinct().ToList();
	}

	public static DayAlmanac For(DateTime solar, bool en = false)
	{
		global::Lunar.Lunar lunar = Day(solar);
		string pengZu = string.Join(" · ", from x in new string[2] { lunar.PengZuGan, lunar.PengZuZhi }.Select((string x) =>
			{
				if (!PengZus.TryGetValue(x, out (string, string) value2))
				{
					return (string)null;
				}
				return (!en) ? value2.Item1 : value2.Item2;
			})
			where x != null
			select x);
		object obj;
		if (!Dirs.TryGetValue(lunar.DaySha, out (string, string) value))
		{
			obj = null;
		}
		else if (!en)
		{
			(obj, _) = value;
		}
		else
		{
			obj = value.Item2;
		}
		string shaDirection = (string)obj;
		return new DayAlmanac(Names(lunar.DayYi, (string x) => ActivityName(x, en)), Names(lunar.DayJi, (string x) => ActivityName(x, en)), Names(lunar.DayJiShen, (string x) => GodName(x, en)), Names(lunar.DayXiongSha, (string x) => GodName(x, en)), pengZu, shaDirection);
	}

	public static (IReadOnlyList<string> Yi, IReadOnlyList<string> Ji) Raw(DateTime solar)
	{
		global::Lunar.Lunar lunar = Day(solar);
		return (Yi: lunar.DayYi.ToList(), Ji: lunar.DayJi.ToList());
	}

	public static int ZhiXingIndex(DateTime solar)
	{
		return "建除满平定执破危成收开闭".IndexOf(Day(solar).ZhiXing, StringComparison.Ordinal);
	}

	public static int XiuIndex(DateTime solar)
	{
		return "角亢氐房心尾箕斗牛女虚危室壁奎娄胃昴毕觜参井鬼柳星张翼轸".IndexOf(Day(solar).Xiu, StringComparison.Ordinal);
	}

	public static bool IsHoangDao(DateTime solar)
	{
		return Day(solar).DayTianShenLuck == "吉";
	}
}
