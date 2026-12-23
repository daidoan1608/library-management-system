using System.Security.Claims;

namespace LibraryManagement.Infrastructure;

public static class ClaimsPrincipalExtensions
{
    /// <summary>Username đăng nhập (tương đương Principal.getName()). Null nếu chưa đăng nhập.</summary>
    public static string? GetUsername(this ClaimsPrincipal user) => user.Identity?.IsAuthenticated == true ? user.Identity.Name : null;

    public static long? GetUserId(this ClaimsPrincipal user) =>
        long.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public static bool IsAdmin(this ClaimsPrincipal user) => user.IsInRole("ADMIN");
    public static bool IsLibrarianOrAdmin(this ClaimsPrincipal user) => user.IsInRole("ADMIN") || user.IsInRole("LIBRARIAN");
}
