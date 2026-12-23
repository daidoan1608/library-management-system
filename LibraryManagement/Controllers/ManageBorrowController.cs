using System.Globalization;
using System.Text;
using LibraryManagement.Infrastructure;
using LibraryManagement.Models;
using LibraryManagement.Services;
using LibraryManagement.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace LibraryManagement.Controllers
{
    /// <summary>Port của ManageBorrowController (/manage/borrows).</summary>
    public class ManageBorrowController : Controller
    {
        private const int PageSize = 10;
        private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

        private readonly IBorrowService _borrowService;

        public ManageBorrowController(IBorrowService borrowService)
        {
            _borrowService = borrowService;
        }

        [HttpGet("/manage/borrows")]
        public IActionResult List(BorrowStatus? status = null, string? keyword = "", int page = 0)
        {
            var kw = keyword ?? string.Empty;
            var vm = new ManageBorrowListViewModel
            {
                Records = _borrowService.Search(status, kw, page, PageSize),
                Statuses = Enum.GetValues<BorrowStatus>(),
                SelectedStatus = status,
                Keyword = kw,
                PendingCount = _borrowService.CountPending()
            };
            return View("~/Views/Manage/Borrows/List.cshtml", vm);
        }

        /// <summary>Trang in phiếu mượn (có nút In / Lưu PDF)</summary>
        [HttpGet("/manage/borrows/{id:long}/print")]
        public IActionResult PrintSlip(long id)
        {
            var record = _borrowService.GetById(id);
            return View("~/Views/Manage/Borrows/Print.cshtml", record);
        }

        /// <summary>Xuất danh sách phiếu mượn ra file CSV (UTF-8 BOM, mở trực tiếp trên Excel chuẩn tiếng Việt)</summary>
        [HttpGet("/manage/borrows/export")]
        public IActionResult ExportCsv(BorrowStatus? status = null, string? keyword = "")
        {
            var records = _borrowService.SearchAllForExport(status, keyword ?? string.Empty);
            var sb = new StringBuilder();
            sb.Append("Mã phiếu,Độc giả,Username,SĐT,Sách trong phiếu,Tổng cuốn,Ngày đặt/mượn,Hạn trả,Ngày trả,Trạng thái,Tiền phạt (VNĐ),Ghi chú\n");

            foreach (var r in records)
            {
                var books = string.Join("; ", r.Items.Select(i => $"{i.Book.Title} (x{i.Quantity})"));
                sb.Append(Csv("#" + r.Id)).Append(',')
                  .Append(Csv(r.User.FullName)).Append(',')
                  .Append(Csv(r.User.Username)).Append(',')
                  .Append(Csv(r.User.Phone)).Append(',')
                  .Append(Csv(books)).Append(',')
                  .Append(r.TotalQuantity).Append(',')
                  .Append(r.BorrowDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)).Append(',')
                  .Append(r.DueDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)).Append(',')
                  .Append(r.ReturnDate.HasValue ? r.ReturnDate.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "").Append(',')
                  .Append(Csv(r.DisplayStatus.Label())).Append(',')
                  .Append(r.CalculatedFine).Append(',')
                  .Append(Csv(r.Note)).Append('\n');
            }

            var preamble = new UTF8Encoding(true).GetPreamble();
            var body = new UTF8Encoding(false).GetBytes(sb.ToString());
            var bytes = new byte[preamble.Length + body.Length];
            Buffer.BlockCopy(preamble, 0, bytes, 0, preamble.Length);
            Buffer.BlockCopy(body, 0, bytes, preamble.Length, body.Length);

            return File(bytes, "text/csv; charset=utf-8", "phieu-muon.csv");
        }

        /// <summary>Thủ thư / Admin duyệt phiếu đặt mượn: PENDING -> BORROWING</summary>
        [HttpPost("/manage/borrows/{id:long}/approve")]
        public IActionResult Approve(long id, BorrowStatus? status = null, string? keyword = "", int page = 0)
        {
            try
            {
                var record = _borrowService.Approve(id);
                TempData["successMessage"] = $"Đã duyệt phiếu #{record.Id} — chuyển sang trạng thái Đang mượn";
            }
            catch (BusinessException ex)
            {
                TempData["errorMessage"] = ex.Message;
            }
            return RedirectBack(status, keyword, page);
        }

        /// <summary>Thủ thư / Admin từ chối phiếu đặt mượn (kèm lý do): PENDING -> REJECTED và hoàn kho</summary>
        [HttpPost("/manage/borrows/{id:long}/reject")]
        public IActionResult Reject(long id, string? reason = null, BorrowStatus? status = null, string? keyword = "", int page = 0)
        {
            try
            {
                var record = _borrowService.Reject(id, reason);
                TempData["successMessage"] = $"Đã từ chối phiếu #{record.Id} và hoàn lại {record.TotalQuantity} cuốn về kho";
            }
            catch (BusinessException ex)
            {
                TempData["errorMessage"] = ex.Message;
            }
            return RedirectBack(status, keyword, page);
        }

        /// <summary>Xác nhận trả CẢ PHIẾU</summary>
        [HttpPost("/manage/borrows/{id:long}/return")]
        public IActionResult ConfirmReturn(long id, BorrowStatus? status = null, string? keyword = "", int page = 0)
        {
            try
            {
                var record = _borrowService.ConfirmReturn(id);
                var fineNote = record.CalculatedFine > 0
                    ? $" (tiền phạt quá hạn: {record.CalculatedFine.ToString("N0", ViCulture)} đ)"
                    : "";
                TempData["successMessage"] = $"Đã xác nhận trả toàn bộ phiếu #{record.Id} ({record.TotalQuantity} cuốn){fineNote}";
            }
            catch (BusinessException ex)
            {
                TempData["errorMessage"] = ex.Message;
            }
            return RedirectBack(status, keyword, page);
        }

        /// <summary>Xác nhận trả LẺ 1 đầu sách trong phiếu</summary>
        [HttpPost("/manage/borrows/{id:long}/items/{itemId:long}/return")]
        public IActionResult ConfirmReturnItem(long id, long itemId, BorrowStatus? status = null, string? keyword = "", int page = 0)
        {
            try
            {
                var record = _borrowService.ConfirmReturnItem(id, itemId);
                var msg = record.Status == BorrowStatus.RETURNED
                    ? $"Đã trả đủ tất cả sách — phiếu #{record.Id} chuyển sang Đã trả"
                    : $"Đã xác nhận trả 1 đầu sách trong phiếu #{record.Id} (còn {record.UnreturnedQuantity} cuốn chưa trả)";
                TempData["successMessage"] = msg;
            }
            catch (BusinessException ex)
            {
                TempData["errorMessage"] = ex.Message;
            }
            return RedirectBack(status, keyword, page);
        }

        private IActionResult RedirectBack(BorrowStatus? status, string? keyword, int page)
        {
            var query = new List<KeyValuePair<string, string?>>
            {
                new("page", page.ToString())
            };
            if (status.HasValue)
            {
                query.Add(new("status", status.Value.ToString()));
            }
            if (!string.IsNullOrWhiteSpace(keyword))
            {
                query.Add(new("keyword", keyword.Trim()));
            }
            return Redirect("/manage/borrows" + QueryString.Create(query).ToUriComponent());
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

    public class ManageBorrowListViewModel
    {
        public PagedResult<BorrowRecord> Records { get; set; } = null!;
        public BorrowStatus[] Statuses { get; set; } = Array.Empty<BorrowStatus>();
        public BorrowStatus? SelectedStatus { get; set; }
        public string Keyword { get; set; } = string.Empty;
        public long PendingCount { get; set; }
    }
}
