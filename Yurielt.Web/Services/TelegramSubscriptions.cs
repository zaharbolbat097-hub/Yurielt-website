using System.Net.Http.Json;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Yurielt.Web.Data;

namespace Yurielt.Web.Services;

public sealed class TelegramSubscriptions(IServiceScopeFactory scopes, IHttpClientFactory clients,
    IConfiguration config, TelegramSubscriptionPassword access, TelegramOutbox outbox,
    ILogger<TelegramSubscriptions> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!config.GetValue<bool>("Telegram:Subscriptions")) return;
        var token = config["Telegram:BotToken"]?.Trim();
        if (string.IsNullOrEmpty(token) || string.IsNullOrWhiteSpace(access.Value))
        {
            log.LogWarning("Для подписок Telegram нужны токен бота и пароль агентства.");
            return;
        }
        using var client = clients.CreateClient("telegram");
        client.BaseAddress = new Uri($"https://api.telegram.org/bot{token}/");

        // Read pending /stop commands before resuming the queue after a restart.
        using (var startup = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            startup.CancelAfter(TimeSpan.FromSeconds(5));
            await TryReadCommandsAsync(client, startup.Token);
        }
        await Task.WhenAll(PollCommandsAsync(client, ct), outbox.RunAsync(client, ct));
    }

    private async Task PollCommandsAsync(HttpClient client, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));
        while (await timer.WaitForNextTickAsync(ct))
            await TryReadCommandsAsync(client, ct);
    }

    private async Task TryReadCommandsAsync(HttpClient client, CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AgencyDb>();
            await ProcessCommands(client, db, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            log.LogWarning("Ошибка чтения команд Telegram ({Type}, HTTP {Status}).",
                ex.GetType().Name, (ex as HttpRequestException)?.StatusCode);
        }
    }

    private async Task ProcessCommands(HttpClient client, AgencyDb db, CancellationToken ct)
    {
        var offset = await db.Database.SqlQueryRaw<long>("SELECT Offset AS Value FROM BotCursor").SingleAsync(ct);
        using var response = await client.PostAsJsonAsync("getUpdates", new { offset, allowed_updates = new[] { "message" } }, ct);
        response.EnsureSuccessStatusCode();
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        foreach (var update in payload.RootElement.GetProperty("result").EnumerateArray())
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            long next = update.GetProperty("update_id").GetInt64() + 1;
            if (await db.Database.ExecuteSqlAsync($"UPDATE BotCursor SET Offset={next} WHERE Id=1 AND Offset<{next}", ct) == 0)
                continue;
            if (update.TryGetProperty("message", out var message) && message.TryGetProperty("text", out var text)
                && message.GetProperty("chat").GetProperty("type").GetString() == "private")
            {
                long chat = message.GetProperty("chat").GetProperty("id").GetInt64();
                var reply = await HandleMessage(db, chat, text.GetString() ?? "", ct);
                if (reply != null) await db.Database.ExecuteSqlAsync($"INSERT INTO BotDeliveries(Chat,Body) VALUES ({chat},{reply})", ct);
            }
            await tx.CommitAsync(ct);
            outbox.Wake();
        }
    }

    private async Task<string?> HandleMessage(AgencyDb db, long chat, string text, CancellationToken ct)
    {
        if (text == "/stop")
        {
            await db.Database.ExecuteSqlAsync($"DELETE FROM BotVerified WHERE Chat={chat}", ct);
            await db.Database.ExecuteSqlAsync($"DELETE FROM BotDeliveries WHERE Chat={chat} AND State=0", ct);
            return "Подписка отключена.";
        }
        bool subscribed = await db.Database.SqlQuery<long>($"SELECT Chat AS Value FROM BotVerified WHERE Chat={chat}").AnyAsync(ct);
        if (subscribed) return text == "/start" ? "Подписка активна. Отключить — /stop." : null;
        if (text.StartsWith('/')) return "Чтобы получать данные новых заявок, введите пароль агентства в этом личном чате.";
        var expected = access.Value;
        if (string.IsNullOrWhiteSpace(expected)) return "Доступ временно отключён.";
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        await db.Database.ExecuteSqlAsync($"INSERT OR IGNORE INTO BotAttempts(Chat,Since,Attempts) VALUES ({chat},{now},0)", ct);
        var expiry = now - 900;
        await db.Database.ExecuteSqlAsync($"UPDATE BotAttempts SET Since={now},Attempts=0 WHERE Chat={chat} AND Since<={expiry}", ct);
        var count = await db.Database.SqlQuery<int>($"SELECT Attempts AS Value FROM BotAttempts WHERE Chat={chat}").SingleAsync(ct);
        if (count >= 5) return "Слишком много попыток. Попробуйте через 15 минут.";
        if (!CryptographicOperations.FixedTimeEquals(Hash(text.Trim()), Hash(expected)))
        {
            await db.Database.ExecuteSqlAsync($"UPDATE BotAttempts SET Attempts=Attempts+1 WHERE Chat={chat}", ct);
            return "Пароль не принят. Проверьте его и попробуйте ещё раз.";
        }
        await db.Database.ExecuteSqlAsync($"INSERT INTO BotVerified(Chat) VALUES ({chat})", ct);
        await db.Database.ExecuteSqlAsync($"DELETE FROM BotAttempts WHERE Chat={chat}", ct);
        return "Пароль принят. Теперь вы получаете данные новых заявок. Отписаться — /stop.";
    }

    private static byte[] Hash(string text) => SHA256.HashData(Encoding.UTF8.GetBytes(text));

    public static async Task InitializeAsync(AgencyDb db, string? password)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync(Schema);
        var columns = await db.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('BotDeliveries')").ToListAsync();
        if (!columns.Contains("RetryAt"))
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE BotDeliveries ADD COLUMN RetryAt INTEGER NOT NULL DEFAULT 0");
        if (!columns.Contains("Attempts"))
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE BotDeliveries ADD COLUMN Attempts INTEGER NOT NULL DEFAULT 0");
        if (string.IsNullOrWhiteSpace(password))
        {
            await tx.CommitAsync();
            return;
        }
        string version = Convert.ToHexString(Hash(password));
        if (!await db.Database.SqlQuery<string>($"SELECT Version AS Value FROM BotGate WHERE Version={version}").AnyAsync())
        {
            await db.Database.ExecuteSqlRawAsync("DELETE FROM BotVerified; DELETE FROM BotAttempts; DELETE FROM BotDeliveries WHERE State=0; DELETE FROM BotGate;");
            await db.Database.ExecuteSqlAsync($"INSERT INTO BotGate(Version) VALUES ({version})");
        }
        await tx.CommitAsync();
    }

    public const string Schema = """
        CREATE TABLE IF NOT EXISTS BotVerified (Chat INTEGER PRIMARY KEY);
        CREATE TABLE IF NOT EXISTS BotGate (Version TEXT PRIMARY KEY);
        CREATE TABLE IF NOT EXISTS BotAttempts (Chat INTEGER PRIMARY KEY, Since INTEGER NOT NULL, Attempts INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS BotCursor (Id INTEGER PRIMARY KEY, Offset INTEGER NOT NULL);
        INSERT OR IGNORE INTO BotCursor VALUES (1,0);
        CREATE TABLE IF NOT EXISTS BotDeliveries (
            Id INTEGER PRIMARY KEY, Chat INTEGER NOT NULL, InquiryId INTEGER, Body TEXT NOT NULL, State INTEGER NOT NULL DEFAULT 0);
        CREATE INDEX IF NOT EXISTS IX_BotDeliveries_State ON BotDeliveries(State,Id);
        DROP TRIGGER IF EXISTS QueueTelegramSubscriptions;
        CREATE TRIGGER IF NOT EXISTS QueueVerifiedSubscribers AFTER INSERT ON Inquiries
        BEGIN
            INSERT INTO BotDeliveries(Chat,InquiryId,Body)
            SELECT Chat,NEW.Id,'' FROM BotVerified;
        END;
        """;
}

public sealed record TelegramSubscriptionPassword(string? Value)
{
    public override string ToString() => nameof(TelegramSubscriptionPassword);
}
