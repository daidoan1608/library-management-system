using System.ComponentModel.DataAnnotations;

namespace LibraryManagement.ViewModels;

public class ChangePasswordForm
{
    [Required(ErrorMessage = "Vui lòng nhập mật khẩu hiện tại")]
    public string? CurrentPassword { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập mật khẩu mới")]
    [StringLength(100, MinimumLength = 6, ErrorMessage = "Mật khẩu mới tối thiểu 6 ký tự")]
    public string? NewPassword { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập lại mật khẩu mới")]
    public string? ConfirmNewPassword { get; set; }
}
