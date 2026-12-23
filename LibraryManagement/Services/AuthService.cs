using System.Security.Claims;
using LibraryManagement.Data;
using LibraryManagement.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;

namespace LibraryManagement.Services;

public enum LoginResult
{
    Success,
    /// <summary>Sai tên đăng nhập hoặc mật khẩu -> /login?error</summary>
    InvalidCredentials,
    /// <summary>Tài khoản bị khóa (enabled = false) -> /login?locked</summary>
    Locked
}

public interface IAuthService
{
    /// <summary>Kiểm tra thông tin đăng nhập (giống Spring: tài khoản khóa được phát hiện trước khi so mật khẩu).</summary>
    (LoginResult Result, User? User) ValidateCredentials(string? username, string? password);

    /// <summary>Phát cookie đăng nhập (claims: NameIdentifier=Id, Name=Username, Role, FullName).</summary>
    Task SignInAsync(HttpContext httpContext, User user);

    Task SignOutAsync(HttpContext httpContext);

    /// <summary>ADMIN -> /admin/dashboard, LIBRARIAN -> /manage/borrows, còn lại "/".</summary>
    string GetHomeUrl(Role role);

    /// <summary>Trang chủ theo principal hiện tại, null nếu chưa đăng nhập.</summary>
    string? GetHomeUrl(ClaimsPrincipal principal);

    /// <summary>Xử lý toàn bộ đăng nhập: trả URL redirect (/admin/dashboard, /manage/borrows, /, /login?error, /login?locked).</summary>
    Task<string> LoginAsync(HttpContext httpContext, string? username, string? password);
}

public class AuthService : IAuthService
{
    private readonly AppDbContext _db;
    private readonly IPasswordEncoder _encoder;

    public AuthService(AppDbContext db, IPasswordEncoder encoder)
    {
        _db = db;
        _encoder = encoder;
    }

    public (LoginResult Result, User? User) ValidateCredentials(string? username, string? password)
    {
        var clean = (username ?? "").Trim();
        var user = _db.Users.FirstOrDefault(u => u.Username == clean);
        if (user == null) return (LoginResult.InvalidCredentials, null);
        if (!user.Enabled) return (LoginResult.Locked, user);
        if (!_encoder.Matches(password ?? "", user.Password)) return (LoginResult.InvalidCredentials, null);
        return (LoginResult.Success, user);
    }

    public Task SignInAsync(HttpContext httpContext, User user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Username),
            new(ClaimTypes.Role, user.Role.ToString()),
            new("FullName", user.FullName)
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        return httpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = false });
    }

    public Task SignOutAsync(HttpContext httpContext) =>
        httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

    public string GetHomeUrl(Role role) => role switch
    {
        Role.ADMIN => "/admin/dashboard",
        Role.LIBRARIAN => "/manage/borrows",
        _ => "/"
    };

    public string? GetHomeUrl(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true) return null;
        if (principal.IsInRole(nameof(Role.ADMIN))) return GetHomeUrl(Role.ADMIN);
        if (principal.IsInRole(nameof(Role.LIBRARIAN))) return GetHomeUrl(Role.LIBRARIAN);
        return "/";
    }

    public async Task<string> LoginAsync(HttpContext httpContext, string? username, string? password)
    {
        var (result, user) = ValidateCredentials(username, password);
        switch (result)
        {
            case LoginResult.Locked: return "/login?locked";
            case LoginResult.InvalidCredentials: return "/login?error";
        }
        await SignInAsync(httpContext, user!);
        return GetHomeUrl(user!.Role);
    }
}
