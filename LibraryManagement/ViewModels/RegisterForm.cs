using System.ComponentModel.DataAnnotations;

namespace LibraryManagement.ViewModels;

/// <summary>Dùng cho form Đăng ký (USER) và form Admin tạo Thủ thư (LIBRARIAN)</summary>
public class RegisterForm
{
    [Required(ErrorMessage = "Tên đăng nhập không được để trống")]
    [StringLength(50, MinimumLength = 4, ErrorMessage = "Tên đăng nhập từ 4 đến 50 ký tự")]
    [RegularExpression(@"^[a-zA-Z0-9_.]*$", ErrorMessage = "Tên đăng nhập chỉ gồm chữ không dấu, số, dấu _ hoặc .")]
    public string? Username { get; set; }

    [Required(ErrorMessage = "Mật khẩu không được để trống")]
    [StringLength(100, MinimumLength = 6, ErrorMessage = "Mật khẩu tối thiểu 6 ký tự")]
    public string? Password { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập lại mật khẩu")]
    public string? ConfirmPassword { get; set; }

    [Required(ErrorMessage = "Họ tên không được để trống")]
    [StringLength(100, ErrorMessage = "Họ tên tối đa 100 ký tự")]
    public string? FullName { get; set; }

    [RegularExpression(@"^$|^0\d{9,10}$", ErrorMessage = "Số điện thoại phải bắt đầu bằng 0 và có 10-11 chữ số")]
    public string? Phone { get; set; }
}
