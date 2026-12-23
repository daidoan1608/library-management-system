namespace LibraryManagement.Infrastructure;

/// <summary>Lỗi nghiệp vụ - message tiếng Việt sẽ hiển thị trực tiếp cho người dùng (tương đương BusinessException của Java).</summary>
public class BusinessException : Exception
{
    public BusinessException(string message) : base(message) { }
}
