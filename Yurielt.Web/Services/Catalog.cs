using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Yurielt.Web.Data;

namespace Yurielt.Web.Services;

public sealed class Catalog(AgencyDb db)
{
    public IQueryable<Listing> PublicListings() => db.Listings.AsNoTracking()
        .Where(x => x.Status == ListingStatus.Published)
        .Include(x => x.Settlement).Include(x => x.Photos);

    public Task<List<Settlement>> PlacesAsync(CancellationToken ct) =>
        db.Settlements.AsNoTracking().OrderBy(x => x.Name).ThenBy(x => x.District).ToListAsync(ct);
}

public static class Display
{
    public static string Kind(PropertyKind kind) => kind switch
    {
        PropertyKind.Apartment => "Квартира", PropertyKind.Room => "Комната или доля",
        PropertyKind.House => "Дом", PropertyKind.Cottage => "Дача", PropertyKind.Land => "Участок",
        PropertyKind.Commercial => "Коммерческая недвижимость", PropertyKind.Garage => "Гараж",
        _ => ""
    };

    public static string Status(ListingStatus status) => status switch
    {
        ListingStatus.Draft => "Черновик", ListingStatus.Published => "Опубликован",
        ListingStatus.Sold => "Продан", ListingStatus.Rented => "Сдан",
        ListingStatus.Archived => "В архиве", _ => ""
    };

    public static string DealName(Deal deal) => deal == Deal.Rent ? "Аренда" : "Продажа";
    public static string Mode(Deal deal) => deal == Deal.Rent ? "rent" : "sale";
    public static string Price(Listing item)
    {
        if (item.PriceMinor is not { } amount) return "Цена по запросу";
        var formatted = (amount / 100m).ToString(amount % 100 == 0 ? "N0" : "N2");
        return $"{formatted} BYN{(item.Deal == Deal.Rent ? " / мес." : "")}";
    }

    public static string PriceInput(long? amount) =>
        amount is { } value ? (value / 100m).ToString("0.##", CultureInfo.InvariantCulture) : "";

    public static string PhoneHref(string phone) => "tel:" + new string(phone.Where(c => char.IsAsciiDigit(c) || c == '+').ToArray());
    public static string Date(long seconds) =>
        DateTimeOffset.FromUnixTimeSeconds(seconds).ToOffset(TimeSpan.FromHours(3)).ToString("dd.MM.yyyy HH:mm");
}
