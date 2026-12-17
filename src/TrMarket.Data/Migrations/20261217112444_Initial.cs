using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace TrMarket.Data.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "trmarket");

            migrationBuilder.CreateTable(
                name: "ApiClients",
                schema: "trmarket",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Username = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PasswordHash = table.Column<string>(type: "text", nullable: false),
                    Role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ApiKeyHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Plan = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ApiClients", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Companies",
                schema: "trmarket",
                columns: table => new
                {
                    Ticker = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Sector = table.Column<string>(type: "text", nullable: true),
                    Indices = table.Column<string[]>(type: "text[]", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Companies", x => x.Ticker);
                });

            migrationBuilder.CreateTable(
                name: "Events",
                schema: "trmarket",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    KapDisclosureId = table.Column<long>(type: "bigint", nullable: false),
                    Ticker = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    PublishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    IngestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TitleTr = table.Column<string>(type: "text", nullable: false),
                    BodyTr = table.Column<string>(type: "text", nullable: false),
                    SourceUrl = table.Column<string>(type: "text", nullable: false),
                    Type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Importance = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    TitleEn = table.Column<string>(type: "text", nullable: true),
                    SummaryEn = table.Column<string>(type: "text", nullable: true),
                    FieldsJson = table.Column<string>(type: "jsonb", nullable: true),
                    KeyDate = table.Column<DateOnly>(type: "date", nullable: true),
                    EnrichmentStatus = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    EnrichmentAttempts = table.Column<int>(type: "integer", nullable: false),
                    EnrichedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DispatchedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Events", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FundPrices",
                schema: "trmarket",
                columns: table => new
                {
                    FundCode = table.Column<string>(type: "text", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Price = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FundPrices", x => new { x.FundCode, x.Date });
                });

            migrationBuilder.CreateTable(
                name: "Funds",
                schema: "trmarket",
                columns: table => new
                {
                    Code = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Manager = table.Column<string>(type: "text", nullable: true),
                    FundType = table.Column<string>(type: "text", nullable: true),
                    Currency = table.Column<string>(type: "text", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Funds", x => x.Code);
                });

            migrationBuilder.CreateTable(
                name: "JobRuns",
                schema: "trmarket",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Job = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FinishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Succeeded = table.Column<bool>(type: "boolean", nullable: false),
                    Processed = table.Column<int>(type: "integer", nullable: false),
                    Error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobRuns", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "UsageCounters",
                schema: "trmarket",
                columns: table => new
                {
                    ApiClientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    Count = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UsageCounters", x => new { x.ApiClientId, x.Day });
                });

            migrationBuilder.CreateTable(
                name: "WebhookSubscriptions",
                schema: "trmarket",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ApiClientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Url = table.Column<string>(type: "text", nullable: false),
                    Secret = table.Column<string>(type: "text", nullable: false),
                    Types = table.Column<string[]>(type: "text[]", nullable: false),
                    Tickers = table.Column<string[]>(type: "text[]", nullable: false),
                    MinImportance = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebhookSubscriptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WebhookSubscriptions_ApiClients_ApiClientId",
                        column: x => x.ApiClientId,
                        principalSchema: "trmarket",
                        principalTable: "ApiClients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WebhookDeliveries",
                schema: "trmarket",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SubscriptionId = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastError = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DeliveredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebhookDeliveries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WebhookDeliveries_Events_EventId",
                        column: x => x.EventId,
                        principalSchema: "trmarket",
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_WebhookDeliveries_WebhookSubscriptions_SubscriptionId",
                        column: x => x.SubscriptionId,
                        principalSchema: "trmarket",
                        principalTable: "WebhookSubscriptions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                schema: "trmarket",
                table: "ApiClients",
                columns: new[] { "Id", "ApiKeyHash", "CreatedAt", "IsActive", "PasswordHash", "Plan", "Role", "Username" },
                values: new object[,]
                {
                    { new Guid("14f58275-d671-4944-b7e0-67722c3e57c3"), null, new DateTimeOffset(new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), true, "AQAAAAIAAYagAAAAEEzXgrYm0c0GDy0edA/QKFtzIIM/fuhuOKuIr7ytlhMozPBlqm3G/YAA1ZRPZthqBA==", "Business", "Admin", "admin" },
                    { new Guid("1edd263c-1c8b-4369-bd8c-b4b5b224d264"), null, new DateTimeOffset(new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), true, "AQAAAAIAAYagAAAAEIp6wmclZw5N/54X1vO3PLwLpjiW84pT5QBP4J294JdM+1P9WTWZl1NEXF0z8KW5Tg==", "Developer", "User", "testuser" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_ApiClients_ApiKeyHash",
                schema: "trmarket",
                table: "ApiClients",
                column: "ApiKeyHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ApiClients_Username",
                schema: "trmarket",
                table: "ApiClients",
                column: "Username",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Events_EnrichmentStatus",
                schema: "trmarket",
                table: "Events",
                column: "EnrichmentStatus");

            migrationBuilder.CreateIndex(
                name: "IX_Events_KapDisclosureId",
                schema: "trmarket",
                table: "Events",
                column: "KapDisclosureId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Events_PublishedAt_KapDisclosureId",
                schema: "trmarket",
                table: "Events",
                columns: new[] { "PublishedAt", "KapDisclosureId" });

            migrationBuilder.CreateIndex(
                name: "IX_Events_Ticker_PublishedAt",
                schema: "trmarket",
                table: "Events",
                columns: new[] { "Ticker", "PublishedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Events_Type_KeyDate",
                schema: "trmarket",
                table: "Events",
                columns: new[] { "Type", "KeyDate" });

            migrationBuilder.CreateIndex(
                name: "IX_JobRuns_Job_StartedAt",
                schema: "trmarket",
                table: "JobRuns",
                columns: new[] { "Job", "StartedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_JobRuns_StartedAt",
                schema: "trmarket",
                table: "JobRuns",
                column: "StartedAt");

            migrationBuilder.CreateIndex(
                name: "IX_WebhookDeliveries_EventId",
                schema: "trmarket",
                table: "WebhookDeliveries",
                column: "EventId");

            migrationBuilder.CreateIndex(
                name: "IX_WebhookDeliveries_Status_NextAttemptAt",
                schema: "trmarket",
                table: "WebhookDeliveries",
                columns: new[] { "Status", "NextAttemptAt" });

            migrationBuilder.CreateIndex(
                name: "IX_WebhookDeliveries_SubscriptionId",
                schema: "trmarket",
                table: "WebhookDeliveries",
                column: "SubscriptionId");

            migrationBuilder.CreateIndex(
                name: "IX_WebhookSubscriptions_ApiClientId",
                schema: "trmarket",
                table: "WebhookSubscriptions",
                column: "ApiClientId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Companies",
                schema: "trmarket");

            migrationBuilder.DropTable(
                name: "FundPrices",
                schema: "trmarket");

            migrationBuilder.DropTable(
                name: "Funds",
                schema: "trmarket");

            migrationBuilder.DropTable(
                name: "JobRuns",
                schema: "trmarket");

            migrationBuilder.DropTable(
                name: "UsageCounters",
                schema: "trmarket");

            migrationBuilder.DropTable(
                name: "WebhookDeliveries",
                schema: "trmarket");

            migrationBuilder.DropTable(
                name: "Events",
                schema: "trmarket");

            migrationBuilder.DropTable(
                name: "WebhookSubscriptions",
                schema: "trmarket");

            migrationBuilder.DropTable(
                name: "ApiClients",
                schema: "trmarket");
        }
    }
}
