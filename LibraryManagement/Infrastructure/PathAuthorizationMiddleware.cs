using Microsoft.AspNetCore.Authentication;

namespace LibraryManagement.Infrastructure;

/// <summary>
/// Tương đương SecurityConfig.authorizeHttpRequests của Java. Đặt sau UseAuthentication():
///  - permitAll : /, /books/**, /login, /admin/login, /register, /api/auth/**, /403, /error, /css|js|images|uploads/**, /favicon.ico
///  - /admin/**           : ADMIN
///  - /manage/**          : LIBRARIAN hoặc ADMIN
///  - /borrows/**, /profile/**, /api/cart/** : USER
///  - còn lại             : phải đăng nhập
/// Chưa đăng nhập -> Challenge (redirect /login; /api/* trả 401). Sai vai trò -> Forbid (redirect /403; /api/* trả 403).
/// </summary>
public class PathAuthorizationMiddleware
{
    private static readonly string[] PermitAll =
    {
        "/books", "/login", "/admin/login", "/register", "/api/auth", "/403", "/404", "/error",
        "/css", "/js", "/images", "/lib", "/uploads", "/favicon.ico"
    };

    private readonly RequestDelegate _next;
    public PathAuthorizationMiddleware(RequestDelegate next) { _next = next; }

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? "/";
        if (path.Length > 1) path = path.TrimEnd('/');
        var user = context.User;
        var authenticated = user.Identity?.IsAuthenticated == true;

        if (path == "/" || PermitAll.Any(p => Matches(path, p)))
        {
            await _next(context);
            return;
        }

        bool allowed;
        if (Matches(path, "/admin")) allowed = user.IsInRole("ADMIN");
        else if (Matches(path, "/manage")) allowed = user.IsInRole("ADMIN") || user.IsInRole("LIBRARIAN");
        else if (Matches(path, "/borrows") || Matches(path, "/profile") || Matches(path, "/api/cart")) allowed = user.IsInRole("USER");
        else allowed = authenticated;

        if (allowed)
        {
            await _next(context);
            return;
        }

        if (!authenticated) await context.ChallengeAsync();
        else await context.ForbidAsync();
    }

    private static bool Matches(string path, string prefix) =>
        path.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase);
}

