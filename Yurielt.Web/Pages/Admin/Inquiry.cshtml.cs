using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Yurielt.Web.Data;

namespace Yurielt.Web.Pages.Admin;

public sealed class InquiryModel(AgencyDb db, IConfiguration config) : PageModel
{
    public static IReadOnlyList<string> Statuses { get; } = ["Новая", "Передана агенту", "В работе", "Закрыта"];
    public string DeliveryLabel { get; private set; } = "";
    public Inquiry Item { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        Response.Headers.CacheControl = "private, no-store";
        var item = await db.Inquiries.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item is null) return NotFound();
        Item = item;
        DeliveryLabel = config.GetValue<bool>("Telegram:Subscriptions") ? (await InquiriesModel.LoadLabels(db, ct)).GetValueOrDefault(id, "Без рассылки") : InquiriesModel.NotificationLabel(item.Notification);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, string status, CancellationToken ct)
    {
        if (!Statuses.Contains(status)) return BadRequest();
        if (await db.Inquiries.Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, status), ct) == 0)
            return NotFound();
        TempData["Message"] = "Статус сохранён.";
        return RedirectToPage(new { id });
    }
}

