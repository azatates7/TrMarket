using Microsoft.EntityFrameworkCore;
using TrMarket.Common.Domain;
using TrMarket.Data.Entities;
using TrMarket.Data.Seed;

namespace TrMarket.Data;

/// <summary>
/// The single PostgreSQL database shared by the API and the Worker.
/// </summary>
/// <param name="options">EF Core options configured with Npgsql by the host.</param>
public sealed class MarketDbContext(DbContextOptions<MarketDbContext> options) : DbContext(options)
{
    /// <summary>
    /// All tables, and the migrations history, live in this schema.
    /// </summary>
    /// <remarks>
    /// The database is shared with MatchForecast on Supabase, so nothing may land in public.
    /// </remarks>
    public const string Schema = "trmarket";

    public DbSet<Company> Companies => Set<Company>();
    public DbSet<DisclosureEvent> Events => Set<DisclosureEvent>();
    public DbSet<Fund> Funds => Set<Fund>();
    public DbSet<FundPrice> FundPrices => Set<FundPrice>();
    public DbSet<ApiClient> ApiClients => Set<ApiClient>();
    public DbSet<WebhookSubscription> WebhookSubscriptions => Set<WebhookSubscription>();
    public DbSet<WebhookDelivery> WebhookDeliveries => Set<WebhookDelivery>();
    public DbSet<UsageCounter> UsageCounters => Set<UsageCounter>();
    public DbSet<JobRun> JobRuns => Set<JobRun>();

    /// <summary>
    /// Stores every enum as its name instead of an int, the same convention MatchForecast uses.
    /// </summary>
    /// <param name="configurationBuilder">The EF Core conventions builder.</param>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<EventType>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<Importance>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<Plan>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<ClientRole>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<EnrichmentStatus>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<DeliveryStatus>().HaveConversion<string>().HaveMaxLength(16);
    }

    /// <summary>
    /// Configures table names, keys and the indexes that the API queries rely on.
    /// </summary>
    /// <param name="modelBuilder">The EF Core model builder.</param>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<Company>(e =>
        {
            e.ToTable("Companies");
            e.HasKey(x => x.Ticker);
            e.Property(x => x.Ticker).HasMaxLength(16);
        });

        modelBuilder.Entity<DisclosureEvent>(e =>
        {
            e.ToTable("Events");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.KapDisclosureId).IsUnique();
            e.HasIndex(x => new { x.PublishedAt, x.KapDisclosureId });
            e.HasIndex(x => new { x.Ticker, x.PublishedAt });
            e.HasIndex(x => new { x.Type, x.KeyDate });
            e.HasIndex(x => x.EnrichmentStatus);
            e.Property(x => x.Ticker).HasMaxLength(16);
            e.Property(x => x.FieldsJson).HasColumnType("jsonb");
        });

        modelBuilder.Entity<Fund>(e =>
        {
            e.ToTable("Funds");
            e.HasKey(x => x.Code);
            e.Property(x => x.Code).HasMaxLength(8);
        });

        modelBuilder.Entity<FundPrice>(e =>
        {
            e.ToTable("FundPrices");
            e.HasKey(x => new { x.FundCode, x.Date });
            e.Property(x => x.Price).HasPrecision(18, 6);
        });

        modelBuilder.Entity<ApiClient>(e =>
        {
            e.ToTable("ApiClients");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Username).IsUnique();
            e.Property(x => x.Username).HasMaxLength(64);
            e.HasIndex(x => x.ApiKeyHash).IsUnique();
            e.Property(x => x.ApiKeyHash).HasMaxLength(64);
            e.HasData(SeedClients.All());
        });

        modelBuilder.Entity<WebhookSubscription>(e =>
        {
            e.ToTable("WebhookSubscriptions");
            e.HasKey(x => x.Id);
            e.HasOne(x => x.ApiClient).WithMany().HasForeignKey(x => x.ApiClientId);
            e.PrimitiveCollection(x => x.Types).ElementType().HasConversion<string>();
        });

        modelBuilder.Entity<WebhookDelivery>(e =>
        {
            e.ToTable("WebhookDeliveries");
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Subscription).WithMany().HasForeignKey(x => x.SubscriptionId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Event).WithMany().HasForeignKey(x => x.EventId);
            e.HasIndex(x => new { x.Status, x.NextAttemptAt });
        });

        modelBuilder.Entity<JobRun>(e =>
        {
            e.ToTable("JobRuns");
            e.HasKey(x => x.Id);
            e.Property(x => x.Job).HasMaxLength(64);
            e.Property(x => x.Error).HasMaxLength(2000);
            e.HasIndex(x => new { x.Job, x.StartedAt });
            e.HasIndex(x => x.StartedAt);
        });

        modelBuilder.Entity<UsageCounter>(e =>
        {
            e.ToTable("UsageCounters");
            e.HasKey(x => new { x.ApiClientId, x.Day });
        });
    }
}
