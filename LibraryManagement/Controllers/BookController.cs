using LibraryManagement.Models;
using LibraryManagement.Services;
using LibraryManagement.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace LibraryManagement.Controllers;

/// <summary>Trang public: danh sách sách (tìm kiếm, lọc, phân trang) và chi tiết sách.</summary>
public class BookController : Controller
{
    private const int PAGE_SIZE = 8;

    private readonly IBookService _bookService;
    private readonly ICategoryService _categoryService;

    public BookController(IBookService bookService, ICategoryService categoryService)
    {
        _bookService = bookService;
        _categoryService = categoryService;
    }

    [HttpGet("/")]
    [HttpGet("/books")]
    public IActionResult Index(
        string? keyword = "",
        long? categoryId = null,
        bool availableOnly = false,
        string? sort = "newest",
        int page = 0)
    {
        var kw = keyword ?? "";
        var normalizedSort = string.IsNullOrWhiteSpace(sort) ? "newest" : sort;
        var books = _bookService.Search(kw, categoryId, availableOnly, normalizedSort, page, PAGE_SIZE);
        var vm = new IndexViewModel
        {
            Books = books,
            Categories = _categoryService.FindAll(),
            Keyword = kw,
            CategoryId = categoryId,
            AvailableOnly = availableOnly,
            Sort = normalizedSort
        };
        return View("~/Views/Book/Index.cshtml", vm);
    }

    [HttpGet("/books/{id:long}")]
    public IActionResult Detail(long id)
    {
        var today = DateTime.Today;
        var vm = new DetailViewModel
        {
            Book = _bookService.GetById(id),
            BookImages = _bookService.GetImages(id),
            MinDueDate = today.AddDays(1),
            MaxDueDate = today.AddDays(IBorrowService.MAX_BORROW_DAYS),
            DefaultDueDate = today.AddDays(14)
        };
        return View("~/Views/Book/Detail.cshtml", vm);
    }

    public class IndexViewModel
    {
        public PagedResult<Book> Books { get; init; } = null!;
        public List<Category> Categories { get; init; } = new();
        public string Keyword { get; init; } = "";
        public long? CategoryId { get; init; }
        public bool AvailableOnly { get; init; }
        public string Sort { get; init; } = "newest";
    }

    public class DetailViewModel
    {
        public Book Book { get; init; } = null!;
        public List<BookImage> BookImages { get; init; } = new();
        public DateTime MinDueDate { get; init; }
        public DateTime MaxDueDate { get; init; }
        public DateTime DefaultDueDate { get; init; }
    }
}
