using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Yurielt.Web.Data;
using Yurielt.Web.Services;

namespace Yurielt.Web.Pages;

public sealed class InquiryModel(AgencyDb db, TimeProvider clock, TelegramOutbox telegram) : PageModel
{
    [BindProperty] public int? ListingId { get; set; }
    [BindProperty] public ContactForm Input { get; set; } = new();
    public string ListingTitle { get; private set; } = "";
    public bool Sent { get; private set; }

    public async Task<IActionResult> OnGetAsync(int? listingId, bool sent, CancellationToken ct)
    {
        Sent = sent;
        ListingId = listingId;
        if (!Sent && !await LoadListingAsync(ct)) return NotFound();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!await LoadListingAsync(ct)) return NotFound();
        if (Input.Phone is { } phone && phone.Count(char.IsAsciiDigit) is < 7 or > 15)
            ModelState.AddModelError("Input.Phone", "Введите номер телефона с кодом.");
        if (!ModelState.IsValid) return Page();

        db.Inquiries.Add(new Inquiry
        {
            Kind = ListingId.HasValue ? InquiryKind.Viewing : InquiryKind.Owner,
            ListingId = ListingId, ListingTitle = ListingTitle,
            Name = Input.Name.Trim(), Phone = Input.Phone.Trim(),
            CreatedAt = clock.GetUtcNow().ToUnixTimeSeconds()
        });
        await db.SaveChangesAsync(ct);
        telegram.Wake();
        return RedirectToPage(new { sent = true });
    }

    private async Task<bool> LoadListingAsync(CancellationToken ct)
    {
        if (ListingId is null) return true;
        var title = await db.Listings.Where(x => x.Id == ListingId && x.Status == ListingStatus.Published)
            .Select(x => x.Title).FirstOrDefaultAsync(ct);
        ListingTitle = title ?? "";
        return title is not null;
    }

    public sealed class ContactForm
    {
        [Display(Name = "Имя"), Required(ErrorMessage = "Укажите имя."), StringLength(80, ErrorMessage = "До 80 символов.")]
        public string Name { get; set; } = "";
        [Display(Name = "Номер телефона"), Required(ErrorMessage = "Укажите телефон."),
         RegularExpression(@"\+?[0-9][0-9\s()\-]{5,30}", ErrorMessage = "Введите номер телефона с кодом.")]
        public string Phone { get; set; } = "";
    }
}
