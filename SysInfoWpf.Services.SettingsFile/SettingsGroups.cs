using System;
using System.Collections.Generic;
using System.Linq;
using SysInfoWpf.Services.Prefs;

namespace SysInfoWpf.Services.SettingsFile;

public static class SettingsGroups
{
	public const string General = "general";

	public const string Tray = "tray";

	public const string Hub = "hub";

	public const string NewPc = "newpc";

	public const string Office = "office";

	public const string Tools = "tools";

	public const string Tests = "tests";

	public const string Account = "account";

	public const string Machine = "machine";

	public static readonly IReadOnlyList<SettingsGroup> Groups = new SettingsGroup[9]
	{
		G("general", B("Giao diện và chung", "Appearance and General")),
		G("tray", B("Khay hệ thống", "System Tray")),
		G("hub", B("Cài phần mềm", "Software Install")),
		G("newpc", B("Thiết lập máy mới", "New PC Setup")),
		G("office", B("Office", "Office")),
		G("tools", B("Tools và dọn dẹp", "Tools and Cleanup")),
		G("tests", B("Các bài test", "Tests")),
		G("account", B("Tài khoản", "Account")),
		G("machine", B("Theo máy này", "This PC Only"))
	};

	public static readonly IReadOnlyList<SettingsKeyRule> Keys = new SettingsKeyRule[145]
	{
		A("ui.theme", "general"),
		A("ui.language", "general"),
		A("ui.mica", "general"),
		A("ui.scale", "general"),
		A("ui.close_keeps_tray", "general"),
		A("ui.auto_check_updates", "general"),
		A("ui.cpu_temp_warn", "general"),
		A("ui.cpu_temp_red", "general"),
		A("ui.sponsor_collapsed", "general"),
		A("tray.enabled", "tray"),
		A("tray.user_off", "tray"),
		A("tray.dock", "tray"),
		A("tray.auto_pin", "tray"),
		A("tray.single_click", "tray"),
		A("tray.dock_left", "tray"),
		A("tray.tooltip_all", "tray"),
		A("tray.show_units", "tray"),
		A("tray.speed_bits", "tray"),
		A("tray.color_mode", "tray"),
		A("tray.fixed_color", "tray"),
		A("tray.font", "tray"),
		A("tray.text_size", "tray"),
		A("tray.battery_style", "tray"),
		A("tray.refresh_ms", "tray"),
		A("tray.icon1", "tray"),
		A("tray.icon2", "tray"),
		A("tray.icon3", "tray"),
		A("tray.icon4", "tray"),
		A("tray.icon5", "tray"),
		A("tray.icon6", "tray"),
		A("tray.net_widget", "tray"),
		A("tray.net_widget_size", "tray"),
		A("tray.battery_widget_size", "tray"),
		A("tray.lunar_format", "tray"),
		A("hub.sort", "hub"),
		A("hub.chip", "hub"),
		A("hub.install_locale", "hub"),
		A("hub.advanced_open", "hub"),
		A("hub.nav_open", "hub"),
		A("hub.ext_target", "hub"),
		A("hub.cache_gb", "hub"),
		A("hub.parallel", "hub"),
		A("hub.keep_installers", "hub"),
		A("hub.kbps", "hub"),
		A("hub.policy.*", "hub"),
		A("autoupd.daily_minutes", "hub"),
		A("autoupd.on_battery", "hub"),
		A("autoupd.restore_mode", "hub"),
		A("uninstall.show_system", "hub"),
		A("uninstall.sort", "hub"),
		A("uninstall.chip", "hub"),
		A("uninstall.restore_point", "hub"),
		A("tech.shared_cache_gb", "hub"),
		A("newpc.selected", "newpc"),
		A("newpc.opt.*", "newpc"),
		A("newpc.extra_apps", "newpc"),
		A("newpc.bext_seen", "newpc"),
		A("newpc.bext_web", "newpc"),
		A("newpc.defaults_v", "newpc"),
		A("newpc.chip", "newpc"),
		A("newpc.filter", "newpc"),
		A("newpc.session.restore_point", "newpc"),
		A("newpc.session.auto_restart", "newpc"),
		A("profiles.*", "newpc"),
		A("office.product", "office"),
		A("office.apps", "office"),
		A("office.lang", "office"),
		A("office.arch", "office"),
		A("office.channel", "office"),
		A("office.addons", "office"),
		A("office.volume", "office"),
		A("office.keep_cache", "office"),
		A("office.download_only", "office"),
		A("office.un_mode", "office"),
		A("office.tools.chip", "office"),
		A("office.tools.conv_target", "office"),
		A("office.tools.lang_pick", "office"),
		A("tools.recent", "tools"),
		A("tools.last_page", "tools"),
		A("tools.device_category", "tools"),
		A("tools.startup_filter", "tools"),
		A("clean.scan_prefs", "tools"),
		A("clean.temp_age", "tools"),
		A("clean.dup_min_size", "tools"),
		A("clean.stale_min_size", "tools"),
		A("clean.stale_age", "tools"),
		A("bloat.category", "tools"),
		A("bloat.safety", "tools"),
		A("bloat.source", "tools"),
		A("bloat.all_store", "tools"),
		A("printer.set_default", "tools"),
		A("printer.test_page", "tools"),
		A("stress.cpu_lines", "tests"),
		A("stress.extra_tiles", "tests"),
		A("stress.loads", "tests"),
		A("stress.duration", "tests"),
		A("stress.mem_pct", "tests"),
		A("stress.max_temp", "tests"),
		A("stress.auto_stop", "tests"),
		A("stress.low_pri", "tests"),
		A("stress.sound", "tests"),
		A("gpu.test_res", "tests"),
		A("gpu.duration", "tests"),
		A("gpu.temp_limit", "tests"),
		A("gpu.lod", "tests"),
		A("gpu.heavy_effect", "tests"),
		A("gpu.keep_awake", "tests"),
		A("ramdeep.time", "tests"),
		A("ramdeep.depth", "tests"),
		A("ramlab.tests", "tests"),
		A("gpuai.deep", "tests"),
		A("npu.deep", "tests"),
		A("battest.cpu_load_enabled", "tests"),
		A("battest.cpu_load_percent", "tests"),
		A("battest.keep_awake", "tests"),
		A("battest.stop_at_percent", "tests"),
		A("battest.chime", "tests"),
		A("battest.profile", "tests"),
		A("battest.post_action", "tests"),
		A("sync.enabled", "account"),
		M("office.cache_dir"),
		M("tech.shared_cache_dir"),
		M("settings.profile_dir"),
		M("tech.shared_cache_write"),
		M("ai.search_enabled"),
		M("tray.net_widget_x"),
		M("tray.net_widget_y"),
		M("tray.battery_widget_x"),
		M("tray.battery_widget_y"),
		M("ui.start_with_windows"),
		M("autoupd.enabled"),
		C("consent.telemetry", "Đồng ý gửi số liệu hỏi ở trình cài, mỗi máy một lần."),
		C("consent.area", "Đồng ý gửi khu vực hỏi riêng trên từng máy."),
		C("consent.area_sent_at", "Bộ đếm gửi số liệu của máy này."),
		C("consent.area_off_sent", "Bộ đếm gửi số liệu của máy này."),
		C("autoupd.consent_utc", "Máy mới phải đọc giải thích và đồng ý tự cập nhật lại."),
		C("account.email", "Danh tính đăng nhập."),
		C("sync.budget", "Bộ đếm yêu cầu đồng bộ trong ngày của máy này."),
		C("newpc.checkpoint", "Việc đang dở qua lần khởi động lại."),
		C("newpc.profile_sync_state", "Trạng thái đồng bộ hồ sơ của máy này."),
		C("driver.block_applied", "Bản ghi việc đã làm trên Windows của máy này."),
		C("ui.roam_defaults", "Bản sao tự sinh cho tài khoản, dựng lại khi khoá gốc đổi."),
		C("settingsfile.autosave", "Công tắc tự lưu trỏ vào tệp trên máy này."),
		C("settingsfile.path", "Đường dẫn tệp tự lưu trên máy này."),
		C("settingsfile.seed_hash", "Dấu tệp mồi đã áp trên máy này.")
	};

	private static readonly Dictionary<string, SettingsKeyRule> ByKey = Keys.ToDictionary((SettingsKeyRule r) => r.Key, StringComparer.Ordinal);

	public static readonly IReadOnlyList<string> RoamKeys = RoamDefaults.Keys;

	private static readonly (string Prefix, (string Vi, string En) Text)[] Labels = new (string, (string, string))[44]
	{
		("ui.theme", B("Chủ đề màu", "Color theme")),
		("ui.language", B("Ngôn ngữ", "Language")),
		("ui.scale", B("Cỡ giao diện", "Interface size")),
		("ui.mica", B("Hiệu ứng nền Mica", "Mica background")),
		("ui.close_keeps_tray", B("Đóng cửa sổ vẫn giữ khay", "Closing keeps the tray")),
		("ui.auto_check_updates", B("Tự kiểm tra cập nhật", "Check for updates automatically")),
		("ui.cpu_temp", B("Ngưỡng nhiệt độ CPU", "CPU temperature threshold")),
		("ai.search_enabled", B("Tìm kiếm AI trên máy", "On-device AI search")),
		("ui.sponsor_collapsed", B("Thu gọn thẻ tài trợ", "Collapse sponsor card")),
		("ui.start_with_windows", B("Khởi động cùng Windows", "Start with Windows")),
		("ui.", B("Giao diện", "Interface")),
		("tray.icon", B("Icon khay", "Tray icon")),
		("tray.net_widget", B("Khung tốc độ mạng", "Network speed box")),
		("tray.battery_widget", B("Khung pin", "Battery box")),
		("tray.", B("Khay hệ thống", "System tray")),
		("hub.policy.", B("Chính sách cập nhật ứng dụng", "App update policy")),
		("hub.cache_gb", B("Bộ nhớ đệm bộ cài", "Installer cache")),
		("hub.parallel", B("Tải song song", "Parallel downloads")),
		("hub.kbps", B("Giới hạn băng thông", "Bandwidth limit")),
		("hub.keep_installers", B("Giữ lại bộ cài", "Keep installers")),
		("hub.", B("Cài phần mềm", "Software install")),
		("autoupd.enabled", B("Tự cập nhật nền", "Background auto-update")),
		("autoupd.", B("Tự cập nhật phần mềm", "Software auto-update")),
		("uninstall.", B("Gỡ phần mềm", "Uninstall")),
		("tech.shared_cache_gb", B("Trần cache dùng chung", "Shared cache limit")),
		("tech.", B("Thư mục cache dùng chung", "Shared cache folder")),
		("newpc.opt.", B("Tuỳ chọn thiết lập Windows", "Windows setup option")),
		("newpc.", B("Thiết lập máy mới", "New PC setup")),
		("profiles.", B("Hồ sơ bộ app", "App set profile")),
		("office.cache_dir", B("Thư mục cache Office", "Office cache folder")),
		("office.tools.", B("Công cụ Office", "Office tools")),
		("office.", B("Cài Office", "Office install")),
		("tools.", B("Tools", "Tools")),
		("clean.", B("Dọn dẹp", "Cleanup")),
		("bloat.", B("Gỡ bloatware", "Bloatware removal")),
		("printer.", B("Máy in", "Printer")),
		("stress.", B("Stress test", "Stress test")),
		("gpuai.", B("Test GPU AI", "GPU AI test")),
		("gpu.", B("Test GPU", "GPU test")),
		("ramdeep.", B("Test RAM chuyên sâu", "Deep RAM test")),
		("ramlab.", B("RAM Lab", "RAM Lab")),
		("npu.", B("Test NPU", "NPU test")),
		("battest.", B("Test pin", "Battery test")),
		("sync.", B("Tự lưu vào tài khoản", "Save to account automatically"))
	};

	public static readonly IReadOnlyList<SettingsStoreRule> Stores = new SettingsStoreRule[116]
	{
		S("prefs.json", SettingClass.A, "Nguồn của tệp hồ sơ."),
		S("prefs.bak.json", SettingClass.D, "Bản sao lưu lần đăng nhập đầu."),
		S("settings.ini", SettingClass.A, "Trùng khoá prefs, áp qua PrefsLegacyBridge."),
		S("theme.txt", SettingClass.A, "Trùng ui.theme."),
		S("theme_custom.txt", SettingClass.C, "Màu của chủ đề Tuỳ chỉnh (riêng máy)."),
		S("language.txt", SettingClass.A, "Trùng ui.language."),
		S("TrayDesigns", SettingClass.A, "Ảnh riêng của icon khay: chỉ theo tệp, không lên tài khoản."),
		S("technician.json", SettingClass.A, "tech.* (thư mục, cho phép ghi: loại B; trần GB: loại A)."),
		S("auto_update.json", SettingClass.A, "Chỉ phần đã có khoá autoupd.* / hub.policy.*; Pins / Pending là dữ liệu."),
		S("profiles", SettingClass.A, "Hồ sơ bộ app: đã lên prefs thì theo prefs, còn lại vào newpc.library."),
		S("ad_state.json", SettingClass.A, "Nay là khoá ui.sponsor_collapsed."),
		S("battery_test_config.json", SettingClass.A, "Kho cũ, đã nhập vào battest.*."),
		S("account_email.txt", SettingClass.C, "Danh tính."),
		S("account_name.txt", SettingClass.C, "Danh tính."),
		S("shoplic.dat", SettingClass.C, "Bản quyền."),
		S("state.dat", SettingClass.C, "Bản quyền."),
		S("license_device_fallback.json", SettingClass.C, "Bản quyền."),
		S("vp.dat", SettingClass.C, "Chính sách phiên bản."),
		S("catalog-floor.dat", SettingClass.C, "Chống hạ cấp danh mục."),
		S("printer-catalog-floor.dat", SettingClass.C, "Chống hạ cấp danh mục driver máy in."),
		S("installation.id", SettingClass.C, "Danh tính cài đặt."),
		S("install.seed", SettingClass.C, "Hàng đợi sự kiện cài / cập nhật (thống kê cài lại theo máy)."),
		S("uninstall.pending", SettingClass.C, "Hàng đợi lần gỡ khi offline (thống kê cài lại theo máy)."),
		S("last_run_version.txt", SettingClass.C, "Bản chạy lần trước, để nhận biết cập nhật không qua bộ cài."),
		S("telemetry_consent.txt", SettingClass.C, "Bản sao lựa chọn gửi số liệu cho bộ cài đọc khi gỡ."),
		S("ai_seed.done", SettingClass.C, "Dấu đã áp ô \"Bật sẵn Tìm bằng AI\" của bộ cài trên máy này."),
		S("feedback_state.json", SettingClass.C, "Trạng thái góp ý của máy này."),
		S("lunar_reminders.json", SettingClass.C, "Ngày giỗ / sinh nhật người dùng tự nhập (dữ liệu riêng, không thuộc hồ sơ cài đặt)."),
		S("lunar_reminders_fired.json", SettingClass.C, "Trạng thái đã nhắc của tiến trình nền."),
		S("lunar_reminders_snooze.json", SettingClass.C, "Thẻ nhắc đang hẹn nhắc lại sau."),
		S("lunar_marks.json", SettingClass.C, "Ngày người dùng tự đánh dấu màu trên Lịch vạn niên (dữ liệu riêng)."),
		S("lunar_weather.json", SettingClass.C, "Thời tiết Lịch vạn niên: tỉnh đã chọn, bật/tắt và bản cache gần nhất (Open-Meteo)."),
		S("sounds", SettingClass.C, "Âm thanh nhắc người dùng tải lên (tệp WAV đã cắt)."),
		S("legal_cache.json", SettingClass.C, "Bộ đệm máy chủ."),
		S("reported.json", SettingClass.C, "Bộ đệm máy chủ."),
		S("hwdb", SettingClass.C, "Bộ đệm máy chủ."),
		S("hwdb_check.txt", SettingClass.C, "Bộ đệm máy chủ."),
		S("hwdb_confidence.txt", SettingClass.C, "Bộ đệm máy chủ."),
		S("panel_cache.json", SettingClass.C, "Bộ đệm máy chủ."),
		S("panel_pv.txt", SettingClass.C, "Bộ đệm máy chủ."),
		S("gpu_specs.json", SettingClass.C, "Bộ đệm máy chủ."),
		S("search_rules.json", SettingClass.C, "Bộ đệm máy chủ."),
		S("availability.json", SettingClass.C, "Bộ đệm máy chủ."),
		S("ai", SettingClass.C, "Model AI + chỉ mục đã tính trên máy (tìm kiếm AI): dữ liệu lớn, tải lại được, không thuộc hồ sơ."),
		S("config.json", SettingClass.C, "Cấu hình model AI (tệp của HuggingFace trong thư mục ai), không phải cài đặt."),
		S("availability.last", SettingClass.C, "Bộ đệm máy chủ."),
		S("availability.seq", SettingClass.C, "Bộ đệm máy chủ."),
		S("winget_list.json", SettingClass.C, "Bộ đệm danh sách winget."),
		S("icons", SettingClass.C, "Bộ đệm icon."),
		S("software", SettingClass.C, "Bộ đệm phần mềm."),
		S("printers", SettingClass.C, "Bộ đệm danh mục driver máy in."),
		S("WebView2", SettingClass.C, "Bộ đệm trình duyệt nhúng."),
		S("newpc_checkpoint.json", SettingClass.C, "Việc đang dở qua lần khởi động lại."),
		S("profile_run.json", SettingClass.C, "Việc đang dở qua lần khởi động lại."),
		S("PagefileResume.json", SettingClass.C, "Việc đang dở qua lần khởi động lại."),
		S("bootops.json", SettingClass.C, "Việc đang dở qua lần khởi động lại."),
		S("queue.json", SettingClass.C, "Việc đang dở qua lần khởi động lại."),
		S("job.txt", SettingClass.C, "Việc đang dở qua lần khởi động lại."),
		S("qa98job.dat", SettingClass.C, "Việc đang dở qua lần khởi động lại."),
		S("result.txt", SettingClass.C, "Việc đang dở qua lần khởi động lại."),
		S("hiberboot.txt", SettingClass.C, "Việc đang dở qua lần khởi động lại."),
		S("convert_pending.json", SettingClass.C, "Việc đang dở qua lần khởi động lại."),
		S("defender_followup.flag", SettingClass.C, "Việc đang dở qua lần khởi động lại."),
		S("bitlocker_resume.txt", SettingClass.C, "Việc đang dở qua lần khởi động lại."),
		S("defender_followup.flag", SettingClass.C, "Việc đang dở qua lần khởi động lại."),
		S("winre_state.txt", SettingClass.C, "Việc đang dở qua lần khởi động lại."),
		S("CA05_Battery_CrashRecovery.json", SettingClass.C, "Việc đang dở qua lần khởi động lại."),
		S("partition_experimental.flag", SettingClass.C, "Cờ thử nghiệm của máy này."),
		S("install_jobs.json", SettingClass.D, "Lịch sử."),
		S("screen_dimming_backup.json", SettingClass.D, "Giá trị registry gốc trước khi tắt tự đổi độ sáng (theo máy)."),
		S("battery_history.json", SettingClass.D, "Lịch sử."),
		S("bloatware_history.json", SettingClass.D, "Lịch sử."),
		S("RamDeepTest", SettingClass.D, "Lịch sử."),
		S("NetMonitor", SettingClass.D, "Giám sát mạng: thư mục dữ liệu riêng của máy."),
		S("blocked_list.json", SettingClass.D, "Giám sát mạng: danh sách IP / dải đã chặn (dữ liệu máy, đồng bộ Firewall)."),
		S("desc_cache.json", SettingClass.D, "Giám sát mạng: cache mô tả IP."),
		S("known_procs.json", SettingClass.D, "Giám sát mạng: chương trình quen đã thấy."),
		S("notes.json", SettingClass.D, "Giám sát mạng: ghi chú theo IP."),
		S("range_notes.json", SettingClass.D, "Giám sát mạng: ghi chú theo dải IP."),
		S("history.json", SettingClass.D, "Giám sát mạng: lịch sử kết nối 30 ngày."),
		S("trusted.json", SettingClass.D, "Giám sát mạng: chương trình tin cậy (bỏ qua cảnh báo)."),
		S("badip_firehol_level1.netset", SettingClass.D, "Giám sát mạng: danh sách IP xấu tải về (tự cập nhật hằng ngày)."),
		S("badip_spamhaus_drop.txt", SettingClass.D, "Giám sát mạng: danh sách IP xấu tải về (tự cập nhật hằng ngày)."),
		S("geo_country.bin", SettingClass.D, "Giám sát mạng: bảng quốc gia theo IP (DB-IP Lite, tự cập nhật hằng tháng)."),
		S("manifest.json", SettingClass.D, "Kết quả RAM Deep."),
		S("README.txt", SettingClass.D, "Kết quả RAM Deep."),
		S("crash", SettingClass.D, "Nhật ký."),
		S("startup_crash.txt", SettingClass.D, "Nhật ký."),
		S("PartitionLogs", SettingClass.D, "Nhật ký."),
		S("PartitionMoves", SettingClass.D, "Nhật ký."),
		S("PartitionTest", SettingClass.D, "Ổ ảo thử."),
		S("CA05_KhoiPhuc_TepLoi.txt", SettingClass.D, "Nhật ký."),
		S("i18n_missing.txt", SettingClass.D, "Nhật ký."),
		S("i18n_late.txt", SettingClass.D, "Nhật ký."),
		S("uninstall_undo.json", SettingClass.D, "Sao lưu để Hoàn tác trên máy này."),
		S("RegBackup", SettingClass.D, "Sao lưu để Hoàn tác trên máy này."),
		S("DefenderBackup", SettingClass.D, "Sao lưu để Hoàn tác trên máy này."),
		S("exclusions.txt", SettingClass.D, "Sao lưu để Hoàn tác trên máy này."),
		S("deep.json", SettingClass.D, "Sao lưu để Hoàn tác trên máy này."),
		S("avclean", SettingClass.D, "Trạng thái gỡ sạch diệt virus của máy này."),
		S("state.json", SettingClass.D, "Trạng thái gỡ sạch diệt virus của máy này."),
		S("startup_deleted.json", SettingClass.D, "Sao lưu để Hoàn tác trên máy này."),
		S("tweaks_backup.json", SettingClass.D, "Sao lưu để Hoàn tác trên máy này."),
		S("Backups", SettingClass.D, "Sao lưu để Hoàn tác trên máy này."),
		S("Backup", SettingClass.D, "Sao lưu để Hoàn tác trên máy này."),
		S("OfficeBackup", SettingClass.D, "Sao lưu để Hoàn tác trên máy này."),
		S("OfficeLanguage", SettingClass.D, "Gói ngôn ngữ Office đã tải."),
		S("sys", SettingClass.D, "Sao lưu để Hoàn tác trên máy này."),
		S("ultimate_scheme.txt", SettingClass.D, "Sao lưu để Hoàn tác trên máy này."),
		S("SettingsBackups", SettingClass.D, "Bản sao lưu trước khi áp hồ sơ cài đặt."),
		S("autoupdate-task-", SettingClass.D, "Tệp tạm khi tạo tác vụ."),
		S("dcm-", SettingClass.D, "Thư mục tạm khi tải trình cài Dell Command | Monitor, xoá sau khi cài."),
		S("desktop.ini", SettingClass.D, "Tệp của Windows trong thư mục Startup, không phải kho của app."),
		S("con.json", SettingClass.D, "Tên dành riêng của Windows dùng để kiểm tên tệp, không phải kho."),
		S("set.privacy.id", SettingClass.D, "Khoá dịch, không phải tệp."),
		S("set.tray.txt", SettingClass.D, "Khoá dịch, không phải tệp.")
	};

	private static (string Vi, string En) B(string vi, string en)
	{
		return (Vi: vi, En: en);
	}

	private static SettingsGroup G(string id, (string Vi, string En) t)
	{
		return new SettingsGroup(id, t.Vi, t.En);
	}

	public static SettingsGroup Group(string id)
	{
		return Groups.FirstOrDefault((SettingsGroup g) => g.Id == id);
	}

	private static SettingsKeyRule A(string key, string group)
	{
		return new SettingsKeyRule(key, group, SettingClass.A);
	}

	private static SettingsKeyRule M(string key)
	{
		return new SettingsKeyRule(key, "machine", SettingClass.B);
	}

	private static SettingsKeyRule C(string key, string reason)
	{
		return new SettingsKeyRule(key, "", SettingClass.C, reason);
	}

	public static SettingsKeyRule Rule(string key)
	{
		PrefDef prefDef = PrefCatalog.Find(key);
		if (prefDef == null || !ByKey.TryGetValue(prefDef.Key, out var value))
		{
			return null;
		}
		return value;
	}

	public static bool InFile(string key)
	{
		SettingsKeyRule settingsKeyRule = Rule(key);
		if (settingsKeyRule != null)
		{
			SettingClass settingClass = settingsKeyRule.Class;
			if ((uint)settingClass <= 1u)
			{
				return true;
			}
		}
		return false;
	}

	public static string LabelOf(string key)
	{
		(string, (string, string)) tuple = (from l in Labels
			where key.StartsWith(l.Prefix, StringComparison.Ordinal)
			orderby l.Prefix.Length descending
			select l).FirstOrDefault();
		if (tuple.Item1 != null)
		{
			if (!LanguageManager.IsEnglish)
			{
				return tuple.Item2.Item1;
			}
			return tuple.Item2.Item2;
		}
		return Group(Rule(key)?.Group ?? "")?.Label ?? "";
	}

	private static SettingsStoreRule S(string name, SettingClass cls, string note)
	{
		return new SettingsStoreRule(name, cls, note);
	}
}
