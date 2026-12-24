using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Yurielt.Web.Data;

namespace Yurielt.Web.Services;

public sealed class TelegramOutbox(IServiceScopeFactory scopes, TimeProvider clock, ILogger<TelegramOutbox> log) : IDisposable
{
    private readonly SemaphoreSlim pending = new(0);

    public void Wake()
    {
        if (pending.CurrentCount == 0) pending.Release();
    }

    public async Task RunAsync(HttpClient client, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AgencyDb>();
                await DeliverDueAsync(client, db, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                log.LogWarning("Не удалось обработать очередь Telegram ({ErrorType}).", ex.GetType().Name);
            }
            // The database also holds scheduled retries and work left over from an earlier run.
            await pending.WaitAsync(TimeSpan.FromSeconds(3), ct);
        }
    }

    private async Task DeliverDueAsync(HttpClient client, AgencyDb db, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var now = clock.GetUtcNow().ToUnixTimeSeconds();
            // The claim outlives the 15 s HTTP timeout, but expires if the process is interrupted.
            var lease = now + 60;
            var rows = await db.Database.SqlQuery<Delivery>($"""
                UPDATE BotDeliveries SET RetryAt={lease}, Attempts=Attempts+1
                WHERE Id=(SELECT Id FROM BotDeliveries WHERE State=0 AND RetryAt<={now} ORDER BY Id LIMIT 1)
                RETURNING Id, Chat, Body, InquiryId, Attempts
                """).ToListAsync(ct);
            if (rows.Count == 0) return;
            var entry = rows.Single();
            var text = await GetTextAsync(db, entry, ct);
            if (text is null)
            {
                await FinishAsync(db, entry.Id, lease, confirmed: false);
                continue;
            }

            var response = await SendAsync(client, entry.Chat, text, ct);
            if (response.Ok)
            {
                await FinishAsync(db, entry.Id, lease, confirmed: true);
                continue;
            }

            if (response.ErrorCode == 403)
            {
                await using var tx = await db.Database.BeginTransactionAsync(CancellationToken.None);
                await FinishAsync(db, entry.Id, lease, confirmed: false);
                await db.Database.ExecuteSqlAsync($"DELETE FROM BotVerified WHERE Chat={entry.Chat}");
                await db.Database.ExecuteSqlAsync($"DELETE FROM BotDeliveries WHERE Chat={entry.Chat} AND State=0");
                await tx.CommitAsync();
                continue;
            }
            if (response.ErrorCode == 400)
            {
                await FinishAsync(db, entry.Id, lease, confirmed: false);
                log.LogWarning("Telegram отклонил сообщение №{Id} (400).", entry.Id);
                continue;
            }

            var delay = response.ErrorCode == 429
                ? Math.Max(1, response.Parameters?.RetryAfter ?? 30)
                : Math.Min(300, 3 * (1 << Math.Min(7, entry.Attempts - 1)));
            var retryAt = clock.GetUtcNow().ToUnixTimeSeconds() + delay;
            await db.Database.ExecuteSqlAsync($"""
                UPDATE BotDeliveries SET RetryAt={retryAt} WHERE Id={entry.Id} AND State=0 AND RetryAt={lease}
                """);
            log.LogWarning("Доставка Telegram №{Id} не подтверждена (код {Code}). Повтор через {Delay} с.",
                entry.Id, response.ErrorCode, delay);
        }
    }

    private static async Task<string?> GetTextAsync(AgencyDb db, Delivery entry, CancellationToken ct)
    {
        if (entry.InquiryId is not int inquiryId) return entry.Body;
        var inquiry = await db.Inquiries.AsNoTracking().SingleOrDefaultAsync(i => i.Id == inquiryId, ct);
        if (inquiry == null) return null;
        if (!await db.Database.SqlQuery<long>($"SELECT Chat AS Value FROM BotVerified WHERE Chat={entry.Chat}").AnyAsync(ct))
            return null;

        var kind = inquiry.Kind == InquiryKind.Viewing ? "Запись на просмотр" : "Обратный звонок";
        var body = $"Заявка №{inquiry.Id} · {kind}\nИмя: {inquiry.Name}\nТелефон: {inquiry.Phone}";
        if (inquiry.ListingId.HasValue) body += $"\nОбъект №{inquiry.ListingId}: {inquiry.ListingTitle}";
        return body;
    }

    private static async Task<BotResponse> SendAsync(HttpClient client, long chat, string text, CancellationToken ct)
    {
        int? status = null;
        try
        {
            using var response = await client.PostAsJsonAsync("sendMessage", new { chat_id = chat, text, protect_content = true }, ct);
            status = (int)response.StatusCode;
            if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var result = await response.Content.ReadFromJsonAsync<BotResponse>(cancellationToken: ct);
                if (response.IsSuccessStatusCode && result != null) return result;
                return new BotResponse(false, status, result?.Parameters);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException or JsonException)
        {
            // An interrupted response must not permanently remove the item from the queue.
        }
        return new BotResponse(false, status, null);
    }

    private static Task FinishAsync(AgencyDb db, long id, long lease, bool confirmed)
    {
        // Persist Telegram's response even when the host is shutting down.
        var state = confirmed ? 1 : 2;
        return db.Database.ExecuteSqlAsync($"""
            UPDATE BotDeliveries SET State={state}, RetryAt=0 WHERE Id={id} AND State=0 AND RetryAt={lease}
            """);
    }

    public void Dispose() => pending.Dispose();

    private sealed record Delivery(long Id, long Chat, string Body, int? InquiryId, int Attempts);
    private sealed record BotResponse(bool Ok, [property: JsonPropertyName("error_code")] int? ErrorCode, BotParameters? Parameters);
    private sealed record BotParameters([property: JsonPropertyName("retry_after")] int? RetryAfter);
}
