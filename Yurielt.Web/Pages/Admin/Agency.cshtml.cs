using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Yurielt.Web.Data;

namespace Yurielt.Web.Pages.Admin;

public sealed class AgencyModel(AgencyDb db) : PageModel
{
    public static IReadOnlyList<string> Districts { get; } =
    [
        "Берестовицкий", "Волковысский", "Вороновский", "Гродненский", "Дятловский",
        "Зельвенский", "Ивьевский", "Кореличский", "Лидский", "Мостовский",
        "Новогрудский", "Островецкий", "Ошмянский", "Свислочский", "Слонимский",
        "Сморгонский", "Щучинский"
    ];
    public List<Agent> Agents { get; private set; } = [];
    public List<Office> Offices { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        Agents = await db.Agents.AsNoTracking().InTeamOrder().ToListAsync(ct);
        Offices = await db.Offices.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct);
    }

    public async Task<IActionResult> OnPostOfficeAsync(int id, string? name, string? address,
        string? phone, string? email, CancellationToken ct)
    {
        var office = await db.Offices.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (office is null) return NotFound();
        if (string.IsNullOrWhiteSpace(name) || name.Length > 90 || string.IsNullOrWhiteSpace(address) || address.Length > 150 ||
            phone is null || phone.Length > 32 || phone.Count(char.IsAsciiDigit) is < 7 or > 15 ||
            !(string.IsNullOrWhiteSpace(email) || (email.Length <= 120 && new EmailAddressAttribute().IsValid(email))))
            return InvalidInput("Проверьте название, адрес, телефон и почту.");
        office.Title = name.Trim();
        office.Address = address.Trim();
        office.Phone = phone.Trim();
        office.Email = email?.Trim() ?? "";
        await db.SaveChangesAsync(ct);
        TempData["Message"] = "Офис сохранён.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostSettlementAsync(string? name, string? district, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 70 || district is null || !Districts.Contains(district))
            return InvalidInput("Заполните название и район.");
        var title = name.Trim();
        if (await db.Settlements.AnyAsync(x => x.Name == title && x.District == district, ct))
            return InvalidInput("Такой населённый пункт уже добавлен.");
        db.Settlements.Add(new Settlement { Name = title, District = district });
        await db.SaveChangesAsync(ct);
        TempData["Message"] = "Населённый пункт добавлен.";
        return RedirectToPage();
    }

    private IActionResult InvalidInput(string message)
    {
        TempData["Error"] = message;
        return RedirectToPage();
    }
}
