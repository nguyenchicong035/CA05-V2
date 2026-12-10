using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Views.Partition;

public sealed class TypeIdDialog : PDialog
{
	private readonly PartInfo _p;

	private readonly bool _mbr;

	private readonly ComboBox _c;

	private readonly TextBox _custom;

	public PartitionOperation Result;

	private static readonly (string Name, string Gpt, string Mbr)[] Types = new (string, string, string)[4]
	{
		("Dữ liệu cơ bản (Windows)", "{ebd0a0a2-b9e5-4433-87c0-68b6b72699c7}", "07"),
		("Khôi phục Windows (Recovery)", "{de94bba4-06d1-4d40-a16a-bfd50179d6ac}", "27"),
		("Linux filesystem", "{0fc63daf-8483-4772-8e79-3d69d8477de4}", "83"),
		("FAT32 (MBR)", "", "0C")
	};

	public TypeIdDialog(Window owner, PartInfo p, bool mbr)
		: base(owner, "Đổi mã loại phân vùng " + p.Title, "Thêm vào hàng đợi", 560.0)
	{
		_p = p;
		_mbr = mbr;
		Banner("Đổi mã loại sai có thể làm Windows ẩn phân vùng hoặc không khởi động được. Chỉ đổi khi biết rõ mục đích. Dữ liệu không bị xóa.", Color.FromRgb(254, 243, 199), Color.FromRgb(146, 64, 14));
		Text("Mã hiện tại: " + (mbr ? p.MbrType.ToString("X2") : p.GptType), 12.5);
		_c = Combo("Mã mới", Types.Where(((string Name, string Gpt, string Mbr) t) => (mbr ? t.Mbr : t.Gpt).Length > 0).Select((Func<(string, string, string), object>)(((string Name, string Gpt, string Mbr) t) => t.Name + "  " + (mbr ? t.Mbr : t.Gpt))), null);
		_custom = Input("Hoặc nhập mã khác (" + (mbr ? "2 chữ số hex, VD 07" : "GUID dạng {xxxxxxxx-...}") + ")", "");
	}

	protected override bool Validate()
	{
		string text = _custom.Text.Trim();
		if (text.Length == 0)
		{
			string obj = (_c.SelectedItem as string) ?? "";
			text = obj.Substring(obj.LastIndexOf(' ') + 1);
		}
		if (!(_mbr ? Regex.IsMatch(text, "^[0-9A-Fa-f]{2}$") : Guid.TryParse(text.Trim(new char[2] { '{', '}' }), out var _)))
		{
			PMsg.Info(this, "Mã không hợp lệ.", Title);
			return false;
		}
		if (!_mbr && !text.StartsWith("{"))
		{
			text = "{" + text + "}";
		}
		Result = new PartitionOperation
		{
			Kind = OpKind.ChangeType,
			DiskNumber = _p.DiskNumber,
			PartitionNumber = _p.PartitionNumber,
			Value = text,
			OldValue = (_mbr ? _p.MbrType.ToString("X2") : _p.GptType),
			AuxLetter = (_mbr ? 'M' : 'G'),
			Description = PDialog.L("Đổi mã loại " + _p.Title + " → " + text, "Change type ID " + _p.Title + " → " + text)
		};
		return true;
	}
}
