using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URLShortener.Redirection.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialRedirection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CreatedInbox",
                columns: table => new
                {
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UrlId = table.Column<long>(type: "bigint", nullable: false),
                    ReceivedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CreatedInbox", x => x.EventId);
                });

            migrationBuilder.CreateTable(
                name: "DeletedInbox",
                columns: table => new
                {
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UrlId = table.Column<long>(type: "bigint", nullable: false),
                    ReceivedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeletedInbox", x => x.EventId);
                });

            migrationBuilder.CreateTable(
                name: "UrlMappings",
                columns: table => new
                {
                    UrlId = table.Column<long>(type: "bigint", nullable: false),
                    ShortCode = table.Column<string>(type: "char(8)", maxLength: 8, nullable: false, collation: "Latin1_General_100_BIN2"),
                    OriginalUrl = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UrlMappings", x => x.UrlId);
                    table.CheckConstraint("CK_UrlMappings_Code_Length", "LEN([ShortCode]) = 8");
                    table.CheckConstraint("CK_UrlMappings_OriginalUrl_Http", "([OriginalUrl] LIKE N'http://%' OR [OriginalUrl] LIKE N'https://%') AND [OriginalUrl] NOT LIKE N'% %'");
                });

            migrationBuilder.CreateTable(
                name: "VisitedOutbox",
                columns: table => new
                {
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ShortCode = table.Column<string>(type: "char(8)", maxLength: 8, nullable: false, collation: "Latin1_General_100_BIN2"),
                    VisitedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    PublishedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VisitedOutbox", x => x.EventId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CreatedInbox_UrlId",
                table: "CreatedInbox",
                column: "UrlId");

            migrationBuilder.CreateIndex(
                name: "IX_DeletedInbox_UrlId",
                table: "DeletedInbox",
                column: "UrlId");

            migrationBuilder.CreateIndex(
                name: "IX_UrlMappings_ShortCode",
                table: "UrlMappings",
                column: "ShortCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VisitedOutbox_PublishedUtc",
                table: "VisitedOutbox",
                column: "PublishedUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CreatedInbox");

            migrationBuilder.DropTable(
                name: "DeletedInbox");

            migrationBuilder.DropTable(
                name: "UrlMappings");

            migrationBuilder.DropTable(
                name: "VisitedOutbox");
        }
    }
}
