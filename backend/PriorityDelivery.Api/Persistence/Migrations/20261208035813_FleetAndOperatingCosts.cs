using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PriorityDelivery.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FleetAndOperatingCosts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "VehicleId",
                table: "Orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "VehicleId",
                table: "Ledger",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "VehicleId",
                table: "Couriers",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Vehicles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Plate = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Model = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CapacityKg = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    MaxLengthCm = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    MaxWidthCm = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    MaxHeightCm = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    OdometerKm = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    MaintenanceDueKm = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    MaintenanceDueAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Vehicles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "VehicleLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VehicleId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    LedgerEntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    OdometerKm = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    Liters = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Actor = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VehicleLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VehicleLogs_Ledger_LedgerEntryId",
                        column: x => x.LedgerEntryId,
                        principalTable: "Ledger",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VehicleLogs_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VehicleLogs_Vehicles_VehicleId",
                        column: x => x.VehicleId,
                        principalTable: "Vehicles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Orders_VehicleId",
                table: "Orders",
                column: "VehicleId");

            migrationBuilder.CreateIndex(
                name: "IX_Ledger_VehicleId",
                table: "Ledger",
                column: "VehicleId");

            migrationBuilder.CreateIndex(
                name: "IX_Couriers_VehicleId",
                table: "Couriers",
                column: "VehicleId",
                unique: true,
                filter: "\"VehicleId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_VehicleLogs_LedgerEntryId",
                table: "VehicleLogs",
                column: "LedgerEntryId");

            migrationBuilder.CreateIndex(
                name: "IX_VehicleLogs_OrderId",
                table: "VehicleLogs",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_VehicleLogs_VehicleId_OccurredAt",
                table: "VehicleLogs",
                columns: new[] { "VehicleId", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Vehicles_Plate",
                table: "Vehicles",
                column: "Plate",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Couriers_Vehicles_VehicleId",
                table: "Couriers",
                column: "VehicleId",
                principalTable: "Vehicles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Ledger_Vehicles_VehicleId",
                table: "Ledger",
                column: "VehicleId",
                principalTable: "Vehicles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Orders_Vehicles_VehicleId",
                table: "Orders",
                column: "VehicleId",
                principalTable: "Vehicles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
            migrationBuilder.Sql("""
                CREATE TRIGGER immutable_vehicle_logs BEFORE UPDATE OR DELETE ON "VehicleLogs" FOR EACH ROW EXECUTE FUNCTION reject_record_mutation();
                ALTER TABLE "Vehicles" ADD CONSTRAINT valid_vehicle_capacity CHECK ("CapacityKg" > 0 AND "OdometerKm" >= 0 AND "MaxLengthCm" > 0 AND "MaxWidthCm" > 0 AND "MaxHeightCm" > 0);
                ALTER TABLE "VehicleLogs" ADD CONSTRAINT valid_vehicle_log CHECK ("Amount" >= 0 AND ("Liters" IS NULL OR "Liters" > 0));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Couriers_Vehicles_VehicleId",
                table: "Couriers");

            migrationBuilder.DropForeignKey(
                name: "FK_Ledger_Vehicles_VehicleId",
                table: "Ledger");

            migrationBuilder.DropForeignKey(
                name: "FK_Orders_Vehicles_VehicleId",
                table: "Orders");

            migrationBuilder.DropTable(
                name: "VehicleLogs");

            migrationBuilder.DropTable(
                name: "Vehicles");

            migrationBuilder.DropIndex(
                name: "IX_Orders_VehicleId",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_Ledger_VehicleId",
                table: "Ledger");

            migrationBuilder.DropIndex(
                name: "IX_Couriers_VehicleId",
                table: "Couriers");

            migrationBuilder.DropColumn(
                name: "VehicleId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "VehicleId",
                table: "Ledger");

            migrationBuilder.DropColumn(
                name: "VehicleId",
                table: "Couriers");
        }
    }
}
