# Music 1 nhân vật · Key online

GitHub Actions đóng gói bản Windows 11 x64 chạy độc lập. Máy chủ Python quản lý key và lưu dữ liệu trong SQLite.

## Chạy máy chủ trên Windows

Trong PowerShell, mở thư mục chứa `Music.csproj` và chạy:

```powershell
$env:MUSIC_ADMIN_TOKEN = (py -3 -c "import secrets; print(secrets.token_urlsafe(32))").Trim()
$env:MUSIC_DB = Join-Path (Get-Location).Path 'music.sqlite3'
Write-Host $env:MUSIC_ADMIN_TOKEN
py -3 server/server.py
```

Mở [http://127.0.0.1:8765/](http://127.0.0.1:8765/), nhập mã quản trị vừa tạo và tạo key. Sao chép key ngay khi trang hiển thị. Máy chủ lưu mã băm của key, nên danh sách quản trị chỉ hiển thị thông tin quản lý. Giữ file SQLite khi khởi động lại hoặc chuyển máy chủ.

Để người khác kích hoạt qua Internet, trỏ reverse proxy hoặc tunnel HTTPS có địa chỉ cố định tới `http://127.0.0.1:8765` trên máy chạy Python. Máy chủ và tunnel cần chạy khi người dùng mở Music hoặc khi Music xác thực lại. GitHub Actions đảm nhiệm việc build EXE.

## Đưa mã nguồn lên GitHub và build

1. Giải nén ZIP vào thư mục gốc của repository GitHub. Kiểm tra thư mục `.github/workflows` đã được đưa lên cùng mã nguồn.
2. Mở **Settings → Secrets and variables → Actions → Variables**. Thêm biến repository `MUSIC_LICENSE_SERVER` với URL HTTPS cố định của máy chủ, ví dụ `https://key.example.com`.
3. Mở **Actions → Build Music EXE → Run workflow**. Sau khi build thành công, tải artifact **Music-Windows-x64**.
4. Giải nén artifact và mở `Music.exe` trong cùng thư mục với hai ảnh giao diện.

Chỉ đưa mã nguồn và URL máy chủ lên GitHub. Mã quản trị, key khách hàng và file SQLite được giữ ở máy quản trị hoặc máy chủ.

## Dùng key

- Key gắn với máy đầu tiên kích hoạt thành công. Quản trị viên có thể gia hạn, khóa, mở khóa hoặc chuyển key sang máy khác.
- Music kiểm tra lúc mở và mỗi 30 giây khi đang chạy. Khi máy chủ báo key bị từ chối, auto dừng khi nhận kết quả. Nếu mất kết nối, lần xác thực gần nhất cho phép hoạt động tối đa 120 giây.
- Khi đổi URL máy chủ, cập nhật biến repository và build lại. Bản này kích hoạt bằng key dạng `MUSIC-…` tạo từ máy chủ online.

## Thử build trên một máy

Cần .NET 8 SDK để build cục bộ. Chạy lệnh sau trong PowerShell ở thư mục dự án khi máy chủ đang chạy, sau đó mở EXE trong thư mục `publish`.

```powershell
$env:MUSIC_LICENSE_SERVER = 'http://127.0.0.1:8765'
.\build.bat
```
