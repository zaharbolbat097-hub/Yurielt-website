using System.Globalization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Yurielt.Web.Data;
using Yurielt.Web.Services;

namespace Yurielt.Web.Pages;

public sealed class CatalogModel(Catalog catalog) : PageModel
{
    private const int PageSize = 12;
    public SearchFilters Search { get; private set; } = new();
    public List<Listing> Listings { get; private set; } = [];
    public int Total { get; private set; }
    public int CurrentPage { get; private set; }
    public int LastPage { get; private set; }
    public string Title => Search.Mode switch
    {
        "sale" => "Недвижимость в продаже",
        "rent" => "Недвижимость в аренду",
        _ => "Каталог недвижимости"
    };

    public async Task OnGetAsync(string? mode, int? place, PropertyKind? kind, int? max, int? rooms,
        int? min, int? minArea, int? maxArea, string? sort, int pageNumber, CancellationToken ct)
    {
        var places = await catalog.PlacesAsync(ct);
        Search = new SearchFilters
        {
            Mode = mode is "sale" or "rent" ? mode : "all",
            Place = places.Any(x => x.Id == place) ? place : null,
            Kind = kind is { } valid && Enum.IsDefined(valid) ? valid : null,
            Min = min is > 0 ? min : null,
            Max = max is > 0 ? max : null,
            Rooms = rooms is > 0 ? rooms : null,
            MinArea = minArea is > 0 ? minArea : null,
            MaxArea = maxArea is > 0 ? maxArea : null,
            Sort = sort is "cheap" or "expensive" ? sort : "new",
            Places = places
        };
        if (Search.InvalidPrice || Search.InvalidArea)
        {
            CurrentPage = LastPage = 1;
            return;
        }
        var result = catalog.PublicListings();
        if (Search.Mode == "sale") result = result.Where(x => x.Deal == Deal.Sale);
        if (Search.Mode == "rent") result = result.Where(x => x.Deal == Deal.Rent);
        if (Search.Place is { } placeId) result = result.Where(x => x.SettlementId == placeId);
        if (Search.Kind is { } propertyKind) result = result.Where(x => x.Kind == propertyKind);
        if (Search.Min is { } minPrice) result = result.Where(x => x.PriceMinor >= (long)minPrice * 100);
        if (Search.MaxArea is { } maxSize) result = result.Where(x => x.Area <= maxSize);
        if (Search.Max is { } maxPrice) result = result.Where(x => x.PriceMinor <= (long)maxPrice * 100);
        if (Search.Rooms is { } minRooms) result = result.Where(x => x.Rooms >= minRooms);
        if (Search.MinArea is { } area) result = result.Where(x => x.Area >= area);
        Total = await result.CountAsync(ct);
        LastPage = Math.Max(1, (Total + PageSize - 1) / PageSize);
        CurrentPage = Math.Clamp(pageNumber, 1, LastPage);
        var sorted = Search.Sort switch
        {
            "cheap" => result.OrderBy(x => x.PriceMinor == null).ThenBy(x => x.PriceMinor),
            "expensive" => result.OrderBy(x => x.PriceMinor == null).ThenByDescending(x => x.PriceMinor),
            _ => result.OrderByDescending(x => x.UpdatedAt)
        };
        Listings = await sorted.ThenByDescending(x => x.Id).Skip((CurrentPage - 1) * PageSize).Take(PageSize).ToListAsync(ct);
    }

    public Dictionary<string, string> PageLink(int number)
    {
        var args = new Dictionary<string, string> { ["mode"] = Search.Mode, ["sort"] = Search.Sort, ["pageNumber"] = number.ToString(CultureInfo.InvariantCulture) };
        foreach (var (key, value) in new (string, int?)[] { ("place", Search.Place), ("min", Search.Min), ("max", Search.Max), ("maxArea", Search.MaxArea), ("rooms", Search.Rooms), ("minArea", Search.MinArea) })
            if (value is { } entry) args[key] = entry.ToString(CultureInfo.InvariantCulture);
        if (Search.Kind is { } kind) args["kind"] = kind.ToString();
        return args;
    }
}
