using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.Uninstall;

internal readonly record struct DeepTally(int Files, int Keys, int Services, int Others)
{
	public int Total => Files + Keys + Services + Others;

	public static DeepTally Of(IEnumerable<DeepKind> kinds)
	{
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		foreach (DeepKind item in kinds ?? Enumerable.Empty<DeepKind>())
		{
			switch (item)
			{
			case DeepKind.Folder:
			case DeepKind.Shortcut:
			case DeepKind.File:
				num++;
				break;
			case DeepKind.Registry:
			case DeepKind.Startup:
			case DeepKind.RegValue:
				num2++;
				break;
			case DeepKind.Service:
			case DeepKind.Driver:
				num3++;
				break;
			default:
				num4++;
				break;
			}
		}
		return new DeepTally(num, num2, num3, num4);
	}

	public DeepTally Add(DeepTally b)
	{
		return new DeepTally(Files + b.Files, Keys + b.Keys, Services + b.Services, Others + b.Others);
	}

	public (string Vi, string En) Text()
	{
		string text = $"Đã xoá {Files} tệp / thư mục, {Keys} khoá registry, {Services} dịch vụ";
		string text2 = $"Deleted {Files} files / folders, {Keys} registry keys, {Services} services";
		if (Others > 0)
		{
			text += $", {Others} mục khác";
			text2 += $", {Others} other items";
		}
		return (Vi: text, En: text2);
	}
}
