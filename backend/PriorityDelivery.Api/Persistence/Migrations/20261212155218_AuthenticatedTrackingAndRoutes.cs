using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace PriorityDelivery.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AuthenticatedTrackingAndRoutes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OrderRoutes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Target = table.Column<int>(type: "integer", nullable: false),
                    Path = table.Column<LineString>(type: "geometry(LineString,4326)", nullable: false),
                    NavigationMinutes = table.Column<int>(type: "integer", nullable: false),
                    DistanceKm = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    EstimatedCost = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    EstimatedMargin = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Source = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    SafetyNotes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    EvaluationJson = table.Column<string>(type: "character varying(50000)", maxLength: 50000, nullable: false),
                    Actor = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderRoutes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderRoutes_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TrackingDevices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CourierId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    TokenHash = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    RevocationReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    LastSequence = table.Column<long>(type: "bigint", nullable: false),
                    LastCapturedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastValidAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastPosition = table.Column<Point>(type: "geometry(Point,4326)", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrackingDevices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TrackingDevices_Couriers_CourierId",
                        column: x => x.CourierId,
                        principalTable: "Couriers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TrackingNotices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Message = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    DedupKey = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    CustomerRelevant = table.Column<bool>(type: "boolean", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TariffVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrackingNotices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TrackingNotices_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TrackingNotices_TariffVersions_TariffVersionId",
                        column: x => x.TariffVersionId,
                        principalTable: "TariffVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TrackingStates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    MonitoringSince = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastValidAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastPosition = table.Column<Point>(type: "geometry(Point,4326)", nullable: true),
                    StationarySince = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    StationaryAnchor = table.Column<Point>(type: "geometry(Point,4326)", nullable: true),
                    AnchorAccuracy = table.Column<double>(type: "double precision", nullable: false),
                    StopRaised = table.Column<bool>(type: "boolean", nullable: false),
                    ProlongedRaised = table.Column<bool>(type: "boolean", nullable: false),
                    LossRaised = table.Column<bool>(type: "boolean", nullable: false),
                    DeviationSince = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DeviationRaised = table.Column<bool>(type: "boolean", nullable: false),
                    ActiveRouteId = table.Column<Guid>(type: "uuid", nullable: true),
                    ApproachedTargets = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrackingStates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TrackingStates_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TelemetryEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    Sequence = table.Column<long>(type: "bigint", nullable: false),
                    CapturedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Position = table.Column<Point>(type: "geometry(Point,4326)", nullable: false),
                    AccuracyMeters = table.Column<double>(type: "double precision", nullable: false),
                    SpeedMetersPerSecond = table.Column<double>(type: "double precision", nullable: true),
                    HeadingDegrees = table.Column<double>(type: "double precision", nullable: true),
                    Fingerprint = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Late = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TelemetryEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TelemetryEvents_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TelemetryEvents_TrackingDevices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "TrackingDevices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "NoticeAcknowledgements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    NoticeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Actor = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NoticeAcknowledgements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NoticeAcknowledgements_TrackingNotices_NoticeId",
                        column: x => x.NoticeId,
                        principalTable: "TrackingNotices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_NoticeAcknowledgements_NoticeId_Actor",
                table: "NoticeAcknowledgements",
                columns: new[] { "NoticeId", "Actor" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrderRoutes_OrderId_Target_CreatedAt",
                table: "OrderRoutes",
                columns: new[] { "OrderId", "Target", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TelemetryEvents_DeviceId_EventId",
                table: "TelemetryEvents",
                columns: new[] { "DeviceId", "EventId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TelemetryEvents_DeviceId_Sequence",
                table: "TelemetryEvents",
                columns: new[] { "DeviceId", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TelemetryEvents_OrderId",
                table: "TelemetryEvents",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_TrackingDevices_CourierId",
                table: "TrackingDevices",
                column: "CourierId",
                unique: true,
                filter: "\"Active\" = TRUE");

            migrationBuilder.CreateIndex(
                name: "IX_TrackingDevices_TokenHash",
                table: "TrackingDevices",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TrackingNotices_DedupKey",
                table: "TrackingNotices",
                column: "DedupKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TrackingNotices_OrderId",
                table: "TrackingNotices",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_TrackingNotices_TariffVersionId",
                table: "TrackingNotices",
                column: "TariffVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_TrackingStates_OrderId",
                table: "TrackingStates",
                column: "OrderId",
                unique: true);
            migrationBuilder.Sql("""
                CREATE TRIGGER immutable_telemetry BEFORE UPDATE OR DELETE ON "TelemetryEvents" FOR EACH ROW EXECUTE FUNCTION reject_record_mutation();
                CREATE TRIGGER immutable_routes BEFORE UPDATE OR DELETE ON "OrderRoutes" FOR EACH ROW EXECUTE FUNCTION reject_record_mutation();
                CREATE TRIGGER immutable_notices BEFORE UPDATE OR DELETE ON "TrackingNotices" FOR EACH ROW EXECUTE FUNCTION reject_record_mutation();
                CREATE TRIGGER immutable_notice_acknowledgements BEFORE UPDATE OR DELETE ON "NoticeAcknowledgements" FOR EACH ROW EXECUTE FUNCTION reject_record_mutation();
                ALTER TABLE "TelemetryEvents" ADD CONSTRAINT telemetry_values CHECK ("Sequence" >= 0 AND "AccuracyMeters" >= 0);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "NoticeAcknowledgements");

            migrationBuilder.DropTable(
                name: "OrderRoutes");

            migrationBuilder.DropTable(
                name: "TelemetryEvents");

            migrationBuilder.DropTable(
                name: "TrackingStates");

            migrationBuilder.DropTable(
                name: "TrackingNotices");

            migrationBuilder.DropTable(
                name: "TrackingDevices");
        }
    }
}
