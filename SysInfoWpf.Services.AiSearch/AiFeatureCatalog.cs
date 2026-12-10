using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.AiSearch;

public static class AiFeatureCatalog
{
	public static readonly (string Page, string TitleKey, string Icon)[] Pages = new (string, string, string)[17]
	{
		("sum", "nav.sum", "dash"),
		("dmi", "nav.dmi", "dmi"),
		("pwr", "nav.pwr", "bat"),
		("pwrtest", "nav.pwrtest", "volt"),
		("mb", "nav.mbpage", "board"),
		("cpu", "nav.cpu", "cpu"),
		("ai", "nav.ai", "cpu"),
		("gpu", "nav.gpu", "gpu"),
		("ram", "nav.ram", "ram"),
		("sto", "nav.sto", "disk"),
		("part", "nav.part", "disk"),
		("disp", "nav.disp", "disp"),
		("sens", "nav.sens", "temp"),
		("os", "nav.os", "os"),
		("mm", "nav.mm", "audio"),
		("net", "nav.net", "net"),
		("per", "nav.per", "usb")
	};

	private static readonly Dictionary<string, (string UseVi, string UseEn, string SynVi, string SynEn)> PageUse = new Dictionary<string, (string, string, string, string)>
	{
		["sum"] = ("Xem cấu hình máy: CPU, RAM, ổ cứng, card đồ họa, màn hình, pin trên một trang", "View the PC's specs: CPU, RAM, storage, graphics, display and battery on one page", "xem cấu hình máy, cấu hình máy tính, thông số máy, máy mình là máy gì, thông tin máy, tóm tắt cấu hình, cấu hình laptop", "view PC specs, computer specifications, system information, what computer do I have, system summary, laptop specs"),
		["dmi"] = ("Số serial, model máy, hãng sản xuất, phiên bản và ngày BIOS", "Serial number, model, manufacturer, BIOS version and date", "số serial máy, model máy, mã máy, phiên bản BIOS, hãng sản xuất máy, service tag, SMBIOS", "serial number, model number, service tag, BIOS version, manufacturer, SMBIOS"),
		["pwr"] = ("Xem tình trạng pin, độ chai pin, dung lượng thiết kế, sạc và chế độ năng lượng", "Check battery health, wear level, design capacity, charging and power plan", "kiểm tra pin, tình trạng pin, độ chai pin, pin chai bao nhiêu phần trăm, dung lượng pin, sạc pin, sức khoẻ pin, pin laptop", "check battery, battery health, battery wear, battery capacity, charging, laptop battery"),
		["pwrtest"] = ("Kiểm tra pin thật: xả pin có kiểm soát, đo thời gian dùng pin, pin tụt nhanh", "Real battery test: controlled discharge, measure runtime, battery draining fast", "test pin, kiểm tra pin, đo pin, pin tụt nhanh, pin hao nhanh, pin dùng được bao lâu, xả pin, laptop yếu pin", "battery test, test battery, battery drains fast, battery runtime, discharge test, weak battery"),
		["mb"] = ("Bo mạch chủ, chipset, BIOS và các khe cắm của máy", "Motherboard, chipset, BIOS and the PC's slots", "bo mạch chủ, mainboard, main máy, chipset, model main, khe cắm", "motherboard, mainboard, chipset, board model, slots"),
		["cpu"] = ("Thông tin bộ xử lý: tên chip, số nhân luồng, xung nhịp, nhiệt độ", "Processor info: chip name, cores and threads, clock speed, temperature", "bộ xử lý, chip máy, CPU đời mấy, số nhân, số luồng, xung nhịp, nhiệt độ CPU, chip Intel, chip AMD", "processor, CPU model, cores, threads, clock speed, CPU temperature, Intel, AMD"),
		["ai"] = ("Máy có bộ xử lý AI (NPU) không, đo tốc độ AI của NPU, CPU, card đồ họa", "Does the PC have an AI processor (NPU), measure AI speed of NPU, CPU and GPU", "NPU, máy có chạy AI không, Copilot+ PC, TOPS, tốc độ AI, chip AI", "NPU, can this PC run AI, Copilot+ PC, TOPS, AI performance"),
		["gpu"] = ("Card đồ họa rời và tích hợp: tên card, bộ nhớ, driver, nhiệt độ", "Discrete and integrated graphics: card name, memory, driver, temperature", "card màn hình, card đồ hoạ, VGA, GPU, card rời, card onboard, NVIDIA, Radeon, Intel Graphics, driver card màn hình, nhiệt độ GPU", "graphics card, video card, GPU, discrete GPU, integrated graphics, NVIDIA, Radeon, GPU driver, GPU temperature"),
		["ram"] = ("Dung lượng RAM, bus, timing, số khe trống để nâng cấp", "RAM capacity, speed, timings, free slots for upgrading", "bộ nhớ RAM, dung lượng RAM, bus RAM, nâng cấp RAM, khe RAM trống, RAM bao nhiêu GB, kiểm tra RAM", "memory, RAM size, RAM speed, upgrade RAM, free RAM slots, how much RAM, check RAM"),
		["sto"] = ("Kiểm tra ổ cứng: sức khoẻ S.M.A.R.T, nhiệt độ, giờ chạy, đo tốc độ đọc ghi, quản lý phân vùng", "Check drives: S.M.A.R.T health, temperature, power-on hours, read/write benchmark, partitions", "kiểm tra ổ cứng, sức khoẻ ổ cứng, sức khoẻ SSD, S.M.A.R.T, SMART, ổ cứng sắp hỏng, ổ chết, ổ cứng bị lỗi, bad sector, nhiệt độ ổ cứng, tốc độ ổ cứng, đo tốc độ SSD, test ổ cứng, ổ SSD, ổ HDD", "check hard drive, drive health, SSD health, SMART status, failing drive, dead disk, bad sectors, drive temperature, disk speed test, SSD benchmark, HDD"),
		["part"] = ("Chia, gộp, tạo, xoá phân vùng an toàn; mở rộng ổ C; phục hồi dữ liệu", "Safely split, merge, create and delete partitions; extend drive C; data recovery", "chia ổ cứng, chia ổ, chia phân vùng, gộp ổ, tạo ổ D, mở rộng ổ C, xoá phân vùng, phục hồi dữ liệu, lấy lại file đã xoá", "partition drive, split drive, merge partitions, extend C drive, create D drive, delete partition, data recovery"),
		["disp"] = ("Thông số màn hình: model, độ phân giải, tần số quét, kích thước, dải màu", "Display specs: model, resolution, refresh rate, size, color gamut", "thông số màn hình, độ phân giải, tần số quét, bao nhiêu Hz, màn hình bao nhiêu inch, dải màu sRGB, tấm nền màn hình", "display specs, screen resolution, refresh rate, Hz, screen size, inches, color gamut, sRGB, panel"),
		["sens"] = ("Theo dõi nhiệt độ, quạt, điện áp, công suất: máy nóng, quạt kêu to", "Monitor temperatures, fans, voltages and power: PC running hot, loud fan", "máy nóng, nhiệt độ máy, nhiệt độ CPU, nhiệt độ GPU, quạt kêu to, tốc độ quạt, quá nhiệt, điện áp, công suất, cảm biến", "temperature, overheating, PC running hot, CPU temperature, GPU temperature, fan speed, loud fan, voltage, power draw, sensors"),
		["os"] = ("Phiên bản Windows, bản dựng, ngày cài, bảo mật (Secure Boot, BitLocker)", "Windows version, build, install date, security (Secure Boot, BitLocker)", "phiên bản Windows, Windows bản nào, Windows 10 hay 11, build Windows, ngày cài Windows, hệ điều hành, Secure Boot", "Windows version, which Windows, Windows 10 or 11, build number, install date, operating system, Secure Boot"),
		["mm"] = ("Loa, micro và thiết bị âm thanh của máy", "The PC's speakers, microphones and audio devices", "loa, micro, âm thanh, card âm thanh, mất tiếng, loa không kêu, micro không nhận, tai nghe", "speakers, microphone, audio devices, sound card, no sound, mic not working, headphones"),
		["net"] = ("Card mạng Wi-Fi, LAN, địa chỉ IP, địa chỉ MAC", "Wi-Fi and LAN adapters, IP address, MAC address", "card mạng, card wifi, Wi-Fi, mạng LAN, địa chỉ IP, địa chỉ MAC, tốc độ kết nối mạng", "network adapter, Wi-Fi card, Ethernet, LAN, IP address, MAC address, link speed"),
		["per"] = ("Cổng USB, bàn phím, chuột, thiết bị cắm ngoài", "USB ports, keyboard, mouse and external devices", "cổng USB, cổng cắm, USB-C, Thunderbolt, bàn phím, chuột, webcam, thiết bị ngoại vi", "USB ports, USB-C, Thunderbolt, keyboard, mouse, webcam, peripherals")
	};

	private static readonly Dictionary<string, (string En, string UseVi, string UseEn, string SynVi, string SynEn)> ToolUse = new Dictionary<string, (string, string, string, string, string)>
	{
		["Test thiết bị"] = ("Device test", "Kiểm tra màn hình, bàn phím, loa, micro, camera, chuột, touchpad có hoạt động không", "Check whether screen, keyboard, speakers, mic, camera, mouse and touchpad work", "test bàn phím, kiểm tra bàn phím, test màn hình, điểm chết màn hình, hở sáng, test loa, test micro, test camera, test chuột, test touchpad, liệt phím", "keyboard test, test keyboard, screen test, dead pixels, speaker test, mic test, camera test, mouse test, touchpad test"),
		["Dung lượng ổ"] = ("Disk usage", "Ổ đầy: xem thư mục, tệp nào chiếm nhiều dung lượng nhất", "Disk full: see which folders and files use the most space", "ổ C đầy, ổ đầy, hết dung lượng, thư mục nào nặng, cái gì chiếm ổ cứng, dung lượng ổ cứng, phân tích dung lượng", "C drive full, disk full, out of space, what is using disk space, folder sizes, disk usage analyzer"),
		["Dọn rác & Zalo"] = ("Junk cleanup & Zalo", "Máy chạy chậm, ổ C đầy: dọn tệp rác, tệp tạm, bộ nhớ đệm, dữ liệu Zalo", "Slow PC, full C drive: clean junk, temp files, caches and Zalo data", "máy chạy chậm, đầy ổ C, ổ C đầy, xoá file rác, dọn rác máy tính, dọn dẹp ổ cứng, giải phóng dung lượng, máy lag, máy giật", "slow PC, C drive full, delete junk files, clean up disk, free up space, PC lagging"),
		["Windows Update"] = ("Windows Update", "Tạm dừng, chặn hoặc bật lại Windows tự cập nhật", "Pause, block or re-enable automatic Windows updates", "chặn windows update, tắt windows update, tắt cập nhật windows, dừng cập nhật, windows tự cập nhật, tạm dừng update, bật lại windows update", "block Windows Update, disable Windows Update, stop updates, pause updates, turn off automatic updates"),
		["Khóa phiên bản"] = ("Version lock", "Giữ Windows ở phiên bản hiện tại, không cho tự nâng cấp lên bản mới", "Keep Windows on its current version, block feature upgrades", "khoá phiên bản windows, không lên windows 11, chặn nâng cấp windows, giữ phiên bản 23H2, chặn lên bản mới", "lock Windows version, block Windows 11 upgrade, stop feature updates, stay on current version"),
		["Chặn Driver Update"] = ("Block driver updates", "Ngăn Windows tự cài đè driver (card màn hình, âm thanh…)", "Stop Windows from overwriting drivers (graphics, audio…)", "chặn cập nhật driver, windows tự cài driver, giữ driver cũ, driver bị thay, chặn driver card màn hình", "block driver updates, Windows replaces drivers, keep old driver, stop automatic driver install"),
		["Ứng dụng khởi động"] = ("Startup apps", "Máy khởi động chậm, chạy chậm: tắt ứng dụng tự chạy cùng Windows", "Slow boot, slow PC: disable apps that start with Windows", "máy khởi động chậm, mở máy lâu, máy chạy chậm, tắt ứng dụng khởi động cùng windows, phần mềm tự chạy, startup", "slow boot, slow startup, slow PC, disable startup programs, apps starting with Windows"),
		["Cài lại ứng dụng đã gỡ"] = ("Reinstall removed apps", "Lỡ xoá ứng dụng có sẵn của Windows (Máy tính, Ảnh, Store…), cài lại", "Reinstall built-in Windows apps removed by mistake (Calculator, Photos, Store…)", "mất máy tính calculator, mất ứng dụng ảnh, lỡ xoá store, cài lại ứng dụng windows, khôi phục app mặc định", "restore Calculator, reinstall Photos, reinstall Microsoft Store, restore built-in apps"),
		["Gỡ Bloatware"] = ("Remove bloatware", "Gỡ phần mềm rác, ứng dụng cài sẵn của hãng cho máy nhẹ hơn", "Remove preinstalled junk apps to lighten the PC", "gỡ phần mềm rác, gỡ app cài sẵn, xoá ứng dụng thừa, bloatware, gỡ McAfee, gỡ Candy Crush, máy nặng", "remove bloatware, uninstall preinstalled apps, delete junk apps, remove McAfee"),
		["Chặn ứng dụng (Firewall)"] = ("Block apps (Firewall)", "Chặn hoặc cho phép từng phần mềm truy cập Internet bằng Windows Firewall", "Block or allow each app's Internet access with Windows Firewall", "chặn phần mềm vào mạng, chặn internet cho ứng dụng, tường lửa, chặn app kết nối mạng, firewall", "block app internet access, firewall rule, block program from network, firewall app blocker"),
		["Tiết kiệm pin"] = ("Battery saver", "Chế độ năng lượng, hiệu năng cao, ngủ đông, tắt Turbo khi dùng pin", "Power plans, high performance, hibernate, disable Turbo on battery", "tiết kiệm pin, kéo dài thời gian pin, chế độ hiệu năng cao, ngủ đông, hibernate, fast startup, pin nhanh hết", "save battery, longer battery life, high performance mode, hibernate, fast startup, power plan"),
		["Lịch vạn niên"] = ("Perpetual Calendar", "Bấm đồng hồ thanh tác vụ là hiện lịch âm Việt Nam thay khay lịch Windows (Cài / Gỡ)", "Click the taskbar clock to show the Vietnamese lunar calendar instead of the Windows calendar (install / uninstall)", "lịch âm, âm lịch, lịch vạn niên, xem ngày âm, can chi, ngày lễ âm lịch, đồng hồ thanh tác vụ", "lunar calendar, vietnamese calendar, lunar date, taskbar clock calendar, can chi, lunar holidays"),
		["Khay hệ thống"] = ("System tray", "Hiện nhiệt độ CPU, phần trăm pin, tốc độ mạng ngay trên thanh tác vụ", "Show CPU temperature, battery percent and network speed on the taskbar", "nhiệt độ CPU trên thanh tác vụ, tốc độ mạng trên taskbar, phần trăm pin, icon khay", "CPU temperature on taskbar, network speed on taskbar, battery percentage, tray icon"),
		["Tinh chỉnh Windows"] = ("Windows tweaks", "Tối ưu Windows cho máy nhanh, mượt hơn; chỉnh Explorer, thanh tác vụ, quyền riêng tư; xem trước và hoàn tác", "Optimize Windows for a faster, smoother PC; tweak Explorer, taskbar, privacy; preview and undo", "tối ưu windows, tăng tốc windows, máy chạy chậm, làm windows mượt hơn, tinh chỉnh, tweak windows, tắt quảng cáo windows", "optimize Windows, speed up Windows, slow PC, Windows tweaks, make Windows faster, turn off Windows ads"),
		["Mạng & Sửa lỗi Win"] = ("Network & Windows repair", "Không vào được mạng, lỗi Windows: sửa mạng, DNS, tệp hệ thống, máy in", "No Internet, Windows errors: fix network, DNS, system files, printers", "không vào được mạng, mất mạng, lỗi mạng, sửa lỗi windows, cứu hộ windows, lỗi DNS, wifi chập chờn", "no internet, network not working, fix Windows errors, DNS error, Wi-Fi keeps dropping"),
		["Dọn rác Temp"] = ("Clean temp files", "Xoá tệp tạm, bộ nhớ đệm trình duyệt cho máy nhanh hơn, ổ C trống hơn", "Delete temp files and browser caches for a faster PC and more free space", "xoá file tạm, xoá temp, dọn cache, xoá bộ nhớ đệm, dọn rác, máy chạy chậm", "delete temp files, clear cache, clean temporary files, junk files"),
		["Quản lý Zalo"] = ("Zalo manager", "Zalo chiếm nhiều dung lượng: dọn ảnh, video, tệp nhận qua Zalo", "Zalo using a lot of space: clean photos, videos and received files", "zalo nặng, zalo chiếm dung lượng, xoá dữ liệu zalo, dọn zalo", "Zalo using disk space, clean Zalo data"),
		["Tìm tệp trùng lặp"] = ("Find duplicate files", "Tìm và xoá tệp trùng để lấy lại dung lượng", "Find and delete duplicate files to free space", "file trùng, tệp trùng nhau, ảnh trùng, xoá file trùng lặp", "duplicate files, find duplicates, duplicate photos"),
		["Tệp lớn lâu không dùng"] = ("Large unused files", "Tìm tệp lớn lâu không mở để giải phóng ổ", "Find large files not opened for a long time to free disk space", "file lớn, tệp nặng, file lâu không dùng, tìm file to", "large files, big files, old unused files"),
		["Làm trống Thùng rác"] = ("Empty Recycle Bin", "Xoá hẳn tệp trong Thùng rác", "Permanently delete files in the Recycle Bin", "xoá thùng rác, dọn thùng rác, recycle bin", "empty recycle bin, clear trash"),
		["Dọn file cập nhật cũ"] = ("Clean old update files", "Xoá bản cập nhật cũ, thư mục Windows.old để lấy lại ổ C", "Remove old updates and Windows.old to reclaim drive C", "xoá windows.old, dọn bản cập nhật cũ, winsxs nặng, ổ C đầy sau khi cập nhật", "delete Windows.old, clean up old updates, WinSxS cleanup"),
		["Đổi DNS 1 chạm"] = ("One-click DNS change", "Mạng chậm, không vào được web, bị chặn trang: đổi DNS Cloudflare, Google", "Slow Internet, websites not loading or blocked: switch to Cloudflare or Google DNS", "đổi DNS, lỗi DNS, không vào được web, vào web bị chặn, mạng chậm, DNS 1.1.1.1, DNS 8.8.8.8", "change DNS, DNS error, websites not loading, blocked websites, slow internet, Cloudflare DNS, Google DNS"),
		["Làm mới mạng & Wi-Fi"] = ("Reset network & Wi-Fi", "Mất mạng, Wi-Fi chấm than vàng, không vào được Internet: làm mới mạng, xem mật khẩu Wi-Fi", "No network, Wi-Fi limited, cannot reach the Internet: reset networking, show Wi-Fi passwords", "không vào được mạng, mất mạng, wifi chập chờn, wifi chấm than vàng, reset mạng, xem mật khẩu wifi, flush dns, mạng có dấu chấm than", "no internet, Wi-Fi keeps dropping, limited connectivity, reset network, show Wi-Fi password, flush DNS"),
		["Dò đường mạng (traceroute)"] = ("Network trace (traceroute)", "Tìm chỗ mạng bị nghẽn, rớt gói, ping cao", "Find where the network is congested, dropping packets or high ping", "mạng lag, ping cao, rớt gói, traceroute, tracert, mạng nghẽn", "network lag, high ping, packet loss, traceroute"),
		["Bản quyền Windows & BIOS Key"] = ("Windows license & BIOS key", "Kiểm tra Windows đã kích hoạt chưa, lấy key bản quyền trong BIOS", "Check Windows activation, read the product key stored in the BIOS", "kích hoạt windows, bản quyền windows, key windows, windows chưa active, lấy key bios", "Windows activation, Windows license, product key, BIOS key, Windows not activated"),
		["BitLocker — tắt hết / bật lại mọi ổ"] = ("BitLocker — turn all drives off / on", "Tắt hoặc bật BitLocker mọi ổ một chạm, mở khoá ổ bị khoá, lưu mã khôi phục 48 số", "Turn BitLocker off or on for every drive, unlock locked drives, save the 48-digit recovery key", "tắt bitlocker, ổ bị khoá bitlocker, mã khôi phục bitlocker, mở khoá ổ, bitlocker hỏi key", "turn off BitLocker, BitLocker locked drive, BitLocker recovery key, unlock drive"),
		["Windows Defender — ép bật lại"] = ("Windows Defender — force back on", "Chẩn đoán vì sao Defender bị tắt và ép bật lại, kể cả khi đã bị dControl / Defender Control tắt hẳn", "Find out why Defender is off and force it back on, even after dControl / Defender Control turned it off", "bật lại windows defender, defender bị tắt, không bật được diệt virus, bảo mật windows trống, bảo vệ thời gian thực tắt", "turn Windows Defender back on, Defender disabled, cannot enable antivirus, Windows Security blank, real-time protection off"),
		["Tắt BitLocker vĩnh viễn (giải mã)"] = ("Turn off BitLocker permanently (decrypt)", "Giải mã ổ và chặn Windows tự mã hoá lại", "Decrypt the drive and stop Windows from encrypting it again", "tắt bitlocker vĩnh viễn, giải mã ổ cứng, tắt mã hoá ổ, chặn tự mã hoá", "disable BitLocker permanently, decrypt drive, turn off device encryption"),
		["Bật BitLocker (mã hóa ổ)"] = ("Turn on BitLocker (encrypt drive)", "Mã hoá ổ cứng để bảo vệ dữ liệu khi mất máy", "Encrypt the drive to protect data if the PC is lost", "bật bitlocker, mã hoá ổ cứng, bảo vệ dữ liệu", "enable BitLocker, encrypt drive, protect data"),
		["Tạm dừng / Bật lại bảo vệ BitLocker"] = ("Suspend / resume BitLocker protection", "Tạm dừng BitLocker trước khi cập nhật BIOS, bật lại sau đó", "Suspend BitLocker before a BIOS update, resume it afterwards", "tạm dừng bitlocker, cập nhật bios bitlocker", "suspend BitLocker, BIOS update BitLocker"),
		["Trạng thái TPM 2.0"] = ("TPM 2.0 status", "Máy có TPM 2.0, có đủ điều kiện lên Windows 11 không", "Does the PC have TPM 2.0 and is it ready for Windows 11", "kiểm tra TPM, máy có lên được windows 11 không, TPM 2.0", "check TPM, can this PC run Windows 11, TPM 2.0"),
		["Tinh chỉnh 1 chạm"] = ("One-click tweaks", "Bật tắt nhanh menu chuột phải kiểu cũ, VBS, Game DVR, đồng bộ giờ Việt Nam", "Quick toggles: classic context menu, VBS, Game DVR, Vietnam time sync", "menu chuột phải kiểu win 10, tắt VBS tăng FPS, sai giờ, đồng bộ giờ, game DVR", "classic right-click menu, disable VBS, wrong clock, sync time, Game DVR"),
		["RAM, BSOD & tệp hệ thống"] = ("RAM, BSOD & system files", "Màn hình xanh, máy treo, lỗi tệp hệ thống: SFC, DISM, giải phóng RAM, xem minidump", "Blue screen, freezes, corrupted system files: SFC, DISM, free RAM, read minidumps", "màn hình xanh, lỗi BSOD, máy bị treo, máy tự khởi động lại, lỗi tệp hệ thống, sfc scannow, DISM, giải phóng RAM", "blue screen, BSOD, PC freezes, random restarts, corrupted system files, sfc scannow, DISM, free RAM"),
		["Menu chuột phải"] = ("Right-click menu", "Chuột phải chậm, bị treo, xoay tròn: tìm và tắt mục gây lỗi", "Right-click slow, hanging or spinning: find and disable the culprit", "chuột phải chậm, chuột phải bị treo, menu chuột phải lỗi", "right click slow, context menu hangs"),
		["Công cụ hệ thống"] = ("System tools", "Mở nhanh Device Manager, Disk Management, Services, Task Manager, Event Viewer", "Quickly open Device Manager, Disk Management, Services, Task Manager, Event Viewer", "quản lý thiết bị, device manager, disk management, services, task manager, event viewer, regedit", "Device Manager, Disk Management, Services, Task Manager, Event Viewer, Registry Editor"),
		["Khởi động lại vào BIOS/UEFI"] = ("Restart into BIOS/UEFI", "Vào BIOS không cần bấm phím lúc khởi động", "Enter the BIOS without pressing keys at boot", "vào bios, vào uefi, không vào được bios, khởi động vào bios", "enter BIOS, boot to UEFI, restart to firmware"),
		["Sao lưu / Khôi phục Driver"] = ("Back up / restore drivers", "Lưu driver trước khi cài lại Windows, khôi phục sau", "Back up drivers before reinstalling Windows and restore them afterwards", "sao lưu driver, backup driver, lưu driver trước khi cài win, khôi phục driver", "back up drivers, driver backup, restore drivers"),
		["Điểm khôi phục hệ thống"] = ("System restore point", "Tạo điểm khôi phục để hoàn tác khi máy lỗi", "Create a restore point to undo changes if something breaks", "tạo điểm khôi phục, system restore, khôi phục hệ thống, quay lại hôm trước", "create restore point, system restore, roll back"),
		["Sửa máy in"] = ("Printer repair", "Máy in không in được, kẹt lệnh in, máy in offline", "Printer won't print, stuck jobs, printer offline", "máy in không in được, sửa máy in, lỗi máy in, kẹt lệnh in", "printer not printing, fix printer, printer error, stuck print job"),
		["Sửa lỗi máy in chia sẻ LAN"] = ("Fix LAN shared printer", "Không in được qua mạng LAN, lỗi 0x0000011b, 0x709", "Cannot print over the LAN, error 0x0000011b, 0x709", "in qua mạng lan, lỗi 0x0000011b, lỗi 0x709, máy in chia sẻ không kết nối", "print over LAN, error 0x0000011b, error 0x709, shared printer cannot connect"),
		["Sửa máy in theo mã lỗi"] = ("Fix printer by error code", "Máy in báo mã lỗi: tra cách sửa theo mã", "Printer shows an error code: look up the fix", "mã lỗi máy in, máy in báo lỗi 0x", "printer error code"),
		["Chia sẻ máy in LAN / thêm máy in chia sẻ"] = ("Share a printer on LAN / add a shared printer", "Chia sẻ máy in cho máy khác, thêm máy in chia sẻ trong mạng", "Share a printer with other PCs, add a shared network printer", "chia sẻ máy in, thêm máy in mạng, share máy in", "share printer, add network printer"),
		["Tự tìm & cài máy in trong mạng"] = ("Find & install network printers", "Tự tìm và cài máy in Wi-Fi, máy in mạng", "Find and install Wi-Fi and network printers automatically", "cài máy in, tìm máy in wifi, cài máy in mạng, thêm máy in", "install printer, find Wi-Fi printer, add network printer"),
		["Gỡ máy in trùng (Copy 1)"] = ("Remove duplicate printers (Copy 1)", "Gỡ máy in bị nhân bản Copy 1, Copy 2", "Remove duplicated printers named Copy 1, Copy 2", "máy in copy 1, máy in bị trùng", "printer Copy 1, duplicate printer"),
		["Sửa lỗi máy in"] = ("Printer troubleshooting", "Spooler lỗi, máy in offline, hàng đợi in kẹt, in trang test", "Spooler errors, printer offline, stuck queue, print a test page", "spooler lỗi, máy in offline, hàng đợi in bị kẹt, in trang test", "spooler error, printer offline, stuck print queue, test page"),
		["Test máy trên Web"] = ("Online PC test", "Kiểm tra máy nhanh trên trang web: bàn phím, màn hình, loa", "Quick PC test on a web page: keyboard, screen, speakers", "test máy online, kiểm tra máy trên web", "online PC test, web test")
	};

	private static readonly Dictionary<string, (string Vi, string En)> TweakSyn = new Dictionary<string, (string, string)>
	{
		["show_ext"] = ("hiện đuôi file, hiện phần mở rộng tệp, đuôi .exe", "show file extensions, file name extensions"),
		["show_hidden"] = ("hiện file ẩn, hiện thư mục ẩn", "show hidden files"),
		["explorer_thispc"] = ("mở This PC, mở My Computer", "open This PC"),
		["no_web_search"] = ("tắt Bing trong Start, tìm kiếm Start ra web", "turn off Bing in Start search"),
		["numlock_logon"] = ("NumLock tự bật", "NumLock on at startup"),
		["dark_mode"] = ("giao diện tối, nền tối, chế độ tối Windows", "dark theme, dark mode Windows"),
		["transparency_off"] = ("tắt hiệu ứng trong suốt, máy yếu giảm hiệu ứng", "disable transparency effects"),
		["storage_sense"] = ("tự dọn rác, ổ C đầy tự dọn", "automatic disk cleanup"),
		["sticky_keys_off"] = ("nhấn Shift 5 lần hiện bảng", "pressing Shift five times"),
		["edge_background_off"] = ("Edge chạy ngầm, Edge tốn RAM", "Edge running in background, Edge using RAM"),
		["taskbar_left"] = ("nút Start bên trái, thanh tác vụ kiểu Windows 10", "Start button on the left"),
		["widgets_off"] = ("tắt widget, tắt tin tức thời tiết thanh tác vụ", "disable widgets, remove news and weather"),
		["game_mode"] = ("chơi game mượt, tăng FPS, chế độ chơi game", "smoother gaming, more FPS"),
		["mouse_accel_off"] = ("tắt gia tốc chuột, chuột chơi game", "disable mouse acceleration"),
		["hags_on"] = ("tăng hiệu năng card đồ hoạ khi chơi game", "GPU scheduling for gaming"),
		["ad_id_off"] = ("tắt quảng cáo windows, quảng cáo cá nhân hoá, theo dõi quảng cáo", "turn off Windows ads, personalized ads, ad tracking"),
		["start_suggestions_off"] = ("tắt quảng cáo windows, quảng cáo trong Start, ứng dụng quảng cáo tự cài", "turn off Windows ads, Start menu ads, promoted apps"),
		["lockscreen_tips_off"] = ("tắt quảng cáo màn hình khoá, quảng cáo windows", "lock screen ads, Windows ads"),
		["tips_off"] = ("tắt thông báo gợi ý windows, quảng cáo windows", "Windows tips notifications, Windows ads"),
		["settings_ads_off"] = ("tắt quảng cáo trong Cài đặt windows", "ads in Windows Settings"),
		["copilot_off"] = ("tắt Copilot, tắt AI của Windows", "disable Copilot, turn off Windows AI"),
		["recall_off"] = ("tắt Recall, Windows chụp màn hình", "disable Recall, Windows screenshots"),
		["background_apps_off"] = ("ứng dụng chạy ngầm, tốn pin, máy chạy chậm", "background apps, battery drain, slow PC"),
		["autoplay_off"] = ("tắt tự chạy USB, virus USB", "disable USB autorun, USB virus"),
		["location_off"] = ("tắt định vị, tắt vị trí", "disable location"),
		["delivery_lan_off"] = ("windows update tốn mạng, chia sẻ cập nhật qua mạng", "Windows Update using bandwidth"),
		["smb1_off"] = ("tắt SMB1, WannaCry", "disable SMB1, WannaCry"),
		["region_date_vn"] = ("định dạng ngày Việt Nam, ngày tháng năm", "Vietnamese date format"),
		["region_time_24h"] = ("giờ 24h, định dạng giờ", "24 hour clock"),
		["region_number_vn"] = ("dấu phẩy thập phân, định dạng số Việt Nam, Excel dấu phẩy", "Vietnamese number format, decimal comma")
	};

	private static readonly Lazy<IReadOnlyList<FeatureEntry>> _entries = new Lazy<IReadOnlyList<FeatureEntry>>(() => (from g in PageEntries().Concat(ToolEntries()).Concat(TweakEntries()).Concat(OtherEntries())
			.ToList()
			.GroupBy((FeatureEntry e) => e.Key, StringComparer.Ordinal)
		select g.First()).ToList());

	public static IReadOnlyList<FeatureEntry> Entries => _entries.Value;

	private static string[] S(string csv)
	{
		return (from x in (csv ?? "").Split(',')
			select x.Trim() into x
			where x.Length > 0
			select x).ToArray();
	}

	private static FeatureEntry F(FeatureKind kind, string target, string titleVi, string titleEn, string descVi, string descEn, string synVi, string synEn, string icon = "")
	{
		return new FeatureEntry
		{
			Kind = kind,
			Target = target,
			TitleVi = titleVi,
			TitleEn = titleEn,
			DescVi = descVi,
			DescEn = descEn,
			SynVi = S(synVi),
			SynEn = S(synEn),
			IconKey = icon
		};
	}

	private static IEnumerable<FeatureEntry> PageEntries()
	{
		(string Page, string TitleKey, string Icon)[] pages = Pages;
		for (int i = 0; i < pages.Length; i++)
		{
			(string, string, string) tuple = pages[i];
			PageUse.TryGetValue(tuple.Item1, out (string, string, string, string) value);
			FeatureEntry featureEntry = F(FeatureKind.Page, tuple.Item1, LanguageManager.Get(tuple.Item2, "vi"), LanguageManager.Get(tuple.Item2, "en"), SemanticRank.Text(value.Item1, LanguageManager.Get("desc." + tuple.Item1, "vi")), SemanticRank.Text(value.Item2, LanguageManager.Get("desc." + tuple.Item1, "en")), value.Item3, value.Item4, tuple.Item3);
			featureEntry.Key = SemanticSources.PageKey(tuple.Item1);
			yield return featureEntry;
		}
	}

	public static string ToolKey(ToolsSearchCore.SearchEntry e)
	{
		return SemanticSources.ToolKey(e.PageTag, e.SubTab, e.Title);
	}

	private static IEnumerable<FeatureEntry> ToolEntries()
	{
		foreach (ToolsSearchCore.SearchEntry allEntry in ToolsSearchCore.AllEntries)
		{
			ToolUse.TryGetValue(allEntry.Title, out (string, string, string, string, string) value);
			string text = ToolsSearchCore.PageLabel(allEntry.PageTag);
			FeatureEntry featureEntry = F(FeatureKind.Tool, allEntry.PageTag, allEntry.Title, value.Item1 ?? "", value.Item2 ?? text, value.Item3 ?? "", value.Item4, value.Item5);
			featureEntry.Key = ToolKey(allEntry);
			featureEntry.Tool = allEntry;
			featureEntry.Group = allEntry.Group;
			featureEntry.Keywords = allEntry.Keywords ?? Array.Empty<string>();
			yield return featureEntry;
		}
	}

	private static (string Vi, string En) TweakGroup(TweakLogic.Group g)
	{
		return g switch
		{
			TweakLogic.Group.General => (Vi: "Tinh chỉnh Windows › Chung", En: "Windows tweaks › General"), 
			TweakLogic.Group.Taskbar => (Vi: "Tinh chỉnh Windows › Thanh tác vụ & Snap", En: "Windows tweaks › Taskbar & Snap"), 
			TweakLogic.Group.Game => (Vi: "Tinh chỉnh Windows › Chơi game", En: "Windows tweaks › Gaming"), 
			TweakLogic.Group.BrowserAi => (Vi: "Tinh chỉnh Windows › Tính năng AI trong trình duyệt", En: "Windows tweaks › AI features in browsers"), 
			TweakLogic.Group.Region => (Vi: "Tinh chỉnh Windows › Ngày giờ và khu vực", En: "Windows tweaks › Date, time & region"), 
			TweakLogic.Group.Features => (Vi: "Tinh chỉnh Windows › Tính năng và dịch vụ cũ", En: "Windows tweaks › Legacy features & services"), 
			_ => (Vi: "Tinh chỉnh Windows › Cài đặt & quyền riêng tư", En: "Windows tweaks › Settings & privacy"), 
		};
	}

	private static IEnumerable<FeatureEntry> TweakEntries()
	{
		foreach (TweakLogic.Tweak item in TweakLogic.Catalog)
		{
			(string, string) tuple = TweakGroup(item.Group);
			TweakSyn.TryGetValue(item.Id, out (string, string) value);
			FeatureEntry featureEntry = F(FeatureKind.Tweak, item.Id, item.Vi, item.En, SemanticRank.Text(tuple.Item1, item.NoteVi), SemanticRank.Text(tuple.Item2, item.NoteEn), value.Item1, value.Item2, "tweak");
			featureEntry.Key = "tweak:" + item.Id;
			featureEntry.Group = ToolsSearchCore.ToolsSearchGroup.System;
			yield return featureEntry;
		}
	}

	private static IEnumerable<FeatureEntry> OtherEntries()
	{
		List<FeatureEntry> list = new List<FeatureEntry>
		{
			F(FeatureKind.Symptom, "WindowsUpdate", "Windows Update lỗi / kẹt tải", "Windows Update fails / stuck downloading", "Sửa theo triệu chứng: đặt lại thành phần Windows Update", "Fix by symptom: reset Windows Update components", "windows update lỗi, không cập nhật được windows, cập nhật bị kẹt, update kẹt 0%, lỗi 0x80070002, sửa windows update", "Windows Update error, cannot update Windows, update stuck, fix Windows Update", "tools"),
			F(FeatureKind.Symptom, "WindowsSearch", "Tìm kiếm Windows không ra kết quả", "Windows Search finds nothing", "Sửa theo triệu chứng: sửa dịch vụ Windows Search và dựng lại chỉ mục", "Fix by symptom: repair Windows Search and rebuild the index", "ô tìm kiếm windows không hoạt động, start không tìm được file, tìm kiếm windows lỗi", "Windows search not working, Start search broken, search index", "tools"),
			F(FeatureKind.Symptom, "MicrosoftStore", "Microsoft Store không mở / không tải được", "Microsoft Store won't open / download", "Sửa theo triệu chứng: chạy wsreset và đăng ký lại Store", "Fix by symptom: run wsreset and re-register the Store", "store không mở, không tải được app từ store, microsoft store lỗi", "Microsoft Store not opening, cannot download from Store, Store error", "tools"),
			F(FeatureKind.Symptom, "Runtimes", "Game / phần mềm báo thiếu DLL (VC++, DirectX)", "Games / apps report missing DLLs (VC++, DirectX)", "Sửa theo triệu chứng: cài VC++ 2015–2022 và DirectX từ máy chủ Microsoft", "Fix by symptom: install VC++ 2015–2022 and DirectX from Microsoft servers", "thiếu dll, lỗi msvcp140.dll, vcruntime140.dll, d3dx9_43.dll, game không chạy, cài visual c++, cài directx", "missing DLL, msvcp140.dll error, vcruntime140.dll, d3dx9_43.dll, game won't start, install Visual C++, install DirectX", "tools"),
			F(FeatureKind.Install, "", "Cài phần mềm", "Install software", "Cài phần mềm chính hãng đã kiểm tra an toàn: Chrome, Zalo, Unikey, WinRAR…", "Install genuine, safety-checked software: Chrome, Zalo, Unikey, WinRAR…", "cài phần mềm, tải phần mềm, cài ứng dụng, cài app, phần mềm cần thiết, cập nhật phần mềm", "install software, download apps, install programs, essential apps, update apps", "apps"),
			F(FeatureKind.Install, "*uninstall", "Gỡ cài đặt", "Uninstall", "Gỡ phần mềm đang có trên máy, gỡ sạch tàn dư, gỡ phần mềm cứng đầu", "Remove installed programs, clean leftovers, remove stubborn apps", "gỡ phần mềm, gỡ cài đặt phần mềm, gỡ ứng dụng, xoá phần mềm, gỡ sạch, gỡ tận gốc, không gỡ được phần mềm, gỡ diệt virus", "uninstall software, remove programs, uninstall apps, clean uninstall, cannot uninstall, remove antivirus", "trash"),
			F(FeatureKind.Install, "*history", "Lịch sử cài đặt", "Install history", "Các lần cài, cập nhật, gỡ phần mềm gần đây", "Recent installs, updates and uninstalls", "lịch sử cài phần mềm, phần mềm đã cài gần đây, lịch sử gỡ", "install history, recently installed apps, uninstall history", "clock"),
			F(FeatureKind.Install, "*newpc", "Thiết lập máy mới", "New PC setup", "Máy mới cài Windows: cài phần mềm cần thiết, tắt BitLocker, chặn Update, tinh chỉnh một lần", "Fresh Windows install: essential apps, BitLocker off, block updates, tweaks in one go", "thiết lập máy mới, cài win xong, máy mới cài lại win, cài phần mềm hàng loạt, setup máy mới, cài đặt máy mới", "new PC setup, after installing Windows, set up a new computer, bulk install apps", "rocket"),
			F(FeatureKind.Install, "*office:0", "Triển khai Office", "Deploy Office", "Cài Microsoft Office (Word, Excel, PowerPoint) bằng công cụ chính thức của Microsoft", "Install Microsoft Office (Word, Excel, PowerPoint) with Microsoft's official tool", "cài office, cài word excel, cài microsoft office, office 2021, office 2024, microsoft 365", "install Office, install Word and Excel, Microsoft 365, Office 2021, Office 2024", "sw"),
			F(FeatureKind.Install, "*office:1", "Công cụ Office", "Office tools", "Gỡ, sửa, đổi kênh cập nhật Microsoft Office", "Remove, repair or change the update channel of Microsoft Office", "gỡ office, sửa office, office bị lỗi, gỡ sạch office", "uninstall Office, repair Office, Office error", "tools"),
			F(FeatureKind.Install, "*browserext", "Tiện ích trình duyệt", "Browser extensions", "Cài tiện ích cho Chrome, Edge: chặn quảng cáo, dịch, quản lý mật khẩu", "Install Chrome and Edge extensions: ad blocking, translation, password managers", "tiện ích trình duyệt, extension chrome, tiện ích chrome, tiện ích edge, add-on", "browser extensions, Chrome extensions, Edge add-ons", "puzzle"),
			F(FeatureKind.NewPc, "bitlocker", "Thiết lập máy mới › BitLocker", "New PC setup › BitLocker", "Tắt = giải mã ổ Windows, chặn Windows tự mã hoá, chặn mã hoá ổ USB", "Off = decrypts the Windows drive, stops automatic encryption, blocks USB drive encryption", "tắt bitlocker khi cài máy, chặn tự mã hoá ổ", "turn off BitLocker on a new PC", "rocket"),
			F(FeatureKind.NewPc, "wu", "Thiết lập máy mới › Windows Update", "New PC setup › Windows Update", "Tắt = chặn hẳn Windows Update sau khi cài xong", "Off = blocks Windows Update after setup", "chặn update khi cài máy mới", "block updates on a new PC", "rocket"),
			F(FeatureKind.NewPc, "win:hibernate", "Ngủ đông (Hibernate)", "Hibernate", "Thiết lập máy mới: tắt để giải phóng tệp hiberfil.sys trên ổ C:", "New PC setup: turn off to free hiberfil.sys on drive C:", "tắt ngủ đông, hiberfil.sys nặng", "disable hibernate, hiberfil.sys", "power"),
			F(FeatureKind.NewPc, "win:faststartup", "Khởi động nhanh (Fast Startup)", "Fast Startup", "Thiết lập máy mới: tắt nếu máy cài song song hệ điều hành khác hoặc hay lỗi khi bật", "New PC setup: turn off for dual boot or if the PC misbehaves after power-on", "tắt fast startup, khởi động nhanh", "disable fast startup", "power"),
			F(FeatureKind.NewPc, "win:telemetry", "Gửi dữ liệu chẩn đoán (Telemetry)", "Diagnostic data (Telemetry)", "Thiết lập máy mới: tắt = giảm dữ liệu gửi về Microsoft", "New PC setup: off = less data sent to Microsoft", "tắt telemetry, quyền riêng tư windows", "disable telemetry, Windows privacy", "tweak"),
			F(FeatureKind.NewPc, "sys:gamedvr", "Ghi hình nền Game DVR", "Game DVR background recording", "Thiết lập máy mới: tắt = bớt tải khi chơi game", "New PC setup: off = less load while gaming", "tắt game dvr, tăng fps", "disable Game DVR", "tweak"),
			F(FeatureKind.NewPc, "sys:dualboot", "Giờ UTC khi cài song song Linux", "UTC clock for Linux dual boot", "Thiết lập máy mới: bật khi cài song song Linux để giờ không bị lệch", "New PC setup: turn on when dual-booting Linux so the clock does not drift", "lệch giờ khi dual boot linux, sai giờ ubuntu", "clock wrong after Linux dual boot", "tweak"),
			F(FeatureKind.NewPc, "win:sleeps3", "Nút Sleep (chế độ ngủ)", "Sleep button", "Thiết lập máy mới: bật chế độ ngủ nếu máy chưa có", "New PC setup: enable sleep mode if missing", "mất nút sleep, không có chế độ ngủ", "sleep option missing", "power"),
			F(FeatureKind.NewPc, "runtimes", "Thành phần (VC++, .NET, DirectX)", "Components (VC++, .NET, DirectX)", "Thiết lập máy mới: cài sẵn Visual C++, .NET Framework, DirectX cho game và phần mềm", "New PC setup: preinstall Visual C++, .NET Framework, DirectX for games and apps", "cài visual c++, cài .net framework 3.5, cài directx", "install Visual C++, install .NET Framework, install DirectX", "rocket"),
			F(FeatureKind.Settings, "general", "Cài đặt chung", "General settings", "Ngôn ngữ, chủ đề màu sáng / tối, cỡ giao diện, chạy với quyền Admin, tìm kiếm AI", "Language, light / dark theme, interface size, run as Admin, AI search", "đổi ngôn ngữ, chuyển sang tiếng anh, giao diện tối CA05, chữ to hơn, cỡ chữ, bật tìm kiếm AI, tắt tìm kiếm AI", "change language, switch to English, dark theme, bigger text, interface size, enable AI search", "settings"),
			F(FeatureKind.Settings, "profile", "Hồ sơ cài đặt", "Settings profile", "Lưu và nạp cài đặt CA05 - Mở Rộng sang máy khác (tệp .qa98settings)", "Save and load CA05 - Extended settings for another PC (.qa98settings file)", "chuyển cài đặt sang máy khác, sao lưu cài đặt CA05 - Mở Rộng", "copy settings to another PC, back up CA05 - Extended settings", "settings"),
			F(FeatureKind.Settings, "license", "Mua & kích hoạt bản quyền", "Buy & activate license", "Mua, nhập mã, kích hoạt bản quyền CA05 - Mở Rộng", "Buy, enter a key and activate the CA05 - Extended license", "kích hoạt CA05 - Mở Rộng, mua bản quyền CA05 - Mở Rộng, nhập key CA05 - Mở Rộng", "activate CA05 - Extended, buy CA05 - Extended license, enter license key", "settings"),
			F(FeatureKind.Settings, "update", "Cập nhật phần mềm", "Software update", "Kiểm tra và cài bản CA05 - Mở Rộng mới", "Check for and install a new CA05 - Extended version", "cập nhật CA05 - Mở Rộng, bản CA05 - Mở Rộng mới nhất, tự động cập nhật CA05 - Mở Rộng", "update CA05 - Extended, latest CA05 - Extended version", "settings"),
			F(FeatureKind.Settings, "privacy", "Quyền riêng tư", "Privacy", "Dữ liệu CA05 - Mở Rộng gửi đi và cách tắt", "What data CA05 - Extended sends and how to turn it off", "quyền riêng tư CA05 - Mở Rộng, tắt gửi dữ liệu", "CA05 - Extended privacy, stop sending data", "settings"),
			F(FeatureKind.Settings, "about", "Giới thiệu & Bản quyền", "About & License", "Phiên bản CA05 - Mở Rộng, giấy phép, thông tin liên hệ", "CA05 - Extended version, licenses, contact information", "phiên bản CA05 - Mở Rộng, giới thiệu CA05 - Mở Rộng", "CA05 - Extended version, about CA05 - Extended", "settings")
		};
		foreach (FeatureEntry item in list)
		{
			item.Key = item.Kind switch
			{
				FeatureKind.Symptom => "symptom:", 
				FeatureKind.Install => "hub:", 
				FeatureKind.NewPc => "newpc:", 
				_ => "settings:", 
			} + item.Target;
			item.Group = ((item.Kind == FeatureKind.Symptom) ? ToolsSearchCore.ToolsSearchGroup.Repair : ToolsSearchCore.ToolsSearchGroup.All);
		}
		return list;
	}

	public static FeatureEntry ByKey(string key)
	{
		return Entries.FirstOrDefault((FeatureEntry e) => string.Equals(e.Key, key, StringComparison.Ordinal));
	}

	public static SemanticItem ToSemantic(FeatureEntry e)
	{
		return new SemanticItem(e.Key, SemanticRank.Text(e.TitleVi, e.DescVi, string.Join(", ", e.SynVi)), SemanticRank.Text(e.TitleEn, e.DescEn, string.Join(", ", e.SynEn)));
	}

	public static List<SemanticItem> All()
	{
		return Entries.Select(ToSemantic).ToList();
	}
}
