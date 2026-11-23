using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URLShortener.Management.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CreatedOutbox",
                columns: table => new
                {
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UrlId = table.Column<long>(type: "bigint", nullable: false),
                    OriginalUrl = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: false),
                    CreatedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    PublishedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CreatedOutbox", x => x.EventId);
                });

            migrationBuilder.CreateTable(
                name: "DeletedOutbox",
                columns: table => new
                {
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UrlId = table.Column<long>(type: "bigint", nullable: false),
                    DeletedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    PublishedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeletedOutbox", x => x.EventId);
                });

            migrationBuilder.CreateTable(
                name: "IdempotencyRequests",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OwnerId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    Key = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    RequestHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    UrlId = table.Column<long>(type: "bigint", nullable: false),
                    CreatedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IdempotencyRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Urls",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "0, 1"),
                    OriginalUrl = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: false),
                    OwnerId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    VisitCount = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    Published = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    CreatedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Urls", x => x.Id);
                    table.CheckConstraint("CK_Urls_Id_Capacity", "[Id] >= 0 AND [Id] < 281474976710656");
                    table.CheckConstraint("CK_Urls_OriginalUrl_Http", "([OriginalUrl] LIKE N'http://%' OR [OriginalUrl] LIKE N'https://%') AND [OriginalUrl] NOT LIKE N'% %'");
                    table.CheckConstraint("CK_Urls_VisitCount_NonNegative", "[VisitCount] >= 0");
                });

            migrationBuilder.CreateTable(
                name: "VisitedInbox",
                columns: table => new
                {
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UrlId = table.Column<long>(type: "bigint", nullable: false),
                    VisitedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ReceivedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ProcessedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VisitedInbox", x => x.EventId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CreatedOutbox_PublishedUtc",
                table: "CreatedOutbox",
                column: "PublishedUtc");

            migrationBuilder.CreateIndex(
                name: "IX_DeletedOutbox_PublishedUtc",
                table: "DeletedOutbox",
                column: "PublishedUtc");

            migrationBuilder.CreateIndex(
                name: "IX_IdempotencyRequests_OwnerId_Key",
                table: "IdempotencyRequests",
                columns: new[] { "OwnerId", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Urls_OwnerId_CreatedUtc",
                table: "Urls",
                columns: new[] { "OwnerId", "CreatedUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_VisitedInbox_ProcessedUtc",
                table: "VisitedInbox",
                column: "ProcessedUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CreatedOutbox");

            migrationBuilder.DropTable(
                name: "DeletedOutbox");

            migrationBuilder.DropTable(
                name: "IdempotencyRequests");

            migrationBuilder.DropTable(
                name: "Urls");

            migrationBuilder.DropTable(
                name: "VisitedInbox");
        }
    }
}
