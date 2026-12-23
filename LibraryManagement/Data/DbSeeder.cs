using LibraryManagement.Models;
using LibraryManagement.Services;
using Microsoft.EntityFrameworkCore;

namespace LibraryManagement.Data;

/// <summary>
/// Tương đương DataInitializer của Java: seed dữ liệu mẫu khi bảng users còn trống.
/// Tài khoản: admin/admin123, librarian/lib123, user/user123 (+ lan, anh / user123).
/// </summary>
public static class DbSeeder
{
    public static void Seed(AppDbContext db, IPasswordEncoder encoder, ILogger logger)
    {
        if (db.Users.Any())
        {
            logger.LogInformation(">>> Dữ liệu đã tồn tại, bỏ qua seed.");
            return;
        }

        // ===== Tài khoản =====
        User U(string username, string raw, string fullName, string phone, Role role) => new()
        {
            Username = username, Password = encoder.Encode(raw), FullName = fullName, Phone = phone, Role = role, Enabled = true, CreatedAt = DateTime.Now
        };
        var admin = U("admin", "admin123", "Nguyễn Văn Quản", "0901000001", Role.ADMIN);
        var librarian = U("librarian", "lib123", "Trần Thị Thu Hà", "0901000002", Role.LIBRARIAN);
        var reader = U("user", "user123", "Lê Minh Tuấn", "0901000003", Role.USER);
        var lan = U("lan", "user123", "Phạm Thị Lan", "0901000004", Role.USER);
        var anh = U("anh", "user123", "Hoàng Đức Anh", "0901000005", Role.USER);
        db.Users.AddRange(admin, librarian, reader, lan, anh);

        // ===== Thể loại =====
        Category C(string n, string d) => new() { Name = n, Description = d };
        var vhvn = C("Văn học Việt Nam", "Tác phẩm văn học kinh điển và hiện đại Việt Nam");
        var vhnn = C("Văn học nước ngoài", "Tiểu thuyết, truyện dịch nổi tiếng thế giới");
        var cntt = C("Công nghệ thông tin", "Lập trình, phần mềm, giải thuật");
        var kns = C("Kỹ năng sống", "Phát triển bản thân, giao tiếp");
        db.Categories.AddRange(vhvn, vhnn, cntt, kns);

        // ===== Sách =====
        Book B(string title, string author, string publisher, int year, int qty, Category cat, string isbn, string shelf, string desc) => new()
        {
            Title = title, Author = author, Publisher = publisher, PublishYear = year, Isbn = isbn, ShelfLocation = shelf,
            TotalQuantity = qty, AvailableQuantity = qty, Category = cat, Description = desc
        };
        var deMen = B("Dế Mèn Phiêu Lưu Ký", "Tô Hoài", "NXB Kim Đồng", 2020, 5, vhvn, "978-604-2-18201-0", "Kệ A1-01",
            "Cuộc phiêu lưu của chú Dế Mèn qua thế giới loài vật - tác phẩm thiếu nhi kinh điển.");
        var soDo = B("Số Đỏ", "Vũ Trọng Phụng", "NXB Văn Học", 2019, 3, vhvn, "978-604-9-81202-1", "Kệ A1-02",
            "Tiểu thuyết trào phúng nổi tiếng về xã hội thành thị Việt Nam thời Pháp thuộc.");
        var tatDen = B("Tắt Đèn", "Ngô Tất Tố", "NXB Văn Học", 2018, 4, vhvn, "978-604-9-81203-8", "Kệ A1-03",
            "Bức tranh chân thực về cuộc sống người nông dân trước Cách mạng tháng Tám.");
        var nhaGiaKim = B("Nhà Giả Kim", "Paulo Coelho", "NXB Hội Nhà Văn", 2020, 6, vhnn, "978-604-5-38404-2", "Kệ B1-01",
            "Hành trình theo đuổi giấc mơ của chàng chăn cừu Santiago.");
        var ongGia = B("Ông Già Và Biển Cả", "Ernest Hemingway", "NXB Văn Học", 2017, 2, vhnn, "978-604-9-81205-2", "Kệ B1-02",
            "Câu chuyện về ý chí kiên cường của ông lão đánh cá Santiago.");
        var cleanCode = B("Clean Code", "Robert C. Martin", "Prentice Hall", 2008, 3, cntt, "978-013-2-35088-4", "Kệ C2-01",
            "Cẩm nang viết mã sạch, dễ đọc và dễ bảo trì cho lập trình viên.");
        var spring = B("Spring Boot in Action", "Craig Walls", "Manning", 2016, 2, cntt, "978-161-7-29254-5", "Kệ C2-02",
            "Hướng dẫn xây dựng ứng dụng Java hiện đại với Spring Boot.");
        var ctdl = B("Cấu Trúc Dữ Liệu Và Giải Thuật", "Đỗ Xuân Lôi", "NXB ĐHQG Hà Nội", 2019, 4, cntt, "978-604-6-29108-7", "Kệ C2-03",
            "Giáo trình nền tảng về cấu trúc dữ liệu và thuật toán.");
        var dacNhanTam = B("Đắc Nhân Tâm", "Dale Carnegie", "NXB Tổng hợp TP.HCM", 2021, 5, kns, "978-604-5-88109-5", "Kệ D1-01",
            "Nghệ thuật thu phục lòng người - cuốn sách kỹ năng bán chạy mọi thời đại.");
        var tuoiTre = B("Tuổi Trẻ Đáng Giá Bao Nhiêu", "Rosie Nguyễn", "NXB Hội Nhà Văn", 2018, 3, kns, "978-604-5-38410-3", "Kệ D1-02",
            "Những trải nghiệm và lời khuyên dành cho người trẻ.");
        db.Books.AddRange(deMen, soDo, tatDen, nhaGiaKim, ongGia, cleanCode, spring, ctdl, dacNhanTam, tuoiTre);

        // ===== Phiếu mượn =====
        var today = DateTime.Today;
        void Borrow(User user, (Book book, int qty)[] items, DateTime borrowDate, DateTime dueDate, DateTime? returnDate, BorrowStatus status)
        {
            var returned = status == BorrowStatus.RETURNED;
            var record = new BorrowRecord { User = user, BorrowDate = borrowDate, DueDate = dueDate, ReturnDate = returnDate, Status = status };
            foreach (var (book, qty) in items)
            {
                record.AddItem(book, qty, returned, returnDate);
                if (status != BorrowStatus.RETURNED && status != BorrowStatus.REJECTED)
                    book.AvailableQuantity -= qty;
            }
            db.BorrowRecords.Add(record);
        }

        // 1 phiếu CHỜ DUYỆT
        Borrow(reader, new[] { (ctdl, 1) }, today, today.AddDays(14), null, BorrowStatus.PENDING);
        // 2 phiếu QUÁ HẠN (vẫn BORROWING)
        Borrow(anh, new[] { (cleanCode, 1) }, today.AddDays(-20), today.AddDays(-5), null, BorrowStatus.BORROWING);
        Borrow(lan, new[] { (soDo, 1), (tatDen, 1) }, today.AddDays(-25), today.AddDays(-10), null, BorrowStatus.BORROWING);
        // 2 phiếu ĐANG MƯỢN còn hạn
        Borrow(reader, new[] { (nhaGiaKim, 1) }, today.AddDays(-3), today.AddDays(11), null, BorrowStatus.BORROWING);
        Borrow(anh, new[] { (dacNhanTam, 1), (tuoiTre, 1) }, today.AddDays(-2), today.AddDays(12), null, BorrowStatus.BORROWING);
        // Các phiếu ĐÃ TRẢ
        Borrow(reader, new[] { (dacNhanTam, 1), (deMen, 1) }, today.AddDays(-60), today.AddDays(-46), today.AddDays(-50), BorrowStatus.RETURNED);
        Borrow(lan, new[] { (dacNhanTam, 1), (nhaGiaKim, 1) }, today.AddDays(-45), today.AddDays(-31), today.AddDays(-33), BorrowStatus.RETURNED);
        Borrow(anh, new[] { (dacNhanTam, 1), (nhaGiaKim, 1) }, today.AddDays(-30), today.AddDays(-16), today.AddDays(-18), BorrowStatus.RETURNED);
        Borrow(anh, new[] { (cleanCode, 1), (deMen, 1) }, today.AddDays(-50), today.AddDays(-36), today.AddDays(-40), BorrowStatus.RETURNED);
        Borrow(lan, new[] { (cleanCode, 1) }, today.AddDays(-28), today.AddDays(-14), today.AddDays(-15), BorrowStatus.RETURNED);
        Borrow(reader, new[] { (soDo, 1) }, today.AddDays(-70), today.AddDays(-56), today.AddDays(-58), BorrowStatus.RETURNED);
        Borrow(lan, new[] { (tatDen, 1) }, today.AddDays(-15), today.AddDays(-1), today.AddDays(-2), BorrowStatus.RETURNED);

        db.SaveChanges();
        logger.LogInformation(">>> Đã seed dữ liệu mẫu: admin/admin123, librarian/lib123, user/user123");
    }
}
