using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Yurielt.Web.Data;
using Yurielt.Web.Services;

namespace Yurielt.Web.Pages;

public sealed class IndexModel(Catalog catalog, AgencyDb db) : PageModel
{
    public List<Listing> Listings { get; private set; } = [];
    public SearchFilters Search { get; private set; } = new();
    public SiteContent Texts { get; private set; } = new();

    public async Task OnGetAsync(CancellationToken ct)
    {
        Texts = await db.ReadSiteContentAsync(ct);
        Search = new SearchFilters { Places = await catalog.PlacesAsync(ct), Mode = "sale", Compact = true };
        Listings = await catalog.PublicListings().OrderByDescending(x => x.UpdatedAt).ThenByDescending(x => x.Id)
            .Take(6).ToListAsync(ct);
    }
}
