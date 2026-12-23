using LibraryManagement.Infrastructure;
using LibraryManagement.Models;
using LibraryManagement.Services;
using LibraryManagement.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace LibraryManagement.ViewModels
{
    public class ManageCategoryListViewModel
    {
        public List<Category> Categories { get; init; } = new();
        public Dictionary<long, long> BookCounts { get; init; } = new();
    }
}

namespace LibraryManagement.Controllers
{
    /// <summary>Port của com.library.controller.manage.ManageCategoryController (/manage/categories).</summary>
    public class ManageCategoryController : Controller
    {
        private readonly ICategoryService _categoryService;

        public ManageCategoryController(ICategoryService categoryService)
        {
            _categoryService = categoryService;
        }

        [HttpGet("/manage/categories")]
        public IActionResult List()
        {
            var categories = _categoryService.FindAll();
            var bookCounts = new Dictionary<long, long>();
            foreach (var c in categories)
            {
                bookCounts[c.Id] = _categoryService.CountBooks(c.Id);
            }

            var vm = new ManageCategoryListViewModel
            {
                Categories = categories,
                BookCounts = bookCounts
            };
            return View("~/Views/Manage/Categories/List.cshtml", vm);
        }

        [HttpGet("/manage/categories/new")]
        public IActionResult CreateForm()
        {
            return View("~/Views/Manage/Categories/Form.cshtml", new Category());
        }

        [HttpGet("/manage/categories/{id}/edit")]
        public IActionResult EditForm(long id)
        {
            return View("~/Views/Manage/Categories/Form.cshtml", _categoryService.GetById(id));
        }

        [HttpPost("/manage/categories/save")]
        public IActionResult Save(Category category)
        {
            if (Request.HasFormContentType && string.IsNullOrWhiteSpace(Request.Form[nameof(Category.Id)]))
            {
                ModelState.Remove(nameof(Category.Id));
                category.Id = 0;
            }

            if (!ModelState.IsValid)
            {
                return View("~/Views/Manage/Categories/Form.cshtml", category);
            }

            var isNew = category.Id == 0;
            try
            {
                _categoryService.Save(category);
            }
            catch (BusinessException ex)
            {
                ModelState.AddModelError(nameof(Category.Name), ex.Message);
                return View("~/Views/Manage/Categories/Form.cshtml", category);
            }

            TempData["successMessage"] = (isNew ? "Đã thêm" : "Đã cập nhật") + " thể loại \"" + category.Name.Trim() + "\"";
            return Redirect("/manage/categories");
        }

        [HttpPost("/manage/categories/{id}/delete")]
        public IActionResult Delete(long id)
        {
            try
            {
                _categoryService.Delete(id);
                TempData["successMessage"] = "Đã xóa thể loại";
            }
            catch (BusinessException ex)
            {
                TempData["errorMessage"] = ex.Message;
            }
            return Redirect("/manage/categories");
        }
    }
}
