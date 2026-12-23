using System.Text.RegularExpressions;
using LibraryManagement.Infrastructure;
using LibraryManagement.Services;
using Microsoft.AspNetCore.Mvc;

namespace LibraryManagement.Controllers;

/// <summary>Các endpoint JSON phục vụ Ajax (kiểm tra trùng username realtime, thêm giỏ mượn không reload trang).</summary>
[ApiController]
public class ApiController : ControllerBase
{
    private static readonly Regex UsernameRegex = new(@"\A[a-zA-Z0-9_.]+\z", RegexOptions.Compiled);

    private readonly IUserService _userService;
    private readonly ICartService _cartService;

    public ApiController(IUserService userService, ICartService cartService)
    {
        _userService = userService;
        _cartService = cartService;
    }

    /// <summary>Ajax: kiểm tra tên đăng nhập đã tồn tại chưa ngay khi gõ ở form Đăng ký.</summary>
    [HttpGet("/api/auth/check-username")]
    public IActionResult CheckUsername([FromQuery] string? username = "")
    {
        var clean = (username ?? "").Trim();
        if (clean.Length < 4)
        {
            return Ok(new { available = false, message = "Tên đăng nhập tối thiểu 4 ký tự" });
        }
        if (!UsernameRegex.IsMatch(clean))
        {
            return Ok(new { available = false, message = "Chỉ gồm chữ không dấu, số, dấu _ hoặc ." });
        }
        var exists = _userService.UsernameExists(clean);
        return Ok(new
        {
            available = !exists,
            message = exists ? "Tên đăng nhập đã tồn tại" : "Tên đăng nhập hợp lệ"
        });
    }

    /// <summary>
    /// Ajax: thêm sách vào Giỏ mượn không reload trang, trả về tổng số cuốn mới trong giỏ.
    /// Hỗ trợ cả FormData (multipart/form-data từ fetch trong _Layout), application/x-www-form-urlencoded và query params.
    /// CSRF được kiểm tra tự động bởi AutoValidateAntiforgeryToken (qua header RequestVerificationToken hoặc field __RequestVerificationToken).
    /// </summary>
    [HttpPost("/api/cart/add")]
    public IActionResult AddToCartAjax([FromQuery] long? bookId = null, [FromQuery] int? quantity = null)
    {
        if (Request.HasFormContentType)
        {
            if (bookId == null && long.TryParse(Request.Form["bookId"], out var formBookId))
                bookId = formBookId;
            if (quantity == null && int.TryParse(Request.Form["quantity"], out var formQty))
                quantity = formQty;
        }

        try
        {
            if (bookId == null)
                throw new BusinessException("Thiếu mã sách");

            var (bookTitle, cartCount) = _cartService.Add(bookId.Value, quantity ?? 1);
            return Ok(new
            {
                success = true,
                message = $"Đã thêm \"{bookTitle}\" vào giỏ mượn",
                cartCount
            });
        }
        catch (BusinessException ex)
        {
            return BadRequest(new
            {
                success = false,
                message = ex.Message
            });
        }
    }
}
