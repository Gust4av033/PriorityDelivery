using Microsoft.EntityFrameworkCore.Migrations;

namespace PriorityDelivery.Api.Persistence.Migrations;

public partial class DefaultCustomerAddresses : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>("DefaultPickupAddressId", "Customers", type: "uuid", nullable: true);
        migrationBuilder.AddColumn<Guid>("DefaultDeliveryAddressId", "Customers", type: "uuid", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("DefaultPickupAddressId", "Customers");
        migrationBuilder.DropColumn("DefaultDeliveryAddressId", "Customers");
    }
}
