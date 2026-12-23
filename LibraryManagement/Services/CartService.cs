using System.Text.Json;
using LibraryManagement.Infrastructure;
using LibraryManagement.ViewModels;
using Microsoft.AspNetCore.Http;

namespace LibraryManagement.Services;

/// <summary>
/// Giỏ mượn lưu trong Session (key "BORROW_CART", JSON Dictionary&lt;bookId, quantity&gt;) – tương đương
/// BorrowController.CART_SESSION_KEY của Java. Scoped service, dùng IHttpContextAccessor.
/// </summary>
public interface ICartService
{
    const string CART_SESSION_KEY = "BORROW_CART";

    /// <summary>Bản sao giỏ hiện tại (bookId -> quantity), giữ thứ tự thêm vào.</summary>
    Dictionary<long, int> Get();
    void Save(Dictionary<long, int> cart);
    void Clear();
    /// <summary>Tổng số cuốn trong giỏ (dùng cho badge navbar).</summary>
    int TotalCount();

    /// <summary>
    /// Thêm sách (logic của BorrowController.addToCart / ApiController.addToCartAjax). Throw BusinessException
    /// nếu hết sách / vượt tồn kho. Trả (book title, tổng số cuốn mới trong giỏ).
    /// </summary>
    (string BookTitle, int CartCount) Add(long bookId, int quantity);

    /// <summary>Cập nhật số lượng; quantity &lt;= 0 sẽ xóa. Throw BusinessException nếu vượt tồn kho.</summary>
    void Update(long bookId, int quantity);

    void Remove(long bookId);

    /// <summary>Giỏ kèm entity Book (tự loại bỏ sách không còn tồn tại, như trang cart của Java).</summary>
    List<CartItemView> GetItems();
}

public class CartService : ICartService
{
    private readonly IHttpContextAccessor _accessor;
    private readonly IBookService _bookService;

    public CartService(IHttpContextAccessor accessor, IBookService bookService)
    {
        _accessor = accessor;
        _bookService = bookService;
    }

    private ISession? Session => _accessor.HttpContext?.Session;

    public Dictionary<long, int> Get()
    {
        var json = Session?.GetString(ICartService.CART_SESSION_KEY);
        if (string.IsNullOrEmpty(json)) return new Dictionary<long, int>();
        try { return JsonSerializer.Deserialize<Dictionary<long, int>>(json) ?? new Dictionary<long, int>(); }
        catch (JsonException) { return new Dictionary<long, int>(); }
    }

    public void Save(Dictionary<long, int> cart) =>
        Session?.SetString(ICartService.CART_SESSION_KEY, JsonSerializer.Serialize(cart));

    public void Clear() => Session?.Remove(ICartService.CART_SESSION_KEY);

    public int TotalCount()
    {
        // Không tạo session mới nếu chưa có (giống request.getSession(false))
        if (Session == null || !Session.IsAvailable) return 0;
        return Get().Values.Sum();
    }

    public (string BookTitle, int CartCount) Add(long bookId, int quantity)
    {
        var book = _bookService.GetById(bookId);
        if (book.AvailableQuantity <= 0)
            throw new BusinessException($"Sách \"{book.Title}\" hiện đã hết");
        var cart = Get();
        var next = cart.GetValueOrDefault(bookId, 0) + Math.Max(quantity, 1);
        if (next > book.AvailableQuantity)
            throw new BusinessException($"Sách \"{book.Title}\" chỉ còn {book.AvailableQuantity} cuốn trong kho");
        cart[bookId] = next;
        Save(cart);
        return (book.Title, cart.Values.Sum());
    }

    public void Update(long bookId, int quantity)
    {
        var cart = Get();
        if (quantity <= 0)
        {
            cart.Remove(bookId);
            Save(cart);
            return;
        }
        var book = _bookService.GetById(bookId);
        if (quantity > book.AvailableQuantity)
            throw new BusinessException($"Sách \"{book.Title}\" chỉ còn {book.AvailableQuantity} cuốn trong kho");
        cart[bookId] = quantity;
        Save(cart);
    }

    public void Remove(long bookId)
    {
        var cart = Get();
        if (cart.Remove(bookId)) Save(cart);
    }

    public List<CartItemView> GetItems()
    {
        var cart = Get();
        var items = new List<CartItemView>();
        var missing = new List<long>();
        foreach (var (bookId, qty) in cart)
        {
            try { items.Add(new CartItemView(_bookService.GetById(bookId), qty)); }
            catch (BusinessException) { missing.Add(bookId); }
        }
        if (missing.Count > 0)
        {
            missing.ForEach(m => cart.Remove(m));
            Save(cart);
        }
        return items;
    }
}
