using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PriorityDelivery.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TariffPublicationAndTraceability : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CreatedBy",
                table: "TariffVersions",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                table: "TariffVersions",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "TariffPublications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TariffVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PublishedBy = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    ReviewReference = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ApprovalReference = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TariffPublications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TariffPublications_TariffVersions_TariffVersionId",
                        column: x => x.TariffVersionId,
                        principalTable: "TariffVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TariffPublications_TariffVersionId",
                table: "TariffPublications",
                column: "TariffVersionId",
                unique: true);

            // Conserva la vigencia de la última versión existente al migrar instalaciones previas.
            // No se actualiza TariffVersions porque su trigger de inmutabilidad rechaza UPDATE.
            migrationBuilder.Sql("""
                INSERT INTO "TariffPublications" ("Id", "CreatedAt", "Version", "TariffVersionId", "PublishedBy", "EffectiveFrom", "Reason", "ReviewReference", "ApprovalReference")
                SELECT gen_random_uuid(), t."CreatedAt", 1, t."Id", 'system:migration', t."CreatedAt",
                       'Versión vigente al migrar el tarifario; publicación retroactiva para conservar la vigencia existente.', NULL, NULL
                FROM "TariffVersions" t
                WHERE t."Id" = (SELECT "Id" FROM "TariffVersions" ORDER BY "CreatedAt" DESC LIMIT 1);
                CREATE TRIGGER immutable_tariff_publications BEFORE UPDATE OR DELETE ON "TariffPublications" FOR EACH ROW EXECUTE FUNCTION reject_record_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TariffPublications");

            migrationBuilder.DropColumn(
                name: "CreatedBy",
                table: "TariffVersions");

            migrationBuilder.DropColumn(
                name: "Reason",
                table: "TariffVersions");
        }
    }
}
