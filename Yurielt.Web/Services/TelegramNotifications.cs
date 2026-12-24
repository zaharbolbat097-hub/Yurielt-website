using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Yurielt.Web.Data;

namespace Yurielt.Web.Services;

public sealed class TelegramNotifications(
    IServiceScopeFactory scopes,
    IHttpClientFactory clients,
    IConfiguration configuration,
    TimeProvider clock,
    ILogger<TelegramNotifications> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (configuration.GetValue<bool>("Telegram:Subscriptions")) return;
        var token = configuration["Telegram:BotToken"];
        var chat = configuration["Telegram:ChatId"];
        if (string.IsNullOrWhiteSpace(token) || !long.TryParse(chat, out var chatId) || chatId <= 0) return;

        await using (var startup = scopes.CreateAsyncScope())
        {
            var db = startup.ServiceProvider.GetRequiredService<AgencyDb>();
            await db.Inquiries.Where(x => x.Notification == NotificationStatus.Sending)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Notification, NotificationStatus.NeedsAttention), stoppingToken);
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10), clock);
        do
        {
            try
            {
                await ProcessNextAsync(token, chatId, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning("Не удалось обработать очередь Telegram. Тип ошибки: {ErrorType}.", ex.GetType().Name);
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task ProcessNextAsync(string token, long chatId, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AgencyDb>();
        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        var inquiry = await db.Inquiries.AsNoTracking()
            .Where(x => x.Notification == NotificationStatus.Pending && x.NotifyAfter <= now)
            .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).FirstOrDefaultAsync(ct);
        if (inquiry is null) return;

        var claimed = await db.Inquiries.Where(x => x.Id == inquiry.Id && x.Notification == NotificationStatus.Pending)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Notification, NotificationStatus.Sending), ct);
        if (claimed == 0) return;

        var text = inquiry.Kind == InquiryKind.Viewing
            ? $"Заявка на просмотр №{inquiry.Id}\nОбъект: {inquiry.ListingTitle} (№{inquiry.ListingId})"
            : $"Заявка от собственника №{inquiry.Id}";
        text += "\nИмя и телефон доступны в админке.";
        object? markup = null;
        if (Uri.TryCreate(configuration["PublicUrl"], UriKind.Absolute, out var site) && site.Scheme == "https")
        {
            var url = new Uri(site, $"/admin/inquiry/{inquiry.Id}").AbsoluteUri;
            markup = new { inline_keyboard = new[] { new[] { new { text = "Открыть заявку", url } } } };
        }

        var result = NotificationStatus.NeedsAttention;
        var retryAt = 0L;
        try
        {
            using var response = await clients.CreateClient("telegram").PostAsJsonAsync(
                $"https://api.telegram.org/bot{token}/sendMessage",
                new { chat_id = chatId, text, reply_markup = markup }, ct);
            if (response.IsSuccessStatusCode)
            {
                var accepted = await response.Content.ReadFromJsonAsync<BotResponse>(cancellationToken: ct);
                if (accepted?.Ok == true) result = NotificationStatus.Sent;
            }
            else if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                result = NotificationStatus.Pending;
                var denied = await response.Content.ReadFromJsonAsync<BotResponse>(cancellationToken: ct);
                retryAt = now + Math.Max(30, denied?.Parameters?.RetryAfter ?? 30);
            }
            else
            {
                logger.LogWarning("Telegram вернул код {Status} для заявки {Id}.", (int)response.StatusCode, inquiry.Id);
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            logger.LogWarning("Доставка Telegram не подтверждена для заявки {Id}.", inquiry.Id);
        }

        await db.Inquiries.Where(x => x.Id == inquiry.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Notification, result).SetProperty(x => x.NotifyAfter, retryAt), ct);
    }

    private sealed record BotResponse(bool Ok, BotParameters? Parameters);
    private sealed record BotParameters(
        [property: System.Text.Json.Serialization.JsonPropertyName("retry_after")] int RetryAfter);
}
