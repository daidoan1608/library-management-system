using LibraryManagement.Services;
using LibraryManagement.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace LibraryManagement.Controllers;

public class AdminDashboardViewModel
{
    public DashboardStats Stats { get; init; } = new();
    public List<TopBookDto> TopBooks { get; init; } = new();
}

/// <summary>Port của AdminDashboardController: GET /admin, GET /admin/dashboard.</summary>
public class AdminDashboardController : Controller
{
    private readonly IReportService _reportService;

    public AdminDashboardController(IReportService reportService)
    {
        _reportService = reportService;
    }

    [HttpGet("/admin")]
    [HttpGet("/admin/dashboard")]
    public IActionResult Dashboard()
    {
        var vm = new AdminDashboardViewModel
        {
            Stats = _reportService.GetStats(),
            TopBooks = _reportService.TopBorrowedBooks(5)
        };
        return View("~/Views/Admin/Dashboard.cshtml", vm);
    }
}
