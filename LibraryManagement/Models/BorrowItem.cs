namespace LibraryManagement.Models;

/// <summary>Chi tiết từng đầu sách trong 1 phiếu mượn (bảng borrow_items). ReturnDate chỉ là ngày (date-only).</summary>
public class BorrowItem
{
    public long Id { get; set; }
    public long BorrowRecordId { get; set; }
    public BorrowRecord BorrowRecord { get; set; } = null!;
    public long BookId { get; set; }
    public Book Book { get; set; } = null!;
    public int Quantity { get; set; } = 1;
    public bool Returned { get; set; }
    public DateTime? ReturnDate { get; set; }
}
