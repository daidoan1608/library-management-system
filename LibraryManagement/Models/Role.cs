namespace LibraryManagement.Models;

/// <summary>Vai trò tài khoản. Lưu dạng chuỗi (USER/LIBRARIAN/ADMIN) trong DB.</summary>
public enum Role
{
    USER,
    LIBRARIAN,
    ADMIN
}

public static class RoleExtensions
{
    public static string Label(this Role role) => role switch
    {
        Role.USER => "Độc giả",
        Role.LIBRARIAN => "Thủ thư",
        Role.ADMIN => "Quản trị viên",
        _ => role.ToString()
    };
}
