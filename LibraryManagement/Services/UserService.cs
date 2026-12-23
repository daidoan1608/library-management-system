using LibraryManagement.Data;
using LibraryManagement.Infrastructure;
using LibraryManagement.Models;
using LibraryManagement.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace LibraryManagement.Services;

public interface IUserService
{
    /// <summary>Throw BusinessException("Không tìm thấy tài khoản {username}").</summary>
    User GetByUsername(string username);
    /// <summary>Trả null nếu không có.</summary>
    User? FindByUsername(string username);
    bool UsernameExists(string username);
    /// <summary>role == null: tất cả; sắp xếp theo Id.</summary>
    List<User> FindAll(Role? role);
    User Create(RegisterForm form, Role role, IFormFile? avatarFile = null);
    void UpdateProfile(string username, ProfileForm form, IFormFile? avatarFile);
    User UpdateAvatar(long userId, IFormFile? avatarFile);
    void ChangePassword(string username, ChangePasswordForm form);
    /// <summary>Khóa / mở khóa. Không cho tự khóa chính mình.</summary>
    User ToggleLock(long userId, string currentUsername);
}

public class UserService : IUserService
{
    private readonly AppDbContext _db;
    private readonly IPasswordEncoder _encoder;
    private readonly IFileStorageService _fileStorage;

    public UserService(AppDbContext db, IPasswordEncoder encoder, IFileStorageService fileStorage)
    {
        _db = db;
        _encoder = encoder;
        _fileStorage = fileStorage;
    }

    public User GetByUsername(string username) =>
        FindByUsername(username) ?? throw new BusinessException("Không tìm thấy tài khoản " + username);

    public User? FindByUsername(string username) => _db.Users.FirstOrDefault(u => u.Username == username);

    public bool UsernameExists(string username)
    {
        var clean = (username ?? "").Trim();
        return _db.Users.Any(u => u.Username == clean);
    }

    public List<User> FindAll(Role? role)
    {
        var q = _db.Users.AsNoTracking();
        if (role.HasValue) q = q.Where(u => u.Role == role.Value);
        return q.OrderBy(u => u.Id).ToList();
    }

    public User Create(RegisterForm form, Role role, IFormFile? avatarFile = null)
    {
        var username = (form.Username ?? "").Trim();
        if (_db.Users.Any(u => u.Username == username))
            throw new BusinessException($"Tên đăng nhập \"{username}\" đã tồn tại");
        if (form.Password != form.ConfirmPassword)
            throw new BusinessException("Mật khẩu nhập lại không khớp");
        var avatarUrl = avatarFile != null && avatarFile.Length > 0 ? _fileStorage.StoreImage(avatarFile, "avatars") : null;
        var user = new User
        {
            Username = username,
            Password = _encoder.Encode(form.Password ?? ""),
            FullName = (form.FullName ?? "").Trim(),
            Phone = string.IsNullOrWhiteSpace(form.Phone) ? null : form.Phone.Trim(),
            AvatarUrl = avatarUrl,
            Role = role,
            Enabled = true,
            CreatedAt = DateTime.Now
        };
        _db.Users.Add(user);
        _db.SaveChanges();
        return user;
    }

    public void UpdateProfile(string username, ProfileForm form, IFormFile? avatarFile)
    {
        var user = GetByUsername(username);
        user.FullName = (form.FullName ?? "").Trim();
        user.Phone = string.IsNullOrWhiteSpace(form.Phone) ? null : form.Phone.Trim();
        if (avatarFile != null && avatarFile.Length > 0)
        {
            var newAvatar = _fileStorage.StoreImage(avatarFile, "avatars");
            _fileStorage.DeleteQuietly(user.AvatarUrl);
            user.AvatarUrl = newAvatar;
        }
        _db.SaveChanges();
    }

    public User UpdateAvatar(long userId, IFormFile? avatarFile)
    {
        if (avatarFile == null || avatarFile.Length == 0)
            throw new BusinessException("Vui lòng chọn ảnh đại diện");
        var user = _db.Users.Find(userId) ?? throw new BusinessException("Không tìm thấy tài khoản");
        var newAvatar = _fileStorage.StoreImage(avatarFile, "avatars");
        _fileStorage.DeleteQuietly(user.AvatarUrl);
        user.AvatarUrl = newAvatar;
        _db.SaveChanges();
        return user;
    }

    public void ChangePassword(string username, ChangePasswordForm form)
    {
        var user = GetByUsername(username);
        if (!_encoder.Matches(form.CurrentPassword ?? "", user.Password))
            throw new BusinessException("Mật khẩu hiện tại không đúng");
        if (form.NewPassword != form.ConfirmNewPassword)
            throw new BusinessException("Mật khẩu mới nhập lại không khớp");
        if (_encoder.Matches(form.NewPassword ?? "", user.Password))
            throw new BusinessException("Mật khẩu mới phải khác mật khẩu hiện tại");
        user.Password = _encoder.Encode(form.NewPassword ?? "");
        _db.SaveChanges();
    }

    public User ToggleLock(long userId, string currentUsername)
    {
        var user = _db.Users.Find(userId) ?? throw new BusinessException("Không tìm thấy tài khoản");
        if (user.Username == currentUsername)
            throw new BusinessException("Bạn không thể tự khóa tài khoản của chính mình");
        user.Enabled = !user.Enabled;
        _db.SaveChanges();
        return user;
    }
}
