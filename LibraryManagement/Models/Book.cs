namespace LibraryManagement.Models;

/// <summary>Sách (bảng books).</summary>
public class Book
{
    public long Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public string? Publisher { get; set; }
    public int? PublishYear { get; set; }
    public string? Isbn { get; set; }
    public string? ShelfLocation { get; set; }
    public string? Description { get; set; }
    public int TotalQuantity { get; set; }
    public int AvailableQuantity { get; set; }

    public long CategoryId { get; set; }
    public Category Category { get; set; } = null!;

    /// <summary>Ảnh sách. Nhớ Include(b =&gt; b.Images) khi cần CoverImageUrl.</summary>
    public List<BookImage> Images { get; set; } = new();

    /// <summary>Số cuốn đang được mượn (chưa trả)</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public int BorrowedQuantity => TotalQuantity - AvailableQuantity;

    /// <summary>Ảnh bìa (ưu tiên ảnh đánh dấu cover, nếu không thì ảnh đầu tiên); null nếu chưa có ảnh.</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public string? CoverImageUrl
    {
        get
        {
            if (Images == null || Images.Count == 0) return null;
            var ordered = Images.OrderByDescending(i => i.IsCover).ThenBy(i => i.DisplayOrder).ThenBy(i => i.Id).ToList();
            return (ordered.FirstOrDefault(i => i.IsCover) ?? ordered[0]).ImageUrl;
        }
    }

    /// <summary>Danh sách ảnh theo thứ tự: cover DESC, displayOrder ASC, id ASC (giống @OrderBy của Java).</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public IEnumerable<BookImage> OrderedImages =>
        (Images ?? new List<BookImage>()).OrderByDescending(i => i.IsCover).ThenBy(i => i.DisplayOrder).ThenBy(i => i.Id);
}
