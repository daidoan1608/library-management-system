using System.ComponentModel.DataAnnotations;

namespace LibraryManagement.ViewModels;

public class ProfileForm
{
    [Required(ErrorMessage = "Họ tên không được để trống")]
    [StringLength(100, ErrorMessage = "Họ tên tối đa 100 ký tự")]
    public string? FullName { get; set; }

    [RegularExpression(@"^$|^0\d{9,10}$", ErrorMessage = "Số điện thoại phải bắt đầu bằng 0 và có 10-11 chữ số")]
    public string? Phone { get; set; }
}
