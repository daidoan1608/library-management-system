using System.Globalization;
using System.Text;
using LibraryManagement.Models;
using LibraryManagement.Services;
using LibraryManagement.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace LibraryManagement.Controllers
{
    /// <summary>Port của ReportController (/manage/reports).</summary>
    public class ReportController : Controller
    {
        private readonly IReportService _reportService;

        public ReportController(IReportService reportService)
        {
            _reportService = reportService;
        }

        [HttpGet("/manage/reports/overdue")]
        public IActionResult Overdue()
        {
            var records = _reportService.FindOverdue();
            var totalFine = records.Sum(r => r.CalculatedFine);
            var vm = new OverdueReportViewModel
            {
                Records = records,
                PendingCount = _reportService.CountPendingOverdue(),
                TotalFine = totalFine
            };
            return View("~/Views/Manage/Reports/OverdueList.cshtml", vm);
        }

        /// <summary>Xuất danh sách quá hạn (kèm tiền phạt) ra CSV mở bằng Excel</summary>
        [HttpGet("/manage/reports/overdue/export")]
        public IActionResult ExportOverdueCsv()
        {
            var records = _reportService.FindOverdue();
            var sb = new StringBuilder();
            sb.Append("Mã phiếu,Độc giả,Username,SĐT,Sách chưa trả,Ngày mượn,Hạn trả,Số ngày trễ,Tiền phạt tạm tính (VNĐ),Trạng thái\n");

            foreach (var r in records)
            {
                var books = string.Join("; ", r.Items
                    .Where(i => !i.Returned)
                    .Select(i => $"{i.Book.Title} (x{i.Quantity})"));

                sb.Append(Csv("#" + r.Id)).Append(',')
                  .Append(Csv(r.User.FullName)).Append(',')
                  .Append(Csv(r.User.Username)).Append(',')
                  .Append(Csv(r.User.Phone)).Append(',')
                  .Append(Csv(books)).Append(',')
                  .Append(r.BorrowDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)).Append(',')
                  .Append(r.DueDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)).Append(',')
                  .Append(r.OverdueDays).Append(',')
                  .Append(r.CalculatedFine).Append(',')
                  .Append(Csv(r.Status.Label())).Append('\n');
            }

            var preamble = new UTF8Encoding(true).GetPreamble();
            var body = new UTF8Encoding(false).GetBytes(sb.ToString());
            var bytes = new byte[preamble.Length + body.Length];
            Buffer.BlockCopy(preamble, 0, bytes, 0, preamble.Length);
            Buffer.BlockCopy(body, 0, bytes, preamble.Length, body.Length);

            return File(bytes, "text/csv; charset=utf-8", "danh-sach-qua-han.csv");
        }

        /// <summary>Chuyển hàng loạt BORROWING -> OVERDUE</summary>
        [HttpPost("/manage/reports/overdue/sync")]
        public IActionResult SyncOverdue()
        {
            var updated = _reportService.SyncOverdueStatus();
            if (updated > 0)
            {
                TempData["successMessage"] = $"Đã cập nhật {updated} phiếu sang trạng thái Quá hạn";
            }
            else
            {
                TempData["successMessage"] = "Tất cả phiếu quá hạn đã được cập nhật trạng thái từ trước";
            }
            return Redirect("/manage/reports/overdue");
        }

        private static string Csv(string? value)
        {
            if (value == null) return "";
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }
}

namespace LibraryManagement.ViewModels
{
    using LibraryManagement.Models;

    public class OverdueReportViewModel
    {
        public List<BorrowRecord> Records { get; set; } = new();
        public long PendingCount { get; set; }
        public long TotalFine { get; set; }
    }
}
