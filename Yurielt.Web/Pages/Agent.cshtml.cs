using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Yurielt.Web.Data;
using Yurielt.Web.Services;

namespace Yurielt.Web.Pages;

public sealed class AgentModel(AgencyDb db, Catalog catalog) : PageModel
{
    public Agent Agent { get; private set; } = null!;
    public List<Listing> Listings { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        var agent = await db.Agents.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.Published, ct);
        if (agent is null) return NotFound();
        Agent = agent;
        Listings = await catalog.PublicListings().Where(x => x.AgentId == id)
            .OrderByDescending(x => x.UpdatedAt).ThenByDescending(x => x.Id).ToListAsync(ct);
        return Page();
    }
}
