using LibraryManagement.Infrastructure;
using LibraryManagement.Models;
using LibraryManagement.Services;
using LibraryManagement.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace LibraryManagement.Controllers;

/// <summary>Port của AdminUserController: quản lý tài khoản &amp; tạo nhanh Thủ thư (/admin/users).</summary>
public class AdminUserController : Controller
{
    private readonly IUserService _userService;

    public AdminUserController(IUserService userService)
    {
        _userService = userService;
    }

    [HttpGet("/admin/users")]
    public IActionResult List(Role? role)
    {
        FillListModel(role, openCreateForm: false);
        return View("~/Views/Admin/Users.cshtml", new RegisterForm());
    }

    /// <summary>Form tạo nhanh tài khoản Thủ thư (hỗ trợ chọn avatar).</summary>
    [HttpPost("/admin/users/librarians")]
    public IActionResult CreateLibrarian(RegisterForm form, IFormFile? avatarFile)
    {
        if (!ModelState.TryGetValue(nameof(RegisterForm.Username), out var u) || u.Errors.Count == 0)
        {
            if (!string.IsNullOrEmpty(form.Username) && _userService.UsernameExists(form.Username))
                ModelState.AddModelError(nameof(RegisterForm.Username), "Tên đăng nhập đã tồn tại");
        }
        if (form.Password != null && form.Password != form.ConfirmPassword)
        {
            ModelState.AddModelError(nameof(RegisterForm.ConfirmPassword), "Mật khẩu nhập lại không khớp");
        }
        if (!ModelState.IsValid)
        {
            FillListModel(null, openCreateForm: true);
            return View("~/Views/Admin/Users.cshtml", form);
        }

        try
        {
            var created = _userService.Create(form, Role.LIBRARIAN, avatarFile);
            TempData["successMessage"] = $"Đã tạo tài khoản Thủ thư \"{created.Username}\"";
        }
        catch (BusinessException ex)
        {
            TempData["errorMessage"] = ex.Message;
            return Redirect("/admin/users");
        }
        return Redirect("/admin/users?role=LIBRARIAN");
    }

    /// <summary>Admin cập nhật ảnh đại diện cho tài khoản.</summary>
    [HttpPost("/admin/users/{id}/avatar")]
    public IActionResult UpdateAvatar(long id, IFormFile? avatarFile, Role? role)
    {
        try
        {
            var updated = _userService.UpdateAvatar(id, avatarFile);
            TempData["successMessage"] = $"Đã cập nhật ảnh đại diện cho \"{updated.Username}\"";
        }
        catch (BusinessException ex)
        {
            TempData["errorMessage"] = ex.Message;
        }
        return Redirect("/admin/users" + (role.HasValue ? "?role=" + role.Value : ""));
    }

    [HttpPost("/admin/users/{id}/toggle-lock")]
    public IActionResult ToggleLock(long id, Role? role)
    {
        try
        {
            var currentUsername = User.Identity?.Name ?? string.Empty;
            var user = _userService.ToggleLock(id, currentUsername);
            TempData["successMessage"] = $"{(user.Enabled ? "Đã mở khóa" : "Đã khóa")} tài khoản \"{user.Username}\"";
        }
        catch (BusinessException ex)
        {
            TempData["errorMessage"] = ex.Message;
        }
        return Redirect("/admin/users" + (role.HasValue ? "?role=" + role.Value : ""));
    }

    private void FillListModel(Role? role, bool openCreateForm)
    {
        ViewBag.Users = _userService.FindAll(role);
        ViewBag.Roles = Enum.GetValues<Role>();
        ViewBag.SelectedRole = role;
        ViewBag.OpenCreateForm = openCreateForm;
    }
}
