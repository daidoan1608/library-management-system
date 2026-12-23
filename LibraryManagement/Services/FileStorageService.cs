using LibraryManagement.Infrastructure;
using LibraryManagement.Models;
using Microsoft.AspNetCore.Http;

namespace LibraryManagement.Services;

/// <summary>Tương đương PasswordEncoder (BCrypt) của Spring. Tương thích hash $2a$/$2b$/$2y$ đã có trong DB.</summary>
public interface IPasswordEncoder
{
    string Encode(string rawPassword);
    bool Matches(string rawPassword, string encodedPassword);
}

public class BCryptPasswordEncoder : IPasswordEncoder
{
    public string Encode(string rawPassword) => BCrypt.Net.BCrypt.HashPassword(rawPassword, 10);

    public bool Matches(string rawPassword, string encodedPassword)
    {
        if (string.IsNullOrEmpty(rawPassword) || string.IsNullOrEmpty(encodedPassword)) return false;
        try { return BCrypt.Net.BCrypt.Verify(rawPassword, encodedPassword); }
        catch (Exception) { return false; }
    }
}

/// <summary>Lưu trữ và xóa file ảnh (sách, avatar) an toàn vào thư mục App:UploadDir.</summary>
public interface IFileStorageService
{
    /// <summary>Lưu ảnh vào thư mục con ("books"/"avatars"); trả "/uploads/&lt;sub&gt;/&lt;guid&gt;.&lt;ext&gt;" hoặc null nếu file rỗng.</summary>
    string? StoreImage(IFormFile? file, string subFolder);

    /// <summary>Xóa file nếu URL bắt đầu bằng /uploads/ (bỏ qua mọi lỗi).</summary>
    void DeleteQuietly(string? publicUrl);

    /// <summary>Đường dẫn tuyệt đối của thư mục upload (dùng để map /uploads trong Program.cs).</summary>
    string RootDirectory { get; }
}

public class FileStorageService : IFileStorageService
{
    private static readonly HashSet<string> AllowedExtensions = new() { "jpg", "jpeg", "png", "webp", "gif" };
    private const long MaxFileSize = 5L * 1024 * 1024; // 5MB

    public string RootDirectory { get; }

    public FileStorageService(IConfiguration configuration, IWebHostEnvironment env)
    {
        var dir = configuration["App:UploadDir"];
        if (string.IsNullOrWhiteSpace(dir)) dir = "uploads";
        RootDirectory = Path.GetFullPath(dir, env.ContentRootPath);
    }

    public string? StoreImage(IFormFile? file, string subFolder)
    {
        if (file == null || file.Length == 0) return null;
        if (file.Length > MaxFileSize)
            throw new BusinessException($"Ảnh \"{file.FileName}\" vượt quá dung lượng tối đa 5MB");
        var contentType = file.ContentType;
        if (contentType == null || !contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            throw new BusinessException($"Tệp \"{file.FileName}\" không phải là file ảnh hợp lệ");

        var ext = ExtractExtension(file.FileName);
        if (!AllowedExtensions.Contains(ext))
            throw new BusinessException("Chỉ hỗ trợ ảnh định dạng JPG, PNG, WEBP hoặc GIF");

        var safeFolder = System.Text.RegularExpressions.Regex.Replace(subFolder, "[^a-zA-Z0-9_-]", "");
        var targetDir = Path.GetFullPath(Path.Combine(RootDirectory, safeFolder));
        if (!IsUnderRoot(targetDir))
            throw new BusinessException("Đường dẫn lưu ảnh không hợp lệ");

        var filename = Guid.NewGuid().ToString() + "." + ext;
        var targetFile = Path.GetFullPath(Path.Combine(targetDir, filename));
        try
        {
            Directory.CreateDirectory(targetDir);
            using var stream = new FileStream(targetFile, FileMode.Create);
            file.CopyTo(stream);
        }
        catch (IOException e)
        {
            throw new BusinessException("Không thể lưu ảnh: " + e.Message);
        }
        return "/uploads/" + safeFolder + "/" + filename;
    }

    public void DeleteQuietly(string? publicUrl)
    {
        if (string.IsNullOrWhiteSpace(publicUrl) || !publicUrl.StartsWith("/uploads/")) return;
        var relative = publicUrl.Substring("/uploads/".Length);
        var file = Path.GetFullPath(Path.Combine(RootDirectory, relative));
        if (!IsUnderRoot(file)) return;
        try { if (File.Exists(file)) File.Delete(file); } catch (Exception) { /* ignore */ }
    }

    private bool IsUnderRoot(string path)
    {
        var root = RootDirectory.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return path.StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    private static string ExtractExtension(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        var dot = name.LastIndexOf('.');
        if (dot < 0 || dot == name.Length - 1) return "";
        return name.Substring(dot + 1).ToLowerInvariant();
    }
}
