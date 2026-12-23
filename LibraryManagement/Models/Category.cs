using System.ComponentModel.DataAnnotations;

namespace LibraryManagement.Models;

/// <summary>Thể loại sách (bảng categories). Có thể dùng trực tiếp làm model cho form (như Java).</summary>
public class Category
{
    public long Id { get; set; }

    [Required(ErrorMessage = "Tên thể loại không được để trống")]
    [StringLength(100, ErrorMessage = "Tên thể loại tối đa 100 ký tự")]
    public string Name { get; set; } = string.Empty;

    [StringLength(255, ErrorMessage = "Mô tả tối đa 255 ký tự")]
    public string? Description { get; set; }
}
