using LibraryManagement.Infrastructure;
using LibraryManagement.Models;
using LibraryManagement.Services;
using LibraryManagement.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace LibraryManagement.Controllers;

/// <summary>Thông tin cá nhân, cập nhật ảnh đại diện và đổi mật khẩu của độc giả.</summary>
public class ProfileController : Controller
{
    private readonly IUserService _userService;

    public ProfileController(IUserService userService)
    {
        _userService = userService;
    }

    [HttpGet("/profile")]
    public IActionResult Index()
    {
        var user = _userService.GetByUsername(User.Identity!.Name!);
        var vm = new IndexViewModel
        {
            Account = user,
            Form = new ProfileForm
            {
                FullName = user.FullName,
                Phone = user.Phone
            },
            PasswordForm = new ChangePasswordForm()
        };
        return View("~/Views/Profile/Index.cshtml", vm);
    }

    [HttpPost("/profile")]
    public IActionResult Update(ProfileForm form, IFormFile? avatarFile)
    {
        var username = User.Identity!.Name!;
        if (!ModelState.IsValid)
        {
            var vm = new IndexViewModel
            {
                Account = _userService.GetByUsername(username),
                Form = form,
                PasswordForm = new ChangePasswordForm()
            };
            return View("~/Views/Profile/Index.cshtml", vm);
        }

        try
        {
            _userService.UpdateProfile(username, form, avatarFile);
            TempData["successMessage"] = "Cập nhật thông tin cá nhân thành công";
        }
        catch (BusinessException ex)
        {
            TempData["errorMessage"] = ex.Message;
        }
        return Redirect("/profile");
    }

    [HttpPost("/profile/password")]
    public IActionResult ChangePassword(ChangePasswordForm passwordForm)
    {
        var username = User.Identity!.Name!;
        if (!ModelState.IsValid)
        {
            var user = _userService.GetByUsername(username);
            var vm = new IndexViewModel
            {
                Account = user,
                Form = new ProfileForm
                {
                    FullName = user.FullName,
                    Phone = user.Phone
                },
                PasswordForm = passwordForm
            };
            return View("~/Views/Profile/Index.cshtml", vm);
        }

        try
        {
            _userService.ChangePassword(username, passwordForm);
            TempData["successMessage"] = "Đổi mật khẩu thành công";
        }
        catch (BusinessException ex)
        {
            TempData["errorMessage"] = ex.Message;
        }
        return Redirect("/profile");
    }

    public class IndexViewModel
    {
        public User Account { get; init; } = null!;
        public ProfileForm Form { get; init; } = new();
        public ChangePasswordForm PasswordForm { get; init; } = new();
    }
}
