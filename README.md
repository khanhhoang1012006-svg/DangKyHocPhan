
# Hệ thống đăng ký học phần thời gian thực

**Đề tài 02 – Bài tập lớn môn Phát triển ứng dụng phân tán**

Hệ thống đăng ký học phần thời gian thực là ứng dụng được xây dựng nhằm hỗ trợ sinh viên tra cứu, đăng ký và hủy đăng ký học phần một cách thuận tiện, đồng thời quản lý chính xác số lượng chỗ còn lại của từng lớp học phần.

Dự án được phát triển theo định hướng kiến trúc phân tán, sử dụng ASP.NET Core, PostgreSQL và gRPC để tách biệt chức năng đăng ký học phần với chức năng quản lý sức chứa.

---

## 1. Giới thiệu dự án

### 1.1. Bối cảnh

Trong môi trường đại học, việc đăng ký học phần là hoạt động quan trọng được thực hiện vào đầu mỗi học kỳ.

Khi có nhiều sinh viên đăng ký đồng thời, hệ thống cần giải quyết các vấn đề như:

- Tra cứu danh sách học phần và số chỗ còn lại.
- Ngăn chặn đăng ký trùng một học phần.
- Không cho phép số lượng đăng ký vượt quá sức chứa.
- Cập nhật số chỗ sau khi đăng ký hoặc hủy.
- Đảm bảo dữ liệu đăng ký được lưu trữ chính xác.
- Hỗ trợ mở rộng khi số lượng người dùng tăng.

Nếu không có cơ chế kiểm soát đồng thời, hai sinh viên có thể cùng đăng ký vào vị trí cuối cùng của một lớp, dẫn đến vượt quá sức chứa cho phép.

Để giải quyết bài toán này, dự án sử dụng PostgreSQL để quản lý dữ liệu và gRPC để giao tiếp giữa các thành phần xử lý nghiệp vụ.

### 1.2. Mục tiêu

Dự án hướng đến việc xây dựng một hệ thống đăng ký học phần có khả năng:

1. Quản lý thông tin sinh viên và học phần.
2. Cung cấp REST API để tra cứu học phần.
3. Cho phép đăng ký và hủy đăng ký học phần.
4. Kiểm soát số lượng đăng ký theo sức chứa.
5. Sử dụng gRPC để giao tiếp giữa các service.
6. Hạn chế việc xử lý lặp các yêu cầu giữ chỗ.
7. Hướng đến cập nhật và thông báo theo thời gian thực.
8. Triển khai các thành phần bằng Docker trong các giai đoạn tiếp theo.

### 1.3. Phạm vi

Dự án được phát triển trong 9 tuần theo tiến độ học phần.

Ở giai đoạn hiện tại, hệ thống đã triển khai REST API, cơ sở dữ liệu PostgreSQL, các chức năng đăng ký/hủy học phần và Course Capacity Service sử dụng gRPC.

Các chức năng giao diện web, thông báo thời gian thực và xử lý sự kiện phân tán sẽ được tiếp tục phát triển trong các tuần sau.

---

## 2. Công nghệ sử dụng

| Công nghệ | Vai trò |
|---|---|
| C# / .NET 10 | Ngôn ngữ và nền tảng phát triển |
| ASP.NET Core Minimal API | Xây dựng REST API |
| PostgreSQL | Hệ quản trị cơ sở dữ liệu |
| Entity Framework Core | Truy cập và quản lý dữ liệu |
| Npgsql | Kết nối PostgreSQL từ .NET |
| gRPC | Giao tiếp giữa các service |
| Protocol Buffers | Định nghĩa hợp đồng giao tiếp gRPC |
| Docker Desktop | Chạy các dịch vụ trong container |
| Docker Compose | Quản lý môi trường container |
| Git và GitHub | Quản lý phiên bản mã nguồn |
| Visual Studio Code | Môi trường phát triển |

**Công nghệ dự kiến tích hợp:** RabbitMQ, SignalR, HTML, CSS và JavaScript.

---

## 3. Kiến trúc hệ thống

### 3.1. Tổng quan

Hệ thống được xây dựng theo hướng phân tách các thành phần nghiệp vụ.

```text
               Student / REST Client
                         |
                         | HTTP REST
                         v
                 Registration API
                    (.NET 10)
                         |
             +-----------+-----------+
             |                       |
             | gRPC / HTTP2          | EF Core
             v                       |
     Course Capacity Service         |
             |                       |
             | Npgsql                |
             v                       v
                PostgreSQL Database
```

### 3.2. Registration API

Registration API là thành phần tiếp nhận yêu cầu từ phía người dùng.

Các chức năng chính:

- Tra cứu danh sách học phần.
- Xem chi tiết học phần.
- Đăng ký học phần.
- Hủy đăng ký học phần.
- Tra cứu học phần sinh viên đã đăng ký.
- Gửi yêu cầu kiểm tra, giữ và trả chỗ qua gRPC.

Registration API sử dụng Entity Framework Core để quản lý dữ liệu sinh viên và các bản ghi đăng ký.

### 3.3. Course Capacity Service

Course Capacity Service là thành phần phụ trách quản lý sức chứa lớp học phần.

Service cung cấp ba phương thức gRPC:

| Phương thức | Chức năng |
|---|---|
| CheckCapacity | Kiểm tra số chỗ còn lại |
| ReserveSeat | Giữ một chỗ khi đăng ký |
| ReleaseSeat | Trả một chỗ khi hủy đăng ký |

Service sử dụng Npgsql để thực hiện các câu lệnh SQL trên PostgreSQL.

### 3.4. Cơ chế kiểm soát đồng thời

Việc giữ và trả chỗ được thực hiện trong transaction PostgreSQL.

Hệ thống sử dụng:

- Khóa bản ghi bằng `SELECT ... FOR UPDATE`.
- Transaction khi cập nhật sức chứa.
- `OperationId` để nhận diện các thao tác đã xử lý.
- Bảng `capacity_operations` để ghi nhận kết quả thao tác.

Cơ chế này hạn chế việc cộng hoặc trừ số chỗ nhiều lần khi gửi lại cùng một mã thao tác.

**Giới hạn hiện tại:** Transaction của Registration API và Course Capacity Service chưa phải một transaction phân tán thống nhất. Khi mất kết nối hoặc ứng dụng dừng giữa các bước, vẫn có khả năng dữ liệu bị sai lệch. Cơ chế xử lý bù hiện tại chưa bảo đảm khôi phục được mọi trường hợp.

---

## 4. Cấu trúc thư mục

```text
DangKyHocPhan/
|
|-- docs/
|   |-- requirements.md
|   |-- architecture.md
|   |-- database-design.md
|   `-- api-design.md
|
|-- scripts/
|   `-- capacity-operations.sql
|
|-- src/
|   |-- Registration.Api/
|   |   |-- Data/
|   |   |-- Migrations/
|   |   |-- Models/
|   |   |-- Properties/
|   |   |-- Program.cs
|   |   |-- appsettings.json
|   |   `-- Registration.Api.csproj
|   |
|   `-- CourseCapacity.Service/
|       |-- Protos/
|       |   `-- capacity.proto
|       |-- Services/
|       |   `-- CapacityGrpcService.cs
|       |-- Program.cs
|       |-- appsettings.json
|       `-- CourseCapacity.Service.csproj
|
|-- .env.example
|-- .gitignore
|-- docker-compose.yml
|-- CourseRegistration.slnx
`-- README.md
```

### Giải thích

- `docs/`: Lưu tài liệu phân tích yêu cầu và thiết kế hệ thống.
- `scripts/`: Lưu script SQL bổ sung.
- `Registration.Api/`: REST API xử lý học phần và đăng ký.
- `CourseCapacity.Service/`: Service gRPC quản lý số chỗ.
- `Protos/`: Định nghĩa các phương thức và thông điệp gRPC.
- `Models/`: Các lớp mô hình dữ liệu.
- `Data/`: DbContext và cấu hình truy cập dữ liệu.
- `Migrations/`: Lịch sử thay đổi cấu trúc cơ sở dữ liệu.
- `docker-compose.yml`: Cấu hình môi trường container.
- `.env.example`: File mẫu cho cấu hình môi trường.

---

## 5. Cơ sở dữ liệu

### 5.1. PostgreSQL

Hệ thống sử dụng PostgreSQL với database:

`course_registration`

Các bảng chính:

| Bảng | Chức năng |
|---|---|
| students | Lưu thông tin sinh viên |
| courses | Lưu thông tin và sức chứa học phần |
| registrations | Lưu thông tin đăng ký |
| capacity_operations | Lưu lịch sử thao tác giữ/trả chỗ |
| __EFMigrationsHistory | Quản lý lịch sử migration |

### 5.2. Quản lý sức chứa

Mỗi học phần có hai thuộc tính quan trọng:

- `Capacity`: Số lượng chỗ tối đa.
- `RegisteredCount`: Số lượng đăng ký hiện tại.

Số chỗ còn lại được tính theo công thức:

```text
AvailableSeats = Capacity - RegisteredCount
```

Ví dụ:

```text
Capacity        = 40
RegisteredCount = 1
AvailableSeats  = 39
```

### 5.3. Lưu mã thao tác

Bảng `capacity_operations` ghi nhận:

- operation_id
- course_id
- action
- available_seats
- created_at

Mỗi `operation_id` là duy nhất nhằm hỗ trợ kiểm tra các yêu cầu đã xử lý.

---

## 6. Hướng dẫn cài đặt và chạy

### 6.1. Yêu cầu môi trường

Máy tính cần có:

- .NET SDK 10
- Docker Desktop
- PostgreSQL thông qua Docker
- Git
- Visual Studio Code hoặc IDE hỗ trợ .NET

### 6.2. Tải mã nguồn

```bash
git clone https://github.com/khanhhoang1012006-svg/DangKyHocPhan.git
cd DangKyHocPhan
```

### 6.3. Cấu hình môi trường

Tạo file `.env` từ `.env.example` và thay mật khẩu mẫu bằng mật khẩu PostgreSQL của môi trường chạy.

Ví dụ:

```env
POSTGRES_PASSWORD=YOUR_DATABASE_PASSWORD
```

Không đưa file `.env` chứa thông tin nhạy cảm lên GitHub.

Khi chạy các ứng dụng .NET trên Windows, cấu hình chuỗi kết nối bằng biến môi trường:

```powershell
$env:ConnectionStrings__DefaultConnection = "Host=localhost;Port=5433;Database=course_registration;Username=courseuser;Password=YOUR_DATABASE_PASSWORD"
```

Địa chỉ gRPC trong cấu hình Registration API:

```json
{
  "GrpcServices": {
    "CourseCapacity": "http://localhost:5101"
  }
}
```

### 6.4. Khởi động PostgreSQL

Mở Docker Desktop, sau đó chạy:

```powershell
docker compose up -d postgres
```

Kiểm tra:

```powershell
docker compose ps
```

Đảm bảo PostgreSQL đã sẵn sàng trước khi chạy ứng dụng.

### 6.5. Khôi phục và build project

```powershell
dotnet restore
dotnet build
```

Kết quả mong đợi:

```text
Build succeeded.
```

### 6.6. Khởi tạo database

Sau khi cấu hình chuỗi kết nối, chạy migration:

```powershell
dotnet ef database update --project src/Registration.Api --startup-project src/Registration.Api
```

Cài đặt công cụ `dotnet-ef` tương thích nếu môi trường chưa có.

Tạo bảng lưu thao tác gRPC bằng script:

```powershell
Get-Content scripts/capacity-operations.sql -Raw |
    docker exec -i dangkyhocphan-postgres psql -U courseuser -d course_registration
```

Script được chạy sau khi migration đã tạo bảng `courses`.

Dữ liệu sinh viên và học phần mẫu cần được khởi tạo riêng trước khi thực hiện các ví dụ đăng ký bên dưới.

### 6.7. Chạy Course Capacity Service

Mở PowerShell, đặt biến môi trường kết nối PostgreSQL:

```powershell
$env:ConnectionStrings__DefaultConnection = "Host=localhost;Port=5433;Database=course_registration;Username=courseuser;Password=YOUR_DATABASE_PASSWORD"
```

Chạy:

```powershell
dotnet run --project src/CourseCapacity.Service --no-launch-profile
```

Các địa chỉ:

- gRPC: http://localhost:5101
- HTTP kiểm tra trạng thái: http://localhost:5102

### 6.8. Chạy Registration API

Mở terminal PowerShell khác, cấu hình chuỗi kết nối:

```powershell
$env:ConnectionStrings__DefaultConnection = "Host=localhost;Port=5433;Database=course_registration;Username=courseuser;Password=YOUR_DATABASE_PASSWORD"
```

Chạy:

```powershell
dotnet run --project src/Registration.Api --no-launch-profile --urls "http://localhost:5000"
```

Kiểm tra:

http://localhost:5000

---

## 7. Danh sách REST API

| HTTP | Endpoint | Chức năng |
|---|---|---|
| GET | / | Kiểm tra trạng thái Registration API |
| GET | /courses | Lấy danh sách học phần |
| GET | /courses/{id} | Xem chi tiết học phần |
| POST | /registrations | Đăng ký học phần |
| DELETE | /registrations/{id} | Hủy đăng ký |
| GET | /students/{id}/registrations | Xem học phần đã đăng ký |
| GET | /grpc/check/{courseId} | Kiểm tra sức chứa qua gRPC |

### 7.1. Tra cứu học phần

```http
GET http://localhost:5000/courses
```

### 7.2. Xem chi tiết học phần

```http
GET http://localhost:5000/courses/1
```

Ví dụ kết quả:

```json
{
  "id": 1,
  "code": "INT101",
  "name": "Lap trinh Java",
  "capacity": 40,
  "registered": 0,
  "available": 40
}
```

### 7.3. Đăng ký học phần

```http
POST http://localhost:5000/registrations
Content-Type: application/json
```

Body:

```json
{
  "studentId": 2,
  "courseId": 1,
  "operationId": "e6b97a55-5f9a-4a56-b3f1-2b028f84940c"
}
```

`operationId` phải là GUID hợp lệ và cần được lưu lại để đối chiếu khi yêu cầu xảy ra lỗi.

Không tái sử dụng một mã thao tác đã hoàn thành cho một lượt đăng ký mới.

### 7.4. Hủy đăng ký

```http
DELETE http://localhost:5000/registrations/3
```

Nếu thành công:

```text
HTTP 204 No Content
```

### 7.5. Xem đăng ký của sinh viên

```http
GET http://localhost:5000/students/2/registrations
```

### 7.6. Kiểm tra gRPC

```http
GET http://localhost:5000/grpc/check/1
```

Ví dụ:

```json
{
  "courseId": 1,
  "success": true,
  "message": "Lop con cho",
  "availableSeats": 40
}
```

---

## 8. Kiểm thử hệ thống

### 8.1. Kiểm thử đã thực hiện

Trong quá trình phát triển đến tuần 5, dự án đã kiểm thử:

- Build hai project .NET 10 thành công.
- Kết nối PostgreSQL từ môi trường phát triển.
- Tạo migration và các bảng dữ liệu.
- Tra cứu thông tin học phần.
- Kết nối Registration API đến Course Capacity Service qua gRPC.
- Kiểm tra số chỗ với `CheckCapacity`.
- Đăng ký học phần qua `ReserveSeat`.
- Hủy đăng ký qua `ReleaseSeat`.
- Xác nhận số chỗ thay đổi khi đăng ký và được trả lại khi hủy.
- Kiểm tra bản ghi trong bảng `capacity_operations`.
- Gửi lại một `operationId` đã xử lý và xác nhận không bị trừ thêm chỗ.
- Đối chiếu số đăng ký với số sinh viên có trạng thái Active.

### 8.2. Kết quả minh họa

Học phần INT101 có sức chứa 40 sinh viên.

Trước khi đăng ký:

```text
RegisteredCount = 0
AvailableSeats  = 40
```

Sau khi đăng ký thành công:

```text
RegisteredCount = 1
AvailableSeats  = 39
```

Sau khi hủy đăng ký:

```text
RegisteredCount = 0
AvailableSeats  = 40
```

### 8.3. Các trường hợp cần kiểm thử bổ sung

- Nhiều sinh viên đăng ký đồng thời.
- Đăng ký lớp đã đầy.
- Gửi lại yêu cầu sau khi mất phản hồi gRPC.
- Course Capacity Service ngừng hoạt động giữa thao tác.
- Lỗi commit transaction tại Registration API.
- Thao tác bù thất bại.
- Khởi động lại hệ thống khi còn giao dịch chưa hoàn tất.

---

## 9. Tiến độ phát triển

| Tuần | Nội dung | Trạng thái |
|---|---|---|
| 1 | Khởi tạo solution, GitHub và phân tích yêu cầu | Hoàn thành |
| 2 | Thiết kế kiến trúc, database và REST API | Hoàn thành |
| 3 | Triển khai REST API tra cứu học phần | Hoàn thành |
| 4 | PostgreSQL, EF Core, đăng ký và hủy học phần | Hoàn thành |
| 5 | Course Capacity Service, gRPC và tích hợp đăng ký/hủy | Đã triển khai, đang hoàn thiện |
| 6 | RabbitMQ và Audit Worker | Dự kiến |
| 7 | SignalR và giao diện sinh viên | Dự kiến |
| 8 | Docker Compose và kiểm thử tích hợp | Dự kiến |
| 9 | Hoàn thiện, báo cáo và demo | Dự kiến |

Tiến độ được cập nhật theo từng giai đoạn và commit tương ứng trên GitHub.

---

## 10. Hạn chế hiện tại

Phiên bản đến tuần 5 tập trung vào REST API, PostgreSQL và giao tiếp gRPC giữa hai service.

Các hạn chế cần tiếp tục giải quyết:

1. Chưa xây dựng đầy đủ giao diện dành cho sinh viên.
2. Chưa hoàn thiện hệ thống thông báo theo thời gian thực.
3. Chưa tích hợp đầy đủ các thành phần xử lý sự kiện.
4. Chưa có bộ kiểm thử tự động toàn diện.
5. Chưa có cơ chế phục hồi giao dịch phân tán hoàn chỉnh.
6. Chưa bảo đảm khả năng xử lý chính xác mọi trường hợp lỗi mạng, mất phản hồi hoặc service dừng đột ngột.

Hiện tại, hệ thống sử dụng transaction, mã định danh thao tác và cơ chế xử lý bù cơ bản. Những kỹ thuật này giúp hạn chế sai lệch dữ liệu nhưng chưa thay thế một cơ chế điều phối giao dịch và khôi phục trạng thái bền vững.

---

## 11. Hướng phát triển

Trong các giai đoạn tiếp theo, dự án dự kiến:

- Tích hợp RabbitMQ để truyền sự kiện.
- Xây dựng Audit Worker ghi nhận lịch sử.
- Phát triển Notification Service.
- Sử dụng SignalR để cập nhật trạng thái theo thời gian thực.
- Xây dựng giao diện web cho sinh viên.
- Bổ sung kiểm thử tự động và kiểm thử đồng thời.
- Hoàn thiện cơ chế xử lý lỗi giữa các service.
- Cải thiện khả năng triển khai và giám sát hệ thống.

---

## 12. Quản lý mã nguồn

Dự án được quản lý bằng Git và GitHub.

Repository:

https://github.com/khanhhoang1012006-svg/DangKyHocPhan

Quy trình thực hiện:

1. Phát triển các chức năng theo tiến độ từng tuần.
2. Kiểm tra build và kiểm thử những chức năng quan trọng.
3. Tạo commit tương ứng với nội dung của tuần.
4. Push mã nguồn lên nhánh `main`.
5. Cập nhật tài liệu theo tiến độ thực tế.

---

## 13. Kết luận

Hệ thống đăng ký học phần thời gian thực là dự án thực hành nhằm vận dụng các kiến thức về phát triển ứng dụng phân tán vào bài toán quản lý đăng ký học phần trong môi trường đại học.

Qua các giai đoạn đầu, dự án đã xây dựng được nền tảng REST API, cơ sở dữ liệu PostgreSQL và cơ chế giao tiếp gRPC giữa Registration API và Course Capacity Service.

Các kết quả kiểm thử bước đầu cho thấy chức năng tra cứu, đăng ký, hủy và quản lý sức chứa hoạt động đúng trong những tình huống đã thử nghiệm.

Trong các tuần tiếp theo, hệ thống sẽ được mở rộng theo hướng tăng khả năng phối hợp giữa các service, bổ sung xử lý sự kiện và xây dựng trải nghiệm đăng ký học phần trực quan hơn.

## Tuan 6 - RabbitMQ va Audit Worker

### Chuc nang da trien khai

- Tich hop RabbitMQ vao Docker Compose.
- Tao fanout exchange `registration.events`.
- Tao hang doi `registration.audit`.
- Su dung PostgreSQL Transactional Outbox.
- Phat su kien RegistrationCreated va RegistrationCancelled.
- Xay dung Registration.AuditWorker.
- Luu lich su su kien vao bang `registration_audit`.
- Chong ghi trung lich su bang `event_id`.

### Chay cac service

```powershell
docker compose up -d --build postgres rabbitmq audit-worker
```

### Kiem tra Audit Worker

```powershell
docker compose logs --tail 50 audit-worker
```

RabbitMQ Management: http://localhost:15673

### Ket qua kiem thu

Da build thanh cong 3 project .NET 10.

Da kiem thu duong truyen su kien gia lap:
Outbox -> RabbitMQ -> Audit Worker -> PostgreSQL.

Can kiem thu bo sung luong dang ky/huy thuc te
va cac tinh huong mat ket noi giua cac service.

### Gioi han

He thong chua co co che khoi phuc giao dich
phan tan hoan chinh.

## Tuan 7 - SignalR va giao dien website

### Chuc nang da trien khai

- Tao Registration.NotificationWeb bang ASP.NET Core .NET 10.
- Xay dung giao dien HTML, CSS va JavaScript.
- Hien thi danh sach hoc phan tu Registration API.
- Tim kiem hoc phan theo ma va ten.
- Dang ky va huy dang ky hoc phan qua REST API.
- Hien thi danh sach hoc phan cua sinh vien.
- Tich hop SignalR de cap nhat so cho giua cac trinh duyet.
- Notification Service nhan su kien tu RabbitMQ.
- Audit Worker tiep tuc luu lich su vao PostgreSQL.

### Chay he thong

Khoi dong PostgreSQL, RabbitMQ va Audit Worker:

```powershell
docker compose up -d postgres rabbitmq audit-worker
```

Chay Course Capacity Service:

```powershell
dotnet run --project src/CourseCapacity.Service --no-launch-profile
```

Chay Registration API:

```powershell
dotnet run --project src/Registration.Api --no-launch-profile --urls http://localhost:5000
```

Chay website:

```powershell
dotnet run --project src/Registration.NotificationWeb --no-launch-profile
```

Can cau hinh ConnectionStrings__DefaultConnection cho cac service
truy cap PostgreSQL khi chay tren Windows.

Website: http://localhost:5500

### Ket qua kiem thu

- Website da hien thi du lieu hoc phan tu API.
- Dang ky va huy dang ky thanh cong tren website.
- So cho duoc cap nhat giua hai tab trinh duyet qua SignalR.
- Audit Worker da luu cac su kien RegistrationCreated
  va RegistrationCancelled trong PostgreSQL.

### Gioi han

- Hien tai website dung ma sinh vien mau de kiem thu.
- Chua co dang nhap va phan quyen that.
- Chua co thoi khoa bieu va hoc phi du kien.
- Chua co bo kiem thu tu dong day du.
- Chua hoan thien co che phuc hoi giao dich phan tan.
- Khong trien khai website hien tai len Internet khi
  chua bo sung xac thuc va kiem soat quyen truy cap.
