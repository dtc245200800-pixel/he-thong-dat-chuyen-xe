# Hệ thống đặt chuyến xe và phân phối tài xế

Giải pháp mẫu dùng C# / .NET 10, ASP.NET Core Minimal API, RabbitMQ, SignalR,
SQLite và Docker Compose. Trip API và Matching Worker lưu dữ liệu ở hai cơ sở
dữ liệu riêng; RabbitMQ vận chuyển yêu cầu và sự kiện giữa các service.

## Chạy bằng .NET trên Windows

Yêu cầu .NET 10 SDK và RabbitMQ đang chạy trên máy tại `localhost:5672`. Tài
khoản demo phải là `rideapp` / `rideapp-local`; bật plugin quản trị tại
`localhost:15672` để dashboard kiểm tra broker.

Build một lần trước khi chạy các service:

```powershell
dotnet build RideBooking.slnx
```

Mở ba terminal PowerShell tại thư mục dự án và chạy mỗi lệnh trong một terminal:

```powershell
dotnet run --no-build --project src\Ride.Api\Ride.Api.csproj
```

```powershell
dotnet run --no-build --project src\Ride.MatchingWorker\Ride.MatchingWorker.csproj
```

```powershell
dotnet run --no-build --project src\Ride.NotificationService\Ride.NotificationService.csproj
```

Các HTTP launch profile cấu hình sẵn cổng, RabbitMQ và địa chỉ giữa các
service. Mở **http://localhost:8080**; nhấn `Ctrl+C` trong từng terminal để
dừng các service .NET. RabbitMQ chạy như Windows service riêng; kiểm tra bằng
`Get-Service RabbitMQ`. Nếu broker đang dừng, mở PowerShell bằng quyền quản trị
và chạy `Start-Service RabbitMQ`.

Nếu gặp lỗi `address already in use`, một instance cũ đang giữ cổng. Dừng
instance cũ bằng `Ctrl+C` trong terminal của nó. Nếu instance chạy nền, lệnh
sau chỉ dừng tiến trình RideFlow đang nghe trên các cổng mặc định:

```powershell
$ports = 8080, 8081, 8082
$processIds = Get-NetTCPConnection -State Listen -LocalPort $ports -ErrorAction SilentlyContinue |
  Select-Object -ExpandProperty OwningProcess -Unique
foreach ($processId in $processIds) {
  $process = Get-CimInstance Win32_Process -Filter "ProcessId=$processId"
  if ($process.CommandLine -match 'Ride\.(Api|MatchingWorker|NotificationService)\.(exe|dll)') {
    Stop-Process -Id $processId
  }
}
```

## Chạy toàn hệ thống bằng Docker Compose

Yêu cầu: Docker Desktop có Docker Compose. Dự án có giao diện web được phục vụ
ngay trên Trip API.

```powershell
docker compose up --build -d
```

Mở **http://localhost:8080** trên trình duyệt, nhập mã hành khách rồi chọn
**Kết nối**. Tại trang này bạn có thể đặt chuyến, xem chi tiết và lịch sử, cập
nhật trạng thái, xem tài xế khả dụng và nhận thông báo ghép chuyến qua SignalR.

Ứng dụng console vẫn có thể chạy tùy chọn nếu máy đã cài .NET 10 SDK:

```powershell
dotnet run --project src\Ride.Client\Ride.Client.csproj
```

Các địa chỉ mặc định:

| Thành phần | URL |
| --- | --- |
| Giao diện web | http://localhost:8080 |
| Trip API | http://localhost:8080 |
| Matching Worker / danh sách tài xế | http://localhost:8081 |
| SignalR hub | http://localhost:8082/hubs/trips |
| RabbitMQ Management | http://localhost:15672 |

Thông tin RabbitMQ dùng cho môi trường demo cục bộ là `rideapp` / `rideapp-local`.
Có thể thay bằng biến môi trường `RABBITMQ_USER` và `RABBITMQ_PASSWORD`; không
dùng thông tin mặc định này cho môi trường thật.

Chạy client trong container (sau khi đã khởi động các service):

```powershell
docker compose --profile client run --rm client
```

Xem log hoặc dừng hệ thống:

```powershell
docker compose logs -f trip-api matching-worker notification-service
docker compose down
```

SQLite và RabbitMQ được lưu trong Docker named volumes. `docker compose down`
giữ nguyên dữ liệu; không xóa volume nếu cần giữ lịch sử chuyến. Các service
chính tự khởi động lại sau khi tiến trình lỗi hoặc Docker khởi động lại; lệnh
`docker compose down` vẫn dừng toàn bộ hệ thống theo yêu cầu.

## API

Các endpoint chính được đặt trên Trip API:

| Method | Endpoint | Mô tả |
| --- | --- | --- |
| `POST` | `/trips` | Tạo yêu cầu chuyến xe |
| `GET` | `/trips/{id}` | Tra cứu chi tiết chuyến |
| `GET` | `/users/{userId}/trips` | Lịch sử chuyến của hành khách |
| `PATCH` | `/trips/{id}/status` | Chuyển trạng thái chuyến |
| `GET` | `/drivers/available` | Danh sách tài xế hiện có thể nhận chuyến |
| `GET` | `/health` | Kiểm tra Trip API |
| `GET` | `/health/services` | Kiểm tra Trip API, Trip Database, Matching Worker, Notification Service và RabbitMQ |

Trang **Trạng thái hệ thống** trên giao diện web hiển thị trạng thái dễ đọc của
các service và RabbitMQ; endpoint `/health` vẫn giữ phản hồi JSON dành cho
health check. Dashboard tự làm mới mỗi 15 giây khi đang mở và kiểm tra lại khi
người dùng quay lại tab.

Ví dụ tạo chuyến:

```json
{
  "passengerId": "passenger-001",
  "pickup": "Bến xe Miền Đông",
  "dropoff": "Sân bay Tân Sơn Nhất"
}
```

Ví dụ cập nhật trạng thái:

```json
{
  "status": "InProgress"
}
```

Trạng thái hợp lệ: `Requested`, `Matched`, `InProgress`, `Completed`,
`Cancelled`. Worker chịu trách nhiệm chuyển sang `Matched`; client chỉ có thể
yêu cầu `InProgress`, `Completed` hoặc `Cancelled`. Chuyển trạng thái sai trả
HTTP `409 Conflict`.

Các driver demo được khởi tạo lần đầu trong Matching Worker. Worker ghép chuyến
đang chờ với tài xế khả dụng theo thứ tự ID; nếu chưa có tài xế, yêu cầu vẫn ở
trạng thái `Requested` và được thử ghép lại khi có tài xế rảnh. Tài xế được giải
phóng khi chuyến chuyển sang `Completed` hoặc `Cancelled`. Yêu cầu bị hủy khi
còn chờ được loại khỏi hàng đợi; worker lưu dấu hủy để một message đến trễ không
thể ghép lại chuyến đó.

## Luồng xử lý

1. Trip API lưu chuyến và thông điệp outbox trong cùng SQLite transaction.
2. Outbox publisher gửi `TripRequested` đến queue `trip.requests`.
3. Matching Worker lưu yêu cầu chờ, ghép tài xế và phát sự kiện `trip.status`.
4. Trip API cập nhật trạng thái; Notification Service phát sự kiện đến nhóm
   SignalR của hành khách (`JoinPassenger`).
5. Sự kiện `Completed` hoặc `Cancelled` trả tài xế về trạng thái khả dụng.

Outbox và publisher confirm giúp thông điệp không bị mất khi RabbitMQ tạm thời
không sẵn sàng; service sẽ thử gửi lại và consumer xử lý trùng lặp an toàn ở
các bước tạo ghép chuyến chính. Log của từng service được ghi ra stdout/stderr
để Docker thu thập.

## Build, test và cấu hình

```powershell
dotnet restore RideBooking.slnx
dotnet build RideBooking.slnx --no-restore
dotnet test RideBooking.slnx --no-build
```

Cấu hình được đọc từ biến môi trường: `ConnectionStrings__Database`,
`RabbitMq__HostName`, `RabbitMq__Port`, `RabbitMq__UserName`,
`RabbitMq__Password`, `MatchingWorker__BaseUrl`, `RIDE_API_URL` và
`RIDE_NOTIFICATION_URL`, `NotificationService__PublicUrl` và `Cors__WebOrigin`.
Mỗi service có Dockerfile riêng; cấu hình Compose dùng service name để các
container giao tiếp trong Docker network.

Không commit file `.env`, thông tin xác thực thật, hoặc dữ liệu cơ sở dữ liệu.
Để đưa mã nguồn lên GitHub, tạo repository riêng rồi cấu hình remote của
repository đó và push nhánh làm việc theo quy trình nhóm.
