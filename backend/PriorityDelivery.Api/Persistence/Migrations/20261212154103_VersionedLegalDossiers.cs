using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PriorityDelivery.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VersionedLegalDossiers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LegalDocuments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Body = table.Column<string>(type: "character varying(12000)", maxLength: 12000, nullable: false),
                    Sha256 = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    ReviewReference = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Actor = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LegalDocuments", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LegalDossiers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    TermsId = table.Column<Guid>(type: "uuid", nullable: false),
                    PrivacyId = table.Column<Guid>(type: "uuid", nullable: false),
                    SnapshotJson = table.Column<string>(type: "character varying(50000)", maxLength: 50000, nullable: false),
                    Sha256 = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Actor = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LegalDossiers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LegalDossiers_LegalDocuments_PrivacyId",
                        column: x => x.PrivacyId,
                        principalTable: "LegalDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LegalDossiers_LegalDocuments_TermsId",
                        column: x => x.TermsId,
                        principalTable: "LegalDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LegalDossiers_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LegalAcceptanceChallenges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DossierId = table.Column<Guid>(type: "uuid", nullable: false),
                    TokenHash = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UsedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevocationReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LegalAcceptanceChallenges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LegalAcceptanceChallenges_LegalDossiers_DossierId",
                        column: x => x.DossierId,
                        principalTable: "LegalDossiers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LegalAcceptances",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DossierId = table.Column<Guid>(type: "uuid", nullable: false),
                    DossierSha256 = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    PersonName = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Method = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Actor = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    EvidenceId = table.Column<Guid>(type: "uuid", nullable: true),
                    ChallengeId = table.Column<Guid>(type: "uuid", nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LegalAcceptances", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LegalAcceptances_Evidence_EvidenceId",
                        column: x => x.EvidenceId,
                        principalTable: "Evidence",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LegalAcceptances_LegalAcceptanceChallenges_ChallengeId",
                        column: x => x.ChallengeId,
                        principalTable: "LegalAcceptanceChallenges",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LegalAcceptances_LegalDossiers_DossierId",
                        column: x => x.DossierId,
                        principalTable: "LegalDossiers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LegalAcceptanceChallenges_DossierId",
                table: "LegalAcceptanceChallenges",
                column: "DossierId");

            migrationBuilder.CreateIndex(
                name: "IX_LegalAcceptanceChallenges_TokenHash",
                table: "LegalAcceptanceChallenges",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LegalAcceptances_ChallengeId",
                table: "LegalAcceptances",
                column: "ChallengeId");

            migrationBuilder.CreateIndex(
                name: "IX_LegalAcceptances_DossierId",
                table: "LegalAcceptances",
                column: "DossierId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LegalAcceptances_EvidenceId",
                table: "LegalAcceptances",
                column: "EvidenceId");

            migrationBuilder.CreateIndex(
                name: "IX_LegalDocuments_Kind_Revision",
                table: "LegalDocuments",
                columns: new[] { "Kind", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LegalDossiers_OrderId_Revision",
                table: "LegalDossiers",
                columns: new[] { "OrderId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LegalDossiers_PrivacyId",
                table: "LegalDossiers",
                column: "PrivacyId");

            migrationBuilder.CreateIndex(
                name: "IX_LegalDossiers_TermsId",
                table: "LegalDossiers",
                column: "TermsId");
            migrationBuilder.Sql("""
                CREATE TRIGGER immutable_legal_documents BEFORE UPDATE OR DELETE ON "LegalDocuments" FOR EACH ROW EXECUTE FUNCTION reject_record_mutation();
                CREATE TRIGGER immutable_legal_dossiers BEFORE UPDATE OR DELETE ON "LegalDossiers" FOR EACH ROW EXECUTE FUNCTION reject_record_mutation();
                CREATE TRIGGER immutable_legal_acceptances BEFORE UPDATE OR DELETE ON "LegalAcceptances" FOR EACH ROW EXECUTE FUNCTION reject_record_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LegalAcceptances");

            migrationBuilder.DropTable(
                name: "LegalAcceptanceChallenges");

            migrationBuilder.DropTable(
                name: "LegalDossiers");

            migrationBuilder.DropTable(
                name: "LegalDocuments");
        }
    }
}
