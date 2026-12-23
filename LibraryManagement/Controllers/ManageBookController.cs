using LibraryManagement.Infrastructure;
using LibraryManagement.Models;
using LibraryManagement.Services;
using LibraryManagement.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace LibraryManagement.ViewModels
{
    public class ManageBookListViewModel
    {
        public PagedResult<Book> Books { get; init; } = null!;
        public List<Category> Categories { get; init; } = new();
        public string Keyword { get; init; } = string.Empty;
        public long? CategoryId { get; init; }
    }
}

namespace LibraryManagement.Controllers
{
    /// <summary>Port của com.library.controller.manage.ManageBookController (/manage/books).</summary>
    public class ManageBookController : Controller
    {
        private const int PAGE_SIZE = 10;

        private readonly IBookService _bookService;
        private readonly ICategoryService _categoryService;

        public ManageBookController(IBookService bookService, ICategoryService categoryService)
        {
            _bookService = bookService;
            _categoryService = categoryService;
        }

        [HttpGet("/manage/books")]
        public IActionResult List(string? keyword = null, long? categoryId = null, int page = 0)
        {
            var kw = keyword ?? string.Empty;
            var vm = new ManageBookListViewModel
            {
                Books = _bookService.Search(kw, categoryId, page, PAGE_SIZE),
                Categories = _categoryService.FindAll(),
                Keyword = kw,
                CategoryId = categoryId
            };
            return View("~/Views/Manage/Books/List.cshtml", vm);
        }

        [HttpGet("/manage/books/new")]
        public IActionResult CreateForm()
        {
            var form = new BookForm { TotalQuantity = 1 };
            ViewData["Categories"] = _categoryService.FindAll();
            ViewData["ExistingImages"] = new List<BookImage>();
            return View("~/Views/Manage/Books/Form.cshtml", form);
        }

        [HttpGet("/manage/books/{id}/edit")]
        public IActionResult EditForm(long id)
        {
            var book = _bookService.GetById(id);
            ViewData["Categories"] = _categoryService.FindAll();
            ViewData["ExistingImages"] = _bookService.GetImages(id);
            return View("~/Views/Manage/Books/Form.cshtml", _bookService.ToForm(book));
        }

        [HttpPost("/manage/books/save")]
        public IActionResult Save(BookForm form, List<IFormFile>? imageFiles = null)
        {
            if (Request.HasFormContentType && string.IsNullOrWhiteSpace(Request.Form[nameof(BookForm.BorrowedQuantity)]))
            {
                ModelState.Remove(nameof(BookForm.BorrowedQuantity));
            }

            if (!ModelState.IsValid)
            {
                ViewData["Categories"] = _categoryService.FindAll();
                ViewData["ExistingImages"] = form.Id.HasValue ? _bookService.GetImages(form.Id.Value) : new List<BookImage>();
                return View("~/Views/Manage/Books/Form.cshtml", form);
            }

            try
            {
                var isNew = !form.Id.HasValue;
                var saved = isNew
                    ? _bookService.Create(form, imageFiles)
                    : _bookService.Update(form.Id!.Value, form, imageFiles);
                TempData["successMessage"] = (isNew ? "Đã thêm sách \"" : "Đã cập nhật sách \"") + saved.Title + "\"";
            }
            catch (BusinessException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
                ViewData["Categories"] = _categoryService.FindAll();
                ViewData["ExistingImages"] = form.Id.HasValue ? _bookService.GetImages(form.Id.Value) : new List<BookImage>();
                return View("~/Views/Manage/Books/Form.cshtml", form);
            }

            return Redirect("/manage/books");
        }

        [HttpPost("/manage/books/{bookId}/images/{imageId}/cover")]
        public IActionResult SetCover(long bookId, long imageId)
        {
            try
            {
                _bookService.SetCoverImage(bookId, imageId);
                TempData["successMessage"] = "Đã đặt làm ảnh bìa";
            }
            catch (BusinessException ex)
            {
                TempData["errorMessage"] = ex.Message;
            }
            return Redirect($"/manage/books/{bookId}/edit");
        }

        [HttpPost("/manage/books/{bookId}/images/{imageId}/delete")]
        public IActionResult DeleteImage(long bookId, long imageId)
        {
            try
            {
                _bookService.DeleteImage(bookId, imageId);
                TempData["successMessage"] = "Đã xóa ảnh khỏi sách";
            }
            catch (BusinessException ex)
            {
                TempData["errorMessage"] = ex.Message;
            }
            return Redirect($"/manage/books/{bookId}/edit");
        }

        [HttpPost("/manage/books/{id}/delete")]
        public IActionResult Delete(long id)
        {
            try
            {
                _bookService.Delete(id);
                TempData["successMessage"] = "Đã xóa sách";
            }
            catch (BusinessException ex)
            {
                TempData["errorMessage"] = ex.Message;
            }
            return Redirect("/manage/books");
        }
    }
}
