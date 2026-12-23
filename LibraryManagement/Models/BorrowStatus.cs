namespace LibraryManagement.Models;

/// <summary>Trạng thái phiếu mượn. Lưu dạng chuỗi trong DB. Dùng .Label() và .BadgeClass() trong Razor.</summary>
public enum BorrowStatus
{
    PENDING,
    BORROWING,
    RETURNED,
    OVERDUE,
    REJECTED
}

public static class BorrowStatusExtensions
{
    public static string Label(this BorrowStatus status) => status switch
    {
        BorrowStatus.PENDING => "Chờ duyệt",
        BorrowStatus.BORROWING => "Đang mượn",
        BorrowStatus.RETURNED => "Đã trả",
        BorrowStatus.OVERDUE => "Quá hạn",
        BorrowStatus.REJECTED => "Đã từ chối",
        _ => status.ToString()
    };

    public static string BadgeClass(this BorrowStatus status) => status switch
    {
        BorrowStatus.PENDING => "bg-warning text-dark",
        BorrowStatus.BORROWING => "bg-primary",
        BorrowStatus.RETURNED => "bg-success",
        BorrowStatus.OVERDUE => "bg-danger",
        BorrowStatus.REJECTED => "bg-secondary",
        _ => "bg-secondary"
    };
}
