using LibraryManagement.Data;
using LibraryManagement.Models;
using LibraryManagement.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;

namespace LibraryManagement.Infrastructure;

/// <summary>
/// Tương đương GlobalControllerAdvice.@ModelAttribute của Java. Chạy trước mọi action của Controller (MVC),
/// gán vào ViewData (dùng được qua ViewBag.* hoặc ViewData["..."] trong view/layout):
///   CurrentUri          (string)  - Request.Path (để tô sáng menu)
///   CurrentUser         (User?)   - tài khoản đang đăng nhập, load từ DB (null nếu chưa đăng nhập)
///   CartItemCount       (int)     - tổng số cuốn trong giỏ mượn (session)
///   PendingBorrowCount  (long)    - số phiếu chờ duyệt, chỉ tính khi URL bắt đầu /admin hoặc /manage, còn lại 0
/// </summary>
public class GlobalViewDataFilter : IActionFilter
{
    private readonly AppDbContext _db;
    private readonly ICartService _cart;

    public GlobalViewDataFilter(AppDbContext db, ICartService cart)
    {
        _db = db;
        _cart = cart;
    }

    public void OnActionExecuting(ActionExecutingContext context)
    {
        if (context.Controller is not Controller controller) return;
        var http = context.HttpContext;
        var path = http.Request.Path.Value ?? "";

        controller.ViewData["CurrentUri"] = path;

        User? currentUser = null;
        var username = http.User.Identity?.IsAuthenticated == true ? http.User.Identity.Name : null;
        if (username != null)
            currentUser = _db.Users.AsNoTracking().FirstOrDefault(u => u.Username == username);
        controller.ViewData["CurrentUser"] = currentUser;

        controller.ViewData["CartItemCount"] = _cart.TotalCount();

        long pending = 0;
        if (path.StartsWith("/admin", StringComparison.OrdinalIgnoreCase) || path.StartsWith("/manage", StringComparison.OrdinalIgnoreCase))
            pending = _db.BorrowRecords.LongCount(r => r.Status == BorrowStatus.PENDING);
        controller.ViewData["PendingBorrowCount"] = pending;
    }

    public void OnActionExecuted(ActionExecutedContext context) { }
}

/// <summary>
/// Tương đương @ExceptionHandler(BusinessException) của Java: BusinessException không được controller bắt
/// sẽ được chuyển thành TempData["errorMessage"] và redirect về Referer (hoặc "/").
/// </summary>
public class BusinessExceptionFilter : IExceptionFilter
{
    private readonly ITempDataDictionaryFactory _tempDataFactory;
    public BusinessExceptionFilter(ITempDataDictionaryFactory tempDataFactory) { _tempDataFactory = tempDataFactory; }

    public void OnException(ExceptionContext context)
    {
        if (context.Exception is not BusinessException ex) return;
        var http = context.HttpContext;
        if (http.Request.Path.StartsWithSegments("/api"))
        {
            context.Result = new BadRequestObjectResult(new { success = false, message = ex.Message });
        }
        else
        {
            _tempDataFactory.GetTempData(http)["errorMessage"] = ex.Message;
            var referer = http.Request.Headers.Referer.ToString();
            context.Result = new RedirectResult(string.IsNullOrEmpty(referer) ? "/" : referer);
        }
        context.ExceptionHandled = true;
    }
}

