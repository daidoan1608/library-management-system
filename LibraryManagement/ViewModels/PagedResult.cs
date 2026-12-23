namespace LibraryManagement.ViewModels;

/// <summary>Tương đương Spring Data Page&lt;T&gt;. Page là chỉ số 0-based (giống Spring: page.number).</summary>
public class PagedResult<T>
{
    public IReadOnlyList<T> Content { get; }
    /// <summary>Trang hiện tại, bắt đầu từ 0</summary>
    public int Number { get; }
    public int Size { get; }
    public long TotalElements { get; }

    public PagedResult(IReadOnlyList<T> content, int number, int size, long totalElements)
    {
        Content = content;
        Number = number;
        Size = size;
        TotalElements = totalElements;
    }

    public int TotalPages => Size <= 0 ? 0 : (int)Math.Ceiling(TotalElements / (double)Size);
    public bool HasContent => Content.Count > 0;
    public bool IsFirst => Number == 0;
    public bool IsLast => Number >= TotalPages - 1;
    public bool HasNext => Number + 1 < TotalPages;
    public bool HasPrevious => Number > 0;
    public int NumberOfElements => Content.Count;
}
