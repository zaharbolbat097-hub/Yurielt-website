using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Yurielt.Web.Data;

namespace Yurielt.Web.Pages.Admin;

public sealed class ContentModel(AgencyDb db) : PageModel
{
    [BindProperty] public TextInput Input { get; set; } = new();

    public async Task OnGetAsync(CancellationToken ct)
    {
        var content = await db.ReadSiteContentAsync(ct);
        Input = new TextInput
        {
            Revision = content.Revision,
            HeroRegion = content.HeroRegion,
            HeroHeading = content.HeroHeading,
            HeroAccent = content.HeroAccent,
            CallbackHeading = content.CallbackHeading,
            CallbackText = content.CallbackText,
            AboutHeading = content.AboutHeading,
            AboutText = content.AboutText
        };
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) return Page();

        var content = await db.SiteContents.SingleAsync(x => x.Id == SiteContent.SingletonId, ct);
        if (content.Revision != Input.Revision) return ConcurrentEdit();

        content.HeroRegion = Input.HeroRegion.Trim();
        content.HeroHeading = Input.HeroHeading.Trim();
        content.HeroAccent = Input.HeroAccent?.Trim() ?? "";
        content.CallbackHeading = Input.CallbackHeading.Trim();
        content.CallbackText = Input.CallbackText.Trim();
        content.AboutHeading = Input.AboutHeading.Trim();
        content.AboutText = Input.AboutText.Trim();
        content.Revision++;

        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return ConcurrentEdit(); }

        TempData["Message"] = "Тексты сайта сохранены.";
        return RedirectToPage();
    }

    private IActionResult ConcurrentEdit()
    {
        ModelState.AddModelError("", "Тексты уже изменились в другом окне. Скопируйте нужные правки и заново откройте страницу.");
        return Page();
    }

    public sealed class TextInput
    {
        public int Revision { get; set; }

        [Display(Name = "Регион"), Required, StringLength(36)]
        public string HeroRegion { get; set; } = "";

        [Display(Name = "Первая строка заголовка"), Required, StringLength(28)]
        public string HeroHeading { get; set; } = "";

        [Display(Name = "Вторая строка заголовка"), StringLength(28)]
        public string? HeroAccent { get; set; }

        [Display(Name = "Заголовок формы обратного звонка"), Required, StringLength(80)]
        public string CallbackHeading { get; set; } = "";

        [Display(Name = "Текст перед формой"), Required, StringLength(240)]
        public string CallbackText { get; set; } = "";

        [Display(Name = "Заголовок страницы об агентстве"), Required, StringLength(80)]
        public string AboutHeading { get; set; } = "";

        [Display(Name = "Описание агентства"), Required, StringLength(2000)]
        public string AboutText { get; set; } = "";
    }
}
