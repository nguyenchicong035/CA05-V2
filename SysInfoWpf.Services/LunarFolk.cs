using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SysInfoWpf.Services;

public static class LunarFolk
{
	public sealed record Unit(string Vi, string En, double Factor);

	public sealed record UnitGroup(string Vi, string En, Unit[] Units, bool Temperature = false);

	public sealed record Que(string Vi, string En, bool Good, string SumVi, string SumEn, string[] TopicVi, string[] TopicEn);

	public sealed record Dream(string Vi, string En, string MeanVi, string MeanEn, bool? Good);

	public sealed record Prayer(string Vi, string En, string WhenVi, string WhenEn, string Offer, string OfferEn, string TextVi, string TextEn);

	public static readonly UnitGroup[] Groups = new UnitGroup[6]
	{
		new UnitGroup("Độ dài", "Length", new Unit[9]
		{
			new Unit("Milimét (mm)", "Millimetre (mm)", 0.001),
			new Unit("Xentimét (cm)", "Centimetre (cm)", 0.01),
			new Unit("Mét (m)", "Metre (m)", 1.0),
			new Unit("Kilômét (km)", "Kilometre (km)", 1000.0),
			new Unit("Inch (in)", "Inch (in)", 0.0254),
			new Unit("Foot (ft)", "Foot (ft)", 0.3048),
			new Unit("Yard (yd)", "Yard (yd)", 0.9144),
			new Unit("Dặm (mile)", "Mile", 1609.344),
			new Unit("Hải lý", "Nautical mile", 1852.0)
		}),
		new UnitGroup("Khối lượng", "Weight", new Unit[11]
		{
			new Unit("Miligam (mg)", "Milligram (mg)", 1E-06),
			new Unit("Gam (g)", "Gram (g)", 0.001),
			new Unit("Lạng (100 g)", "Lang (100 g)", 0.1),
			new Unit("Kilôgam (kg)", "Kilogram (kg)", 1.0),
			new Unit("Yến (10 kg)", "Yen (10 kg)", 10.0),
			new Unit("Tạ (100 kg)", "Ta (100 kg)", 100.0),
			new Unit("Tấn (1000 kg)", "Tonne (1000 kg)", 1000.0),
			new Unit("Ounce (oz)", "Ounce (oz)", 0.028349523125),
			new Unit("Pound (lb)", "Pound (lb)", 0.45359237),
			new Unit("Chỉ vàng (3,75 g)", "Chi of gold (3.75 g)", 3.0 / 800.0),
			new Unit("Cây / lượng vàng (37,5 g)", "Tael of gold (37.5 g)", 0.0375)
		}),
		new UnitGroup("Diện tích", "Area", new Unit[11]
		{
			new Unit("Mét vuông (m²)", "Square metre (m²)", 1.0),
			new Unit("Kilômét vuông (km²)", "Square kilometre (km²)", 1000000.0),
			new Unit("Hécta (ha)", "Hectare (ha)", 10000.0),
			new Unit("Sào Bắc Bộ (360 m²)", "Sao, North (360 m²)", 360.0),
			new Unit("Mẫu Bắc Bộ (3.600 m²)", "Mau, North (3,600 m²)", 3600.0),
			new Unit("Sào Trung Bộ (500 m²)", "Sao, Central (500 m²)", 500.0),
			new Unit("Mẫu Trung Bộ (5.000 m²)", "Mau, Central (5,000 m²)", 5000.0),
			new Unit("Công Nam Bộ (1.000 m²)", "Cong, South (1,000 m²)", 1000.0),
			new Unit("Mẫu Nam Bộ (10.000 m²)", "Mau, South (10,000 m²)", 10000.0),
			new Unit("Foot vuông (ft²)", "Square foot (ft²)", 0.09290304),
			new Unit("Mẫu Anh (acre)", "Acre", 4046.8564224)
		}),
		new UnitGroup("Thể tích", "Volume", new Unit[6]
		{
			new Unit("Mililít (ml)", "Millilitre (ml)", 0.001),
			new Unit("Lít (l)", "Litre (l)", 1.0),
			new Unit("Mét khối (m³)", "Cubic metre (m³)", 1000.0),
			new Unit("Gallon Mỹ", "US gallon", 3.785411784),
			new Unit("Gallon Anh", "UK gallon", 4.54609),
			new Unit("Thìa canh (15 ml)", "Tablespoon (15 ml)", 0.015)
		}),
		new UnitGroup("Tốc độ", "Speed", new Unit[4]
		{
			new Unit("Km/giờ", "km/h", 1.0),
			new Unit("Mét/giây", "m/s", 3.6),
			new Unit("Dặm/giờ (mph)", "mph", 1.609344),
			new Unit("Hải lý/giờ (knot)", "Knot", 1.852)
		}),
		new UnitGroup("Nhiệt độ", "Temperature", new Unit[3]
		{
			new Unit("Độ C (°C)", "Celsius (°C)", 0.0),
			new Unit("Độ F (°F)", "Fahrenheit (°F)", 0.0),
			new Unit("Độ K (K)", "Kelvin (K)", 0.0)
		}, Temperature: true)
	};

	private static readonly Dictionary<int, (string TVi, string TEn, string DVi, string DEn)> LifeText = new Dictionary<int, (string, string, string, string)>
	{
		[1] = ("Người tiên phong", "The Pioneer", "Độc lập, quyết đoán, thích tự mở đường. Nên rèn sự kiên nhẫn và biết lắng nghe.", "Independent and decisive, likes to blaze a trail. Work on patience and listening."),
		[2] = ("Người hòa giải", "The Peacemaker", "Tinh tế, giàu cảm xúc, giỏi kết nối và hợp tác. Nên tự tin hơn, bớt lo nghĩ.", "Sensitive and caring, good at connecting people. Build confidence, worry less."),
		[3] = ("Người truyền cảm hứng", "The Communicator", "Sáng tạo, vui vẻ, nói và viết tốt. Nên giữ tập trung, làm đến nơi đến chốn.", "Creative and cheerful, expressive in speech and writing. Stay focused and finish things."),
		[4] = ("Người xây dựng", "The Builder", "Thực tế, kỷ luật, đáng tin cậy, làm việc có hệ thống. Nên linh hoạt, bớt cứng nhắc.", "Practical, disciplined and reliable. Allow more flexibility."),
		[5] = ("Người tự do", "The Free Spirit", "Thích trải nghiệm, thay đổi, xê dịch; thích nghi nhanh. Nên giữ cam kết và tiết chế.", "Loves change, travel and new experiences; adapts fast. Keep commitments, practise moderation."),
		[6] = ("Người chăm sóc", "The Nurturer", "Trách nhiệm, yêu gia đình, thích giúp đỡ người khác. Nên chăm lo cho bản thân nữa.", "Responsible, family-minded, loves to help. Remember to care for yourself too."),
		[7] = ("Người tìm tòi", "The Seeker", "Sâu sắc, thích nghiên cứu, cần không gian riêng để suy ngẫm. Nên cởi mở, chia sẻ nhiều hơn.", "Thoughtful and analytical, needs quiet time. Open up and share more."),
		[8] = ("Người điều hành", "The Achiever", "Có tham vọng, giỏi quản lý và tài chính, hướng tới thành tựu. Nên cân bằng công việc và cuộc sống.", "Ambitious, good with management and money. Balance work and life."),
		[9] = ("Người nhân ái", "The Humanitarian", "Bao dung, lý tưởng, muốn đóng góp cho cộng đồng. Nên biết buông bỏ chuyện cũ.", "Generous and idealistic, wants to serve others. Learn to let go of the past."),
		[11] = ("Số bậc thầy 11 — Người soi đường", "Master 11 — The Illuminator", "Trực giác mạnh, giàu cảm hứng, dễ truyền động lực cho người khác; cần giữ cân bằng cảm xúc.", "Strong intuition and inspiration, motivates others; keep emotions balanced."),
		[22] = ("Số bậc thầy 22 — Người kiến tạo", "Master 22 — The Master Builder", "Biến ước mơ lớn thành hiện thực bằng kế hoạch và bền bỉ; tránh tự tạo áp lực quá lớn.", "Turns big dreams into reality through planning; avoid putting too much pressure on yourself."),
		[33] = ("Số bậc thầy 33 — Người thầy", "Master 33 — The Master Teacher", "Yêu thương, chữa lành, dẫn dắt bằng sự tận tâm; cần đặt giới hạn để không kiệt sức.", "Compassionate healer and guide; set limits to avoid burnout.")
	};

	private static readonly string[,] YearText = new string[9, 2]
	{
		{ "Khởi đầu mới: đặt mục tiêu, bắt tay việc mới.", "New beginnings: set goals, start new things." },
		{ "Kiên nhẫn, hợp tác, vun đắp các mối quan hệ.", "Patience and partnership; nurture relationships." },
		{ "Sáng tạo, giao lưu, thể hiện bản thân.", "Creativity, socialising, self-expression." },
		{ "Làm việc chăm chỉ, xây nền tảng, kỷ luật.", "Hard work, foundations, discipline." },
		{ "Thay đổi, tự do, đi lại nhiều.", "Change, freedom, travel." },
		{ "Gia đình, trách nhiệm, chăm sóc nhà cửa.", "Family, responsibility, home." },
		{ "Học hỏi, nghỉ ngơi, nhìn lại bản thân.", "Study, rest, reflection." },
		{ "Sự nghiệp, tài chính, gặt hái thành quả.", "Career, money, results." },
		{ "Kết thúc chu kỳ: dọn dẹp, buông bỏ, chuẩn bị cho chu kỳ mới.", "End of a cycle: clear out, let go, prepare for the next." }
	};

	public static readonly (string Vi, string En)[] Topics = new (string, string)[5]
	{
		("Công việc", "Work"),
		("Tài lộc", "Money"),
		("Tình cảm", "Love"),
		("Sức khỏe", "Health"),
		("Đi xa", "Travel")
	};

	public static readonly Que[] Ques = new Que[6]
	{
		new Que("Đại An", "Dai An (Great Peace)", Good: true, "Mọi việc yên ổn, vững vàng; cứ giữ nhịp hiện tại.", "Calm and steady; keep your current pace.", new string[5] { "Ổn định, được cấp trên tin tưởng.", "Thu nhập đều, giữ của tốt.", "Êm ấm, hiểu nhau.", "Khỏe mạnh, ăn ngủ điều độ.", "Đi đường bình an." }, new string[5] { "Stable; trusted by superiors.", "Steady income, savings hold.", "Warm and harmonious.", "Healthy; keep regular habits.", "Safe journey." }),
		new Que("Lưu Niên", "Luu Nien (Delay)", Good: false, "Việc dễ chậm trễ, kéo dài; chưa nên vội.", "Things drag on; don't rush yet.", new string[5] { "Hồ sơ, giấy tờ dễ bị chậm.", "Tiền về muộn, chưa nên đầu tư lớn.", "Cần thêm thời gian tìm hiểu.", "Bệnh cũ lâu khỏi, nên khám lại.", "Dễ trễ chuyến, nên dời ngày." }, new string[5] { "Paperwork may be delayed.", "Money comes late; hold big investments.", "Give it more time.", "Slow recovery; get a check-up.", "Delays likely; consider rescheduling." }),
		new Que("Tốc Hỷ", "Toc Hy (Quick Joy)", Good: true, "Tin vui đến nhanh; nên làm ngay.", "Good news comes fast; act now.", new string[5] { "Có cơ hội tốt, nên nắm bắt.", "Có lộc bất ngờ.", "Có tin vui, dễ gặp người hợp ý.", "Sức khỏe tiến triển tốt.", "Đi nhanh về nhanh, thuận lợi." }, new string[5] { "A good chance appears; take it.", "Unexpected gains.", "Happy news; a good match may appear.", "Health improves.", "Quick, smooth trip." }),
		new Que("Xích Khẩu", "Xich Khau (Quarrel)", Good: false, "Dễ cãi vã, thị phi; giữ lời nói ôn hòa.", "Arguments and gossip; speak gently.", new string[5] { "Dễ bất đồng với đồng nghiệp.", "Cẩn thận tranh chấp tiền bạc.", "Dễ hiểu lầm, nên nhường nhịn.", "Giữ gìn cổ họng, nóng trong.", "Cẩn thận va chạm, giấy tờ." }, new string[5] { "Disagreements at work.", "Watch for money disputes.", "Misunderstandings; be patient.", "Mind your throat and heat.", "Beware of incidents and paperwork." }),
		new Que("Tiểu Cát", "Tieu Cat (Small Luck)", Good: true, "May mắn vừa phải, có quý nhân giúp.", "Modest luck; helpful people appear.", new string[5] { "Có người giúp đỡ, việc suôn sẻ.", "Tài lộc khá, buôn bán thuận.", "Hòa hợp, có tin vui nhỏ.", "Bình thường, nghỉ ngơi đủ.", "Đi xa gặp may." }, new string[5] { "Helped by others; things go well.", "Fair income, trade goes well.", "Harmony, small good news.", "Normal; rest enough.", "Lucky trip." }),
		new Que("Không Vong", "Khong Vong (Void)", Good: false, "Việc khó thành, dễ mất mát; nên chờ thời.", "Hard to succeed; wait for a better time.", new string[5] { "Kế hoạch dễ đổ vỡ, chưa nên khởi sự.", "Dễ hao tài, giữ chặt ví.", "Tình cảm nhạt, cần quan tâm hơn.", "Dễ mệt mỏi, nên nghỉ ngơi.", "Dễ thất lạc đồ, nên hoãn." }, new string[5] { "Plans may fall through; don't start yet.", "Money may slip away; be careful.", "Feelings cool; show more care.", "Fatigue likely; rest.", "Things may get lost; postpone." })
	};

	public static readonly Dream[] Dreams = new Dream[48]
	{
		new Dream("Rắn", "Snake", "Sắp có tin vui hoặc gặp quý nhân; rắn cắn: cẩn thận người xấu.", "Good news or a helpful person; a bite: beware of bad people.", true),
		new Dream("Chó", "Dog", "Có bạn bè trung thành giúp đỡ; chó cắn: dễ xích mích.", "Loyal friends will help; a bite: quarrels ahead.", null),
		new Dream("Mèo", "Cat", "Cần cẩn thận lời nói, dễ bị nói xấu.", "Watch your words; gossip possible.", false),
		new Dream("Cá", "Fish", "Điềm tài lộc; bắt được cá to: có tiền.", "Sign of wealth; catching a big fish: money coming.", true),
		new Dream("Nước", "Water", "Nước trong: may mắn, thuận lợi; nước đục: lo âu, bệnh vặt.", "Clear water: luck; muddy water: worries, minor illness.", null),
		new Dream("Lửa", "Fire", "Lửa cháy to: việc làm ăn hưng thịnh; cháy nhà: thay đổi lớn.", "Big fire: thriving business; a house fire: big change.", true),
		new Dream("Mưa", "Rain", "Gột rửa phiền muộn, sắp có khởi đầu mới.", "Washing away worries; a fresh start soon.", true),
		new Dream("Tiền", "Money", "Nhặt được tiền: dễ hao tài; cho tiền: có lộc quay về.", "Finding money: you may lose some; giving money: it comes back.", null),
		new Dream("Vàng", "Gold", "Điềm may về tài chính, công việc được ghi nhận.", "Financial luck; your work gets recognised.", true),
		new Dream("Rụng răng", "Losing teeth", "Lo lắng về sức khỏe người thân, nên quan tâm gia đình.", "Worry about family health; care for loved ones.", false),
		new Dream("Người chết", "A dead person", "Dân gian cho là điềm thọ, thay đổi tốt, sắp có tin vui.", "Folk belief: long life and good change ahead.", true),
		new Dream("Đám cưới", "A wedding", "Có thay đổi lớn; dân gian cho là nên cẩn trọng.", "A big change; be careful, folk belief says.", null),
		new Dream("Em bé", "A baby", "Khởi đầu mới, ý tưởng mới, may mắn.", "New beginnings and ideas, good luck.", true),
		new Dream("Mang thai", "Pregnancy", "Sắp có kế hoạch hoặc dự án mới thành hình.", "A new plan or project is taking shape.", true),
		new Dream("Bay", "Flying", "Mong muốn tự do, sắp vượt qua khó khăn.", "Longing for freedom; overcoming difficulties.", true),
		new Dream("Rơi, ngã", "Falling", "Lo âu, mất kiểm soát; nên bình tĩnh, nghỉ ngơi.", "Anxiety, loss of control; stay calm and rest.", false),
		new Dream("Bị đuổi", "Being chased", "Đang né tránh một việc cần đối mặt.", "Avoiding something you need to face.", false),
		new Dream("Thi cử", "An exam", "Áp lực, sợ bị đánh giá; chuẩn bị kỹ là ổn.", "Pressure and fear of judgement; prepare well.", null),
		new Dream("Nhà mới", "A new house", "Thay đổi cuộc sống theo hướng tốt.", "Life changes for the better.", true),
		new Dream("Xe hơi", "A car", "Lái êm: mọi việc trong tầm tay; tai nạn: nên thận trọng.", "Smooth drive: in control; accident: be careful.", null),
		new Dream("Máu", "Blood", "Dân gian cho là có tài lộc; chảy máu nhiều: giữ sức khỏe.", "Folk belief: wealth; heavy bleeding: mind your health.", null),
		new Dream("Ma", "Ghost", "Lo lắng chuyện cũ chưa giải quyết.", "Worry about unresolved past matters.", false),
		new Dream("Hổ", "Tiger", "Gặp người có quyền thế; bị hổ đuổi: áp lực công việc.", "Meeting a powerful person; chased: work pressure.", null),
		new Dream("Rồng", "Dragon", "Điềm đại cát, công danh thăng tiến.", "Very auspicious; career advancement.", true),
		new Dream("Chim", "Bird", "Tin tức tốt từ xa; chim bay vào nhà: có khách.", "Good news from afar; a bird flies in: visitors.", true),
		new Dream("Hoa", "Flowers", "Niềm vui, tình cảm nảy nở.", "Joy and blossoming love.", true),
		new Dream("Cây xanh", "Green trees", "Sức khỏe tốt, sự nghiệp phát triển.", "Good health, career growth.", true),
		new Dream("Núi", "Mountain", "Leo lên đỉnh: thành công; tụt xuống: trở ngại.", "Reaching the top: success; sliding down: obstacles.", null),
		new Dream("Biển", "Sea", "Biển lặng: bình yên; sóng lớn: biến động.", "Calm sea: peace; big waves: upheaval.", null),
		new Dream("Mất đồ", "Losing things", "Sợ mất cơ hội hoặc người thân; nên giữ gìn.", "Fear of losing a chance or someone; be careful.", false),
		new Dream("Khóc", "Crying", "Giải tỏa cảm xúc, chuyện buồn sắp qua.", "Emotional release; sadness will pass.", true),
		new Dream("Cười", "Laughing", "Dân gian cho là dễ có chuyện phiền nhỏ.", "Folk belief: minor troubles ahead.", false),
		new Dream("Tóc rụng", "Hair falling out", "Lo lắng, mệt mỏi; nên nghỉ ngơi.", "Worry and fatigue; get rest.", false),
		new Dream("Gà", "Chicken", "Gà trống gáy: tin vui; gà đẻ trứng: có lộc nhỏ.", "Rooster crowing: good news; laying eggs: small gains.", true),
		new Dream("Trâu, bò", "Buffalo, cow", "Chăm chỉ được đền đáp, làm ăn khấm khá.", "Hard work pays off; business improves.", true),
		new Dream("Chuột", "Rat", "Cẩn thận hao hụt tiền bạc, kẻ tiểu nhân.", "Watch for money leaks and petty people.", false),
		new Dream("Ong", "Bees", "Siêng năng, có thu hoạch; bị đốt: lời nói làm tổn thương.", "Diligence and reward; stung: hurtful words.", null),
		new Dream("Nhện", "Spider", "Có khách hoặc tin vui đến.", "Visitors or good news coming.", true),
		new Dream("Áo trắng", "White clothes", "Thanh thản; dân gian cũng cho là nên giữ sức khỏe.", "Peace of mind; also mind your health.", null),
		new Dream("Ăn uống", "Eating", "Ăn ngon: đủ đầy; ăn không no: thiếu thốn tình cảm.", "Tasty food: plenty; still hungry: emotional need.", null),
		new Dream("Bị thương", "Getting hurt", "Cần cẩn trọng khi đi lại, làm việc.", "Be careful when travelling and working.", false),
		new Dream("Người yêu cũ", "An ex", "Còn vương vấn chuyện cũ; nên khép lại để bước tiếp.", "Lingering feelings; close the chapter and move on.", null),
		new Dream("Sét, sấm", "Thunder, lightning", "Tin bất ngờ, thay đổi đột ngột.", "Sudden news or change.", null),
		new Dream("Trăng", "Moon", "Trăng tròn: viên mãn; trăng khuyết: còn dang dở.", "Full moon: fulfilment; crescent: unfinished business.", null),
		new Dream("Mặt trời", "Sun", "Thành công, danh tiếng, sức khỏe tốt.", "Success, recognition, good health.", true),
		new Dream("Cầu", "Bridge", "Sắp vượt qua giai đoạn chuyển tiếp.", "About to cross a transition.", true),
		new Dream("Chùa, đền", "Temple, pagoda", "Bình an, được che chở; nên làm việc thiện.", "Peace and protection; do good deeds.", true),
		new Dream("Quan tài", "Coffin", "Dân gian cho là điềm thăng quan phát tài.", "Folk belief: promotion and wealth.", true)
	};

	private const string Open = "Nam mô A Di Đà Phật! (3 lần)\n";

	private const string OpenEn = "Namo Amitabha Buddha! (3 times)\n";

	public static readonly Prayer[] Prayers = new Prayer[6]
	{
		new Prayer("Mùng 1 và ngày Rằm", "1st and 15th of the lunar month", "Sáng mùng 1 và ngày 15 âm lịch", "Morning of the 1st and 15th lunar day", "Hương, hoa tươi, đèn nến, trầu cau, trái cây, nước sạch.", "Incense, fresh flowers, candles, betel, fruit, clean water.", "Nam mô A Di Đà Phật! (3 lần)\nCon lạy chín phương Trời, mười phương chư Phật, chư Phật mười phương.\nCon kính lạy Hoàng thiên Hậu thổ chư vị Tôn thần, ngài Bản cảnh Thành hoàng, ngài Bản xứ Thổ địa, ngài Bản gia Táo quân cùng chư vị Tôn thần.\nCon kính lạy tổ tiên nội ngoại họ {họ}.\nTín chủ con là {tên}, ngụ tại {địa chỉ}.\nHôm nay là ngày {ngày âm}, tín chủ con thành tâm sắm lễ, hương hoa trà quả, thắp nén tâm hương dâng lên trước án.\nKính mời các ngài và tổ tiên về chứng giám lòng thành, phù hộ độ trì cho cả gia đình con bình an, mạnh khỏe, công việc hanh thông, vạn sự tốt lành.\nTín chủ con lễ bạc tâm thành, cúi xin chứng giám.\nNam mô A Di Đà Phật! (3 lần)", "Namo Amitabha Buddha! (3 times)\nWe bow to the heavens, the Buddhas of the ten directions, the guardian deities of this land, this place and this home, and to our ancestors of the {family} family.\nI am {name}, living at {address}.\nToday, {lunar date}, we sincerely offer incense, flowers, tea and fruit.\nWe humbly ask the deities and our ancestors to witness our devotion and bless our whole family with peace, good health, smooth work and good fortune.\nNamo Amitabha Buddha! (3 times)"),
		new Prayer("Thần Tài – Thổ Địa", "God of Wealth and Earth God", "Hằng ngày, mùng 1, Rằm, mùng 10 tháng Giêng", "Daily, the 1st, 15th and 10th of the first month", "Hương, hoa, trái cây, nước, rượu, thuốc lá; có thể thêm heo quay, bánh.", "Incense, flowers, fruit, water, rice wine; optionally roast pork, cakes.", "Nam mô A Di Đà Phật! (3 lần)\nCon kính lạy Hoàng thiên Hậu thổ chư vị Tôn thần.\nCon kính lạy ngài Thần Tài vị tiền, ngài Thổ Địa cai quản nơi này.\nTín chủ con là {tên}, ngụ tại {địa chỉ}.\nHôm nay ngày {ngày âm}, tín chủ con thành tâm sắm lễ dâng lên trước án.\nCúi xin các ngài thương xót, phù hộ cho công việc làm ăn thuận lợi, buôn may bán đắt, tài lộc dồi dào, gia đạo bình an.\nTín chủ con lễ bạc tâm thành, cúi xin chứng giám.\nNam mô A Di Đà Phật! (3 lần)", "Namo Amitabha Buddha! (3 times)\nWe bow to the deities of heaven and earth, the God of Wealth and the Earth God who look after this place.\nI am {name}, living at {address}. Today, {lunar date}, I sincerely make these offerings.\nPlease bless our business with success, steady income and a peaceful home.\nNamo Amitabha Buddha! (3 times)"),
		new Prayer("Ông Công Ông Táo – Táo quân (23 tháng Chạp)", "Kitchen Gods (23rd of the 12th month)", "Trước 12 giờ trưa ngày 23 tháng Chạp", "Before noon on the 23rd of the 12th lunar month", "Mũ ông Công (2 mũ ông, 1 mũ bà), cá chép, hương hoa, mâm cỗ hoặc lễ chay.", "Kitchen God hats, live carp, incense, flowers, a meal or vegetarian tray.", "Nam mô A Di Đà Phật! (3 lần)\nCon kính lạy ngài Đông Trù Tư Mệnh Táo phủ Thần quân.\nTín chủ con là {tên}, ngụ tại {địa chỉ}.\nHôm nay ngày 23 tháng Chạp, tín chủ con thành tâm sắm lễ, hương hoa phẩm vật, xiêm hài áo mũ, dâng lên trước án.\nMột năm qua ngài đã soi xét, giữ gìn bếp lửa gia đình. Nay ngài về chầu Thiên đình, cúi xin ngài tâu những điều tốt lành, bỏ qua lỗi lầm của gia đình con.\nCầu cho năm mới cả nhà mạnh khỏe, bình an, làm ăn phát đạt.\nTín chủ con lễ bạc tâm thành, cúi xin chứng giám.\nNam mô A Di Đà Phật! (3 lần)", "Namo Amitabha Buddha! (3 times)\nWe bow to the Kitchen God who watches over our hearth.\nI am {name}, living at {address}. Today, the 23rd of the 12th month, we offer incense, gifts, robes and hats.\nYou have watched over our family all year. As you return to the Heavenly Court, please report the good and forgive our faults.\nWe pray for health, peace and prosperity in the new year.\nNamo Amitabha Buddha! (3 times)"),
		new Prayer("Giao thừa (ngoài trời)", "New Year's Eve (outdoors)", "Đúng thời khắc Giao thừa, đặt lễ ngoài sân", "At the stroke of midnight, offerings set outdoors", "Hương, hoa, gà luộc hoặc lễ chay, bánh chưng, mứt, rượu, nước, vàng mã.", "Incense, flowers, boiled chicken or vegetarian tray, banh chung, candied fruit, wine, water.", "Nam mô A Di Đà Phật! (3 lần)\nCon kính lạy chín phương Trời, mười phương chư Phật.\nCon kính lạy Đức Đương lai hạ sinh Di Lặc Tôn Phật.\nCon kính lạy ngài Cựu niên Hành khiển, ngài Tân niên Hành khiển cùng các vị Phán quan.\nNay phút Giao thừa năm cũ qua, năm mới {năm} đến, tín chủ con là {tên}, ngụ tại {địa chỉ}, thành tâm sắm lễ dâng lên trước án.\nKính tiễn quan cũ, đón rước quan mới, cầu xin phù hộ cho cả gia đình con năm mới an khang thịnh vượng, vạn sự như ý.\nTín chủ con lễ bạc tâm thành, cúi xin chứng giám.\nNam mô A Di Đà Phật! (3 lần)", "Namo Amitabha Buddha! (3 times)\nWe bow to the heavens and the Buddhas of the ten directions, the deity of the old year and the deity of the new year.\nAs the old year ends and the year of {year} begins, I, {name}, living at {address}, sincerely make these offerings.\nWe see off the old year's guardian and welcome the new, and pray for a peaceful, prosperous new year for our whole family.\nNamo Amitabha Buddha! (3 times)"),
		new Prayer("Cúng giỗ tổ tiên (ngày giỗ chính)", "Death anniversary (main day)", "Ngày giỗ theo âm lịch", "On the lunar death anniversary", "Mâm cỗ, hương hoa, trái cây, rượu, nước, trầu cau.", "A meal, incense, flowers, fruit, wine, water, betel.", "Nam mô A Di Đà Phật! (3 lần)\nCon kính lạy Hoàng thiên Hậu thổ chư vị Tôn thần, các ngài Thổ công, Táo quân cai quản trong nhà.\nCon kính lạy tổ tiên nội ngoại họ {họ}.\nHôm nay ngày {ngày âm}, là ngày giỗ của {người mất}.\nChúng con là {tên}, ngụ tại {địa chỉ}, cùng toàn thể con cháu thành tâm sắm lễ, hương hoa phẩm vật dâng lên trước linh vị.\nKính mời hương linh về hưởng lễ, phù hộ độ trì cho con cháu mạnh khỏe, bình an, gia đạo hưng long.\nChúng con lễ bạc tâm thành, cúi xin chứng giám.\nNam mô A Di Đà Phật! (3 lần)", "Namo Amitabha Buddha! (3 times)\nWe bow to the deities of heaven and earth and the guardians of this home, and to our ancestors of the {family} family.\nToday, {lunar date}, is the death anniversary of {deceased}.\nWe, {name} and all descendants, living at {address}, sincerely offer this meal, incense and flowers.\nWe invite the spirit to come and receive our offerings, and to bless the family with health, peace and harmony.\nNamo Amitabha Buddha! (3 times)"),
		new Prayer("Nhập trạch (về nhà mới)", "Moving into a new home", "Ngày giờ tốt khi dọn vào nhà mới", "On a good day and hour when moving in", "Hương, hoa, trái cây, gạo, muối, nước, bếp lửa (bếp than / bếp điện), mâm cỗ.", "Incense, flowers, fruit, rice, salt, water, a lit stove, a meal.", "Nam mô A Di Đà Phật! (3 lần)\nCon kính lạy Hoàng thiên Hậu thổ chư vị Tôn thần, ngài Bản cảnh Thành hoàng, ngài Bản xứ Thổ địa, ngài Bản gia Táo quân.\nTín chủ con là {tên}, nay dọn đến ở tại {địa chỉ}.\nHôm nay ngày {ngày âm}, ngày lành tháng tốt, tín chủ con thành tâm sắm lễ, dâng lên trước án.\nKính mời các ngài chứng giám, cho phép gia đình con được nhập trạch, cư ngụ lâu dài; phù hộ cho cả nhà bình an, mạnh khỏe, làm ăn phát đạt.\nTín chủ con lễ bạc tâm thành, cúi xin chứng giám.\nNam mô A Di Đà Phật! (3 lần)", "Namo Amitabha Buddha! (3 times)\nWe bow to the deities of heaven and earth and the guardians of this land and home.\nI am {name}, moving in at {address}. Today, {lunar date}, a good day, I sincerely make these offerings.\nPlease allow our family to live here for many years and bless us with peace, health and prosperity.\nNamo Amitabha Buddha! (3 times)")
	};

	private static string L(bool en, string vi, string e)
	{
		if (!en)
		{
			return vi;
		}
		return e;
	}

	public static double Convert(UnitGroup g, int from, int to, double v)
	{
		if (!g.Temperature)
		{
			return v * g.Units[from].Factor / g.Units[to].Factor;
		}
		double num = from switch
		{
			1 => (v - 32.0) * 5.0 / 9.0, 
			2 => v - 273.15, 
			_ => v, 
		};
		return to switch
		{
			1 => num * 9.0 / 5.0 + 32.0, 
			2 => num + 273.15, 
			_ => num, 
		};
	}

	public static string Format(double v, bool en)
	{
		if (double.IsNaN(v) || double.IsInfinity(v))
		{
			return "—";
		}
		double num = Math.Abs(v);
		string text = ((num != 0.0 && (num >= 1000000000000.0 || num < 1E-06)) ? v.ToString("0.#####E+0", CultureInfo.InvariantCulture) : Math.Round(v, Math.Max(0, Math.Min(10, 6 - ((!(num < 1.0)) ? ((int)Math.Floor(Math.Log10(num)) + 1) : 0)))).ToString("#,0.##########", CultureInfo.InvariantCulture));
		if (!en)
		{
			return text.Replace(",", "\u0001").Replace(".", ",").Replace("\u0001", ".");
		}
		return text;
	}

	public static bool TryParse(string s, out double v)
	{
		s = (s ?? "").Trim().Replace(" ", "");
		if (s.Contains(',') && !s.Contains('.'))
		{
			s = s.Replace(',', '.');
		}
		else if (s.Contains(',') && s.Contains('.'))
		{
			s = ((s.LastIndexOf(',') > s.LastIndexOf('.')) ? s.Replace(".", "").Replace(',', '.') : s.Replace(",", ""));
		}
		return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
	}

	private static int Reduce(int n, bool keepMaster)
	{
		while (n > 9 && (!keepMaster || (n != 11 && n != 22 && n != 33)))
		{
			int num = 0;
			string text = n.ToString(CultureInfo.InvariantCulture);
			foreach (char c in text)
			{
				num += c - 48;
			}
			n = num;
		}
		return n;
	}

	public static int LifePath(DateTime birth)
	{
		return Reduce(Reduce(birth.Day, keepMaster: true) + Reduce(birth.Month, keepMaster: true) + Reduce(DigitSum(birth.Year), keepMaster: true), keepMaster: true);
	}

	public static int PersonalYear(DateTime birth, int year)
	{
		return Reduce(Reduce(birth.Day, keepMaster: false) + Reduce(birth.Month, keepMaster: false) + Reduce(DigitSum(year), keepMaster: false), keepMaster: false);
	}

	private static int DigitSum(int n)
	{
		int num = 0;
		string text = Math.Abs(n).ToString(CultureInfo.InvariantCulture);
		foreach (char c in text)
		{
			num += c - 48;
		}
		return num;
	}

	public static (string Title, string Text) LifePathText(int n, bool en)
	{
		if (!LifeText.TryGetValue(n, out (string, string, string, string) value))
		{
			return (Title: "", Text: "");
		}
		string item;
		if (!en)
		{
			(item, _, _, _) = value;
		}
		else
		{
			item = value.Item2;
		}
		return (Title: item, Text: en ? value.Item4 : value.Item3);
	}

	public static string PersonalYearText(int n, bool en)
	{
		if (n < 1 || n > 9)
		{
			return "";
		}
		return YearText[n - 1, en ? 1u : 0u];
	}

	public static Que Cast(LunarDate l, int hourChi, int extra)
	{
		return Ques[((l.Month + l.Day + hourChi + 1 + extra - 3) % 6 + 6) % 6];
	}

	public static List<Dream> FindDreams(string q)
	{
		string k = Fold(q);
		if (!string.IsNullOrEmpty(k))
		{
			return Dreams.Where((Dream d) => Fold(d.Vi).Contains(k) || Fold(d.En).Contains(k) || Fold(d.MeanVi).Contains(k)).ToList();
		}
		return Dreams.ToList();
	}

	public static string Fold(string s)
	{
		if (string.IsNullOrWhiteSpace(s))
		{
			return "";
		}
		string text = s.Trim().ToLowerInvariant().Replace('đ', 'd')
			.Normalize(NormalizationForm.FormD);
		StringBuilder stringBuilder = new StringBuilder(text.Length);
		string text2 = text;
		foreach (char c in text2)
		{
			if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
			{
				stringBuilder.Append(c);
			}
		}
		return stringBuilder.ToString();
	}

	public static string FillPrayer(string text, string name, string address, string family, string lunarDate, string year, bool en)
	{
		text = R(text, "{tên}", "{name}", name);
		text = R(text, "{địa chỉ}", "{address}", address);
		text = R(text, "{họ}", "{family}", family);
		text = R(text, "{ngày âm}", "{lunar date}", lunarDate);
		text = R(text, "{năm}", "{year}", year);
		return text;
		string R(string s, string vi, string e, string v)
		{
			if (!string.IsNullOrWhiteSpace(v))
			{
				return s.Replace(en ? e : vi, v.Trim());
			}
			return s;
		}
	}
}
