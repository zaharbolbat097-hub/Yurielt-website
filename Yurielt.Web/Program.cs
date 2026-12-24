using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Yurielt.Web.Data;
using Yurielt.Web.Services;

var builder = WebApplication.CreateBuilder(args);
var dataDirectory = Path.GetFullPath(builder.Configuration["DataDirectory"]
    ?? Path.Combine(builder.Environment.ContentRootPath, "App_Data"));
Directory.CreateDirectory(dataDirectory);

var culture = CultureInfo.GetCultureInfo("ru-BY");
CultureInfo.DefaultThreadCurrentCulture = culture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("ru-RU");

builder.Services.AddDbContext<AgencyDb>(options => options.UseSqlite(
    new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
    {
        DataSource = Path.Combine(dataDirectory, "agency.sqlite3"),
        ForeignKeys = true
    }.ToString()));
builder.Services.AddSingleton(new PhotoStorage(Path.Combine(dataDirectory, "photos")));
builder.Services.AddSingleton<PhotoPreviews>();
builder.Services.AddScoped<Catalog>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddRazorPages(options =>
{
    options.Conventions.AuthorizeFolder("/Admin");
    options.Conventions.AllowAnonymousToPage("/Admin/Login");
});
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.LoginPath = "/admin/login";
    options.Cookie.Name = "Yurielt.SiteManager";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;
});
builder.Services.AddAuthorization();
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.MimeTypes = ["text/css", "text/javascript", "application/javascript", "image/svg+xml"];
});
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(
    Directory.CreateDirectory(Path.Combine(dataDirectory, "keys")).FullName));
builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = 85L * 1024 * 1024);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 85L * 1024 * 1024);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("lead", context => ByAddress(context, 8, TimeSpan.FromMinutes(10)));
    options.AddPolicy("login", context => ByAddress(context, 12, TimeSpan.FromMinutes(10)));
});
builder.Services.AddHttpClient("telegram", client => client.Timeout = TimeSpan.FromSeconds(15))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
    .RemoveAllLoggers();
builder.Services.AddHostedService<TelegramNotifications>();
builder.Services.AddSingleton<TelegramOutbox>();
var subscriptionPassword = new TelegramSubscriptionPassword(builder.Configuration["Telegram:AccessWord"]);
builder.Services.AddSingleton(subscriptionPassword);
builder.Services.AddHostedService<TelegramSubscriptions>();
builder.Services.Configure<ForwardedHeadersOptions>(options =>
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto);

var app = builder.Build();
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AgencyDb>();
    await db.InitializeAsync(app.Lifetime.ApplicationStopping);
    if (app.Configuration.GetValue<bool>("Telegram:Subscriptions"))
        await TelegramSubscriptions.InitializeAsync(db, subscriptionPassword.Value);
}

app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    await next();
});
app.UseResponseCompression();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = file =>
    {
        file.Context.Response.Headers.CacheControl = file.Context.Request.Query.ContainsKey("v")
            ? "public,max-age=31536000,immutable"
            : "public,max-age=86400";
    }
});
app.UseWhen(
    context => HttpMethods.IsGet(context.Request.Method) &&
        context.Request.GetTypedHeaders().Accept?.Any(type => type.MediaType.Value == "text/html") == true,
    pages => pages.UseStatusCodePagesWithReExecute("/Error"));
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/photos/{key}", async (string key, string? size, HttpContext context, AgencyDb db,
    PhotoStorage storage, PhotoPreviews previews, CancellationToken ct) =>
{
    if (!storage.TryGetPath(key, out var path, out var mime)) return Results.NotFound();
    var isAdmin = context.User.Identity?.IsAuthenticated == true;
    var permitted = await db.Photos.AnyAsync(p => p.Key == key &&
        (isAdmin || p.Property.Status == ListingStatus.Published), ct) ||
        await db.Agents.AnyAsync(a => a.PhotoKey == key && (isAdmin || a.Published), ct);
    if (!permitted || !File.Exists(path)) return Results.NotFound();
    context.Response.Headers.CacheControl = "private, no-store";
    var preview = await previews.GetAsync(path, size, ct);
    if (preview != null) return Results.File(preview, "image/webp");
    return File.Exists(path) ? Results.File(path, mime) : Results.NotFound();
});
app.MapRazorPages();
app.Run();

static RateLimitPartition<string> ByAddress(HttpContext context, int limit, TimeSpan window)
{
    if (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
        return RateLimitPartition.GetNoLimiter("read");
    return RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "local", _ =>
        new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = window, QueueLimit = 0 });
}
