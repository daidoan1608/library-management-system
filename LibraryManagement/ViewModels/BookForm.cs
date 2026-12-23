using System.ComponentModel.DataAnnotations;

namespace LibraryManagement.ViewModels;

public class BookForm
{
    public long? Id { get; set; }

    [Required(ErrorMessage = "Tên sách không được để trống")]
    [StringLength(200, ErrorMessage = "Tên sách tối đa 200 ký tự")]
    public string? Title { get; set; }

    [Required(ErrorMessage = "Tác giả không được để trống")]
    [StringLength(100, ErrorMessage = "Tên tác giả tối đa 100 ký tự")]
    public string? Author { get; set; }

    [StringLength(100, ErrorMessage = "Nhà xuất bản tối đa 100 ký tự")]
    public string? Publisher { get; set; }

    [Range(1000, 2100, ErrorMessage = "Năm xuất bản không hợp lệ")]
    public int? PublishYear { get; set; }

    [StringLength(30, ErrorMessage = "Mã ISBN tối đa 30 ký tự")]
    public string? Isbn { get; set; }

    [StringLength(50, ErrorMessage = "Vị trí kệ tối đa 50 ký tự")]
    public string? ShelfLocation { get; set; }

    [StringLength(1000, ErrorMessage = "Mô tả tối đa 1000 ký tự")]
    public string? Description { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập tổng số lượng")]
    [Range(1, 10000, ErrorMessage = "Tổng số lượng phải từ 1 đến 10000")]
    public int? TotalQuantity { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn thể loại")]
    public long? CategoryId { get; set; }

    /// <summary>Chỉ để hiển thị khi sửa: số cuốn đang được mượn</summary>
    public int BorrowedQuantity { get; set; }
}
