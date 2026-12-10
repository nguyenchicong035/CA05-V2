# CA05 - Mở Rộng

Phần mềm kiểm tra máy tính (WPF / .NET 10, Windows x64) — bản đã đổi thương hiệu sang **CA05 - Mở Rộng**.

- Tác giả: **Nguyễn Chí Công**
- Zalo / Điện thoại: **0333532607** - **0814923222**
- Email: **nguyenchicong035@gmail.com**
- Telegram: **https://t.me/Cong_Profile**
- Phiên bản: **3.0.2**

---

## 1. Những gì đã thay đổi so với bản gốc

| Hạng mục | Nội dung |
|---|---|
| Tên phần mềm | Toàn bộ chữ QA98 → **CA05 - Mở Rộng** (tiêu đề cửa sổ, màn hình splash, menu, báo cáo HTML, tên file xuất ra) |
| Icon / logo | Thay bằng icon mới (7 kích thước 16→256, đã nhúng vào `CA05.exe`) |
| Bản quyền | **Đã gỡ toàn bộ** mục "Mua & kích hoạt bản quyền": không còn tab, không còn nút mua gói, không còn link thanh toán, không còn đăng nhập tài khoản để mở khoá |
| Tính năng bị khoá | Toàn bộ công cụ **mở sẵn**, không cần key, không cần mạng |
| Trang web | Đã gỡ mục "Trang web" khỏi Cài đặt và mọi link website cũ |
| Cộng đồng Facebook | Đã gỡ mục "Cộng đồng (Facebook)" và link group cũ |
| Tác giả | Thay toàn bộ thông tin tác giả cũ bằng thông tin của Nguyễn Chí Công (trong app, trong metadata file .exe, trong báo cáo) |
| Test máy tính (Web) | **Đã bỏ hoàn toàn tính năng Test máy tính (Web)**: xoá nút trên thanh công cụ, mục trong cửa sổ Công cụ, thẻ giới thiệu màu xanh và mục tương ứng trong ô tìm kiếm. Các bài kiểm tra trong ứng dụng (màn hình, bàn phím, chuột, loa, micro, camera, pin, ổ cứng...) vẫn giữ nguyên |
| Tự cập nhật | Đã tắt nhận bản cập nhật từ server cũ (tránh bị tải đè lại bản QA98) |
| Dữ liệu | Thư mục dữ liệu đổi thành `CA05Data`, registry thành `SOFTWARE\CA05`, `%ProgramData%\CA05`, `%LocalAppData%\CA05` |

---

## 2. Cấu trúc thư mục

```
CA05-MoRong/
├─ CA05.csproj              # project chính
├─ Properties/AssemblyInfo.cs
├─ app.ico                  # icon phần mềm
├─ app.manifest             # yêu cầu quyền Administrator (bắt buộc)
├─ SysInfoWpf/              # UI, MainWindow, các cửa sổ
├─ SysInfoWpf.Views/        # các màn hình chức năng
├─ SysInfoWpf.Services*/    # nghiệp vụ: phần cứng, pin, Office, phân vùng...
├─ themes/, assets/         # giao diện + ảnh/âm thanh
├─ libs/                    # thư viện bên thứ ba (Wpf.Ui, LibreHardwareMonitor, Onnx, SharpVectors, CA05.Licensing...)
└─ SysInfoWpf.Data.qa98native.exe, SysInfoWpf.Drivers.PawnIO_setup.exe  # file nhúng
```

> `libs/CA05.Licensing.dll` là thư viện bản quyền gốc đã được đổi tên; app đã bỏ hết chỗ gọi kiểm tra bản quyền nên thư viện này không còn chặn tính năng.

---

## 3. Build từ source

Yêu cầu: **.NET SDK 10** (tải tại https://dotnet.microsoft.com/download/dotnet/10.0) và Visual Studio 2022 (workload .NET desktop) nếu muốn mở bằng IDE.

Dòng lệnh:

```bat
dotnet build -c Release
```

Xuất bản chạy được (self-contained, không cần cài .NET trên máy đích):

```bat
dotnet publish -c Release -r win-x64 --self-contained true
```

Kết quả nằm ở `bin\Release\net10.0-windows10.0.17763.0\win-x64\publish\` — chạy `CA05.exe`.

Nếu build trên Linux/macOS thì thêm `-p:EnableWindowsTargeting=true`.

---

## 4. Chế độ chạy

- **Portable**: đặt file rỗng tên `CA05.portable` cạnh `CA05.exe` → dữ liệu lưu trong thư mục `CA05Data` ngay cạnh app.
- **Cài đặt**: không có file marker → dữ liệu lưu ở `%ProgramData%\CA05` và `%LocalAppData%\CA05`.

App yêu cầu quyền Administrator khi mở (để đọc cảm biến, phân vùng ổ, driver) — Windows sẽ hiện UAC.

---

## 5. Đưa lên GitHub

```bat
git init
git add .
git commit -m "CA05 - Mo Rong 3.0.1"
git branch -M main
git remote add origin https://github.com/<tai-khoan>/<repo>.git
git push -u origin main
```

Lưu ý: thư mục `libs/` chứa vài file .dll khá lớn (Microsoft.Windows.SDK.NET.dll ~50MB). Nếu GitHub báo lỗi dung lượng, dùng Git LFS:

```bat
git lfs install
git lfs track "libs/*.dll"
```

Hoặc thêm `.gitignore` cho `bin/`, `obj/`.
