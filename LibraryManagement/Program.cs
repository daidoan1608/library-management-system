using System.Text.Encodings.Web;
using System.Text.Unicode;
using LibraryManagement.Data;
using LibraryManagement.Infrastructure;
using LibraryManagement.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);

// ---------- Database (SQL Server). Override: ConnectionStrings__Default ----------
builder.Services.AddDbContext<AppDbContext>((sp, o) =>
{
    var cs = sp.GetRequiredService<IConfiguration>().GetConnectionString("Default")
             ?? throw new InvalidOperationException("Missing ConnectionStrings:Default");
    o.UseSqlServer(cs);
});

// ---------- MVC + global filters ----------
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add<GlobalViewDataFilter>();      // = GlobalControllerAdvice @ModelAttribute
    options.Filters.Add<BusinessExceptionFilter>();   // = @ExceptionHandler(BusinessException)
    options.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute()); // = CSRF của Spring Security
});
builder.Services.AddHttpContextAccessor();
builder.Services.Configure<Microsoft.Extensions.WebEncoders.WebEncoderOptions>(o =>
    o.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));

// ---------- Upload limits: 5MB / ảnh (kiểm tra trong FileStorageService), 25MB / request ----------
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = 25 * 1024 * 1024);
builder.Services.Configure<KestrelServerOptions>(o => o.Limits.MaxRequestBodySize = 30 * 1024 * 1024);

// ---------- Session (giỏ mượn) ----------
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(o =>
{
    o.Cookie.Name = ".Library.Session";
    o.Cookie.HttpOnly = true;
    o.Cookie.IsEssential = true;
    o.IdleTimeout = TimeSpan.FromHours(2);
});

// ---------- Cookie authentication ----------
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = ".Library.Auth";
        o.Cookie.HttpOnly = true;
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
        o.SlidingExpiration = true;
        o.LoginPath = "/login";
        o.AccessDeniedPath = "/403";
        o.Events.OnRedirectToLogin = ctx =>
        {
            if (ctx.Request.Path.StartsWithSegments("/api"))
            {
                if (ctx.HttpContext.Features.Get<Microsoft.AspNetCore.Diagnostics.IStatusCodePagesFeature>() is { } scp)
                    scp.Enabled = false;
                ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            }
            else ctx.Response.Redirect("/login");
            return Task.CompletedTask;
        };
        o.Events.OnRedirectToAccessDenied = ctx =>
        {
            if (ctx.Request.Path.StartsWithSegments("/api") &&
                ctx.HttpContext.Features.Get<Microsoft.AspNetCore.Diagnostics.IStatusCodePagesFeature>() is { } scp)
            {
                scp.Enabled = false;
            }
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddAntiforgery();

// ---------- Application services ----------
builder.Services.AddSingleton<IPasswordEncoder, BCryptPasswordEncoder>();
builder.Services.AddSingleton<IFileStorageService, FileStorageService>();
builder.Services.AddScoped<ICategoryService, CategoryService>();
builder.Services.AddScoped<IBookService, BookService>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IBorrowService, BorrowService>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<ICartService, CartService>();

var app = builder.Build();

// ---------- Auto-migrate + seed ----------
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();
    DbSeeder.Seed(db, scope.ServiceProvider.GetRequiredService<IPasswordEncoder>(),
        scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DbSeeder"));
}

// ---------- Pipeline ----------
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error");
}
else
{
    app.UseDeveloperExceptionPage();
}
app.UseStatusCodePagesWithReExecute("/error", "?code={0}");

app.UseStaticFiles();

// /uploads/** -> thư mục App:UploadDir
var uploadRoot = app.Services.GetRequiredService<IFileStorageService>().RootDirectory;
Directory.CreateDirectory(uploadRoot);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(uploadRoot),
    RequestPath = "/uploads"
});

app.UseRouting();
app.UseSession();
app.UseAuthentication();
app.UseMiddleware<PathAuthorizationMiddleware>(); // = SecurityConfig authorizeHttpRequests
app.UseAuthorization();

// Chỉ dùng ATTRIBUTE ROUTING (giống @RequestMapping của Java) - xem PORTING_NOTES.md
app.MapControllers();

app.Run();

public partial class Program { }

