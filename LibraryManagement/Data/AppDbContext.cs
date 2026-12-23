using LibraryManagement.Models;
using Microsoft.EntityFrameworkCore;

namespace LibraryManagement.Data;

/// <summary>
/// EF Core context. Tên bảng/cột giữ nguyên snake_case như schema Java (books, book_images, borrow_items, ...).
/// Enum lưu chuỗi. Cột ngày dùng kiểu SQL "date". Cascade: chỉ Book->Images và BorrowRecord->Items; còn lại Restrict
/// (tránh lỗi "multiple cascade paths" của SQL Server).
/// </summary>
public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Book> Books => Set<Book>();
    public DbSet<BookImage> BookImages => Set<BookImage>();
    public DbSet<BorrowRecord> BorrowRecords => Set<BorrowRecord>();
    public DbSet<BorrowItem> BorrowItems => Set<BorrowItem>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>(e =>
        {
            e.ToTable("users");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Username).HasColumnName("username").HasMaxLength(50).IsRequired();
            e.HasIndex(x => x.Username).IsUnique();
            e.Property(x => x.Password).HasColumnName("password").HasMaxLength(255).IsRequired();
            e.Property(x => x.FullName).HasColumnName("full_name").HasMaxLength(100).IsRequired();
            e.Property(x => x.Phone).HasColumnName("phone").HasMaxLength(20);
            e.Property(x => x.AvatarUrl).HasColumnName("avatar_url").HasMaxLength(255);
            e.Property(x => x.Role).HasColumnName("role").HasMaxLength(20).HasConversion<string>().IsRequired();
            e.Property(x => x.Enabled).HasColumnName("enabled");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
        });

        b.Entity<Category>(e =>
        {
            e.ToTable("categories");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Name).HasColumnName("name").HasMaxLength(100).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Description).HasColumnName("description").HasMaxLength(255);
        });

        b.Entity<Book>(e =>
        {
            e.ToTable("books");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
            e.Property(x => x.Author).HasColumnName("author").HasMaxLength(100).IsRequired();
            e.Property(x => x.Publisher).HasColumnName("publisher").HasMaxLength(100);
            e.Property(x => x.PublishYear).HasColumnName("publish_year");
            e.Property(x => x.Isbn).HasColumnName("isbn").HasMaxLength(30);
            e.Property(x => x.ShelfLocation).HasColumnName("shelf_location").HasMaxLength(50);
            e.Property(x => x.Description).HasColumnName("description").HasMaxLength(1000);
            e.Property(x => x.TotalQuantity).HasColumnName("total_quantity");
            e.Property(x => x.AvailableQuantity).HasColumnName("available_quantity");
            e.Property(x => x.CategoryId).HasColumnName("category_id");
            e.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Images).WithOne(i => i.Book).HasForeignKey(i => i.BookId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<BookImage>(e =>
        {
            e.ToTable("book_images");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.BookId).HasColumnName("book_id");
            e.Property(x => x.ImageUrl).HasColumnName("image_url").HasMaxLength(255).IsRequired();
            e.Property(x => x.IsCover).HasColumnName("is_cover");
            e.Property(x => x.DisplayOrder).HasColumnName("display_order");
        });

        b.Entity<BorrowRecord>(e =>
        {
            e.ToTable("borrow_records");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.UserId).HasColumnName("user_id");
            e.Property(x => x.BorrowDate).HasColumnName("borrow_date").HasColumnType("date");
            e.Property(x => x.DueDate).HasColumnName("due_date").HasColumnType("date");
            e.Property(x => x.ReturnDate).HasColumnName("return_date").HasColumnType("date");
            e.Property(x => x.Status).HasColumnName("status").HasMaxLength(20).HasConversion<string>().IsRequired();
            e.Property(x => x.Note).HasColumnName("note").HasMaxLength(500);
            e.Property(x => x.FineAmount).HasColumnName("fine_amount");
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Items).WithOne(i => i.BorrowRecord).HasForeignKey(i => i.BorrowRecordId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<BorrowItem>(e =>
        {
            e.ToTable("borrow_items");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.BorrowRecordId).HasColumnName("borrow_record_id");
            e.Property(x => x.BookId).HasColumnName("book_id");
            e.Property(x => x.Quantity).HasColumnName("quantity");
            e.Property(x => x.Returned).HasColumnName("returned");
            e.Property(x => x.ReturnDate).HasColumnName("return_date").HasColumnType("date");
            e.HasOne(x => x.Book).WithMany().HasForeignKey(x => x.BookId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
