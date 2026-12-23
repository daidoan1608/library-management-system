using LibraryManagement.Data;
using LibraryManagement.Models;
using LibraryManagement.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace LibraryManagement.Services;

public interface IReportService
{
    /// <summary>Phiếu BORROWING/OVERDUE có DueDate &lt; hôm nay (kèm User, Items.Book), sắp theo DueDate tăng.</summary>
    List<BorrowRecord> FindOverdue();
    /// <summary>Chuyển hàng loạt BORROWING -> OVERDUE; trả về số phiếu cập nhật.</summary>
    int SyncOverdueStatus();
    long CountPendingOverdue();
    DashboardStats GetStats();
    List<TopBookDto> TopBorrowedBooks(int limit);
}

public class ReportService : IReportService
{
    private static readonly BorrowStatus[] ActiveStatuses = { BorrowStatus.BORROWING, BorrowStatus.OVERDUE };
    private static readonly BorrowStatus[] ApprovedStatuses = { BorrowStatus.BORROWING, BorrowStatus.RETURNED, BorrowStatus.OVERDUE };

    private readonly AppDbContext _db;
    public ReportService(AppDbContext db) { _db = db; }

    public List<BorrowRecord> FindOverdue()
    {
        var today = DateTime.Today;
        return _db.BorrowRecords.AsNoTracking()
            .Include(r => r.User)
            .Include(r => r.Items.OrderBy(i => i.Id)).ThenInclude(i => i.Book)
            .Where(r => ActiveStatuses.Contains(r.Status) && r.DueDate < today)
            .OrderBy(r => r.DueDate)
            .ToList();
    }

    public int SyncOverdueStatus()
    {
        var today = DateTime.Today;
        return _db.BorrowRecords
            .Where(r => r.Status == BorrowStatus.BORROWING && r.DueDate < today)
            .ExecuteUpdate(s => s.SetProperty(r => r.Status, BorrowStatus.OVERDUE));
    }

    public long CountPendingOverdue()
    {
        var today = DateTime.Today;
        return _db.BorrowRecords.LongCount(r => r.Status == BorrowStatus.BORROWING && r.DueDate < today);
    }

    public DashboardStats GetStats() => new()
    {
        TotalTitles = _db.Books.LongCount(),
        TotalCopies = _db.Books.Sum(b => (long?)b.TotalQuantity) ?? 0,
        AvailableCopies = _db.Books.Sum(b => (long?)b.AvailableQuantity) ?? 0,
        PendingCount = _db.BorrowRecords.LongCount(r => r.Status == BorrowStatus.PENDING),
        BorrowingCount = _db.BorrowRecords.LongCount(r => r.Status == BorrowStatus.BORROWING),
        OverdueCount = _db.BorrowRecords.LongCount(r => r.Status == BorrowStatus.OVERDUE),
        PendingOverdueCount = CountPendingOverdue(),
        UserCount = _db.Users.LongCount(u => u.Role == Role.USER),
        LibrarianCount = _db.Users.LongCount(u => u.Role == Role.LIBRARIAN)
    };

    public List<TopBookDto> TopBorrowedBooks(int limit) =>
        _db.BorrowItems.AsNoTracking()
            .Where(i => ApprovedStatuses.Contains(i.BorrowRecord.Status))
            .GroupBy(i => new { i.BookId, i.Book.Title, i.Book.Author })
            .Select(g => new { g.Key.BookId, g.Key.Title, g.Key.Author, Count = g.Sum(x => (long)x.Quantity) })
            .OrderByDescending(x => x.Count).ThenBy(x => x.Title)
            .Take(limit)
            .AsEnumerable()
            .Select(x => new TopBookDto { BookId = x.BookId, Title = x.Title, Author = x.Author, BorrowCount = x.Count })
            .ToList();
}
