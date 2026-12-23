using LibraryManagement.Data;
using LibraryManagement.Infrastructure;
using LibraryManagement.Models;
using Microsoft.EntityFrameworkCore;

namespace LibraryManagement.Services;

public interface ICategoryService
{
    /// <summary>Tất cả thể loại sắp xếp theo tên.</summary>
    List<Category> FindAll();
    /// <summary>Throw BusinessException("Không tìm thấy thể loại") nếu không có.</summary>
    Category GetById(long id);
    long CountBooks(long categoryId);
    /// <summary>Tạo mới (form.Id == 0) hoặc cập nhật; kiểm tra trùng tên không phân biệt hoa thường.</summary>
    Category Save(Category form);
    /// <summary>Chặn xóa nếu thể loại đang có sách.</summary>
    void Delete(long id);
}

public class CategoryService : ICategoryService
{
    private readonly AppDbContext _db;
    public CategoryService(AppDbContext db) { _db = db; }

    public List<Category> FindAll() => _db.Categories.AsNoTracking().OrderBy(c => c.Name).ToList();

    public Category GetById(long id) =>
        _db.Categories.Find(id) ?? throw new BusinessException("Không tìm thấy thể loại");

    public long CountBooks(long categoryId) => _db.Books.LongCount(b => b.CategoryId == categoryId);

    public Category Save(Category form)
    {
        var name = (form.Name ?? "").Trim();
        var lower = name.ToLower();
        var duplicated = form.Id == 0
            ? _db.Categories.Any(c => c.Name.ToLower() == lower)
            : _db.Categories.Any(c => c.Name.ToLower() == lower && c.Id != form.Id);
        if (duplicated) throw new BusinessException($"Thể loại \"{name}\" đã tồn tại");

        Category category;
        if (form.Id == 0)
        {
            category = new Category();
            _db.Categories.Add(category);
        }
        else category = GetById(form.Id);
        category.Name = name;
        category.Description = form.Description;
        _db.SaveChanges();
        return category;
    }

    public void Delete(long id)
    {
        var category = GetById(id);
        var bookCount = CountBooks(id);
        if (bookCount > 0)
            throw new BusinessException($"Không thể xóa thể loại \"{category.Name}\" vì đang có {bookCount} đầu sách thuộc thể loại này");
        _db.Categories.Remove(category);
        _db.SaveChanges();
    }
}
