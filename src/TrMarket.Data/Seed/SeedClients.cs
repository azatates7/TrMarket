using TrMarket.Common.Domain;
using TrMarket.Data.Entities;

namespace TrMarket.Data.Seed;

/// <summary>
/// Test accounts written to the database by the migration that includes them (HasData).
/// </summary>
/// <remarks>
/// Every value is a constant: a hash generated at runtime would get a new salt on each build and EF Core would see a model change in every migration.
/// The hashes are ASP.NET Core Identity V3 (PBKDF2-HMAC-SHA512, 100,000 iterations, 128-bit salt), the same format PasswordHasher verifies.
/// The plain passwords are not stored in the repository.
/// These accounts reach the production database too, so change their passwords or remove them with a migration before going live.
/// </remarks>
public static class SeedClients
{
    public static readonly Guid AdminId = Guid.Parse("14f58275-d671-4944-b7e0-67722c3e57c3");
    public static readonly Guid TestUserId = Guid.Parse("1edd263c-1c8b-4369-bd8c-b4b5b224d264");

    private static readonly DateTimeOffset SeededAt = new(2026, 12, 10, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// The seeded accounts: an admin on the Business plan and a normal user on the Developer plan.
    /// </summary>
    /// <returns>The rows passed to HasData.</returns>
    public static ApiClient[] All() =>
    [
        new ApiClient
        {
            Id = AdminId,
            Username = "admin",
            PasswordHash = "AQAAAAIAAYagAAAAEEzXgrYm0c0GDy0edA/QKFtzIIM/fuhuOKuIr7ytlhMozPBlqm3G/YAA1ZRPZthqBA==",
            Role = ClientRole.Admin,
            Plan = Plan.Business,
            IsActive = true,
            CreatedAt = SeededAt
        },
        new ApiClient
        {
            Id = TestUserId,
            Username = "testuser",
            PasswordHash = "AQAAAAIAAYagAAAAEIp6wmclZw5N/54X1vO3PLwLpjiW84pT5QBP4J294JdM+1P9WTWZl1NEXF0z8KW5Tg==",
            Role = ClientRole.User,
            Plan = Plan.Developer,
            IsActive = true,
            CreatedAt = SeededAt
        }
    ];
}
