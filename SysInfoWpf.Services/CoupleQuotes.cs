using System.Collections.Generic;

namespace SysInfoWpf.Services;

public static class CoupleQuotes
{
	public readonly record struct Quote(string Vi, string En);

	public static readonly Quote[] Mild = new Quote[10]
	{
		new Quote("Ngũ hành có thể tương khắc, nhưng lòng người biết nhường nhịn ắt sẽ sinh tương sinh. Quẻ bói chỉ nhắc nhở ta cần thấu hiểu nhau hơn, chứ chưa từng bảo ta phải buông tay.", "Elements may clash, but hearts that give way to each other turn clash into harmony. A reading only asks you to understand each other better; it never tells you to let go."),
		new Quote("Tình duyên cũng giống như tu đạo, không trải qua vài kiếp nạn làm sao biết chân tình sâu nặng. Chút trắc trở trong bát tự chính là bài kiểm tra ông trời dành riêng cho hai người.", "Love is like a long practice: without a few trials, how would you know how deep it runs? A little friction in the chart is simply a test made for the two of you."),
		new Quote("Thiên cơ chỉ lộ ra một nửa, nửa còn lại nằm ở cách hai người đối đãi với nhau mỗi ngày. Chỉ cần tâm hướng về nhau, mọi sự xung khắc đều có thể hóa giải.", "Fate shows only half the picture; the other half is how you treat each other every day. As long as your hearts turn toward each other, every clash can be undone."),
		new Quote("Hợp hay khắc chỉ là khởi đầu của một câu chuyện. Viết tiếp thành bi kịch hay viên mãn, ngòi bút nằm trong tay hai người.", "Match or clash is only how a story begins. Whether it ends in sorrow or in joy, the pen is in your two hands."),
		new Quote("Duyên phận giống như hạt giống trời ban, quẻ bói chỉ cho biết đất này cằn cỗi hay màu mỡ, còn hoa có nở rộ hay không hoàn toàn nhờ vào công sức vun trồng của cả hai.", "Love is a seed from heaven. A reading can only say whether the soil is poor or rich; whether the flower blooms depends entirely on how the two of you tend it."),
		new Quote("Thiên thư có thể đoán trước sóng gió, nhưng không thể đo được sự vững chãi của đôi bàn tay đang nắm chặt. Sóng gió càng lớn, tình cảm càng thêm bền chặt.", "The heavens may foresee storms, but they cannot measure how firmly two hands hold on. The bigger the storm, the stronger the bond."),
		new Quote("Đừng vì một lời phán của thiên cơ mà đánh mất người thương trước mắt. Đạo của tình yêu không nằm trên trang giấy tử vi, mà nằm ở sự bao dung trong từng nhịp thở.", "Don't lose the one you love over a single verdict of fate. The way of love isn't written in a horoscope; it lives in the patience of every breath."),
		new Quote("Mệnh lý có lúc thăng trầm, tình người quý ở chỗ không rời bỏ. Cùng nhau bước qua ngày giông bão, ắt sẽ thấy cầu vồng rực rỡ nhất.", "Fortune rises and falls; what makes love precious is never walking away. Walk through the storm together and you will see the brightest rainbow."),
		new Quote("Thuận vợ thuận chồng, tát biển Đông cũng cạn. Hai người đồng lòng thì lá số nào cũng phải nhường đường.", "When husband and wife agree, they could empty the sea. When two hearts are one, any chart has to make way."),
		new Quote("Không có đôi nào hợp sẵn, chỉ có đôi biết nhường nhau mà hợp. Một câu nói nhẹ hơn mỗi ngày, hơn trăm lá bùa hóa giải.", "No couple is born a match; couples become one by giving way. One gentler word a day is worth more than a hundred charms.")
	};

	public static readonly Quote[] Strong = new Quote[12]
	{
		new Quote("Nếu cúi đầu trước hai chữ 'xung khắc' là thuận theo thiên mệnh, vậy ta tình nguyện cùng người nghịch lại cả càn khôn để viết nên một kết cục khác.", "If bowing to the word 'clash' is obeying fate, then I'd rather defy heaven and earth with you and write a different ending."),
		new Quote("Thiên đạo vô tình phán duyên mỏng, nhân gian hữu ý nguyện bạc đầu. Bát tự có thể không hợp, nhưng chỉ cần lòng người kiên định, trời cao cũng chẳng thể chia lìa.", "Heaven coldly calls the bond thin; people on earth vow to grow old together. The chart may not match, but with steadfast hearts not even the sky can part you."),
		new Quote("Kẻ phàm phu tin vào số mệnh đã an bài, người tu tâm tin vào 'nhân định thắng thiên'. Hạnh phúc của hai ta, không mượn một quẻ bói để định đoạt.", "Ordinary people believe fate is fixed; the wise believe people can overcome heaven. Our happiness will not be decided by a fortune reading."),
		new Quote("Trên đời này làm gì có đôi lứa nào sinh ra đã hoàn hảo cho nhau. Sự tương khắc trong lá số chỉ là thử thách để chứng minh tình yêu của hai người đủ lớn để vượt qua tất cả.", "No couple in this world is born perfect for each other. A clash in the chart is just a challenge to prove your love is big enough to overcome it all."),
		new Quote("Thiên mệnh phán ta và người mệnh cách tương khắc, không thể bạc đầu. Nếu thuận theo ý trời là phải buông tay, vậy ta tình nguyện nghịch thiên mà đi, lấy cả đời này để chứng minh nhân định thắng thiên.", "Fate says our destinies clash and we will never grow old together. If obeying heaven means letting go, I will walk against heaven and spend my whole life proving people can win."),
		new Quote("Thế gian đều nói bát tự bất hợp, duyên phận khó thành. Nhưng nếu cúi đầu trước quẻ bói mới là thuận đạo, vậy ta thà làm kẻ phàm phu điên cuồng chống lại cả thiên địa để nắm chặt tay người.", "Everyone says our charts don't match and our bond won't last. If bowing to a reading is the right way, I'd rather be the mad mortal who fights heaven and earth to hold your hand."),
		new Quote("Nếu tin vào một quẻ bói mà phải bỏ lỡ nhau mới là thuận theo tự nhiên, vậy ta tình nguyện nghịch lại cả trời đất này để cưới người.", "If missing each other because of one reading is the natural way, then I'll go against heaven and earth to marry you."),
		new Quote("Bát tự tương khắc thì đã sao? Nếu cúi đầu trước số mệnh là lẽ phải, ta thà làm kẻ điên chống lại cả càn khôn.", "So what if our charts clash? If bowing to fate is right, I'd rather be the madman who stands against the whole universe."),
		new Quote("Nếu cúi đầu trước cái gọi là 'mệnh số không hợp' mới là thuận theo ý trời, vậy ta tình nguyện làm kẻ điên cuồng nghịch lại cả càn khôn để ở bên người.", "If giving in to 'mismatched destinies' is the will of heaven, I'd gladly be the madman who turns the universe upside down to stay by your side."),
		new Quote("Nếu buông tay trước hai chữ 'xung khắc' là thuận theo thiên mệnh, vậy ta thà làm kẻ cuồng si chống lại cả thế gian này.", "If letting go at the word 'clash' is obeying fate, I'd rather be the fool in love who stands against the whole world."),
		new Quote("Cái gọi là nhân duyên thiên định, chẳng qua chỉ là cái cớ của kẻ yếu đuối. Ta muốn ở bên ai, thiên địa này cũng không ngăn nổi.", "So-called destined love is only the excuse of the weak. Whoever I choose to be with, heaven and earth cannot stop me."),
		new Quote("Thế gian vốn không có duyên định sẵn, chỉ có lòng người có đủ kiên định để nắm giữ hay không mà thôi.", "There is no love decided in advance; there are only hearts steady enough to hold on, or not.")
	};

	public static readonly Quote[] Destiny = new Quote[8]
	{
		new Quote("Mệnh là do mình quyết định, không phải do trời.", "Your destiny is yours to decide, not heaven's."),
		new Quote("Số mệnh chỉ có thể định ra điểm khởi đầu, còn đi đến đâu, nắm tay ai đến bạc đầu, tất cả đều nằm ở lựa chọn của chính chúng ta.", "Fate can only set the starting point. Where we go and whose hand we hold until our hair turns grey is our own choice."),
		new Quote("Quẻ bói chỉ đoán được quá khứ, không định đoạt được tương lai. Tương lai nằm ở bước chân dưới gót giày của chính ngươi.", "A reading can only guess the past, never decide the future. The future lies in the steps beneath your own feet."),
		new Quote("Ngoài kia có biết bao đôi không hợp tuổi vẫn sống viên mãn, hạnh phúc đến đầu bạc răng long. Đừng để một con số làm lung lay điều mình đang có.", "Countless couples whose ages 'don't match' live happily until old age. Don't let a number shake what you have."),
		new Quote("Đức năng thắng số. Sống tử tế với nhau mỗi ngày là lá bùa hộ mệnh tốt nhất.", "Virtue overcomes fate. Being kind to each other every day is the best charm there is."),
		new Quote("Tương lai không viết trên lá số, mà viết bằng những bữa cơm chung, những lần biết lắng nghe và những cái nắm tay không buông.", "The future isn't written in a chart; it's written in shared meals, in listening, and in hands that never let go."),
		new Quote("Trời sinh ra gió bão, người dựng nên mái nhà. Hai người cùng chung tay thì sóng gió nào cũng qua.", "Heaven sends the storms; people build the roof. Two people working together can weather any storm."),
		new Quote("Muốn biết duyên có bền không, đừng hỏi lá số, hãy hỏi chính trái tim mình có đủ kiên nhẫn và bao dung hay không.", "Want to know if your love will last? Don't ask a chart; ask whether your own heart has enough patience and kindness.")
	};

	public static readonly Quote[] Good = new Quote[4]
	{
		new Quote("Hợp tuổi là trời cho thuận gió, còn thuyền đi xa được hay không là ở tay chèo của hai người.", "A good match is a fair wind from heaven; how far the boat sails depends on the two of you rowing."),
		new Quote("Lá số đẹp chỉ là khởi đầu thuận lợi. Hạnh phúc thật sự đến từ sự chân thành và vun đắp mỗi ngày.", "A good chart is only a lucky start. Real happiness comes from sincerity and care, day after day."),
		new Quote("Duyên đã thuận, xin đừng xem nhẹ. Hoa đẹp mấy cũng cần người tưới nước mỗi sớm mai.", "Your bond is blessed; don't take it lightly. Even the loveliest flower needs watering every morning."),
		new Quote("Trời hợp người hợp, chỉ cần thêm chữ 'nhẫn' và chữ 'thương' là trọn vẹn một đời.", "Heaven and hearts agree; add patience and love, and a whole lifetime is complete.")
	};

	public static readonly Quote[] Closers = new Quote[6]
	{
		new Quote("Quẻ bói là để tham khảo, hạnh phúc là do tự tay mình nắm giữ.", "A reading is for reference; happiness is held in your own hands."),
		new Quote("Tương khắc trên giấy, tương hợp trong tim.", "A clash on paper, a match in the heart."),
		new Quote("Thiên mệnh khó cãi, nhưng chân tình có thể cảm hóa cả đất trời.", "Fate is hard to argue with, but true love can move heaven and earth."),
		new Quote("Đừng để vài dòng luận giải định đoạt cả một đời thương nhớ.", "Don't let a few lines of reading decide a lifetime of love."),
		new Quote("Xem cho vui, sống cho thật, thương cho trọn.", "Read it for fun, live it for real, love it fully."),
		new Quote("Tương lai do mình quyết định, không phải do số phận.", "The future is yours to decide, not fate's.")
	};

	public static IReadOnlyList<Quote> For(int score)
	{
		List<Quote> list = new List<Quote>();
		if (score >= 6)
		{
			list.AddRange(Good);
		}
		else if (score >= 4)
		{
			list.AddRange(Mild);
			list.AddRange(Destiny);
		}
		else
		{
			list.AddRange(Strong);
			list.AddRange(Mild);
			list.AddRange(Destiny);
		}
		return list;
	}

	public static Quote Pick(int score, int index)
	{
		IReadOnlyList<Quote> readOnlyList = For(score);
		return readOnlyList[(index % readOnlyList.Count + readOnlyList.Count) % readOnlyList.Count];
	}

	public static Quote Closer(int index)
	{
		return Closers[(index % Closers.Length + Closers.Length) % Closers.Length];
	}
}
