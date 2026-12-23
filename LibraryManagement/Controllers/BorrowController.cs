using System.Globalization;
using LibraryManagement.Infrastructure;
using LibraryManagement.Models;
using LibraryManagement.Services;
using LibraryManagement.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace LibraryManagement.Controllers;

/// <summary>Đặt mượn nhanh, giỏ mượn sách, hủy yêu cầu và lịch sử mượn trả của độc giả.</summary>
public class BorrowController : Controller
{
    private readonly IBorrowService _borrowService;
    private readonly ICartService _cartService;

    public BorrowController(IBorrowService borrowService, ICartService cartService)
    {
        _borrowService = borrowService;
        _cartService = cartService;
    }

    /// <summary>Mượn nhanh 1 cuốn trực tiếp ở trang chi tiết sách.</summary>
    [HttpPost("/borrows")]
    public IActionResult Borrow(long bookId, DateTime? dueDate)
    {
        try
        {
            var record = _borrowService.Borrow(User.Identity!.Name!, bookId, dueDate);
            var dueStr = record.DueDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            TempData["successMessage"] =
                $"Đã gửi yêu cầu đặt mượn #{record.Id} ({record.TotalQuantity} cuốn, hẹn trả {dueStr}). Vui lòng chờ Thủ thư xác nhận.";
            return Redirect("/borrows/my-history");
        }
        catch (BusinessException ex)
        {
            TempData["errorMessage"] = ex.Message;
            return Redirect($"/books/{bookId}");
        }
    }

    /// <summary>Trang Giỏ mượn sách (gom nhiều đầu sách vào 1 phiếu mượn).</summary>
    [HttpGet("/borrows/cart")]
    public IActionResult Cart()
    {
        var items = _cartService.GetItems();
        var totalBooks = items.Sum(i => i.Quantity);
        ViewData["CartItemCount"] = totalBooks;

        var today = DateTime.Today;
        var vm = new CartViewModel
        {
            CartItems = items,
            TotalBooks = totalBooks,
            MinDueDate = today.AddDays(1),
            MaxDueDate = today.AddDays(IBorrowService.MAX_BORROW_DAYS),
            DefaultDueDate = today.AddDays(14)
        };
        return View("~/Views/Borrow/Cart.cshtml", vm);
    }

    /// <summary>Thêm sách vào Giỏ mượn.</summary>
    [HttpPost("/borrows/cart/add")]
    public IActionResult AddToCart(long bookId, int quantity = 1)
    {
        try
        {
            var (bookTitle, _) = _cartService.Add(bookId, quantity);
            TempData["successMessage"] = $"Đã thêm \"{bookTitle}\" vào giỏ mượn";
        }
        catch (BusinessException ex)
        {
            TempData["errorMessage"] = ex.Message;
        }
        var referer = Request.Headers.Referer.ToString();
        return Redirect(!string.IsNullOrEmpty(referer) ? referer : $"/books/{bookId}");
    }

    /// <summary>Cập nhật số lượng trong Giỏ mượn.</summary>
    [HttpPost("/borrows/cart/update")]
    public IActionResult UpdateCart(long bookId, int quantity)
    {
        if (quantity <= 0)
        {
            _cartService.Remove(bookId);
            TempData["successMessage"] = "Đã bỏ sách khỏi giỏ mượn";
            return Redirect("/borrows/cart");
        }
        try
        {
            _cartService.Update(bookId, quantity);
        }
        catch (BusinessException ex)
        {
            TempData["errorMessage"] = ex.Message;
        }
        return Redirect("/borrows/cart");
    }

    /// <summary>Xóa 1 đầu sách khỏi Giỏ mượn.</summary>
    [HttpPost("/borrows/cart/remove")]
    public IActionResult RemoveFromCart(long bookId)
    {
        _cartService.Remove(bookId);
        TempData["successMessage"] = "Đã bỏ sách khỏi giỏ mượn";
        return Redirect("/borrows/cart");
    }

    /// <summary>Tạo 1 phiếu mượn duy nhất cho toàn bộ sách trong Giỏ mượn.</summary>
    [HttpPost("/borrows/cart/checkout")]
    public IActionResult Checkout(DateTime? dueDate)
    {
        var cart = _cartService.Get();
        try
        {
            var record = _borrowService.BorrowMultiple(User.Identity!.Name!, cart, dueDate);
            _cartService.Clear();
            var dueStr = record.DueDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            TempData["successMessage"] =
                $"Đã gửi yêu cầu đặt mượn #{record.Id} gồm {record.Items.Count} đầu sách ({record.TotalQuantity} cuốn, hẹn trả {dueStr}). Vui lòng chờ Thủ thư xác nhận.";
            return Redirect("/borrows/my-history");
        }
        catch (BusinessException ex)
        {
            TempData["errorMessage"] = ex.Message;
            return Redirect("/borrows/cart");
        }
    }

    /// <summary>Độc giả hủy yêu cầu đặt mượn khi vẫn đang Chờ duyệt.</summary>
    [HttpPost("/borrows/{id:long}/cancel")]
    public IActionResult Cancel(long id)
    {
        try
        {
            var record = _borrowService.CancelByUser(id, User.Identity!.Name!);
            TempData["successMessage"] = $"Đã hủy yêu cầu đặt mượn #{record.Id}";
        }
        catch (BusinessException ex)
        {
            TempData["errorMessage"] = ex.Message;
        }
        return Redirect("/borrows/my-history");
    }

    [HttpGet("/borrows/my-history")]
    public IActionResult MyHistory()
    {
        var records = _borrowService.FindHistory(User.Identity!.Name!);
        var vm = new MyHistoryViewModel
        {
            Records = records,
            PendingCount = records.LongCount(r => r.Status == BorrowStatus.PENDING),
            ActiveCount = records.LongCount(r => r.Status == BorrowStatus.BORROWING || r.Status == BorrowStatus.OVERDUE),
            OverdueCount = records.LongCount(r => r.IsOverdue)
        };
        return View("~/Views/Borrow/MyHistory.cshtml", vm);
    }

    public class CartViewModel
    {
        public List<CartItemView> CartItems { get; init; } = new();
        public int TotalBooks { get; init; }
        public DateTime MinDueDate { get; init; }
        public DateTime MaxDueDate { get; init; }
        public DateTime DefaultDueDate { get; init; }
    }

    public class MyHistoryViewModel
    {
        public List<BorrowRecord> Records { get; init; } = new();
        public long PendingCount { get; init; }
        public long ActiveCount { get; init; }
        public long OverdueCount { get; init; }
    }
}
