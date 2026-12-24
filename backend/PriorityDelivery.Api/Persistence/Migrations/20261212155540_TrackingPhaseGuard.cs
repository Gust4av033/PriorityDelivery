using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PriorityDelivery.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TrackingPhaseGuard : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "LastOrderStatus",
                table: "TrackingStates",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LastOrderStatus",
                table: "TrackingStates");
        }
    }
}
