using System.Collections.Generic;

namespace SysInfoWpf.Services.Partition;

public static class PartitionText
{
	public static bool English;

	private static readonly Dictionary<string, string> En = new Dictionary<string, string>
	{
		["Tạo phân vùng"] = "Create Partition",
		["Khôi phục phân vùng (quét vùng này)"] = "Partition Recovery (scan this area)",
		["Kiểm tra bề mặt"] = "Surface Test",
		["Di chuyển / Đổi kích thước"] = "Move/Resize",
		["Mở rộng phân vùng"] = "Extend Partition",
		["Gộp phân vùng"] = "Merge Partition",
		["Chia phân vùng"] = "Split Partition",
		["Sao chép phân vùng"] = "Copy Partition",
		["Xóa phân vùng"] = "Delete Partition",
		["Định dạng phân vùng"] = "Format Partition",
		["Đặt tên"] = "Label",
		["Đổi ký tự ổ"] = "Change Letter",
		["Căn chỉnh phân vùng"] = "Align Partition",
		["Kiểm tra hệ thống tệp"] = "Check File System",
		["Xóa sạch phân vùng"] = "Wipe Partition",
		["Thuộc tính"] = "Properties",
		["Trình hướng dẫn"] = "Wizard",
		["Thao tác ổ đĩa · Ổ "] = "Disk Operations · Disk ",
		["Vùng chưa phân vùng"] = "Unallocated Space",
		["Thay đổi phân vùng"] = "Change Partition",
		["Quản lý phân vùng"] = "Partition Management",
		["Khôi phục dữ liệu..."] = "Data Recovery...",
		["Định dạng"] = "Format",
		["Xóa"] = "Delete",
		["Mở rộng"] = "Extend",
		["Gộp"] = "Merge",
		["Chia"] = "Split",
		["Sao chép"] = "Copy",
		["Căn chỉnh"] = "Align",
		["Mở trong File Explorer"] = "Explore",
		["Chuyển FAT sang NTFS"] = "Convert FAT to NTFS",
		["Đổi cỡ cluster (giữ dữ liệu)"] = "Change Cluster Size",
		["Chuyển NTFS sang FAT32 (giữ dữ liệu)"] = "Convert NTFS to FAT32",
		["Đổi số serial"] = "Change Serial Number",
		["Đổi mã loại phân vùng"] = "Change Partition Type ID",
		["Sửa phân vùng RAW..."] = "Fix RAW Partition...",
		["Kiểm tra căn chỉnh tất cả phân vùng"] = "Check Alignment (All Partitions)",
		["Xóa tất cả phân vùng"] = "Delete All Partitions",
		["Kiểm tra bề mặt ổ (tìm sector lỗi)"] = "Surface Test",
		["Khôi phục phân vùng..."] = "Partition Recovery...",
		["Sửa ổ RAW..."] = "Fix RAW Disk...",
		["Xóa sạch ổ (Wipe)"] = "Wipe Disk",
		["Khởi tạo ổ (GPT)"] = "Initialize Disk (GPT)",
		["Áp dụng thay đổi"] = "Apply Changes",
		["Hủy mọi thay đổi"] = "Discard All Changes",
		["Hoàn tác"] = "Undo",
		["Làm lại"] = "Redo",
		["Đọc lại ổ đĩa"] = "Reload Disks",
		["Xuất nhật ký + bản sao lưu"] = "Export Logs + Backups",
		["Điều khoản & nguyên tắc an toàn"] = "Terms & Safety Rules",
		["Phím tắt"] = "Shortcuts",
		["Khôi phục phân vùng"] = "Partition Recovery",
		["Đo tốc độ ổ"] = "Disk Benchmark",
		["Kiểm tra bảng phân vùng"] = "Check Partition Table",
		["Đọc lại"] = "Reload",
		["Hướng dẫn"] = "Manual",
		["Danh sách ổ đĩa / phân vùng"] = "Disk / Partition List",
		["Bản đồ ổ"] = "Disk Map",
		["Chú giải"] = "Legend",
		["Khôi phục phân vùng (quét phân vùng bị mất)"] = "Partition Recovery (scan lost partitions)",
		["Quản lý BitLocker"] = "BitLocker Manager",
		["Chuyển Windows sang ổ khác"] = "Migrate OS to Another Disk",
		["Sao chép ổ"] = "Copy Disk",
		["Khôi phục dữ liệu"] = "Data Recovery",
		["Căn chỉnh tất cả phân vùng (kiểm tra 4K)"] = "Align All Partitions (check 4K)",
		["Xóa sạch ổ"] = "Wipe Disk",
		["Chuyển GPT ↔ MBR / Khởi tạo ổ (ổ trống)"] = "Convert GPT ↔ MBR / Initialize (empty disk)",
		["Chuyển MBR sang GPT (ổ Windows, giữ dữ liệu)"] = "Convert MBR to GPT (system disk)",
		["Dựng lại khởi động (MBR / BCD)"] = "Rebuild MBR / BCD",
		["Chuyển GPT ↔ MBR giữ dữ liệu (ổ dữ liệu)"] = "Convert GPT ↔ MBR (data disk, keep data)",
		["Chuyển ổ động sang cơ bản (ổ trống)"] = "Convert Dynamic Disk to Basic (empty)",
		["Sửa ổ RAW"] = "Fix RAW Disk",
		["Thuộc tính ổ"] = "Disk Properties",
		["Tạo phân vùng (vùng trống)"] = "Create Partition (unallocated)",
		["_Chung"] = "_General",
		["_Xem"] = "_View",
		["Ổ _đĩa"] = "_Disk",
		["_Phân vùng"] = "_Partition",
		["Ổ đ_ộng"] = "D_ynamic Disk",
		["_Trình hướng dẫn"] = "_Wizard",
		["Trợ _giúp"] = "_Help",
		["Phân vùng"] = "Partition",
		["Dung lượng"] = "Capacity",
		["Đã dùng"] = "Used",
		["Chưa dùng"] = "Unused",
		["Hệ thống tệp"] = "File System",
		["Loại"] = "Type",
		["Trạng thái"] = "Status",
		["Hoạt động & Hệ thống"] = "Active & System",
		["Khởi động"] = "Boot",
		["Ẩn"] = "Hidden",
		["Không"] = "None",
		["Khác"] = "Other",
		["Chưa phân vùng"] = "Unallocated",
		["*: Chưa phân vùng"] = "*: Unallocated",
		["GPT (Phân vùng dữ liệu)"] = "GPT (Data Partition)",
		["GPT (Phân vùng hệ thống EFI)"] = "GPT (EFI System partition)",
		["GPT (Phân vùng dành riêng)"] = "GPT (Reserved Partition)",
		["GPT (Phân vùng khôi phục)"] = "GPT (Recovery Partition)",
		["Chính"] = "Primary",
		["Áp dụng"] = "Apply",
		["Hệ điều hành"] = "OS",
		["Dữ liệu"] = "Data",
		["Hệ thống"] = "System",
		["Trống"] = "Free",
		["Hủy tất cả"] = "Discard",
		["Đã dùng: "] = "Used: ",
		[" thao tác đang chờ"] = " Operations Pending",
		["Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng."] = "This feature needs Administrator rights — click 'Restart with Admin rights' in the top banner."
	};

	public static int Count => En.Count;

	public static string T(string vi)
	{
		if ((!English && !LanguageManager.IsEnglish) || vi == null)
		{
			return vi;
		}
		if (!En.TryGetValue(vi, out var value))
		{
			return LanguageManager.Translate(vi, toEnglish: true);
		}
		return value;
	}
}
