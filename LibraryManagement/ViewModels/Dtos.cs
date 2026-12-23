using LibraryManagement.Models;

namespace LibraryManagement.ViewModels;

/// <summary>Dòng trong Giỏ mượn (session) đã gắn Book để hiển thị.</summary>
public class CartItemView
{
    public CartItemView(Book book, int quantity) { Book = book; Quantity = quantity; }
    public Book Book { get; }
    public int Quantity { get; }
}

public class DashboardStats
{
    public long TotalTitles { get; init; }
    public long TotalCopies { get; init; }
    public long AvailableCopies { get; init; }
    public long PendingCount { get; init; }
    public long BorrowingCount { get; init; }
    public long OverdueCount { get; init; }
    public long PendingOverdueCount { get; init; }
    public long UserCount { get; init; }
    public long LibrarianCount { get; init; }
}

public class TopBookDto
{
    public long BookId { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Author { get; init; } = string.Empty;
    public long BorrowCount { get; init; }
}
