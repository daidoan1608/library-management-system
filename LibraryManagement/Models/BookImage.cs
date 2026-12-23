namespace LibraryManagement.Models;

/// <summary>Ảnh của sách (bảng book_images).</summary>
public class BookImage
{
    public long Id { get; set; }
    public long BookId { get; set; }
    public Book Book { get; set; } = null!;
    public string ImageUrl { get; set; } = string.Empty;
    public bool IsCover { get; set; }
    public int DisplayOrder { get; set; }
}
