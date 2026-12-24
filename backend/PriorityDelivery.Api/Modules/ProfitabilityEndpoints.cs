using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PriorityDelivery.Api.Domain;
using PriorityDelivery.Api.Persistence;

namespace PriorityDelivery.Api.Modules;

public record ReversalRequest(string Reason);
public record MeasurementRequest(Guid? SupersedesId, decimal DistanceKm, decimal OperatingMinutes, string Basis);
public record ProfitRow(Guid Id, string Reference, string Status, decimal Income, decimal Costs, decimal Refunds, decimal Margin, decimal? DistanceKm, decimal? OperatingMinutes, decimal? MarginPerKm, decimal? MarginPerHour, string? MeasurementBasis);

public static class ProfitabilityEndpoints
{
    public static void MapProfitability(this RouteGroupBuilder api)
    {
        api.MapPost("/ledger/{id:guid}/reverse", (Guid id, ReversalRequest r, AppDbContext db, Commands cmd) => cmd.Run(r, async () =>
        {
            Commands.Text(r.Reason, "Motivo de reversión");
            var original = await db.Ledger.FindAsync(id) ?? throw new KeyNotFoundException();
            TariffRules.Require(original.ReversesEntryId is null && !await db.Ledger.AnyAsync(x => x.ReversesEntryId == id), "Este movimiento es una reversión o ya fue revertido.");
            var reversal = new LedgerEntry { ReversesEntryId = id, Kind = original.Kind, Amount = original.Amount, OrderId = original.OrderId, VehicleId = original.VehicleId, Description = $"Reversión {id}: {r.Reason}", OccurredAt = DateTimeOffset.UtcNow };
            db.Ledger.Add(reversal); return new { reversal.Id, reversal.ReversesEntryId, reversal.Kind, reversal.Amount, reversal.OccurredAt };
        })).RequireAuthorization("Admin");
        api.MapGet("/orders/{id:guid}/measurements", async (Guid id, AppDbContext db) =>
        {
            if (!await db.Orders.AnyAsync(x => x.Id == id)) throw new KeyNotFoundException();
            return await db.OrderMeasurements.AsNoTracking().Where(x => x.OrderId == id).OrderByDescending(x => x.CreatedAt).Select(x => new { x.Id, x.SupersedesId, x.DistanceKm, x.OperatingMinutes, x.Basis, x.Actor, x.CreatedAt }).ToListAsync();
        });
        api.MapPost("/orders/{id:guid}/measurements", (Guid id, MeasurementRequest r, AppDbContext db, Commands cmd, HttpContext ctx) => cmd.Run(r, async () =>
        {
            var order = await db.Orders.FindAsync(id) ?? throw new KeyNotFoundException();
            TariffRules.Require(Workflow.IsTerminal(order.Status), "Registre tiempos y distancias finales al cerrar el pedido.");
            Commands.Text(r.Basis, "Fuente de medición y criterio de reparto");
            TariffRules.Require(r.DistanceKm is >= 0 and <= 100000 && r.OperatingMinutes is > 0 and <= 525600 && decimal.Round(r.DistanceKm, 2) == r.DistanceKm && decimal.Round(r.OperatingMinutes, 2) == r.OperatingMinutes, "Tiempo o distancia inválidos (máximo dos decimales).");
            var latest = await db.OrderMeasurements.Where(x => x.OrderId == id && !db.OrderMeasurements.Any(y => y.SupersedesId == x.Id)).SingleOrDefaultAsync();
            if (latest?.Id != r.SupersedesId) throw new Conflict("La medición cambió; recargue antes de corregirla.");
            var x = new OrderMeasurement { OrderId = id, SupersedesId = r.SupersedesId, DistanceKm = r.DistanceKm, OperatingMinutes = r.OperatingMinutes, Basis = r.Basis, Actor = ctx.User.Identity!.Name! };
            db.OrderMeasurements.Add(x); return new { x.Id, x.DistanceKm, x.OperatingMinutes, x.Basis, x.SupersedesId };
        })).RequireAuthorization("Operate");
        api.MapGet("/reports/profitability", async (AppDbContext db, DateTimeOffset? from, DateTimeOffset? to) => await Rows(db, from, to));
        api.MapGet("/reports/profitability.csv", async (AppDbContext db, DateTimeOffset? from, DateTimeOffset? to) =>
        {
            var rows = await Rows(db, from, to);
            var csv = new StringBuilder("Pedido,Estado,Ingresos USD,Costos USD,Reembolsos USD,Margen USD,Km atribuidos,Minutos atribuidos,USD por km,USD por hora,Fuente\r\n");
            foreach (var x in rows)
                csv.AppendLine(string.Join(',', new[] { x.Reference, x.Status, N(x.Income), N(x.Costs), N(x.Refunds), N(x.Margin), N(x.DistanceKm), N(x.OperatingMinutes), N(x.MarginPerKm), N(x.MarginPerHour), x.MeasurementBasis ?? "Sin medición" }.Select(ReportingEndpoints.Csv)));
            return Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(), "text/csv; charset=utf-8", "rentabilidad.csv");
        });
    }
    private static string N(decimal? n) => n?.ToString(CultureInfo.InvariantCulture) ?? "";
    private static async Task<IReadOnlyList<ProfitRow>> Rows(AppDbContext db, DateTimeOffset? from, DateTimeOffset? to)
    {
        var (start, end) = ReportingEndpoints.Range(from, to);
        var orders = await db.Orders.AsNoTracking().Where(x => x.CreatedAt >= start && x.CreatedAt < end).OrderByDescending(x => x.CreatedAt).Take(10001).ToListAsync();
        TariffRules.Require(orders.Count <= 10000, "El reporte supera 10.000 pedidos; reduzca el intervalo.");
        var ids = orders.Select(x => x.Id).ToArray();
        var entries = (await db.Ledger.AsNoTracking().Where(x => x.OrderId.HasValue && ids.Contains(x.OrderId.Value)).ToListAsync()).ToLookup(x => x.OrderId!.Value);
        var measurements = await db.OrderMeasurements.AsNoTracking().Where(x => ids.Contains(x.OrderId) && !db.OrderMeasurements.Any(y => y.SupersedesId == x.Id)).ToDictionaryAsync(x => x.OrderId);
        return orders.Select(order =>
        {
            decimal Sum(string kind) => entries[order.Id].Where(x => x.Kind == kind).Sum(ReportingEndpoints.SignedAmount);
            var income = Sum("Income"); var cost = Sum("Cost"); var refunds = Sum("Refund"); var margin = income - cost - refunds;
            measurements.TryGetValue(order.Id, out var m);
            return new ProfitRow(order.Id, order.Reference, order.Status.ToString(), income, cost, refunds, margin, m?.DistanceKm, m?.OperatingMinutes,
                m?.DistanceKm > 0 ? decimal.Round(margin / m.DistanceKm, 2) : null,
                m?.OperatingMinutes > 0 ? decimal.Round(margin * 60 / m.OperatingMinutes, 2) : null, m?.Basis);
        }).ToList();
    }
}
