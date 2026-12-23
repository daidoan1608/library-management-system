using LibraryManagement.Data;
using LibraryManagement.Infrastructure;
using LibraryManagement.Models;
using LibraryManagement.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace LibraryManagement.Services;

public interface IBookService
{
    /// <summary>Tìm theo tên/tác giả/ISBN + thể loại. page 0-based.</summary>
    PagedResult<Book> Search(string? keyword, long? categoryId, int page, int size);

    /// <summary>sort: "newest" (mặc định, Id DESC), "title" (A-Z), "popular" (tổng lượt mượn giảm dần).</summary>
    PagedResult<Book> Search(string? keyword, long? categoryId, bool availableOnly, string? sort, int page, int size);

    /// <summary>Lấy sách (kèm Category + Images). Throw BusinessException("Không tìm thấy sách").</summary>
    Book GetById(long id);
    List<BookImage> GetImages(long bookId);
    BookForm ToForm(Book book);
    Book Create(BookForm form, IEnumerable<IFormFile>? imageFiles);
    Book Update(long id, BookForm form, IEnumerable<IFormFile>? imageFiles);
    void SetCoverImage(long bookId, long imageId);
    void DeleteImage(long bookId, long imageId);
    void Delete(long id);
}

public class BookService : IBookService
{
    private readonly AppDbContext _db;
    private readonly ICategoryService _categoryService;
    private readonly IFileStorageService _fileStorage;

    public BookService(AppDbContext db, ICategoryService categoryService, IFileStorageService fileStorage)
    {
        _db = db;
        _categoryService = categoryService;
        _fileStorage = fileStorage;
    }

    public PagedResult<Book> Search(string? keyword, long? categoryId, int page, int size) =>
        Search(keyword, categoryId, false, "newest", page, size);

    public PagedResult<Book> Search(string? keyword, long? categoryId, bool availableOnly, string? sort, int page, int size)
    {
        var kw = (keyword ?? "").Trim();
        var safePage = Math.Max(page, 0);

        IQueryable<Book> q = _db.Books.AsNoTracking();
        if (kw.Length > 0)
            q = q.Where(b => b.Title.Contains(kw) || b.Author.Contains(kw) || (b.Isbn != null && b.Isbn.Contains(kw)));
        if (categoryId.HasValue) q = q.Where(b => b.CategoryId == categoryId.Value);
        if (availableOnly) q = q.Where(b => b.AvailableQuantity > 0);

        var total = q.LongCount();

        IOrderedQueryable<Book> ordered = sort switch
        {
            "popular" => q.OrderByDescending(b => _db.BorrowItems.Where(i => i.BookId == b.Id).Sum(i => (int?)i.Quantity) ?? 0)
                          .ThenByDescending(b => b.Id),
            "title" => q.OrderBy(b => b.Title),
            _ => q.OrderByDescending(b => b.Id)
        };

        var items = ordered.Include(b => b.Category).Include(b => b.Images)
            .Skip(safePage * size).Take(size).ToList();
        return new PagedResult<Book>(items, safePage, size, total);
    }

    public Book GetById(long id) =>
        _db.Books.Include(b => b.Category).Include(b => b.Images).FirstOrDefault(b => b.Id == id)
        ?? throw new BusinessException("Không tìm thấy sách");

    public List<BookImage> GetImages(long bookId) =>
        _db.BookImages.AsNoTracking().Where(i => i.BookId == bookId)
            .OrderByDescending(i => i.IsCover).ThenBy(i => i.DisplayOrder).ThenBy(i => i.Id).ToList();

    public BookForm ToForm(Book book) => new()
    {
        Id = book.Id,
        Title = book.Title,
        Author = book.Author,
        Publisher = book.Publisher,
        PublishYear = book.PublishYear,
        Isbn = book.Isbn,
        ShelfLocation = book.ShelfLocation,
        Description = book.Description,
        TotalQuantity = book.TotalQuantity,
        CategoryId = book.CategoryId,
        BorrowedQuantity = book.BorrowedQuantity
    };

    public Book Create(BookForm form, IEnumerable<IFormFile>? imageFiles)
    {
        using var tx = _db.Database.BeginTransaction();
        var book = new Book();
        ApplyInfo(book, form);
        book.TotalQuantity = form.TotalQuantity ?? 0;
        book.AvailableQuantity = form.TotalQuantity ?? 0;
        _db.Books.Add(book);
        _db.SaveChanges();
        AddImages(book, imageFiles);
        _db.SaveChanges();
        tx.Commit();
        return book;
    }

    /// <summary>availableQuantity mới = total mới - số cuốn đang được mượn.</summary>
    public Book Update(long id, BookForm form, IEnumerable<IFormFile>? imageFiles)
    {
        using var tx = _db.Database.BeginTransaction();
        var book = GetById(id);
        var borrowed = book.BorrowedQuantity;
        var total = form.TotalQuantity ?? 0;
        if (total < borrowed)
            throw new BusinessException($"Tổng số lượng không được nhỏ hơn số cuốn đang cho mượn ({borrowed})");
        ApplyInfo(book, form);
        book.TotalQuantity = total;
        book.AvailableQuantity = total - borrowed;
        AddImages(book, imageFiles);
        _db.SaveChanges();
        tx.Commit();
        return book;
    }

    public void SetCoverImage(long bookId, long imageId)
    {
        var images = _db.BookImages.Where(i => i.BookId == bookId).ToList();
        var found = false;
        foreach (var img in images)
        {
            var isTarget = img.Id == imageId;
            img.IsCover = isTarget;
            if (isTarget) found = true;
        }
        if (!found) throw new BusinessException("Không tìm thấy ảnh của sách này");
        _db.SaveChanges();
    }

    public void DeleteImage(long bookId, long imageId)
    {
        var target = _db.BookImages.FirstOrDefault(i => i.Id == imageId && i.BookId == bookId)
                     ?? throw new BusinessException("Không tìm thấy ảnh cần xóa");
        var wasCover = target.IsCover;
        var url = target.ImageUrl;
        _db.BookImages.Remove(target);
        _db.SaveChanges();
        _fileStorage.DeleteQuietly(url);

        if (wasCover)
        {
            var first = _db.BookImages.Where(i => i.BookId == bookId)
                .OrderByDescending(i => i.IsCover).ThenBy(i => i.DisplayOrder).ThenBy(i => i.Id).FirstOrDefault();
            if (first != null)
            {
                first.IsCover = true;
                _db.SaveChanges();
            }
        }
    }

    public void Delete(long id)
    {
        var book = GetById(id);
        if (_db.BorrowItems.Any(i => i.BookId == id))
            throw new BusinessException($"Không thể xóa sách \"{book.Title}\" vì đã có lịch sử mượn trả. Hãy giảm số lượng thay vì xóa.");
        var urls = book.Images.Select(i => i.ImageUrl).ToList();
        _db.Books.Remove(book);
        _db.SaveChanges();
        urls.ForEach(_fileStorage.DeleteQuietly);
    }

    private void AddImages(Book book, IEnumerable<IFormFile>? imageFiles)
    {
        if (imageFiles == null) return;
        var files = imageFiles.Where(f => f != null && f.Length > 0).ToList();
        if (files.Count == 0) return;

        var existing = _db.BookImages.Where(i => i.BookId == book.Id).ToList();
        var hasCover = existing.Any(i => i.IsCover);
        var order = existing.Count;
        var storedUrls = new List<string>();
        try
        {
            foreach (var file in files)
            {
                var url = _fileStorage.StoreImage(file, "books");
                if (url == null) continue;
                storedUrls.Add(url);
                var img = new BookImage { Book = book, ImageUrl = url, IsCover = !hasCover, DisplayOrder = order++ };
                hasCover = true;
                _db.BookImages.Add(img);
            }
        }
        catch (Exception)
        {
            // Dọn file đã lưu nếu có file lỗi trong cùng lần tải
            storedUrls.ForEach(_fileStorage.DeleteQuietly);
            throw;
        }
    }

    private void ApplyInfo(Book book, BookForm form)
    {
        var category = _categoryService.GetById(form.CategoryId ?? 0);
        book.Title = (form.Title ?? "").Trim();
        book.Author = (form.Author ?? "").Trim();
        book.Publisher = string.IsNullOrWhiteSpace(form.Publisher) ? null : form.Publisher.Trim();
        book.PublishYear = form.PublishYear;
        book.Isbn = string.IsNullOrWhiteSpace(form.Isbn) ? null : form.Isbn.Trim();
        book.ShelfLocation = string.IsNullOrWhiteSpace(form.ShelfLocation) ? null : form.ShelfLocation.Trim();
        book.Description = form.Description;
        book.Category = category;
        book.CategoryId = category.Id;
    }
}
