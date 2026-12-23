using System.ComponentModel.DataAnnotations.Schema;

namespace LibraryManagement.Models;

/// <summary>
/// Phiếu mượn (bảng borrow_records). Các cột ngày (BorrowDate, DueDate, ReturnDate) là DATE trong SQL Server,
/// trong C# dùng DateTime với phần giờ = 00:00 (date-only). Dùng DateTime.Today để so sánh.
/// </summary>
public class BorrowRecord
{
    /// <summary>Đơn giá phạt quá hạn mặc định: 5.000đ / ngày trễ</summary>
    public const long FINE_PER_DAY = 5_000L;

    public long Id { get; set; }
    public long UserId { get; set; }
    public User User { get; set; } = null!;
    public List<BorrowItem> Items { get; set; } = new();

    public DateTime BorrowDate { get; set; }
    public DateTime DueDate { get; set; }
    public DateTime? ReturnDate { get; set; }
    public BorrowStatus Status { get; set; }

    /// <summary>Lý do từ chối hoặc ghi chú của Thủ thư</summary>
    public string? Note { get; set; }

    /// <summary>Tiền phạt quá hạn đã chốt khi trả sách (VNĐ)</summary>
    public long? FineAmount { get; set; }

    public void AddItem(Book book, int quantity, bool returned, DateTime? itemReturnDate)
    {
        Items.Add(new BorrowItem
        {
            BorrowRecord = this,
            Book = book,
            Quantity = quantity,
            Returned = returned,
            ReturnDate = itemReturnDate
        });
    }

    /// <summary>Tổng số cuốn sách trong phiếu</summary>
    [NotMapped]
    public int TotalQuantity => Items?.Sum(i => i.Quantity) ?? 0;

    /// <summary>Số cuốn chưa trả trong phiếu</summary>
    [NotMapped]
    public int UnreturnedQuantity => Items?.Where(i => !i.Returned).Sum(i => i.Quantity) ?? 0;

    /// <summary>Chỉ tính quá hạn khi phiếu đang mượn (BORROWING / OVERDUE) và đã qua ngày hẹn trả</summary>
    [NotMapped]
    public bool IsOverdue =>
        (Status == BorrowStatus.BORROWING || Status == BorrowStatus.OVERDUE) && DueDate.Date < DateTime.Today;

    /// <summary>Trạng thái hiển thị: phiếu BORROWING đã quá hạn vẫn hiển thị là "Quá hạn"</summary>
    [NotMapped]
    public BorrowStatus DisplayStatus => IsOverdue ? BorrowStatus.OVERDUE : Status;

    [NotMapped]
    public long OverdueDays
    {
        get
        {
            if (IsOverdue) return (long)(DateTime.Today - DueDate.Date).TotalDays;
            if (Status == BorrowStatus.RETURNED && ReturnDate.HasValue && ReturnDate.Value.Date > DueDate.Date)
                return (long)(ReturnDate.Value.Date - DueDate.Date).TotalDays;
            return 0;
        }
    }

    /// <summary>Tiền phạt: nếu đã chốt khi trả thì lấy FineAmount, nếu đang quá hạn thì tạm tính 5.000đ/ngày</summary>
    [NotMapped]
    public long CalculatedFine => FineAmount ?? (IsOverdue ? OverdueDays * FINE_PER_DAY : 0L);
}
