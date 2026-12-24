using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Yurielt.Web.Pages.Admin;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class LoginModel(IConfiguration configuration) : PageModel
{
    [BindProperty] public string Username { get; set; } = "";
    [BindProperty] public string Password { get; set; } = "";
    public string? ReturnUrl { get; private set; }
    private string? ExpectedPassword => configuration["Admin:Password"];
    private string? ExpectedUsername => configuration["Admin:Username"];
    public bool Configured => !string.IsNullOrWhiteSpace(ExpectedUsername) && ExpectedPassword is { Length: >= 12 and <= 256 };

    public IActionResult OnGet(string? returnUrl)
    {
        if (User.Identity?.IsAuthenticated == true) return Destination(returnUrl);
        ReturnUrl = returnUrl;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string? returnUrl)
    {
        ReturnUrl = returnUrl;
        bool passwordMatches = Configured && Password is { Length: >= 12 and <= 256 } &&
            CryptographicOperations.FixedTimeEquals(Hash(Password), Hash(ExpectedPassword!));
        if (!passwordMatches || Username is not { Length: > 0 and <= 64 } ||
            !string.Equals(Username.Trim(), ExpectedUsername, StringComparison.OrdinalIgnoreCase))
        {
            ModelState.AddModelError("", "Проверьте логин и пароль.");
            return Page();
        }

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, ExpectedUsername!)],
            CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
        return Destination(returnUrl);
    }

    public async Task<IActionResult> OnPostLogoutAsync()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToPage("/Index");
    }

    private IActionResult Destination(string? returnUrl) => Url.IsLocalUrl(returnUrl)
        ? LocalRedirect(returnUrl!) : RedirectToPage("/Admin/Index");

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
}
