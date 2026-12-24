using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Yurielt.Web.Data;
using Yurielt.Web.Services;

namespace Yurielt.Web.Pages;

public sealed class ObjectModel(AgencyDb db, Catalog catalog) : PageModel
{
    public Listing Listing { get; private set; } = null!;
    public List<Listing> Related { get; private set; } = [];
    public bool Preview { get; private set; }

    public async Task<IActionResult> OnGetAsync(int id, bool preview, CancellationToken ct)
    {
        Preview = preview && User.Identity?.IsAuthenticated == true;
        var listing = await db.Listings.AsNoTracking().Include(x => x.Settlement)
            .Include(x => x.Photos).Include(x => x.Agent)
            .FirstOrDefaultAsync(x => x.Id == id && (Preview || x.Status == ListingStatus.Published), ct);
        if (listing is null) return NotFound();
        if (Preview) Response.Headers.CacheControl = "private, no-store";
        Listing = listing;
        if (!Preview)
        {
            Related = await catalog.PublicListings()
                .Where(x => x.Id != id && x.Deal == listing.Deal && x.Kind == listing.Kind)
                .OrderByDescending(x => x.SettlementId == listing.SettlementId)
                .ThenByDescending(x => x.UpdatedAt).ThenByDescending(x => x.Id)
                .Take(3).ToListAsync(ct);
        }
        return Page();
    }
}
