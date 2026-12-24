using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Yurielt.Web.Data;

namespace Yurielt.Web.Pages.Admin;

public sealed class IndexModel(AgencyDb db) : PageModel
{
    public List<Listing> Listings { get; private set; } = [];
    public Dictionary<ListingStatus, int> Counts { get; private set; } = [];
    public ListingStatus? Status { get; private set; }

    public async Task OnGetAsync(ListingStatus? status, CancellationToken ct)
    {
        Status = status is { } value && Enum.IsDefined(value) ? status : null;
        Counts = await db.Listings.GroupBy(x => x.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Status, group => group.Count, ct);
        var query = db.Listings.AsNoTracking().Include(x => x.Settlement).AsQueryable();
        if (Status is { } filter) query = query.Where(x => x.Status == filter);
        Listings = await query.OrderByDescending(x => x.UpdatedAt).ThenByDescending(x => x.Id).ToListAsync(ct);
    }
}
