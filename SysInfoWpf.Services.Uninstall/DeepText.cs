namespace SysInfoWpf.Services.Uninstall;

internal static class DeepText
{
	public static (string Vi, string En) Why(DeepItem i)
	{
		(string, string) result = i.Why switch
		{
			DeepWhy.InstallDir => ("Thư mục cài của phần mềm", "The app's install folder"), 
			DeepWhy.PointsInto => ("Trỏ vào thư mục phần mềm đã gỡ", "Points into the removed app's folder"), 
			DeepWhy.ExactName => ("Trùng đúng tên phần mềm", "Exact app name match"), 
			DeepWhy.UnderPublisher => ("Nằm dưới tên nhà phát hành, trùng tên phần mềm", "Under the publisher, matches the app name"), 
			DeepWhy.AllWords => ("Chứa đủ các từ trong tên phần mềm — chưa chắc, kiểm tra", "Contains every word of the app name — unsure, review"), 
			DeepWhy.OneWord => ("Chứa một từ trong tên phần mềm — chưa chắc, kiểm tra kỹ", "Contains one word of the app name — unsure, review carefully"), 
			DeepWhy.PublisherFolder => ("Thư mục / khoá của nhà phát hành — chưa chắc", "Publisher folder / key — unsure"), 
			DeepWhy.OwnUninstallKey => ("Mục gỡ cài đặt của phần mềm còn sót", "The app's leftover uninstall entry"), 
			DeepWhy.OrphanUninstallKey => ("Mục gỡ cài đặt mồ côi (trỏ vào thư mục đã gỡ)", "Orphaned uninstall entry (points into the removed folder)"), 
			DeepWhy.StorePackageData => ("Dữ liệu của gói Store đã gỡ", "Data of the removed Store package"), 
			DeepWhy.MissingTarget => ("Tệp nó trỏ tới đã không còn", "The file it points to no longer exists"), 
			_ => ("", ""), 
		};
		if (i.SharedWith.Length > 0)
		{
			return (Vi: result.Item1 + " · phần mềm khác còn dùng: " + i.SharedWith, En: result.Item2 + " · still used by: " + i.SharedWith);
		}
		return result;
	}
}
