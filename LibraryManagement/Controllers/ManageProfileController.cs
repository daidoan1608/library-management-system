using LibraryManagement.Infrastructure;
using LibraryManagement.Models;
using LibraryManagement.Services;
using LibraryManagement.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace LibraryManagement.Controllers
{
    /// <summary>Hồ sơ cá nhân riêng của Admin và Thủ thư (tách khỏi /profile của Độc giả).</summary>
    public class ManageProfileController : Controller
    {
        private readonly IUserService _userService;

        public ManageProfileController(IUserService userService)
        {
            _userService = userService;
        }

        [HttpGet("/manage/profile")]
        public IActionResult Profile()
        {
            var user = _userService.GetByUsername(User.Identity!.Name!);
            var vm = new ManageProfileViewModel
            {
                Account = user,
                Form = new ProfileForm
                {
                    FullName = user.FullName,
                    Phone = user.Phone
                },
                PasswordForm = new ChangePasswordForm()
            };
            return View("~/Views/Manage/Profile.cshtml", vm);
        }

        [HttpPost("/manage/profile")]
        public IActionResult Update(ProfileForm form, IFormFile? avatarFile)
        {
            var username = User.Identity!.Name!;
            if (!ModelState.IsValid)
            {
                var vm = new ManageProfileViewModel
                {
                    Account = _userService.GetByUsername(username),
                    Form = form,
                    PasswordForm = new ChangePasswordForm()
                };
                return View("~/Views/Manage/Profile.cshtml", vm);
            }

            try
            {
                _userService.UpdateProfile(username, form, avatarFile);
                TempData["successMessage"] = "Cập nhật hồ sơ thành công";
            }
            catch (BusinessException ex)
            {
                TempData["errorMessage"] = ex.Message;
            }
            return Redirect("/manage/profile");
        }

        [HttpPost("/manage/profile/password")]
        public IActionResult ChangePassword(ChangePasswordForm passwordForm)
        {
            var username = User.Identity!.Name!;
            if (!ModelState.IsValid)
            {
                var user = _userService.GetByUsername(username);
                var vm = new ManageProfileViewModel
                {
                    Account = user,
                    Form = new ProfileForm
                    {
                        FullName = user.FullName,
                        Phone = user.Phone
                    },
                    PasswordForm = passwordForm
                };
                return View("~/Views/Manage/Profile.cshtml", vm);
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
            return Redirect("/manage/profile");
        }
    }
}

namespace LibraryManagement.ViewModels
{
    using LibraryManagement.Models;

    public class ManageProfileViewModel
    {
        public User Account { get; set; } = null!;
        public ProfileForm Form { get; set; } = new();
        public ChangePasswordForm PasswordForm { get; set; } = new();
    }
}
