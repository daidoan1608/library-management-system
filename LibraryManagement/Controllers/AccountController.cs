using LibraryManagement.Infrastructure;
using LibraryManagement.Models;
using LibraryManagement.Services;
using LibraryManagement.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace LibraryManagement.Controllers;

/// <summary>Port của AuthController + LoginSuccessHandler/LoginFailureHandler: /login, /register, /logout, /admin/login.</summary>
public class AccountController : Controller
{
    private readonly IAuthService _auth;
    private readonly IUserService _userService;

    public AccountController(IAuthService auth, IUserService userService)
    {
        _auth = auth;
        _userService = userService;
    }

    [HttpGet("/login")]
    public IActionResult Login()
    {
        var home = _auth.GetHomeUrl(User);
        if (home != null) return Redirect(home);
        return View("Login");
    }

    /// <summary>Thành công: redirect theo vai trò. Sai thông tin: /login?error. Tài khoản khóa: /login?locked.</summary>
    [HttpPost("/login")]
    public async Task<IActionResult> LoginPost(LoginForm form)
    {
        var target = await _auth.LoginAsync(HttpContext, form.Username, form.Password);
        return Redirect(target);
    }

    [HttpPost("/logout")]
    public async Task<IActionResult> Logout()
    {
        await _auth.SignOutAsync(HttpContext);
        return Redirect("/login?logout");
    }

    [HttpGet("/admin/login")]
    public IActionResult AdminLogin() => Redirect("/login");

    [HttpGet("/register")]
    public IActionResult Register()
    {
        var home = _auth.GetHomeUrl(User);
        if (home != null) return Redirect(home);
        return View("Register", new RegisterForm());
    }

    [HttpPost("/register")]
    public IActionResult RegisterPost(RegisterForm form)
    {
        if (!ModelState.TryGetValue(nameof(RegisterForm.Username), out var u) || u.Errors.Count == 0)
        {
            if (!string.IsNullOrEmpty(form.Username) && _userService.UsernameExists(form.Username))
                ModelState.AddModelError(nameof(RegisterForm.Username), "Tên đăng nhập đã tồn tại, vui lòng chọn tên khác");
        }
        if (form.Password != null && form.Password != form.ConfirmPassword)
            ModelState.AddModelError(nameof(RegisterForm.ConfirmPassword), "Mật khẩu nhập lại không khớp");
        if (!ModelState.IsValid) return View("Register", form);

        try
        {
            _userService.Create(form, Role.USER);   // đăng ký công khai luôn là USER
        }
        catch (BusinessException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            return View("Register", form);
        }
        TempData["successMessage"] = "Đăng ký thành công! Vui lòng đăng nhập.";
        return Redirect("/login");
    }
}
