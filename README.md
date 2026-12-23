# Hệ thống Quản lý Thư viện (Library Management System — ASP.NET Core 8)

Ứng dụng web **Quản lý Thư viện** xây dựng bằng **ASP.NET Core 8 MVC + Razor Views + Entity Framework Core 8 + SQL Server**, phân quyền 3 vai trò (`ADMIN`, `LIBRARIAN`, `USER`) với 2 khu vực giao diện tách biệt hoàn toàn (Quản trị/Thủ thư và Độc giả).

---

## 1. Công nghệ sử dụng

- **.NET 8** (`net8.0`), **ASP.NET Core 8 MVC** + **Razor Views** + **Bootstrap 5.3** + **Bootstrap Icons**
- **Xác thực & Bảo mật**:
  - Cookie Authentication (`.Library.Auth`, sliding expiration 8 giờ)
  - Mã hóa mật khẩu chuẩn **BCrypt** (`BCrypt.Net-Next`, tương thích `$2a$/$2b$/$2y$`)
  - Phân quyền tập trung theo URL (`PathAuthorizationMiddleware`) & chống giả mạo yêu cầu **CSRF** toàn cục (`AutoValidateAntiforgeryTokenAttribute`)
- **Cơ sở dữ liệu & ORM**:
  - **Entity Framework Core 8** (`Microsoft.EntityFrameworkCore.SqlServer`)
  - **SQL Server 2022 / SQL Server LocalDB** (tự động chạy `Database.Migrate()` và seed dữ liệu mẫu khi khởi động)
  - Khóa bi quan mức dòng (`SELECT ... WITH (UPDLOCK, ROWLOCK)`) trong transaction khi đặt mượn / duyệt / trả sách để chống tranh chấp tồn kho
- **Session**: Giỏ mượn nhiều đầu sách trên 1 phiếu (`.Library.Session`), hỗ trợ thêm nhanh bằng Ajax không tải lại trang
- **Kiểm thử tích hợp**: **xUnit** + `Microsoft.AspNetCore.Mvc.Testing` (`WebApplicationFactory<Program>`) chạy trực tiếp trên SQL Server LocalDB thật

---

## 2. Tài khoản mẫu (`DbSeeder`)

Hệ thống sử dụng **1 cổng đăng nhập duy nhất** (`/login`), tự động điều hướng người dùng về khu vực giao diện tương ứng theo vai trò (không có liên kết chéo giữa cổng Quản trị và cổng Độc giả):

| Vai trò | Username | Password | Khu vực & Trang điều hướng |
|---|---|---|---|
| **Quản trị viên (`ADMIN`)** | `admin` | `admin123` | Admin Console → `/admin/dashboard` |
| **Thủ thư (`LIBRARIAN`)** | `librarian` | `lib123` | Admin Console → `/manage/borrows` |
| **Độc giả (`USER`)** | `user` | `user123` | Cổng Độc giả → `/` |
| Độc giả phụ | `lan` / `anh` | `user123` | Cổng Độc giả → `/` |

Khi cơ sở dữ liệu trống, `DbSeeder` tự động khởi tạo:
- **5 tài khoản** (`admin`, `librarian`, `user`, `lan`, `anh`)
- **4 thể loại** (*Văn học Việt Nam*, *Văn học nước ngoài*, *Công nghệ thông tin*, *Kỹ năng sống*)
- **10 đầu sách** tiếng Việt & CNTT kèm thông tin ISBN, vị trí kệ, tồn kho
- **12 phiếu mượn mẫu** (gồm **1 phiếu `PENDING`** chờ duyệt, **2 phiếu quá hạn** đang ở trạng thái `BORROWING` để kiểm thử đồng bộ quá hạn & chặn mượn thêm, **2 phiếu `BORROWING`** còn hạn, và **7 phiếu `RETURNED`** để thống kê Top 5 sách mượn nhiều nhất)

---

## 3. Hướng dẫn chạy ứng dụng

### Yêu cầu môi trường

- **.NET 8 SDK** trở lên (hỗ trợ mở trực tiếp `LibraryManagement.sln` trên **Visual Studio 2022**)
- **SQL Server LocalDB** (đi kèm Visual Studio), **SQL Server 2019/2022**, hoặc **Docker Desktop**

### Cách 1: Chạy nhanh với SQL Server LocalDB (mặc định trên Windows)

Chuỗi kết nối mặc định trong `LibraryManagement/appsettings.json` trỏ sẵn tới `(localdb)\MSSQLLocalDB` (database `library_db`). Ứng dụng sẽ tự tạo database, chạy migration và seed dữ liệu mẫu ở lần chạy đầu tiên:

```powershell
dotnet build LibraryManagement.sln
dotnet run --project LibraryManagement --urls "http://localhost:8080"
```

Truy cập: **http://localhost:8080**

### Cách 2: Chạy với SQL Server (Express / Developer / Server riêng)

Cập nhật `ConnectionStrings:Default` trong `LibraryManagement/appsettings.json` hoặc đặt biến môi trường `ConnectionStrings__Default` trước khi chạy:

```powershell
$env:ConnectionStrings__Default = "Server=localhost,1433;Database=library_db;User Id=sa;Password=YourStrong@Passw0rd;TrustServerCertificate=True"
dotnet run --project LibraryManagement --urls "http://localhost:8080"
```

> Thư mục lưu ảnh tải lên (ảnh bìa sách & ảnh đại diện) mặc định là `LibraryManagement/uploads` (phục vụ qua đường dẫn `/uploads/**`), có thể tùy chỉnh qua cấu hình `App:UploadDir` hoặc biến môi trường `App__UploadDir`.

### Cách 3: Chạy bằng Docker Compose (App + SQL Server 2022)

```bash
docker compose up --build -d
```

- Ứng dụng web chạy tại: **http://localhost:8080**
- SQL Server 2022 container (`library-mssql`) lắng nghe tại cổng `1433` (mật khẩu `sa` mặc định: `Library@12345`, có thể ghi đè qua biến môi trường `DB_PASSWORD`).
- Dừng container:
  ```bash
  docker compose down
  ```
  *(Thêm cờ `-v` nếu muốn xóa cả volume dữ liệu SQL Server và ảnh upload để khởi tạo lại từ đầu).*

---

## 4. Chạy bộ kiểm thử tích hợp (`dotnet test`)

Dự án đi kèm bộ kiểm thử tích hợp end-to-end trong `LibraryManagement.Tests` kiểm tra toàn bộ luồng nghiệp vụ: đăng nhập theo vai trò, ma trận phân quyền `403`/`/login`, khóa tài khoản, CRUD sách & thể loại, upload nhiều ảnh sách (carousel, đổi ảnh bìa, tự đôn ảnh bìa khi xóa), upload avatar, đặt mượn nhanh, giỏ mượn nhiều sách & trả lẻ từng đầu sách, duyệt/từ chối/hủy phiếu hoàn kho, đồng bộ quá hạn, Dashboard thống kê, in phiếu mượn, xuất CSV UTF-8 BOM và các API Ajax kèm xác thực CSRF thật.

Bộ test tự tạo database tạm biệt lập trên `(localdb)\MSSQLLocalDB` cùng thư mục upload tạm, và tự động dọn sạch sau khi chạy xong:

```powershell
dotnet test LibraryManagement.sln
```

---

## 5. Các lệnh EF Core Migrations thông dụng

Cài đặt công cụ `dotnet-ef` (nếu chưa có):

```powershell
dotnet tool install --global dotnet-ef --version 8.*
```

Các lệnh quản lý schema (chạy tại thư mục gốc chứa `LibraryManagement.sln`):

```powershell
# Tạo migration mới
dotnet ef migrations add <TenMigration> -o Data/Migrations --project LibraryManagement --startup-project LibraryManagement

# Áp dụng migration lên database hiện tại
dotnet ef database update --project LibraryManagement --startup-project LibraryManagement

# Xem danh sách các migration
dotnet ef migrations list --project LibraryManagement --startup-project LibraryManagement

# Xóa database để ứng dụng tạo & seed lại từ đầu ở lần chạy kế tiếp
dotnet ef database drop --force --project LibraryManagement --startup-project LibraryManagement
```

---

## 6. Cấu trúc thư mục dự án

```text
library-management-dotnet/
├── LibraryManagement.sln                  # Classic Visual Studio 2022 Solution (.NET 8)
├── Dockerfile                             # Multi-stage Docker build cho ASP.NET Core 8
├── docker-compose.yml                     # Khởi chạy App + SQL Server 2022 Express
├── LibraryManagement/                     # Dự án Web MVC chính (net8.0)
│   ├── Program.cs                         # Cấu hình DI, Cookie Auth, Session, Static /uploads, Auto-Migrate & Seed
│   ├── appsettings.json                   # Cấu hình ConnectionStrings:Default và App:UploadDir
│   ├── Controllers/
│   │   ├── AccountController.cs           # /login, /register, /logout, /admin/login
│   │   ├── ApiController.cs               # Ajax JSON: /api/auth/check-username, /api/cart/add
│   │   ├── BookController.cs              # Trang chủ tra cứu /, /books, chi tiết /books/{id}
│   │   ├── BorrowController.cs            # Đặt mượn, giỏ mượn /borrows/cart/*, hủy phiếu, /borrows/my-history
│   │   ├── ProfileController.cs           # Hồ sơ độc giả, upload avatar & đổi mật khẩu (/profile)
│   │   ├── ManageBookController.cs        # Quản lý sách & thư viện nhiều ảnh (/manage/books/*)
│   │   ├── ManageCategoryController.cs    # Quản lý thể loại, chặn xóa khi đang có sách (/manage/categories/*)
│   │   ├── ManageBorrowController.cs      # Duyệt/từ chối/trả cả phiếu/trả lẻ, in phiếu & xuất CSV (/manage/borrows/*)
│   │   ├── ManageProfileController.cs     # Hồ sơ cá nhân dành riêng cho Admin & Thủ thư (/manage/profile)
│   │   ├── ReportController.cs            # Báo cáo quá hạn, đồng bộ trạng thái & xuất CSV (/manage/reports/*)
│   │   ├── AdminDashboardController.cs    # Thống kê tổng quan & Top 5 sách mượn nhiều nhất (/admin/dashboard)
│   │   ├── AdminUserController.cs         # Quản lý người dùng, tạo Thủ thư, khóa/mở khóa (/admin/users/*)
│   │   └── ErrorController.cs             # Trang lỗi /403, /404, /error
│   ├── Data/
│   │   ├── AppDbContext.cs                # Cấu hình EF Core Fluent API (bảng/cột chuẩn snake_case)
│   │   ├── AppDbContextFactory.cs         # Design-time DbContext factory cho dotnet ef
│   │   ├── DbSeeder.cs                    # Khởi tạo dữ liệu mẫu khi database trống
│   │   └── Migrations/                    # EF Core SQL Server Migrations
│   ├── Infrastructure/
│   │   ├── BusinessException.cs           # Ngoại lệ nghiệp vụ tiếng Việt
│   │   ├── ClaimsPrincipalExtensions.cs   # Tiện ích đọc thông tin người dùng từ Claims
│   │   ├── GlobalFilters.cs               # GlobalViewDataFilter & BusinessExceptionFilter
│   │   └── PathAuthorizationMiddleware.cs # Ma trận phân quyền tập trung theo URL & vai trò
│   ├── Models/                            # Thực thể & Enum: User, Role, Category, Book, BookImage, BorrowRecord, BorrowItem, BorrowStatus
│   ├── Services/                          # Tầng dịch vụ nghiệp vụ: Auth, User, Category, Book, Borrow, Cart, Report, FileStorage
│   ├── ViewModels/                        # Form DTOs, phân trang PagedResult<T>, DashboardStats, TopBookDto
│   ├── Views/                             # Giao diện Razor tách biệt _Layout (Độc giả) & _AdminLayout (Admin/Thủ thư)
│   └── wwwroot/css/style.css              # Giao diện CSS tùy chỉnh cho cả 2 khu vực
├── LibraryManagement.Tests/               # Dự án kiểm thử tích hợp xUnit (net8.0)
│   ├── LibraryManagement.Tests.csproj
│   └── LibraryIntegrationTests.cs         # 17 kịch bản kiểm thử tích hợp end-to-end trên SQL Server LocalDB
└── docs/                                  # Tài liệu thiết kế, sơ đồ UML/ERD, báo cáo & ảnh giao diện
    ├── Baocao.docx                        # Báo cáo đồ án phiên bản ASP.NET Core 8 MVC
    ├── drawio/                            # 5 file sơ đồ chuẩn Draw.io (Use Case, Class, ERD, Sequence, Activity)
    └── screenshots/                       # Sơ đồ kiến trúc 3 tầng & 9 ảnh chụp giao diện thực tế
```

---

## 7. Tài liệu thiết kế & Sơ đồ

Thư mục `docs/` chứa đầy đủ tài liệu phân tích thiết kế và minh họa giao diện cho phiên bản **ASP.NET Core 8 MVC + EF Core 8 + SQL Server**:

- **Sơ đồ Draw.io (`docs/drawio/`)**:
  - `01_dac_ta_use_case.drawio` — Use Case tổng quát và 4 phân hệ chi tiết
  - `02_class_diagram.drawio` — Class Diagram tầng Domain và tầng Controller–Service–Data–ViewModels
  - `03_erd_database.drawio` — Sơ đồ ERD cơ sở dữ liệu `library_db` (SQL Server, 6 bảng)
  - `04_sequence_diagrams.drawio` — 5 sơ đồ tuần tự cho các luồng nghiệp vụ chính
  - `05_activity_diagrams.drawio` — 4 sơ đồ hoạt động (Đăng ký/Đăng nhập, Mượn–Duyệt–Trả, Sách/Ảnh, Tài khoản & Báo cáo)
- **Kiến trúc & Giao diện (`docs/screenshots/`)**:
  - `hinh_4_1_kien_truc.png` — Sơ đồ kiến trúc 3 tầng ASP.NET Core 8 MVC
  - `01_trang_chu_doc_gia.png` → `09_quan_ly_tai_khoan.png` — 9 ảnh chụp giao diện thực tế
- **Báo cáo đồ án**: `docs/Baocao.docx`
