using LibraryManagement.Data;
using LibraryManagement.Infrastructure;
using LibraryManagement.Models;
using LibraryManagement.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace LibraryManagement.Services;

public interface IBorrowService
{
    /// <summary>Thời hạn mượn tối đa (ngày)</summary>
    const int MAX_BORROW_DAYS = 60;
    /// <summary>Tổng số cuốn tối đa 1 độc giả được giữ (đang mượn + chờ duyệt)</summary>
    const int MAX_ACTIVE_BOOKS_PER_USER = 5;

    /// <summary>Lấy phiếu (kèm User, Items.Book). Throw "Không tìm thấy phiếu mượn #id".</summary>
    BorrowRecord GetById(long id);
    /// <summary>Đặt mượn nhanh 1 cuốn (phiếu PENDING).</summary>
    BorrowRecord Borrow(string username, long bookId, DateTime? dueDate);
    /// <summary>Đặt mượn nhiều đầu sách (từ giỏ). Phiếu PENDING, trừ kho ngay. dueDate là ngày (date-only).</summary>
    BorrowRecord BorrowMultiple(string username, IDictionary<long, int> bookQuantities, DateTime? dueDate);
    BorrowRecord Approve(long recordId);
    BorrowRecord Reject(long recordId, string? reason);
    BorrowRecord CancelByUser(long recordId, string username);
    /// <summary>Lịch sử của 1 độc giả: BorrowDate DESC, Id DESC.</summary>
    List<BorrowRecord> FindHistory(string username);
    PagedResult<BorrowRecord> Search(BorrowStatus? status, string? keyword, int page, int size);
    List<BorrowRecord> SearchAllForExport(BorrowStatus? status, string? keyword);
    long CountPending();
    /// <summary>Trả cả phiếu (tự chốt tiền phạt).</summary>
    BorrowRecord ConfirmReturn(long recordId);
    /// <summary>Trả lẻ 1 đầu sách trong phiếu.</summary>
    BorrowRecord ConfirmReturnItem(long recordId, long itemId);
}

public class BorrowService : IBorrowService
{
    private static readonly BorrowStatus[] ActiveStatuses = { BorrowStatus.BORROWING, BorrowStatus.OVERDUE };
    private static readonly BorrowStatus[] HoldingStatuses = { BorrowStatus.PENDING, BorrowStatus.BORROWING, BorrowStatus.OVERDUE };

    private readonly AppDbContext _db;
    private readonly IUserService _userService;

    public BorrowService(AppDbContext db, IUserService userService)
    {
        _db = db;
        _userService = userService;
    }

    private IQueryable<BorrowRecord> WithDetails() =>
        _db.BorrowRecords.Include(r => r.User).Include(r => r.Items.OrderBy(i => i.Id)).ThenInclude(i => i.Book);

    public BorrowRecord GetById(long id) =>
        WithDetails().FirstOrDefault(r => r.Id == id)
        ?? throw new BusinessException("Không tìm thấy phiếu mượn #" + id);

    public BorrowRecord Borrow(string username, long bookId, DateTime? dueDate) =>
        BorrowMultiple(username, new Dictionary<long, int> { [bookId] = 1 }, dueDate);

    public BorrowRecord BorrowMultiple(string username, IDictionary<long, int> bookQuantities, DateTime? dueDate)
    {
        var today = DateTime.Today;
        if (bookQuantities == null || bookQuantities.Count == 0)
            throw new BusinessException("Phiếu mượn chưa có cuốn sách nào");
        if (dueDate == null) throw new BusinessException("Vui lòng chọn ngày hẹn trả");
        var due = dueDate.Value.Date;
        if (due <= today) throw new BusinessException("Ngày hẹn trả phải sau ngày hôm nay");
        if (due > today.AddDays(IBorrowService.MAX_BORROW_DAYS))
            throw new BusinessException($"Thời hạn mượn tối đa là {IBorrowService.MAX_BORROW_DAYS} ngày");

        var user = _userService.GetByUsername(username);
        if (_db.BorrowRecords.Any(r => r.UserId == user.Id && ActiveStatuses.Contains(r.Status) && r.DueDate < today))
            throw new BusinessException("Bạn đang có sách quá hạn chưa trả, vui lòng trả sách trước khi đặt mượn thêm");

        var requestedTotal = bookQuantities.Values.Sum();
        var currentHolding = _db.BorrowItems
            .Where(i => i.BorrowRecord.UserId == user.Id && HoldingStatuses.Contains(i.BorrowRecord.Status) && !i.Returned)
            .Sum(i => (int?)i.Quantity) ?? 0;
        if (currentHolding + requestedTotal > IBorrowService.MAX_ACTIVE_BOOKS_PER_USER)
        {
            var remaining = Math.Max(0, IBorrowService.MAX_ACTIVE_BOOKS_PER_USER - currentHolding);
            throw new BusinessException($"Mỗi độc giả chỉ được giữ tối đa {IBorrowService.MAX_ACTIVE_BOOKS_PER_USER}" +
                                        $" cuốn cùng lúc (bạn đang giữ/chờ duyệt {currentHolding} cuốn, có thể đặt thêm tối đa {remaining} cuốn)");
        }

        using var tx = _db.Database.BeginTransaction();
        var record = new BorrowRecord { User = user, UserId = user.Id, BorrowDate = today, DueDate = due, Status = BorrowStatus.PENDING };

        // Sắp xếp bookId tăng dần để khóa dòng nhất quán
        foreach (var bookId in bookQuantities.Keys.OrderBy(k => k))
        {
            var qty = bookQuantities[bookId];
            if (qty <= 0) throw new BusinessException("Số lượng mượn phải lớn hơn 0");
            var book = FindBookForUpdate(bookId) ?? throw new BusinessException("Không tìm thấy sách #" + bookId);
            if (book.AvailableQuantity <= 0)
                throw new BusinessException($"Sách \"{book.Title}\" đã hết, vui lòng quay lại sau");
            if (book.AvailableQuantity < qty)
                throw new BusinessException($"Sách \"{book.Title}\" chỉ còn {book.AvailableQuantity} cuốn, không đủ số lượng yêu cầu ({qty})");
            book.AvailableQuantity -= qty;
            record.AddItem(book, qty, false, null);
        }
        _db.BorrowRecords.Add(record);
        _db.SaveChanges();
        tx.Commit();
        return record;
    }

    public BorrowRecord Approve(long recordId)
    {
        var record = GetById(recordId);
        if (record.Status != BorrowStatus.PENDING)
            throw new BusinessException("Chỉ có thể duyệt phiếu đang ở trạng thái Chờ duyệt");
        record.Status = BorrowStatus.BORROWING;
        record.BorrowDate = DateTime.Today;
        _db.SaveChanges();
        return record;
    }

    public BorrowRecord Reject(long recordId, string? reason)
    {
        using var tx = _db.Database.BeginTransaction();
        var record = GetById(recordId);
        if (record.Status != BorrowStatus.PENDING)
            throw new BusinessException("Chỉ có thể từ chối phiếu đang ở trạng thái Chờ duyệt");
        RestoreStockForAllItems(record);
        record.Status = BorrowStatus.REJECTED;
        record.Note = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        _db.SaveChanges();
        tx.Commit();
        return record;
    }

    public BorrowRecord CancelByUser(long recordId, string username)
    {
        using var tx = _db.Database.BeginTransaction();
        var record = GetById(recordId);
        if (record.User.Username != username) throw new BusinessException("Bạn không có quyền hủy phiếu này");
        if (record.Status != BorrowStatus.PENDING)
            throw new BusinessException("Chỉ có thể hủy phiếu khi đang ở trạng thái Chờ duyệt");
        RestoreStockForAllItems(record);
        record.Status = BorrowStatus.REJECTED;
        record.Note = "Độc giả tự hủy yêu cầu";
        _db.SaveChanges();
        tx.Commit();
        return record;
    }

    public List<BorrowRecord> FindHistory(string username)
    {
        var user = _userService.GetByUsername(username);
        return WithDetails().AsNoTracking().Where(r => r.UserId == user.Id)
            .OrderByDescending(r => r.BorrowDate).ThenByDescending(r => r.Id).ToList();
    }

    public PagedResult<BorrowRecord> Search(BorrowStatus? status, string? keyword, int page, int size)
    {
        var kw = (keyword ?? "").Trim();
        var safePage = Math.Max(page, 0);
        var q = ApplyFilter(_db.BorrowRecords.AsNoTracking(), status, kw);
        var total = q.LongCount();
        var items = q.OrderByDescending(r => r.Id)
            .Include(r => r.User).Include(r => r.Items.OrderBy(i => i.Id)).ThenInclude(i => i.Book)
            .Skip(safePage * size).Take(size).ToList();
        return new PagedResult<BorrowRecord>(items, safePage, size, total);
    }

    public List<BorrowRecord> SearchAllForExport(BorrowStatus? status, string? keyword)
    {
        var kw = (keyword ?? "").Trim();
        return ApplyFilter(_db.BorrowRecords.AsNoTracking(), status, kw)
            .Include(r => r.User).Include(r => r.Items.OrderBy(i => i.Id)).ThenInclude(i => i.Book)
            .OrderByDescending(r => r.Id).ToList();
    }

    public long CountPending() => _db.BorrowRecords.LongCount(r => r.Status == BorrowStatus.PENDING);

    public BorrowRecord ConfirmReturn(long recordId)
    {
        using var tx = _db.Database.BeginTransaction();
        var record = GetById(recordId);
        EnsureActiveBorrowing(record);
        var today = DateTime.Today;
        foreach (var item in record.Items.Where(i => !i.Returned).OrderBy(i => i.BookId).ToList())
        {
            var book = FindBookForUpdate(item.BookId) ?? throw new BusinessException("Không tìm thấy sách");
            book.AvailableQuantity = Math.Min(book.AvailableQuantity + item.Quantity, book.TotalQuantity);
            item.Returned = true;
            item.ReturnDate = today;
        }
        FinalizeReturn(record, today);
        _db.SaveChanges();
        tx.Commit();
        return record;
    }

    public BorrowRecord ConfirmReturnItem(long recordId, long itemId)
    {
        using var tx = _db.Database.BeginTransaction();
        var record = GetById(recordId);
        EnsureActiveBorrowing(record);
        var target = record.Items.FirstOrDefault(i => i.Id == itemId)
                     ?? throw new BusinessException("Không tìm thấy đầu sách trong phiếu #" + recordId);
        if (target.Returned)
            throw new BusinessException($"Sách \"{target.Book.Title}\" trong phiếu #{recordId} đã được trả trước đó");

        var today = DateTime.Today;
        var book = FindBookForUpdate(target.BookId) ?? throw new BusinessException("Không tìm thấy sách");
        book.AvailableQuantity = Math.Min(book.AvailableQuantity + target.Quantity, book.TotalQuantity);
        target.Returned = true;
        target.ReturnDate = today;
        if (record.Items.All(i => i.Returned)) FinalizeReturn(record, today);
        _db.SaveChanges();
        tx.Commit();
        return record;
    }

    // ---------- helpers ----------

    private static IQueryable<BorrowRecord> ApplyFilter(IQueryable<BorrowRecord> q, BorrowStatus? status, string kw)
    {
        long? recordId = ParseRecordId(kw);
        if (status.HasValue) q = q.Where(r => r.Status == status.Value);
        if (kw.Length > 0)
            q = q.Where(r => r.User.FullName.Contains(kw) || r.User.Username.Contains(kw)
                             || (recordId != null && r.Id == recordId));
        return q;
    }

    private static long? ParseRecordId(string keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword)) return null;
        var digits = keyword.StartsWith('#') ? keyword.Substring(1).Trim() : keyword;
        return long.TryParse(digits, out var id) ? id : null;
    }

    /// <summary>Khóa dòng (UPDLOCK) để tránh 2 người cùng mượn cuốn cuối cùng. Phải gọi trong transaction.</summary>
    private Book? FindBookForUpdate(long id) =>
        _db.Books.FromSqlInterpolated($"SELECT * FROM books WITH (UPDLOCK, ROWLOCK) WHERE id = {id}").AsEnumerable().FirstOrDefault() is { } b ? Reloaded(b) : null;

    private Book Reloaded(Book b) { _db.Entry(b).Reload(); return b; }

    private static void FinalizeReturn(BorrowRecord record, DateTime returnDate)
    {
        record.Status = BorrowStatus.RETURNED;
        record.ReturnDate = returnDate;
        if (returnDate.Date > record.DueDate.Date)
        {
            var days = (long)(returnDate.Date - record.DueDate.Date).TotalDays;
            record.FineAmount = days * BorrowRecord.FINE_PER_DAY;
        }
        else record.FineAmount = 0L;
    }

    private static void EnsureActiveBorrowing(BorrowRecord record)
    {
        if (record.Status == BorrowStatus.RETURNED)
            throw new BusinessException($"Phiếu #{record.Id} đã được trả trước đó");
        if (record.Status != BorrowStatus.BORROWING && record.Status != BorrowStatus.OVERDUE)
            throw new BusinessException($"Phiếu #{record.Id} chưa ở trạng thái Đang mượn nên không thể xác nhận trả");
    }

    private void RestoreStockForAllItems(BorrowRecord record)
    {
        foreach (var item in record.Items.OrderBy(i => i.BookId).ToList())
        {
            var book = FindBookForUpdate(item.BookId) ?? throw new BusinessException("Không tìm thấy sách");
            book.AvailableQuantity = Math.Min(book.AvailableQuantity + item.Quantity, book.TotalQuantity);
        }
    }
}

