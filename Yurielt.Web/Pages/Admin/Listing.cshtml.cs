using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Yurielt.Web.Data;
using Yurielt.Web.Services;

namespace Yurielt.Web.Pages.Admin;

public sealed class ListingModel(AgencyDb db, PhotoStorage storage, TimeProvider clock) : PageModel
{
    [BindProperty] public EditInput Input { get; set; } = new();
    public int? Id { get; private set; }
    public List<Settlement> Settlements { get; private set; } = [];
    public List<Agent> Agents { get; private set; } = [];
    public List<ListingPhoto> Photos { get; private set; } = [];

    public async Task<IActionResult> OnPostDeleteAsync(int id, int revision, CancellationToken ct)
    {
        var item = await db.Listings.Include(x => x.Photos).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item == null) return RedirectToPage("/Admin/Index");
        if (item.Revision != revision) return ConflictResult();
        var keys = item.Photos.Select(p => p.Key).ToList();
        db.Listings.Remove(item);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return ConflictResult(); }
        foreach (var key in keys) storage.Delete(key);
        TempData["Message"] = "Объявление удалено.";
        return RedirectToPage("/Admin/Index");

        IActionResult ConflictResult() {
            TempData["Message"] = "Объявление изменилось. Откройте актуальную версию.";
            return RedirectToPage("/Admin/Index");
        }
    }
    public async Task<IActionResult> OnGetAsync(int? id, CancellationToken ct)
    {
        if (!await LoadAsync(id, ct)) return NotFound();
        if (id.HasValue)
        {
            var item = await db.Listings.AsNoTracking().SingleAsync(x => x.Id == id, ct);
            Input = new EditInput
            {
                Revision = item.Revision, Title = item.Title, Deal = item.Deal, Kind = item.Kind, Status = item.Status,
                SettlementId = item.SettlementId, Address = item.Address, Price = Display.PriceInput(item.PriceMinor),
                Area = item.Area?.ToString("0.#", CultureInfo.InvariantCulture), Rooms = item.Rooms,
                Floor = item.Floor, Description = item.Description, AgentId = item.AgentId
            };
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id, List<IFormFile> files, int[] removeIds, int? coverId, CancellationToken ct)
    {
        if (!await LoadAsync(id, ct)) return NotFound();
        var price = Parse(Input.Price, "цену", 2, 2_000_000_000);
        var area = Parse(Input.Area, "площадь", 1, 1_000_000);
        if (!Settlements.Any(x => x.Id == Input.SettlementId)) ModelState.AddModelError("", "Выберите населённый пункт Гродненской области.");
        if (Input.AgentId.HasValue && !Agents.Any(x => x.Id == Input.AgentId)) ModelState.AddModelError("", "Выберите агента из списка.");
        if (!Enum.IsDefined(Input.Kind) || !Enum.IsDefined(Input.Deal) || !Enum.IsDefined(Input.Status))
            ModelState.AddModelError("", "Проверьте тип объекта, сделку и статус.");
        if (Input.Status == ListingStatus.Published && string.IsNullOrWhiteSpace(Input.Description))
            ModelState.AddModelError("", "Добавьте описание перед публикацией.");
        if (files.Count > 10) ModelState.AddModelError("", "До 10 фото за одно сохранение.");
        if (!ModelState.IsValid) return Page();

        var item = id.HasValue
            ? await db.Listings.Include(x => x.Photos).SingleAsync(x => x.Id == id, ct)
            : new Listing();
        if (id.HasValue && item.Revision != Input.Revision)
        {
            ModelState.AddModelError("", "Карточка изменилась в другом окне. Откройте её заново и проверьте данные.");
            return Page();
        }
        var newKeys = new List<string>();
        try
        {
            foreach (var file in files) newKeys.Add(await storage.SaveAsync(file, ct));
        }
        catch (InvalidDataException ex)
        {
            foreach (var key in newKeys) storage.Delete(key);
            ModelState.AddModelError("", ex.Message);
            return Page();
        }
        catch
        {
            foreach (var key in newKeys) storage.Delete(key);
            throw;
        }

        item.Title = Input.Title.Trim();
        item.Deal = Input.Deal;
        item.Kind = Input.Kind;
        item.Status = Input.Status;
        item.SettlementId = Input.SettlementId!.Value;
        item.Address = Input.Address?.Trim() ?? "";
        item.PriceMinor = price is { } amount ? decimal.ToInt64(amount * 100) : null;
        item.Area = area is { } size ? (double)size : null;
        item.Rooms = Input.Rooms;
        item.Floor = Input.Floor?.Trim() ?? "";
        item.Description = Input.Description?.Trim() ?? "";
        item.AgentId = Input.AgentId;
        item.UpdatedAt = clock.GetUtcNow().ToUnixTimeSeconds();
        item.Revision++;

        var kept = item.Photos.Where(x => !removeIds.Contains(x.Id))
            .OrderBy(x => x.Id != coverId).ThenBy(x => x.Position).ThenBy(x => x.Id).ToList();
        var removed = item.Photos.Except(kept).ToList();
        foreach (var photo in removed) item.Photos.Remove(photo);
        db.Photos.RemoveRange(removed);
        for (var index = 0; index < kept.Count; index++) kept[index].Position = index;
        foreach (var key in newKeys) item.Photos.Add(new ListingPhoto { Key = key, Position = item.Photos.Count });
        if (!id.HasValue) db.Listings.Add(item);

        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException)
        {
            foreach (var key in newKeys) storage.Delete(key);
            ModelState.AddModelError("", "Карточка изменилась. Откройте её заново.");
            return Page();
        }
        catch
        {
            foreach (var key in newKeys) storage.Delete(key);
            throw;
        }
        foreach (var photo in removed) storage.Delete(photo.Key);
        TempData["Message"] = "Объект сохранён.";
        return RedirectToPage("/Admin/Index");
    }

    private async Task<bool> LoadAsync(int? id, CancellationToken ct)
    {
        Id = id;
        if (id.HasValue && !await db.Listings.AnyAsync(x => x.Id == id, ct)) return false;
        Settlements = await db.Settlements.AsNoTracking().OrderBy(x => x.Name).ThenBy(x => x.District).ToListAsync(ct);
        Agents = await db.Agents.AsNoTracking().InTeamOrder().ToListAsync(ct);
        if (id.HasValue)
            Photos = await db.Photos.AsNoTracking().Where(x => x.ListingId == id)
                .OrderBy(x => x.Position).ThenBy(x => x.Id).ToListAsync(ct);
        return true;
    }

    private decimal? Parse(string? source, string label, int decimals, decimal max)
    {
        if (string.IsNullOrWhiteSpace(source)) return null;
        if (decimal.TryParse(source.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var value) && value > 0 && value <= max &&
            decimal.Round(value, decimals) == value) return value;
        ModelState.AddModelError("", $"Проверьте {label}. Допустимо до {decimals} знаков после запятой.");
        return null;
    }

    public sealed class EditInput
    {
        public int Revision { get; set; }
        [Required(ErrorMessage = "Укажите название."), StringLength(135)] public string Title { get; set; } = "";
        public Deal Deal { get; set; } = Deal.Sale;
        public PropertyKind Kind { get; set; } = PropertyKind.Apartment;
        public ListingStatus Status { get; set; }
        public int? SettlementId { get; set; }
        [StringLength(180)] public string? Address { get; set; }
        [StringLength(24)] public string? Price { get; set; }
        [StringLength(24)] public string? Area { get; set; }
        [Range(1, 30)] public int? Rooms { get; set; }
        [StringLength(36)] public string? Floor { get; set; }
        [StringLength(8000)] public string? Description { get; set; }
        public int? AgentId { get; set; }
    }
}

