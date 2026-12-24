using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace PriorityDelivery.Api.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261207220000_OperationalGuards")]
public class OperationalGuards : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE FUNCTION reject_record_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'Record is append-only: %', TG_TABLE_NAME; END; $$;
            CREATE TRIGGER immutable_tariffs BEFORE UPDATE OR DELETE ON "TariffVersions" FOR EACH ROW EXECUTE FUNCTION reject_record_mutation();
            CREATE TRIGGER immutable_quotes BEFORE UPDATE OR DELETE ON "Quotes" FOR EACH ROW EXECUTE FUNCTION reject_record_mutation();
            CREATE TRIGGER immutable_events BEFORE UPDATE OR DELETE ON "OrderEvents" FOR EACH ROW EXECUTE FUNCTION reject_record_mutation();
            CREATE TRIGGER immutable_ledger BEFORE UPDATE OR DELETE ON "Ledger" FOR EACH ROW EXECUTE FUNCTION reject_record_mutation();
            CREATE TRIGGER immutable_audit BEFORE UPDATE OR DELETE ON "Audit" FOR EACH ROW EXECUTE FUNCTION reject_record_mutation();
            CREATE TRIGGER immutable_idempotency BEFORE UPDATE OR DELETE ON "Idempotency" FOR EACH ROW EXECUTE FUNCTION reject_record_mutation();
            CREATE TRIGGER preserve_orders BEFORE DELETE ON "Orders" FOR EACH ROW EXECUTE FUNCTION reject_record_mutation();
            CREATE FUNCTION preserve_accepted_contract() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
              IF OLD."AcceptedQuoteId" IS NOT NULL AND
                ROW(OLD."AcceptedQuoteId", OLD."AcceptedTotal", OLD."ConditionsSnapshot", OLD."AcceptedBy", OLD."AcceptanceActor", OLD."ConfirmedAt", OLD."OriginalEta", OLD."PickupWindowStart", OLD."PickupWindowEnd", OLD."DeliveryWindowStart", OLD."DeliveryWindowEnd", OLD."CargoJson", OLD."Mode", OLD."CustomerId", OLD."RecipientName", OLD."RecipientPhone", OLD."PickupAddress", OLD."DeliveryAddress")
                IS DISTINCT FROM
                ROW(NEW."AcceptedQuoteId", NEW."AcceptedTotal", NEW."ConditionsSnapshot", NEW."AcceptedBy", NEW."AcceptanceActor", NEW."ConfirmedAt", NEW."OriginalEta", NEW."PickupWindowStart", NEW."PickupWindowEnd", NEW."DeliveryWindowStart", NEW."DeliveryWindowEnd", NEW."CargoJson", NEW."Mode", NEW."CustomerId", NEW."RecipientName", NEW."RecipientPhone", NEW."PickupAddress", NEW."DeliveryAddress")
              THEN RAISE EXCEPTION 'Accepted contract is immutable'; END IF;
              RETURN NEW;
            END; $$;
            CREATE TRIGGER protect_accepted_contract BEFORE UPDATE ON "Orders" FOR EACH ROW EXECUTE FUNCTION preserve_accepted_contract();
            ALTER TABLE "CapacitySlots" ADD CONSTRAINT valid_slot CHECK ("Start" < "End");
            ALTER TABLE "Couriers" ADD CONSTRAINT positive_capacity CHECK ("CapacityKg" > 0 AND "MaxConcurrentOrders" > 0);
            ALTER TABLE "Ledger" ADD CONSTRAINT positive_amount CHECK ("Amount" > 0 AND "Kind" IN ('Income','Cost','Refund'));
            CREATE INDEX coverage_boundary_gist ON "CoverageZones" USING GIST ("Boundary");
            """);
    }
    protected override void Down(MigrationBuilder migrationBuilder) => throw new NotSupportedException("No rollback destructivo de registros contractuales; restaure una copia verificada o aplique una migración correctiva.");
}
