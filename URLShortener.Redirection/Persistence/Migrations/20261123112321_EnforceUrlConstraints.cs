using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URLShortener.Redirection.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EnforceUrlConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_UrlMappings_OriginalUrl_Http",
                table: "UrlMappings");

            migrationBuilder.AddCheckConstraint(
                name: "CK_UrlMappings_OriginalUrl_Http",
                table: "UrlMappings",
                sql: "(LOWER([OriginalUrl]) LIKE N'http://[!-~]%' OR LOWER([OriginalUrl]) LIKE N'https://[!-~]%') AND [OriginalUrl] COLLATE Latin1_General_100_BIN2 NOT LIKE N'%[^!-~]%'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_UrlMappings_OriginalUrl_Http",
                table: "UrlMappings");

            migrationBuilder.AddCheckConstraint(
                name: "CK_UrlMappings_OriginalUrl_Http",
                table: "UrlMappings",
                sql: "([OriginalUrl] LIKE N'http://%' OR [OriginalUrl] LIKE N'https://%') AND [OriginalUrl] NOT LIKE N'% %'");
        }
    }
}
