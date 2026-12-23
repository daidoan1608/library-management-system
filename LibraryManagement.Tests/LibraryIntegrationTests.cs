using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using LibraryManagement.Data;
using LibraryManagement.Models;
using LibraryManagement.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace LibraryManagement.Tests;

[CollectionDefinition("LibraryIntegration", DisableParallelization = true)]
public class LibraryIntegrationCollection : ICollectionFixture<LibraryWebApplicationFactory>
{
}

/// <summary>
/// WebApplicationFactory chạy trên SQL Server LocalDB thật với database tạm biệt lập
/// và thư mục upload tạm; tự động dọn dẹp database tạm (+ library_smoke nếu còn) và thư mục upload khi kết thúc.
/// </summary>
public sealed class LibraryWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string MasterConnectionString =
        "Server=(localdb)\\MSSQLLocalDB;Database=master;Trusted_Connection=True;TrustServerCertificate=True";

    private readonly CachedBCryptEncoder _cachedSeedEncoder = new();

    public string DatabaseName { get; } = $"library_test_{Guid.NewGuid():N}";
    public string TempUploadDir { get; } = Path.Combine(Path.GetTempPath(), $"library_test_uploads_{Guid.NewGuid():N}");

    public string TestConnectionString =>
        $"Server=(localdb)\\MSSQLLocalDB;Database={DatabaseName};Trusted_Connection=True;TrustServerCertificate=True";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        Directory.CreateDirectory(TempUploadDir);
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = TestConnectionString,
                ["App:UploadDir"] = TempUploadDir
            });
        });
    }

    public Task InitializeAsync()
    {
        // Khởi động host một lần để chạy EF Core Migration + seed ban đầu trên LocalDB.
        _ = Services;
        return Task.CompletedTask;
    }

    /// <summary>
    /// Đưa database về đúng trạng thái dữ liệu mẫu ban đầu của DbSeeder trước mỗi bài kiểm thử
    /// (tương đương @Transactional rollback của bộ test Java).
    /// </summary>
    public void ResetDatabase()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.ExecuteSqlRaw(@"
            DELETE FROM borrow_items;
            DELETE FROM borrow_records;
            DELETE FROM book_images;
            DELETE FROM books;
            DELETE FROM categories;
            DELETE FROM users;");
        db.ChangeTracker.Clear();
        DbSeeder.Seed(db, _cachedSeedEncoder, NullLogger.Instance);
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        DropDatabaseIfExists(DatabaseName);
        DropDatabaseIfExists("library_smoke");

        try
        {
            if (Directory.Exists(TempUploadDir))
            {
                Directory.Delete(TempUploadDir, recursive: true);
            }
        }
        catch
        {
            // Bỏ qua lỗi khóa file tạm của hệ điều hành nếu có
        }
    }

    Task IAsyncLifetime.DisposeAsync() => DisposeAsync().AsTask();

    private static void DropDatabaseIfExists(string dbName)
    {
        if (!Regex.IsMatch(dbName, @"^[a-zA-Z0-9_]+$"))
        {
            return;
        }

        SqlConnection.ClearAllPools();
        using var conn = new SqlConnection(MasterConnectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $@"
            IF DB_ID(N'{dbName}') IS NOT NULL
            BEGIN
                ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE [{dbName}];
            END";
        cmd.ExecuteNonQuery();
    }

    private sealed class CachedBCryptEncoder : IPasswordEncoder
    {
        private readonly BCryptPasswordEncoder _inner = new();
        private readonly ConcurrentDictionary<string, string> _cache = new();

        public string Encode(string rawPassword) =>
            _cache.GetOrAdd(rawPassword, p => _inner.Encode(p));

        public bool Matches(string rawPassword, string encodedPassword) =>
            _inner.Matches(rawPassword, encodedPassword);
    }
}

/// <summary>
/// Bộ kiểm thử tích hợp đầy đủ port từ com.library.LibraryIntegrationTest (Java) sang xUnit + ASP.NET Core 8 + SQL Server LocalDB.
/// Kiểm thử end-to-end thật qua HTTP pipeline: Cookie Auth (.Library.Auth), Session (.Library.Session), Antiforgery CSRF và TempData flash.
/// </summary>
[Collection("LibraryIntegration")]
public class LibraryIntegrationTests
{
    private static readonly Regex MetaCsrfRegex =
        new(@"<meta\s+name=""csrf-token""\s+content=""([^""]+)""", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex InputCsrfRegex =
        new(@"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex SuccessFlashRegex =
        new(@"alert-success[\s\S]*?<span>([\s\S]*?)</span>", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex ErrorFlashRegex =
        new(@"alert-danger[\s\S]*?<span>([\s\S]*?)</span>", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private readonly LibraryWebApplicationFactory _factory;

    public LibraryIntegrationTests(LibraryWebApplicationFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    private static string Due(int plusDays) => DateTime.Today.AddDays(plusDays).ToString("yyyy-MM-dd");

    private T WithDb<T>(Func<AppDbContext, T> action)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return action(db);
    }

    private TestClient CreateAnonymousClient()
    {
        var http = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });
        return new TestClient(http);
    }

    private async Task<TestClient> CreateAuthenticatedClientAsync(string username, string password)
    {
        var client = CreateAnonymousClient();
        var loginResp = await client.LoginAsync(username, password);
        Assert.Equal(HttpStatusCode.Redirect, loginResp.StatusCode);
        var location = loginResp.Headers.Location?.OriginalString ?? "";
        Assert.DoesNotContain("/login?", location, StringComparison.OrdinalIgnoreCase);
        // Sau khi đăng nhập, identity thay đổi nên làm mới CSRF token gắn với user hiện tại
        await client.RefreshCsrfAsync();
        return client;
    }

    // ---------- 1. Đăng nhập từ 1 cổng (/login) và tự điều hướng theo vai trò ----------
    [Fact(DisplayName = "Đăng nhập 1 cổng /login -> tự điều hướng sang Admin, Thủ thư hoặc Độc giả")]
    public async Task LoginRedirectByRole()
    {
        using var adminClient = CreateAnonymousClient();
        var adminResp = await adminClient.LoginAsync("admin", "admin123");
        AssertRedirectedTo(adminResp, "/admin/dashboard");

        using var libClient = CreateAnonymousClient();
        var libResp = await libClient.LoginAsync("librarian", "lib123");
        AssertRedirectedTo(libResp, "/manage/borrows");

        using var userClient = CreateAnonymousClient();
        var userResp = await userClient.LoginAsync("user", "user123");
        AssertRedirectedTo(userResp, "/");

        using var badClient = CreateAnonymousClient();
        var badResp = await badClient.LoginAsync("user", "sai-mat-khau");
        AssertRedirectedTo(badResp, "/login?error");

        // Kiểm tra CSRF thật: POST /login không kèm token bị chặn 400 Bad Request
        using var noCsrfClient = CreateAnonymousClient();
        using var rawResp = await noCsrfClient.Http.PostAsync("/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Username"] = "user",
            ["Password"] = "user123"
        }));
        Assert.Equal(HttpStatusCode.BadRequest, rawResp.StatusCode);
    }

    // ---------- 2. KB1: Phân quyền ----------
    [Fact(DisplayName = "KB1 - Phân quyền & chặn truy cập chéo giữa 2 khu vực")]
    public async Task PermissionMatrix()
    {
        using var librarian = await CreateAuthenticatedClientAsync("librarian", "lib123");
        using var user = await CreateAuthenticatedClientAsync("user", "user123");
        using var admin = await CreateAuthenticatedClientAsync("admin", "admin123");
        using var anon = CreateAnonymousClient();

        // LIBRARIAN vào /admin/** -> 403 + render trang 403
        var libAdminDash = await librarian.Http.GetAsync("/admin/dashboard");
        Assert.Equal(HttpStatusCode.Forbidden, libAdminDash.StatusCode);
        Assert.Contains("Bạn không có quyền truy cập trang này", await libAdminDash.Content.ReadAsStringAsync());

        var libAdminUsers = await librarian.Http.GetAsync("/admin/users");
        Assert.Equal(HttpStatusCode.Forbidden, libAdminUsers.StatusCode);

        // USER vào /manage/** -> 403 + render trang 403
        var userManageBooks = await user.Http.GetAsync("/manage/books");
        Assert.Equal(HttpStatusCode.Forbidden, userManageBooks.StatusCode);
        Assert.Contains("Bạn không có quyền truy cập trang này", await userManageBooks.Content.ReadAsStringAsync());

        // ADMIN vào /borrows/** (chỉ dành cho USER) -> 403 + render trang 403
        var adminBorrows = await admin.Http.GetAsync("/borrows/my-history");
        Assert.Equal(HttpStatusCode.Forbidden, adminBorrows.StatusCode);
        Assert.Contains("Bạn không có quyền truy cập trang này", await adminBorrows.Content.ReadAsStringAsync());

        // Chưa đăng nhập -> đều chuyển về 1 cổng /login
        var anonAdmin = await anon.Http.GetAsync("/admin/dashboard");
        AssertRedirectedTo(anonAdmin, "/login");

        var anonBorrows = await anon.Http.GetAsync("/borrows/my-history");
        AssertRedirectedTo(anonBorrows, "/login");

        // Admin được vào /manage/**
        var adminManageBooks = await admin.Http.GetAsync("/manage/books");
        Assert.Equal(HttpStatusCode.OK, adminManageBooks.StatusCode);
    }

    // ---------- 3. KB2: Khóa tài khoản ----------
    [Fact(DisplayName = "KB2 - Admin khóa user -> user đăng nhập bị từ chối; Admin không tự khóa mình")]
    public async Task LockAccount()
    {
        using var adminClient = await CreateAuthenticatedClientAsync("admin", "admin123");

        var readerId = WithDb(db => db.Users.Single(u => u.Username == "user").Id);
        var lockResp = await adminClient.PostFormAsync($"/admin/users/{readerId}/toggle-lock");
        AssertRedirectedTo(lockResp, "/admin/users");
        var flashAfterLock = await adminClient.FollowRedirectForFlashAsync(lockResp);
        Assert.False(string.IsNullOrWhiteSpace(flashAfterLock.SuccessMessage));
        Assert.False(WithDb(db => db.Users.AsNoTracking().Single(u => u.Username == "user").Enabled));

        using var lockedLoginClient = CreateAnonymousClient();
        var loginResp = await lockedLoginClient.LoginAsync("user", "user123");
        AssertRedirectedTo(loginResp, "/login?locked");

        var adminId = WithDb(db => db.Users.Single(u => u.Username == "admin").Id);
        var selfLockResp = await adminClient.PostFormAsync($"/admin/users/{adminId}/toggle-lock");
        AssertRedirectedTo(selfLockResp, "/admin/users");
        var flashAfterSelfLock = await adminClient.FollowRedirectForFlashAsync(selfLockResp);
        Assert.False(string.IsNullOrWhiteSpace(flashAfterSelfLock.ErrorMessage));
        Assert.True(WithDb(db => db.Users.AsNoTracking().Single(u => u.Username == "admin").Enabled));
    }

    // ---------- 4. KB3: Tạo sách & tìm kiếm ----------
    [Fact(DisplayName = "KB3 - Thủ thư thêm sách (SL=2) -> trang chủ tìm thấy")]
    public async Task CreateBookAndSearch()
    {
        using var librarian = await CreateAuthenticatedClientAsync("librarian", "lib123");
        var categoryId = WithDb(db => db.Books.AsNoTracking().OrderBy(b => b.Id).First().CategoryId);

        var saveResp = await librarian.PostFormAsync("/manage/books/save", new Dictionary<string, string>
        {
            ["Title"] = "Lập Trình Spring Boot Thực Chiến",
            ["Author"] = "Nhóm 4",
            ["TotalQuantity"] = "2",
            ["CategoryId"] = categoryId.ToString()
        });
        AssertRedirectedTo(saveResp, "/manage/books");

        var created = WithDb(db => db.Books.AsNoTracking().Single(b => b.Title == "Lập Trình Spring Boot Thực Chiến"));
        Assert.Equal(2, created.TotalQuantity);
        Assert.Equal(2, created.AvailableQuantity);

        var searchResp = await librarian.Http.GetAsync("/?keyword=" + Uri.EscapeDataString("thực chiến"));
        Assert.Equal(HttpStatusCode.OK, searchResp.StatusCode);
        var html = await searchResp.Content.ReadAsStringAsync();
        Assert.Contains("Lập Trình Spring Boot Thực Chiến", html);
    }

    // ---------- 5. KB4: Mượn & trừ kho ----------
    [Fact(DisplayName = "KB4 - Mượn trừ kho; hết kho thì báo lỗi; hạn trả phải sau hôm nay")]
    public async Task BorrowDecreasesStock()
    {
        using var user = await CreateAuthenticatedClientAsync("user", "user123");

        var book = WithDb(db => db.Books.AsNoTracking().Single(b => b.Title == "Spring Boot in Action"));
        Assert.Equal(2, book.AvailableQuantity);

        var b1 = await user.PostFormAsync("/borrows", new Dictionary<string, string>
        {
            ["bookId"] = book.Id.ToString(),
            ["dueDate"] = Due(7)
        });
        AssertRedirectedTo(b1, "/borrows/my-history");
        Assert.Equal(1, WithDb(db => db.Books.AsNoTracking().Single(b => b.Id == book.Id).AvailableQuantity));

        var b2 = await user.PostFormAsync("/borrows", new Dictionary<string, string>
        {
            ["bookId"] = book.Id.ToString(),
            ["dueDate"] = Due(7)
        });
        AssertRedirectedTo(b2, "/borrows/my-history");
        Assert.Equal(0, WithDb(db => db.Books.AsNoTracking().Single(b => b.Id == book.Id).AvailableQuantity));

        var beforeCount = WithDb(db => db.BorrowRecords.LongCount());
        var b3 = await user.PostFormAsync("/borrows", new Dictionary<string, string>
        {
            ["bookId"] = book.Id.ToString(),
            ["dueDate"] = Due(7)
        });
        AssertRedirectedTo(b3, $"/books/{book.Id}");
        var outOfStockFlash = await user.FollowRedirectForFlashAsync(b3);
        Assert.Contains("đã hết", outOfStockFlash.ErrorMessage ?? "");
        Assert.Equal(beforeCount, WithDb(db => db.BorrowRecords.LongCount()));

        // Ngày hẹn trả không hợp lệ (hôm nay)
        var other = WithDb(db => db.Books.AsNoTracking().Single(b => b.Title == "Tắt Đèn"));
        var invalidDueResp = await user.PostFormAsync("/borrows", new Dictionary<string, string>
        {
            ["bookId"] = other.Id.ToString(),
            ["dueDate"] = Due(0)
        });
        var invalidDueFlash = await user.FollowRedirectForFlashAsync(invalidDueResp);
        Assert.Contains("sau ngày hôm nay", invalidDueFlash.ErrorMessage ?? "");

        var historyResp = await user.Http.GetAsync("/borrows/my-history");
        Assert.Equal(HttpStatusCode.OK, historyResp.StatusCode);
        Assert.Contains("Spring Boot in Action", await historyResp.Content.ReadAsStringAsync());
    }

    // ---------- 6. KB5: Trả & cộng kho ----------
    [Fact(DisplayName = "KB5 - Thủ thư xác nhận trả cả phiếu -> RETURNED, returnDate = hôm nay, kho tăng đúng số lượng")]
    public async Task ReturnIncreasesStock()
    {
        using var librarian = await CreateAuthenticatedClientAsync("librarian", "lib123");

        var activeInfo = WithDb(db =>
        {
            var r = db.BorrowRecords.AsNoTracking()
                .Include(x => x.Items)
                .First(x => x.Status == BorrowStatus.BORROWING);
            var first = r.Items.OrderBy(i => i.Id).First();
            var avail = db.Books.AsNoTracking().Single(b => b.Id == first.BookId).AvailableQuantity;
            return (RecordId: r.Id, BookId: first.BookId, Qty: first.Quantity, AvailableBefore: avail);
        });

        var returnResp = await librarian.PostFormAsync($"/manage/borrows/{activeInfo.RecordId}/return");
        Assert.Equal(HttpStatusCode.Redirect, returnResp.StatusCode);
        var flash1 = await librarian.FollowRedirectForFlashAsync(returnResp);
        Assert.False(string.IsNullOrWhiteSpace(flash1.SuccessMessage));

        WithDb(db =>
        {
            var after = db.BorrowRecords.AsNoTracking()
                .Include(x => x.Items)
                .Single(x => x.Id == activeInfo.RecordId);
            Assert.Equal(BorrowStatus.RETURNED, after.Status);
            Assert.Equal(DateTime.Today, after.ReturnDate);
            Assert.All(after.Items, item => Assert.True(item.Returned));
            var bookAfter = db.Books.AsNoTracking().Single(b => b.Id == activeInfo.BookId);
            Assert.Equal(activeInfo.AvailableBefore + activeInfo.Qty, bookAfter.AvailableQuantity);
            return 0;
        });

        // Trả lần 2 -> báo lỗi, kho không đổi
        var returnAgainResp = await librarian.PostFormAsync($"/manage/borrows/{activeInfo.RecordId}/return");
        var flash2 = await librarian.FollowRedirectForFlashAsync(returnAgainResp);
        Assert.False(string.IsNullOrWhiteSpace(flash2.ErrorMessage));
        Assert.Equal(
            activeInfo.AvailableBefore + activeInfo.Qty,
            WithDb(db => db.Books.AsNoTracking().Single(b => b.Id == activeInfo.BookId).AvailableQuantity));
    }

    // ---------- 7. KB6: Quá hạn & Dashboard ----------
    [Fact(DisplayName = "KB6 - Đồng bộ quá hạn -> Dashboard khớp DB")]
    public async Task OverdueAndDashboard()
    {
        using var librarian = await CreateAuthenticatedClientAsync("librarian", "lib123");
        using var admin = await CreateAuthenticatedClientAsync("admin", "admin123");

        var overdueResp = await librarian.Http.GetAsync("/manage/reports/overdue");
        Assert.Equal(HttpStatusCode.OK, overdueResp.StatusCode);
        var overdueHtml = await overdueResp.Content.ReadAsStringAsync();
        Assert.Contains("trong đó <strong>2</strong> phiếu chưa được đồng bộ", overdueHtml);
        Assert.Contains("Clean Code", overdueHtml);

        var syncResp = await librarian.PostFormAsync("/manage/reports/overdue/sync");
        AssertRedirectedTo(syncResp, "/manage/reports/overdue");
        var syncFlash = await librarian.FollowRedirectForFlashAsync(syncResp);
        Assert.Contains("2 phiếu", syncFlash.SuccessMessage ?? "");

        var (overdueInDb, borrowingInDb, totalTitlesInDb) = WithDb(db => (
            db.BorrowRecords.LongCount(r => r.Status == BorrowStatus.OVERDUE),
            db.BorrowRecords.LongCount(r => r.Status == BorrowStatus.BORROWING),
            db.Books.LongCount()
        ));
        Assert.Equal(2L, overdueInDb);

        var dashResp = await admin.Http.GetAsync("/admin/dashboard");
        Assert.Equal(HttpStatusCode.OK, dashResp.StatusCode);
        var dashHtml = await dashResp.Content.ReadAsStringAsync();
        Assert.Contains($"id=\"stat-overdue\">{overdueInDb}<", dashHtml);
        Assert.Contains($"id=\"stat-borrowing\">{borrowingInDb}<", dashHtml);
        Assert.Contains($"id=\"stat-total-titles\">{totalTitlesInDb}<", dashHtml);
        Assert.Contains("Đắc Nhân Tâm", dashHtml);
    }

    // ---------- 8. Nghiệp vụ phụ: Chặn xóa thể loại đang có sách ----------
    [Fact(DisplayName = "Chặn xóa thể loại đang có sách")]
    public async Task CannotDeleteCategoryWithBooks()
    {
        using var librarian = await CreateAuthenticatedClientAsync("librarian", "lib123");
        var categoryId = WithDb(db => db.Books.AsNoTracking().OrderBy(b => b.Id).First().CategoryId);

        var delResp = await librarian.PostFormAsync($"/manage/categories/{categoryId}/delete");
        AssertRedirectedTo(delResp, "/manage/categories");
        var flash = await librarian.FollowRedirectForFlashAsync(delResp);
        Assert.Contains("Không thể xóa", flash.ErrorMessage ?? "");
    }

    // ---------- 9. Đăng ký ----------
    [Fact(DisplayName = "Đăng ký mới mặc định USER; trùng username báo lỗi")]
    public async Task Register()
    {
        using var client = CreateAnonymousClient();

        var okResp = await client.PostFormAsync("/register", new Dictionary<string, string>
        {
            ["Username"] = "docgia01",
            ["Password"] = "123456",
            ["ConfirmPassword"] = "123456",
            ["FullName"] = "Độc Giả Mới"
        });
        AssertRedirectedTo(okResp, "/login");
        Assert.Equal(Role.USER, WithDb(db => db.Users.AsNoTracking().Single(u => u.Username == "docgia01").Role));

        var dupResp = await client.PostFormAsync("/register", new Dictionary<string, string>
        {
            ["Username"] = "user",
            ["Password"] = "123456",
            ["ConfirmPassword"] = "123456",
            ["FullName"] = "Trùng"
        });
        Assert.Equal(HttpStatusCode.OK, dupResp.StatusCode);
        var dupHtml = await dupResp.Content.ReadAsStringAsync();
        Assert.Contains("Tên đăng nhập đã tồn tại", dupHtml);
    }

    // ---------- 10. Smoke test: tất cả trang quản trị render được ----------
    [Fact(DisplayName = "Smoke - các trang quản trị render OK với Admin")]
    public async Task AllPagesRender()
    {
        using var admin = await CreateAuthenticatedClientAsync("admin", "admin123");
        var (bookId, categoryId) = WithDb(db =>
        {
            var b = db.Books.AsNoTracking().OrderBy(x => x.Id).First();
            return (b.Id, b.CategoryId);
        });

        string[] urls =
        {
            "/manage/profile",
            "/manage/books", "/manage/books/new", $"/manage/books/{bookId}/edit",
            "/manage/categories", "/manage/categories/new", $"/manage/categories/{categoryId}/edit",
            "/manage/borrows", "/manage/borrows?status=OVERDUE", "/manage/reports/overdue",
            "/admin/dashboard", "/admin/users", "/admin/users?role=LIBRARIAN", "/403"
        };

        foreach (var url in urls)
        {
            var resp = await admin.Http.GetAsync(url);
            Assert.True(resp.StatusCode == HttpStatusCode.OK, $"Expected 200 OK for {url}, got {(int)resp.StatusCode}");
        }
    }

    // ---------- 11. Smoke test: trang public & trang login khi chưa đăng nhập ----------
    [Fact(DisplayName = "Smoke - trang public & trang login khi chưa đăng nhập")]
    public async Task PublicPagesRender()
    {
        using var anon = CreateAnonymousClient();
        var bookId = WithDb(db => db.Books.AsNoTracking().OrderBy(b => b.Id).First().Id);

        Assert.Equal(HttpStatusCode.OK, (await anon.Http.GetAsync("/login")).StatusCode);
        AssertRedirectedTo(await anon.Http.GetAsync("/admin/login"), "/login");
        Assert.Equal(HttpStatusCode.OK, (await anon.Http.GetAsync("/register")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anon.Http.GetAsync("/?page=1")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anon.Http.GetAsync($"/books/{bookId}")).StatusCode);
    }

    // ---------- 12. Tách giao diện Admin/Thủ thư & Người dùng ----------
    [Fact(DisplayName = "Giao diện 2 cổng tách biệt hoàn toàn, không có liên kết chéo")]
    public async Task SeparateAdminAndReaderLayouts()
    {
        using var admin = await CreateAuthenticatedClientAsync("admin", "admin123");
        var adminDash = await admin.Http.GetAsync("/admin/dashboard");
        Assert.Equal(HttpStatusCode.OK, adminDash.StatusCode);
        var adminHtml = await adminDash.Content.ReadAsStringAsync();
        Assert.Contains("admin-sidebar", adminHtml);
        Assert.DoesNotContain("app-navbar", adminHtml);
        Assert.DoesNotContain("Xem trang Độc giả", adminHtml);

        using var librarian = await CreateAuthenticatedClientAsync("librarian", "lib123");
        var libBooks = await librarian.Http.GetAsync("/manage/books");
        Assert.Equal(HttpStatusCode.OK, libBooks.StatusCode);
        var libHtml = await libBooks.Content.ReadAsStringAsync();
        Assert.Contains("admin-sidebar", libHtml);
        Assert.DoesNotContain("href=\"/books/", libHtml);

        using var user = await CreateAuthenticatedClientAsync("user", "user123");
        var readerHome = await user.Http.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, readerHome.StatusCode);
        var readerHtml = await readerHome.Content.ReadAsStringAsync();
        Assert.Contains("app-navbar", readerHtml);
        Assert.DoesNotContain("admin-sidebar", readerHtml);
        Assert.DoesNotContain("/admin", readerHtml);
        Assert.DoesNotContain("/manage", readerHtml);
    }

    // ---------- 13. Upload nhiều ảnh cho sách ----------
    [Fact(DisplayName = "Upload nhiều ảnh cho sách, đặt ảnh bìa và xóa từng ảnh")]
    public async Task UploadMultipleBookImages()
    {
        using var librarian = await CreateAuthenticatedClientAsync("librarian", "lib123");
        var categoryId = WithDb(db => db.Books.AsNoTracking().OrderBy(b => b.Id).First().CategoryId);

        using var multipart = new MultipartFormDataContent();
        AddFilePart(multipart, "imageFiles", "cover1.png", "image/png", new byte[] { 1, 2, 3, 4 });
        AddFilePart(multipart, "imageFiles", "inside2.jpg", "image/jpeg", new byte[] { 5, 6, 7, 8 });
        multipart.Add(new StringContent("Sách Có Nhiều Ảnh"), "Title");
        multipart.Add(new StringContent("Tác Giả Test"), "Author");
        multipart.Add(new StringContent("3"), "TotalQuantity");
        multipart.Add(new StringContent(categoryId.ToString()), "CategoryId");

        var saveResp = await librarian.PostMultipartAsync("/manage/books/save", multipart);
        AssertRedirectedTo(saveResp, "/manage/books");

        var createdId = WithDb(db => db.Books.AsNoTracking().Single(b => b.Title == "Sách Có Nhiều Ảnh").Id);
        var images = WithDb(db => db.BookImages.AsNoTracking()
            .Where(i => i.BookId == createdId)
            .OrderByDescending(i => i.IsCover).ThenBy(i => i.DisplayOrder).ThenBy(i => i.Id)
            .ToList());
        Assert.Equal(2, images.Count);
        Assert.True(images[0].IsCover);
        Assert.False(images[1].IsCover);

        // Đặt ảnh thứ 2 làm ảnh bìa
        var setCoverResp = await librarian.PostFormAsync($"/manage/books/{createdId}/images/{images[1].Id}/cover");
        AssertRedirectedTo(setCoverResp, $"/manage/books/{createdId}/edit");

        var afterCover = WithDb(db => db.BookImages.AsNoTracking()
            .Where(i => i.BookId == createdId)
            .OrderByDescending(i => i.IsCover).ThenBy(i => i.DisplayOrder).ThenBy(i => i.Id)
            .ToList());
        Assert.Equal(images[1].Id, afterCover[0].Id);
        Assert.True(afterCover[0].IsCover);

        // Xem chi tiết sách có carousel & ảnh
        var detailResp = await librarian.Http.GetAsync($"/books/{createdId}");
        Assert.Equal(HttpStatusCode.OK, detailResp.StatusCode);
        var detailHtml = await detailResp.Content.ReadAsStringAsync();
        Assert.Contains("bookCarousel", detailHtml);
        Assert.Contains(afterCover[0].ImageUrl, detailHtml);

        // Kiểm tra static file /uploads/** phục vụ được file thật từ thư mục tạm
        var imgFileResp = await librarian.Http.GetAsync(afterCover[0].ImageUrl);
        Assert.Equal(HttpStatusCode.OK, imgFileResp.StatusCode);

        // Xóa ảnh bìa -> ảnh còn lại tự lên làm ảnh bìa
        var delImgResp = await librarian.PostFormAsync($"/manage/books/{createdId}/images/{afterCover[0].Id}/delete");
        AssertRedirectedTo(delImgResp, $"/manage/books/{createdId}/edit");

        var remaining = WithDb(db => db.BookImages.AsNoTracking()
            .Where(i => i.BookId == createdId)
            .OrderByDescending(i => i.IsCover).ThenBy(i => i.DisplayOrder).ThenBy(i => i.Id)
            .ToList());
        Assert.Single(remaining);
        Assert.True(remaining[0].IsCover);
    }

    // ---------- 14. Upload ảnh đại diện cho tài khoản ----------
    [Fact(DisplayName = "Người dùng upload ảnh đại diện ở /profile")]
    public async Task UploadUserAvatar()
    {
        using var user = await CreateAuthenticatedClientAsync("user", "user123");

        using var multipart = new MultipartFormDataContent();
        AddFilePart(multipart, "avatarFile", "me.png", "image/png", new byte[] { 9, 8, 7, 6 });
        multipart.Add(new StringContent("Lê Minh Tuấn"), "FullName");
        multipart.Add(new StringContent("0901000003"), "Phone");

        var resp = await user.PostMultipartAsync("/profile", multipart);
        AssertRedirectedTo(resp, "/profile");
        var flash = await user.FollowRedirectForFlashAsync(resp);
        Assert.False(string.IsNullOrWhiteSpace(flash.SuccessMessage));

        var avatarUrl = WithDb(db => db.Users.AsNoTracking().Single(u => u.Username == "user").AvatarUrl);
        Assert.NotNull(avatarUrl);
        Assert.StartsWith("/uploads/avatars/", avatarUrl);
    }

    // ---------- 15. 1 phiếu mượn nhiều sách: Chờ duyệt -> Duyệt -> Trả lẻ từng cuốn ----------
    [Fact(DisplayName = "Độc giả đặt nhiều sách từ Giỏ mượn (PENDING) -> Thủ thư duyệt (BORROWING) -> Trả lẻ từng đầu sách")]
    public async Task BorrowMultipleBooksInOneRecordAndPartialReturn()
    {
        using var user = await CreateAuthenticatedClientAsync("user", "user123");
        using var librarian = await CreateAuthenticatedClientAsync("librarian", "lib123");

        var (book1, book2, recordsBefore) = WithDb(db => (
            db.Books.AsNoTracking().Single(b => b.Title == "Spring Boot in Action"),
            db.Books.AsNoTracking().Single(b => b.Title == "Tắt Đèn"),
            db.BorrowRecords.LongCount()
        ));
        var avail1 = book1.AvailableQuantity;
        var avail2 = book2.AvailableQuantity;

        // Thêm 2 đầu sách vào giỏ trong cùng session (cuốn 1 lấy 2 bản, cuốn 2 lấy 1 bản)
        var add1 = await user.PostFormAsync("/borrows/cart/add", new Dictionary<string, string>
        {
            ["bookId"] = book1.Id.ToString(),
            ["quantity"] = "2"
        });
        Assert.Equal(HttpStatusCode.Redirect, add1.StatusCode);

        var add2 = await user.PostFormAsync("/borrows/cart/add", new Dictionary<string, string>
        {
            ["bookId"] = book2.Id.ToString(),
            ["quantity"] = "1"
        });
        Assert.Equal(HttpStatusCode.Redirect, add2.StatusCode);

        // Xem giỏ mượn thấy đủ cả 2 đầu sách
        var cartResp = await user.Http.GetAsync("/borrows/cart");
        Assert.Equal(HttpStatusCode.OK, cartResp.StatusCode);
        var cartHtml = await cartResp.Content.ReadAsStringAsync();
        Assert.Contains("Spring Boot in Action", cartHtml);
        Assert.Contains("Tắt Đèn", cartHtml);

        // Checkout tạo 1 phiếu ở trạng thái PENDING (giữ kho ngay)
        var checkoutResp = await user.PostFormAsync("/borrows/cart/checkout", new Dictionary<string, string>
        {
            ["dueDate"] = Due(10)
        });
        AssertRedirectedTo(checkoutResp, "/borrows/my-history");
        var checkoutFlash = await user.FollowRedirectForFlashAsync(checkoutResp);
        Assert.Contains("2 đầu sách", checkoutFlash.SuccessMessage ?? "");

        Assert.Equal(recordsBefore + 1, WithDb(db => db.BorrowRecords.LongCount()));
        Assert.Equal(avail1 - 2, WithDb(db => db.Books.AsNoTracking().Single(b => b.Id == book1.Id).AvailableQuantity));
        Assert.Equal(avail2 - 1, WithDb(db => db.Books.AsNoTracking().Single(b => b.Id == book2.Id).AvailableQuantity));

        var created = WithDb(db =>
        {
            var userId = db.Users.AsNoTracking().Single(u => u.Username == "user").Id;
            return db.BorrowRecords.AsNoTracking()
                .Include(r => r.Items)
                .Where(r => r.UserId == userId)
                .OrderByDescending(r => r.BorrowDate).ThenByDescending(r => r.Id)
                .First();
        });
        Assert.Equal(BorrowStatus.PENDING, created.Status);
        Assert.Equal(2, created.Items.Count);
        Assert.Equal(3, created.TotalQuantity);

        // Chưa duyệt thì không cho xác nhận trả
        var earlyReturnResp = await librarian.PostFormAsync($"/manage/borrows/{created.Id}/return");
        var earlyReturnFlash = await librarian.FollowRedirectForFlashAsync(earlyReturnResp);
        Assert.False(string.IsNullOrWhiteSpace(earlyReturnFlash.ErrorMessage));
        Assert.Equal(BorrowStatus.PENDING, WithDb(db => db.BorrowRecords.AsNoTracking().Single(r => r.Id == created.Id).Status));

        // Thủ thư duyệt phiếu -> chuyển sang BORROWING
        var approveResp = await librarian.PostFormAsync($"/manage/borrows/{created.Id}/approve");
        Assert.Equal(HttpStatusCode.Redirect, approveResp.StatusCode);
        var approveFlash = await librarian.FollowRedirectForFlashAsync(approveResp);
        Assert.False(string.IsNullOrWhiteSpace(approveFlash.SuccessMessage));
        Assert.Equal(BorrowStatus.BORROWING, WithDb(db => db.BorrowRecords.AsNoTracking().Single(r => r.Id == created.Id).Status));

        // Thủ thư trả lẻ đầu sách thứ nhất -> phiếu vẫn BORROWING, kho đầu sách 1 tăng lại
        var item1 = created.Items.Single(i => i.BookId == book1.Id);
        var item2 = created.Items.Single(i => i.BookId == book2.Id);

        var retItem1Resp = await librarian.PostFormAsync($"/manage/borrows/{created.Id}/items/{item1.Id}/return");
        Assert.Equal(HttpStatusCode.Redirect, retItem1Resp.StatusCode);
        Assert.Equal(BorrowStatus.BORROWING, WithDb(db => db.BorrowRecords.AsNoTracking().Single(r => r.Id == created.Id).Status));
        Assert.Equal(avail1, WithDb(db => db.Books.AsNoTracking().Single(b => b.Id == book1.Id).AvailableQuantity));

        // Trả nốt đầu sách thứ hai -> phiếu tự chuyển sang RETURNED
        var retItem2Resp = await librarian.PostFormAsync($"/manage/borrows/{created.Id}/items/{item2.Id}/return");
        Assert.Equal(HttpStatusCode.Redirect, retItem2Resp.StatusCode);
        var done = WithDb(db => db.BorrowRecords.AsNoTracking().Single(r => r.Id == created.Id));
        Assert.Equal(BorrowStatus.RETURNED, done.Status);
        Assert.Equal(DateTime.Today, done.ReturnDate);
        Assert.Equal(avail2, WithDb(db => db.Books.AsNoTracking().Single(b => b.Id == book2.Id).AvailableQuantity));
    }

    // ---------- 16a. Từ chối hoặc tự hủy phiếu PENDING hoàn kho ----------
    [Fact(DisplayName = "Thủ thư từ chối phiếu PENDING hoặc Độc giả tự hủy -> REJECTED và hoàn kho")]
    public async Task RejectAndCancelPendingBorrowRestoresStock()
    {
        using var librarian = await CreateAuthenticatedClientAsync("librarian", "lib123");
        using var user = await CreateAuthenticatedClientAsync("user", "user123");

        // 1. Thủ thư từ chối phiếu PENDING mẫu -> hoàn kho
        var seededInfo = WithDb(db =>
        {
            var r = db.BorrowRecords.AsNoTracking()
                .Include(x => x.Items)
                .First(x => x.Status == BorrowStatus.PENDING);
            var item = r.Items.First();
            var avail = db.Books.AsNoTracking().Single(b => b.Id == item.BookId).AvailableQuantity;
            return (RecordId: r.Id, BookId: item.BookId, Qty: item.Quantity, AvailBefore: avail);
        });

        var rejectResp = await librarian.PostFormAsync($"/manage/borrows/{seededInfo.RecordId}/reject", new Dictionary<string, string>
        {
            ["reason"] = "Sách đang bảo trì"
        });
        Assert.Equal(HttpStatusCode.Redirect, rejectResp.StatusCode);
        var rejectFlash = await librarian.FollowRedirectForFlashAsync(rejectResp);
        Assert.False(string.IsNullOrWhiteSpace(rejectFlash.SuccessMessage));

        var rejected = WithDb(db => db.BorrowRecords.AsNoTracking().Single(r => r.Id == seededInfo.RecordId));
        Assert.Equal(BorrowStatus.REJECTED, rejected.Status);
        Assert.Equal("Sách đang bảo trì", rejected.Note);
        Assert.Equal(
            seededInfo.AvailBefore + seededInfo.Qty,
            WithDb(db => db.Books.AsNoTracking().Single(b => b.Id == seededInfo.BookId).AvailableQuantity));

        // 2. Độc giả đặt mới rồi tự hủy khi còn PENDING -> hoàn kho
        var book = WithDb(db => db.Books.AsNoTracking().Single(b => b.Title == "Spring Boot in Action"));
        var stockBefore = book.AvailableQuantity;

        var borrowResp = await user.PostFormAsync("/borrows", new Dictionary<string, string>
        {
            ["bookId"] = book.Id.ToString(),
            ["dueDate"] = Due(5)
        });
        AssertRedirectedTo(borrowResp, "/borrows/my-history");
        Assert.Equal(stockBefore - 1, WithDb(db => db.Books.AsNoTracking().Single(b => b.Id == book.Id).AvailableQuantity));

        var newestId = WithDb(db =>
        {
            var userId = db.Users.AsNoTracking().Single(u => u.Username == "user").Id;
            return db.BorrowRecords.AsNoTracking()
                .Where(r => r.UserId == userId)
                .OrderByDescending(r => r.BorrowDate).ThenByDescending(r => r.Id)
                .First().Id;
        });

        var cancelResp = await user.PostFormAsync($"/borrows/{newestId}/cancel");
        AssertRedirectedTo(cancelResp, "/borrows/my-history");
        var cancelFlash = await user.FollowRedirectForFlashAsync(cancelResp);
        Assert.False(string.IsNullOrWhiteSpace(cancelFlash.SuccessMessage));
        Assert.Equal(BorrowStatus.REJECTED, WithDb(db => db.BorrowRecords.AsNoTracking().Single(r => r.Id == newestId).Status));
        Assert.Equal(stockBefore, WithDb(db => db.Books.AsNoTracking().Single(b => b.Id == book.Id).AvailableQuantity));
    }

    // ---------- 16b / 17. Các tính năng nâng cao ----------
    [Fact(DisplayName = "Đổi mật khẩu, chặn mượn khi có sách quá hạn, tìm kiếm/in phiếu và xuất CSV")]
    public async Task AdvancedFeaturesWork()
    {
        // 1. Đổi mật khẩu thành công cho user -> đăng nhập bằng mật khẩu mới OK
        using var user = await CreateAuthenticatedClientAsync("user", "user123");
        var pwdResp = await user.PostFormAsync("/profile/password", new Dictionary<string, string>
        {
            ["CurrentPassword"] = "user123",
            ["NewPassword"] = "newpass123",
            ["ConfirmNewPassword"] = "newpass123"
        });
        AssertRedirectedTo(pwdResp, "/profile");
        var pwdFlash = await user.FollowRedirectForFlashAsync(pwdResp);
        Assert.Contains("Đổi mật khẩu thành công", pwdFlash.SuccessMessage ?? "");

        using var reloginClient = CreateAnonymousClient();
        var reloginResp = await reloginClient.LoginAsync("user", "newpass123");
        AssertRedirectedTo(reloginResp, "/");

        // 2. Độc giả "lan" đang có phiếu quá hạn -> bị chặn không cho đặt mượn thêm
        using var lan = await CreateAuthenticatedClientAsync("lan", "user123");
        var book = WithDb(db => db.Books.AsNoTracking().Single(b => b.Title == "Spring Boot in Action"));
        var lanBorrowResp = await lan.PostFormAsync("/borrows", new Dictionary<string, string>
        {
            ["bookId"] = book.Id.ToString(),
            ["dueDate"] = Due(7)
        });
        AssertRedirectedTo(lanBorrowResp, $"/books/{book.Id}");
        var lanFlash = await lan.FollowRedirectForFlashAsync(lanBorrowResp);
        Assert.Contains("quá hạn", lanFlash.ErrorMessage ?? "");

        // 3. Tìm kiếm phiếu mượn, trang in phiếu và xuất Excel CSV
        using var librarian = await CreateAuthenticatedClientAsync("librarian", "lib123");
        var anyRecordId = WithDb(db => db.BorrowRecords.AsNoTracking().OrderBy(r => r.Id).First().Id);

        var searchBorrows = await librarian.Http.GetAsync("/manage/borrows?keyword=lan");
        Assert.Equal(HttpStatusCode.OK, searchBorrows.StatusCode);
        Assert.Contains("Phạm Thị Lan", await searchBorrows.Content.ReadAsStringAsync());

        var printResp = await librarian.Http.GetAsync($"/manage/borrows/{anyRecordId}/print");
        Assert.Equal(HttpStatusCode.OK, printResp.StatusCode);
        Assert.Contains("PHIẾU MƯỢN SÁCH", await printResp.Content.ReadAsStringAsync());

        var exportBorrows = await librarian.Http.GetAsync("/manage/borrows/export");
        Assert.Equal(HttpStatusCode.OK, exportBorrows.StatusCode);
        Assert.Contains("phieu-muon.csv", exportBorrows.Content.Headers.ContentDisposition?.ToString() ?? "");
        var borrowCsvBytes = await exportBorrows.Content.ReadAsByteArrayAsync();
        Assert.True(borrowCsvBytes.Length >= 3 && borrowCsvBytes[0] == 0xEF && borrowCsvBytes[1] == 0xBB && borrowCsvBytes[2] == 0xBF);
        Assert.Contains("Mã phiếu,Độc giả,Username", await exportBorrows.Content.ReadAsStringAsync());

        var exportOverdue = await librarian.Http.GetAsync("/manage/reports/overdue/export");
        Assert.Equal(HttpStatusCode.OK, exportOverdue.StatusCode);
        Assert.Contains("danh-sach-qua-han.csv", exportOverdue.Content.Headers.ContentDisposition?.ToString() ?? "");
        var overdueCsvBytes = await exportOverdue.Content.ReadAsByteArrayAsync();
        Assert.True(overdueCsvBytes.Length >= 3 && overdueCsvBytes[0] == 0xEF && overdueCsvBytes[1] == 0xBB && overdueCsvBytes[2] == 0xBF);
        Assert.Contains("Mã phiếu,Độc giả,Username", await exportOverdue.Content.ReadAsStringAsync());

        // 4. Sắp xếp sách mượn nhiều nhất & lọc còn kho trên trang chủ
        using var anon = CreateAnonymousClient();
        var popularResp = await anon.Http.GetAsync("/?sort=popular&availableOnly=true");
        Assert.Equal(HttpStatusCode.OK, popularResp.StatusCode);
        Assert.Contains("Đắc Nhân Tâm", await popularResp.Content.ReadAsStringAsync());

        // 5. Login tự cắt khoảng trắng đầu/cuối ở username
        using var trimLoginClient = CreateAnonymousClient();
        var trimLoginResp = await trimLoginClient.LoginAsync("  admin  ", "admin123");
        AssertRedirectedTo(trimLoginResp, "/admin/dashboard");

        // 6. Ajax check-username & Ajax thêm giỏ mượn không reload trang
        var checkAdmin = await anon.Http.GetAsync("/api/auth/check-username?username=admin");
        Assert.Equal(HttpStatusCode.OK, checkAdmin.StatusCode);
        using (var doc = JsonDocument.Parse(await checkAdmin.Content.ReadAsStringAsync()))
        {
            Assert.False(doc.RootElement.GetProperty("available").GetBoolean());
        }

        var checkNew = await anon.Http.GetAsync("/api/auth/check-username?username=sinhvien_vnua");
        Assert.Equal(HttpStatusCode.OK, checkNew.StatusCode);
        using (var doc = JsonDocument.Parse(await checkNew.Content.ReadAsStringAsync()))
        {
            Assert.True(doc.RootElement.GetProperty("available").GetBoolean());
        }

        await reloginClient.RefreshCsrfAsync();
        var apiCartResp = await reloginClient.PostFormAsync("/api/cart/add", new Dictionary<string, string>
        {
            ["bookId"] = book.Id.ToString(),
            ["quantity"] = "1"
        });
        Assert.Equal(HttpStatusCode.OK, apiCartResp.StatusCode);
        using (var doc = JsonDocument.Parse(await apiCartResp.Content.ReadAsStringAsync()))
        {
            Assert.True(doc.RootElement.GetProperty("success").GetBoolean());
            Assert.Equal(1, doc.RootElement.GetProperty("cartCount").GetInt32());
        }
    }

    // ---------- Helpers ----------

    private static void AssertRedirectedTo(HttpResponseMessage response, string expectedUrl)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var actual = response.Headers.Location?.OriginalString ?? "";
        Assert.Equal(expectedUrl, actual);
    }

    private static void AddFilePart(MultipartFormDataContent multipart, string fieldName, string fileName, string contentType, byte[] bytes)
    {
        var part = new ByteArrayContent(bytes);
        part.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        multipart.Add(part, fieldName, fileName);
    }

    private static string ExtractCsrfToken(string html)
    {
        var m = MetaCsrfRegex.Match(html);
        if (m.Success) return WebUtility.HtmlDecode(m.Groups[1].Value);
        var f = InputCsrfRegex.Match(html);
        if (f.Success) return WebUtility.HtmlDecode(f.Groups[1].Value);
        throw new InvalidOperationException("Không tìm thấy CSRF token trong trang HTML.");
    }

    private sealed record FlashMessages(string? SuccessMessage, string? ErrorMessage);

    private sealed class TestClient : IDisposable
    {
        private string? _csrfToken;

        public HttpClient Http { get; }

        public TestClient(HttpClient http)
        {
            Http = http;
        }

        public async Task RefreshCsrfAsync()
        {
            // /403 là trang public (PermitAll), luôn trả 200 OK cho cả anonymous và mọi role, có sẵn <meta name="csrf-token">
            using var resp = await Http.GetAsync("/403");
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var html = await resp.Content.ReadAsStringAsync();
            _csrfToken = ExtractCsrfToken(html);
        }

        public async Task<HttpResponseMessage> LoginAsync(string username, string password)
        {
            using var getLogin = await Http.GetAsync("/login");
            Assert.Equal(HttpStatusCode.OK, getLogin.StatusCode);
            _csrfToken = ExtractCsrfToken(await getLogin.Content.ReadAsStringAsync());

            return await PostFormAsync("/login", new Dictionary<string, string>
            {
                ["Username"] = username,
                ["Password"] = password
            });
        }

        public async Task<HttpResponseMessage> PostFormAsync(string url, IDictionary<string, string>? fields = null)
        {
            if (string.IsNullOrEmpty(_csrfToken))
            {
                await RefreshCsrfAsync();
            }

            var payload = new Dictionary<string, string>();
            if (fields != null)
            {
                foreach (var kv in fields) payload[kv.Key] = kv.Value;
            }
            payload["__RequestVerificationToken"] = _csrfToken!;

            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new FormUrlEncodedContent(payload)
            };
            req.Headers.Add("RequestVerificationToken", _csrfToken);
            return await Http.SendAsync(req);
        }

        public async Task<HttpResponseMessage> PostMultipartAsync(string url, MultipartFormDataContent content)
        {
            if (string.IsNullOrEmpty(_csrfToken))
            {
                await RefreshCsrfAsync();
            }

            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = content
            };
            req.Headers.Add("RequestVerificationToken", _csrfToken);
            return await Http.SendAsync(req);
        }

        public async Task<FlashMessages> FollowRedirectForFlashAsync(HttpResponseMessage redirectResponse)
        {
            Assert.Equal(HttpStatusCode.Redirect, redirectResponse.StatusCode);
            var target = redirectResponse.Headers.Location?.OriginalString
                         ?? throw new InvalidOperationException("Thiếu Location header trong redirect response.");
            using var getResp = await Http.GetAsync(target);
            Assert.Equal(HttpStatusCode.OK, getResp.StatusCode);
            var html = await getResp.Content.ReadAsStringAsync();

            var s = SuccessFlashRegex.Match(html);
            var e = ErrorFlashRegex.Match(html);
            return new FlashMessages(
                s.Success ? WebUtility.HtmlDecode(s.Groups[1].Value.Trim()) : null,
                e.Success ? WebUtility.HtmlDecode(e.Groups[1].Value.Trim()) : null);
        }

        public void Dispose() => Http.Dispose();
    }
}
