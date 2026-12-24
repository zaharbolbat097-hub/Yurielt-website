using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Yurielt.Web.Data;

namespace Yurielt.Web.Pages.Admin;

public sealed class InquiriesModel(AgencyDb db, IConfiguration config) : PageModel
{
    public List<Inquiry> Items { get; private set; } = [];
    public async Task OnGetAsync(CancellationToken ct)
    {
        Response.Headers.CacheControl = "private, no-store";
        if (config.GetValue<bool>("Telegram:Subscriptions")) DeliveryLabels = await LoadLabels(db, ct);
        Items = await db.Inquiries.AsNoTracking().OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).ToListAsync(ct);
    }

    public Dictionary<int,string> DeliveryLabels { get; private set; } = [];

    public static async Task<Dictionary<int,string>> LoadLabels(AgencyDb db, CancellationToken ct)
    {
        var rows = await db.Database.SqlQueryRaw<DeliveryCount>("""
            SELECT InquiryId, COUNT(*) AS Total, SUM(State=1) AS Sent, SUM(State=0) AS Queued, SUM(State=2) AS Unconfirmed
            FROM BotDeliveries WHERE InquiryId IS NOT NULL GROUP BY InquiryId
            """).ToListAsync(ct);
        return rows.ToDictionary(r => r.InquiryId, r => $"Доставлено {r.Sent} из {r.Total}" +
            (r.Queued > 0 ? $" · в очереди {r.Queued}" : "") +
            (r.Unconfirmed > 0 ? $" · без подтверждения {r.Unconfirmed}" : ""));
    }

    private sealed class DeliveryCount
    {
        public int InquiryId { get; set; }
        public int Total { get; set; }
        public int Sent { get; set; }
        public int Queued { get; set; }
        public int Unconfirmed { get; set; }
    }

    public string Label(Inquiry item) => config.GetValue<bool>("Telegram:Subscriptions")
        ? DeliveryLabels.GetValueOrDefault(item.Id, "Без рассылки") : NotificationLabel(item.Notification);
    public static string NotificationLabel(NotificationStatus status) => status switch
    {
        NotificationStatus.Sent => "Отправлено", NotificationStatus.Sending => "Отправляется",
        NotificationStatus.NeedsAttention => "Доставка не подтверждена", _ => "В очереди"
    };
}

