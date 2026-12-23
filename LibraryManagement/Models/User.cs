namespace LibraryManagement.Models;

/// <summary>Tài khoản (bảng users). Password là BCrypt hash.</summary>
public class User
{
    public long Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? Phone { get; set; }

    /// <summary>Đường dẫn ảnh đại diện (ví dụ: /uploads/avatars/xxx.jpg)</summary>
    public string? AvatarUrl { get; set; }

    public Role Role { get; set; }

    /// <summary>false = tài khoản bị khóa, không đăng nhập được</summary>
    public bool Enabled { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
