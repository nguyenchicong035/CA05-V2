namespace SysInfoWpf.Services;

public static class LunarExplain
{
	private static readonly (string Vi, string En)[] NapAm = new (string, string)[30]
	{
		("vàng dưới đáy biển — quý nhưng còn ẩn, cần thời cơ mới lộ ra", "gold at the bottom of the sea — precious but hidden, waiting for its moment"),
		("lửa trong lò — lửa đang nung, mạnh mẽ, nhiệt huyết", "fire in the furnace — strong, intense, full of energy"),
		("gỗ cây rừng lớn — vững chãi, che chở cho nhiều người", "wood of a great forest — sturdy and sheltering"),
		("đất ven đường — rộng rãi, bền bỉ, nuôi dưỡng", "roadside earth — broad, enduring, nurturing"),
		("vàng mũi kiếm — sắc bén, cương quyết", "gold of a sword's edge — sharp and decisive"),
		("lửa trên đỉnh núi — sáng rực, lan xa", "fire on the mountain top — bright, seen from afar"),
		("nước dưới khe — trong mát, lặng lẽ", "water in a ravine — cool, clear and quiet"),
		("đất trên tường thành — vững chắc, bảo vệ", "earth of the city wall — solid and protective"),
		("vàng trong nến trắng (kim loại đang tôi luyện) — tinh khiết, cần rèn giũa", "gold in white wax (metal being refined) — pure, needs polishing"),
		("gỗ cây dương liễu — mềm mại, uyển chuyển", "willow wood — soft and graceful"),
		("nước giữa lòng giếng — trong lành, dồi dào", "water in a well — clean and plentiful"),
		("đất trên mái nhà (ngói) — che chở, ổn định", "earth on the roof (tiles) — sheltering and steady"),
		("lửa sấm sét — mạnh mẽ, bất ngờ", "thunderbolt fire — powerful and sudden"),
		("gỗ cây tùng bách — cứng cỏi, chịu đựng bền bỉ", "pine and cypress wood — tough and long-lasting"),
		("nước sông chảy dài — liên tục, bền lâu", "a long-flowing river — steady and lasting"),
		("vàng trong cát — quý nhưng phải sàng lọc mới thấy", "gold in sand — precious but must be sifted out"),
		("lửa dưới chân núi — ấm áp, âm ỉ", "fire at the foot of the mountain — warm and smouldering"),
		("gỗ cây đồng bằng — giản dị, dễ sinh sôi", "wood of the plains — simple and quick to grow"),
		("đất trên vách tường — vững vàng, che chắn", "earth of a wall — firm and shielding"),
		("vàng lá dát mỏng — đẹp, tinh tế nhưng mỏng manh", "gold leaf — beautiful and refined but delicate"),
		("lửa ngọn đèn — nhỏ mà bền, soi sáng", "lamp fire — small but steady, giving light"),
		("nước sông trên trời (mưa) — tưới mát khắp nơi", "water of the heavenly river (rain) — refreshing everywhere"),
		("đất bãi rộng, đường cái lớn — rộng lớn, bao dung", "earth of a great highway — wide and generous"),
		("vàng trang sức (thoa = trâm cài tóc, xuyến = vòng tay) — đẹp, quý, mềm mại", "jewellery gold (hairpins and bracelets) — beautiful, precious, gentle"),
		("gỗ cây dâu (nuôi tằm) — có ích, cần cù", "mulberry wood (feeds silkworms) — useful and hard-working"),
		("nước khe suối lớn — mạnh, chảy xiết", "water of a big stream — strong and fast-flowing"),
		("đất pha cát — linh hoạt, dễ thay đổi", "earth in sand — flexible, changes easily"),
		("lửa trên trời (mặt trời) — rực rỡ, soi sáng muôn nơi", "fire in the sky (the sun) — brilliant, lighting everything"),
		("gỗ cây thạch lựu — cứng, sai quả", "pomegranate wood — hard and fruitful"),
		("nước biển lớn — bao la, sâu rộng", "water of the great ocean — vast and deep")
	};

	private static readonly (string Vi, string En)[] Terms = new (string, string)[24]
	{
		("khoảng 20/3: giữa mùa xuân, ngày và đêm dài bằng nhau", "around 20 Mar: mid-spring, day and night are equal"),
		("khoảng 4/4: trời trong sáng; dịp tảo mộ, viếng mộ tổ tiên", "around 4 Apr: clear, bright weather; time to tend family graves"),
		("khoảng 20/4: mưa rào giúp lúa thóc lớn nhanh", "around 20 Apr: showers that help the grain grow"),
		("khoảng 5/5: bắt đầu mùa hè", "around 5 May: summer begins"),
		("khoảng 21/5: lúa bắt đầu vào hạt sữa", "around 21 May: grain starts to fill"),
		("khoảng 6/6: lúa trổ bông, mùa gieo trồng bận rộn", "around 6 Jun: grain in ear, busy planting season"),
		("khoảng 21/6: giữa mùa hè, ngày dài nhất năm", "around 21 Jun: midsummer, the longest day of the year"),
		("khoảng 7/7: bắt đầu nắng nóng", "around 7 Jul: the heat begins"),
		("khoảng 23/7: nóng nhất năm", "around 23 Jul: the hottest time of year"),
		("khoảng 7/8: bắt đầu mùa thu", "around 7 Aug: autumn begins"),
		("khoảng 23/8: hết nóng, trời dịu dần", "around 23 Aug: the heat ends, weather gets milder"),
		("khoảng 8/9: sương trắng xuất hiện buổi sớm", "around 8 Sep: white dew appears in the early morning"),
		("khoảng 23/9: giữa mùa thu, ngày và đêm dài bằng nhau", "around 23 Sep: mid-autumn, day and night are equal"),
		("khoảng 8/10: sương lạnh, trời se lạnh", "around 8 Oct: cold dew, the air turns chilly"),
		("khoảng 23/10: sương muối bắt đầu rơi", "around 23 Oct: the first frost"),
		("khoảng 7/11: bắt đầu mùa đông", "around 7 Nov: winter begins"),
		("khoảng 22/11: tuyết nhỏ ở phương Bắc; ở Việt Nam trời lạnh dần, hanh khô", "around 22 Nov: light snow up north; in Vietnam it gets colder and dry"),
		("khoảng 7/12: tuyết lớn ở phương Bắc; ở Việt Nam rét đậm hơn", "around 7 Dec: heavy snow up north; in Vietnam it gets much colder"),
		("khoảng 22/12: giữa mùa đông, đêm dài nhất năm", "around 22 Dec: midwinter, the longest night of the year"),
		("khoảng 6/1: bắt đầu rét", "around 6 Jan: the cold begins"),
		("khoảng 20/1: rét nhất năm", "around 20 Jan: the coldest time of year"),
		("khoảng 4/2: bắt đầu mùa xuân", "around 4 Feb: spring begins"),
		("khoảng 19/2: mưa xuân, mưa phùn ẩm ướt", "around 19 Feb: spring rain and drizzle"),
		("khoảng 6/3: sấm đầu xuân, sâu bọ thức giấc", "around 6 Mar: first spring thunder, insects wake up")
	};

	private static readonly (string Vi, string En)[] Trucs = new (string, string)[12]
	{
		("Kiến = dựng lên, khởi đầu. Tốt để bắt đầu việc mới.", "Establish = set up, begin. Good for starting something new."),
		("Trừ = loại bỏ. Hợp dọn dẹp, chữa bệnh, giải hạn; không hợp việc vui.", "Remove = clear away. Good for cleaning, medical care, warding off bad luck; not for celebrations."),
		("Mãn = đầy đủ. Hợp cầu tài, cúng tế.", "Full = abundance. Good for seeking wealth and making offerings."),
		("Bình = bằng phẳng. Ngày bình thường, hợp việc thường ngày.", "Balance = level. An ordinary day, fine for routine work."),
		("Định = ổn định. Hợp cưới hỏi, ký kết, việc cần bền lâu.", "Stable = settled. Good for weddings, contracts, anything meant to last."),
		("Chấp = giữ lấy. Hợp xây đắp, trồng trọt; không hợp đi xa, chuyển nhà.", "Hold = keep. Good for building and planting; not for long trips or moving house."),
		("Phá = phá vỡ. Xấu cho việc lớn, chỉ hợp phá dỡ, chữa bệnh.", "Break = destroy. Bad for big plans; only good for demolition or medical care."),
		("Nguy = nguy hiểm. Nên thận trọng, tránh việc lớn, leo cao, sông nước.", "Danger = risk. Be careful; avoid big plans, heights and water travel."),
		("Thành = thành công. Một trong những ngày tốt nhất cho việc lớn.", "Success = achievement. One of the best days for big plans."),
		("Thu = thu về. Hợp thu nợ, thu hoạch, nhập kho.", "Receive = gather in. Good for collecting debts, harvesting, stocking up."),
		("Khai = mở ra. Rất tốt cho khai trương, nhập học, động thổ.", "Open = open up. Very good for openings, starting school, groundbreaking."),
		("Bế = đóng lại. Không hợp mở việc mới; chỉ hợp lấp, đắp, xây tường.", "Close = shut. Not for starting anything new; only for filling, banking up, building walls.")
	};

	private static (string Vi, string En) At((string Vi, string En)[] a, int i)
	{
		return a[(i % a.Length + a.Length) % a.Length];
	}

	public static string NapAmMeaning(int index, bool en)
	{
		(string, string) tuple = At(NapAm, index);
		if (!en)
		{
			return tuple.Item1;
		}
		return tuple.Item2;
	}

	public static string TermMeaning(int index, bool en)
	{
		(string, string) tuple = At(Terms, index);
		if (!en)
		{
			return tuple.Item1;
		}
		return tuple.Item2;
	}

	public static string TrucMeaning(int index, bool en)
	{
		(string, string) tuple = At(Trucs, index);
		if (!en)
		{
			return tuple.Item1;
		}
		return tuple.Item2;
	}

	public static string NapAmElement(int index, bool en)
	{
		string text = VietLunarCalendar.NapAmNameAt(index, en: true);
		return text.Substring(0, (text.IndexOf(' ') < 0) ? text.Length : text.IndexOf(' ')) switch
		{
			"Metal" => en ? "Metal" : "Kim", 
			"Wood" => en ? "Wood" : "Mộc", 
			"Water" => en ? "Water" : "Thủy", 
			"Fire" => en ? "Fire" : "Hỏa", 
			"Earth" => en ? "Earth" : "Thổ", 
			_ => "", 
		};
	}
}
