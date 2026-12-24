using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Yurielt.Web.Data;
using Yurielt.Web.Services;

namespace Yurielt.Web.Pages.Admin;

public sealed class AgentModel(AgencyDb db, PhotoStorage storage) : PageModel
{
    [BindProperty] public AgentInput Input { get; set; } = new();
    public int? Id { get; private set; }
    public string PhotoKey { get; private set; } = "";

    public async Task<IActionResult> OnGetAsync(int? id, CancellationToken ct)
    {
        Id = id;
        if (!id.HasValue) return Page();
        var agent = await db.Agents.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (agent is null) return NotFound();
        PhotoKey = agent.PhotoKey;
        Input = new AgentInput
        {
            Name = agent.Name, Role = agent.Role, Specialty = agent.Specialty,
            Phone = agent.Phone, Biography = agent.Biography, Published = agent.Published
        };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id, IFormFile? photo, CancellationToken ct)
    {
        Id = id;
        var agent = id.HasValue ? await db.Agents.SingleOrDefaultAsync(x => x.Id == id, ct) : new Agent();
        if (agent is null) return NotFound();
        PhotoKey = agent.PhotoKey;
        if (!string.IsNullOrWhiteSpace(Input.Phone) && Input.Phone.Count(char.IsAsciiDigit) is < 7 or > 15)
            ModelState.AddModelError("", "Проверьте рабочий телефон.");
        if (!ModelState.IsValid) return Page();
        string? newKey = null;
        try { if (photo is not null) newKey = await storage.SaveAsync(photo, ct); }
        catch (InvalidDataException ex)
        {
            ModelState.AddModelError("", ex.Message);
            return Page();
        }
        agent.Name = Input.Name.Trim();
        agent.Role = Input.Role?.Trim() ?? "";
        agent.Specialty = Input.Specialty?.Trim() ?? "";
        agent.Phone = Input.Phone?.Trim() ?? "";
        agent.Biography = Input.Biography?.Trim() ?? "";
        agent.Published = Input.Published;
        if (newKey is not null) agent.PhotoKey = newKey;
        if (!id.HasValue) db.Agents.Add(agent);
        try { await db.SaveChangesAsync(ct); }
        catch
        {
            if (newKey is not null) storage.Delete(newKey);
            throw;
        }
        if (newKey is not null && PhotoKey.Length > 0) storage.Delete(PhotoKey);
        TempData["Message"] = "Агент сохранён.";
        return RedirectToPage("/Admin/Agency");
    }

    public sealed class AgentInput
    {
        [Required(ErrorMessage = "Укажите имя."), StringLength(100)] public string Name { get; set; } = "";
        [StringLength(100)] public string? Role { get; set; }
        [StringLength(180)] public string? Specialty { get; set; }
        [StringLength(32)] public string? Phone { get; set; }
        [StringLength(4000)] public string? Biography { get; set; }
        public bool Published { get; set; }
    }
}
