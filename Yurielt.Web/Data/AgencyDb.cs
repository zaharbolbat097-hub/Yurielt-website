using Microsoft.EntityFrameworkCore;

namespace Yurielt.Web.Data;

public sealed class AgencyDb(DbContextOptions<AgencyDb> options) : DbContext(options)
{
    public DbSet<Listing> Listings => Set<Listing>();
    public DbSet<Settlement> Settlements => Set<Settlement>();
    public DbSet<Agent> Agents => Set<Agent>();
    public DbSet<ListingPhoto> Photos => Set<ListingPhoto>();
    public DbSet<Inquiry> Inquiries => Set<Inquiry>();
    public DbSet<Office> Offices => Set<Office>();
    public DbSet<SiteContent> SiteContents => Set<SiteContent>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Listing>().HasIndex(x => new { x.Status, x.Deal, x.SettlementId });
        model.Entity<Listing>().Property(x => x.Revision).IsConcurrencyToken();
        model.Entity<Settlement>().HasIndex(x => new { x.Name, x.District }).IsUnique();
        model.Entity<ListingPhoto>().HasIndex(x => x.Key).IsUnique();
        model.Entity<ListingPhoto>().HasOne(x => x.Property).WithMany(x => x.Photos)
            .HasForeignKey(x => x.ListingId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<Inquiry>().HasIndex(x => new { x.Notification, x.CreatedAt });
        model.Entity<SiteContent>().Property(x => x.Revision).IsConcurrencyToken();
    }

    public async Task InitializeAsync(CancellationToken ct)
    {
        var created = await Database.EnsureCreatedAsync(ct);
        await InitializeSiteContentAsync(ct);
        if (!created) return;
        var places = new (string Name, string District)[]
        {
            ("Гродно", "Гродненский"), ("Гожа", "Гродненский"), ("Озёры", "Гродненский"),
            ("Скидель", "Гродненский"), ("Поречье", "Гродненский"), ("Коробчицы", "Гродненский"),
            ("Лида", "Лидский"), ("Волковыск", "Волковысский"), ("Слоним", "Слонимский"),
            ("Ошмяны", "Ошмянский"), ("Сморгонь", "Сморгонский"), ("Новогрудок", "Новогрудский"),
            ("Щучин", "Щучинский"), ("Рожанка", "Щучинский"), ("Дятлово", "Дятловский"),
            ("Зельва", "Зельвенский"), ("Мосты", "Мостовский"), ("Берестовица", "Берестовицкий"),
            ("Вороново", "Вороновский"), ("Ивье", "Ивьевский"), ("Свислочь", "Свислочский"),
            ("Островец", "Островецкий"), ("Кореличи", "Кореличский"), ("Сопоцкин", "Гродненский")
        };
        Settlements.AddRange(places.Select(x => new Settlement { Name = x.Name, District = x.District }));
        Offices.AddRange(
            new Office { Title = "Офис на Карла Маркса", Address = "Гродно, ул. Карла Маркса, 30", Phone = "+375 (33) 911-17-41", Email = "yrielt.grodno@mail.ru" },
            new Office { Title = "Офис на Горького", Address = "Гродно, ул. Максима Горького, 63", Phone = "+375 (29) 770-98-54", Email = "yrielt.grodno@mail.ru" });
        await SaveChangesAsync(ct);
    }

    public async Task<SiteContent> ReadSiteContentAsync(CancellationToken ct) =>
        await SiteContents.AsNoTracking().SingleAsync(x => x.Id == SiteContent.SingletonId, ct);

    private async Task InitializeSiteContentAsync(CancellationToken ct)
    {
        await Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS SiteContents (
                Id INTEGER NOT NULL PRIMARY KEY,
                Revision INTEGER NOT NULL,
                HeroRegion TEXT NOT NULL,
                HeroHeading TEXT NOT NULL,
                HeroAccent TEXT NOT NULL,
                CallbackHeading TEXT NOT NULL,
                CallbackText TEXT NOT NULL,
                AboutHeading TEXT NOT NULL,
                AboutText TEXT NOT NULL
            )
            """, ct);

        var defaults = new SiteContent();
        await Database.ExecuteSqlAsync($"""
            INSERT OR IGNORE INTO SiteContents
                (Id, Revision, HeroRegion, HeroHeading, HeroAccent, CallbackHeading, CallbackText, AboutHeading, AboutText)
            VALUES
                ({defaults.Id}, {defaults.Revision}, {defaults.HeroRegion}, {defaults.HeroHeading}, {defaults.HeroAccent},
                 {defaults.CallbackHeading}, {defaults.CallbackText}, {defaults.AboutHeading}, {defaults.AboutText})
            """, ct);
    }
}

public enum Deal { Sale = 1, Rent }
public enum PropertyKind { Apartment = 1, Room, House, Cottage, Land, Commercial, Garage }
public enum ListingStatus { Draft = 0, Published, Sold, Rented, Archived }
public enum InquiryKind { Viewing = 1, Owner }
public enum NotificationStatus { Pending = 0, Sending, Sent, NeedsAttention }

public sealed class Settlement
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string District { get; set; } = "";
}

public sealed class Listing
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public Deal Deal { get; set; }
    public PropertyKind Kind { get; set; }
    public ListingStatus Status { get; set; }
    public int SettlementId { get; set; }
    public Settlement Settlement { get; set; } = null!;
    public string Address { get; set; } = "";
    public long? PriceMinor { get; set; }
    public double? Area { get; set; }
    public int? Rooms { get; set; }
    public string Floor { get; set; } = "";
    public string Description { get; set; } = "";
    public int? AgentId { get; set; }
    public Agent? Agent { get; set; }
    public long UpdatedAt { get; set; }
    public int Revision { get; set; }
    public List<ListingPhoto> Photos { get; set; } = [];
    public ListingPhoto? Cover => Photos.OrderBy(p => p.Position).ThenBy(p => p.Id).FirstOrDefault();
}

public sealed class ListingPhoto
{
    public int Id { get; set; }
    public int ListingId { get; set; }
    public Listing Property { get; set; } = null!;
    public string Key { get; set; } = "";
    public int Position { get; set; }
}

public sealed class Agent
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Role { get; set; } = "";
    public string Specialty { get; set; } = "";
    public string Biography { get; set; } = "";
    public string Phone { get; set; } = "";
    public string PhotoKey { get; set; } = "";
    public bool Published { get; set; }
}

public sealed class Inquiry
{
    public int Id { get; set; }
    public InquiryKind Kind { get; set; }
    public int? ListingId { get; set; }
    public string ListingTitle { get; set; } = "";
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public long CreatedAt { get; set; }
    public string Status { get; set; } = "Новая";
    public NotificationStatus Notification { get; set; }
    public long NotifyAfter { get; set; }
}

public sealed class Office
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Address { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
}
