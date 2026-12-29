using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PriorityDelivery.Api.Domain;
using PriorityDelivery.Api.Persistence;

namespace PriorityDelivery.Api.Modules;

public static class ReportingEndpoints
{
    public static void MapReporting(this RouteGroupBuilder api)
    {
        api.MapGet("/ledger", async (AppDbContext db, DateTimeOffset? from, DateTimeOffset? to) =>
        {
            var (start, end) = Range(from, to);
            return await db.Ledger.AsNoTracking().Where(x => x.OccurredAt >= start && x.OccurredAt < end).OrderByDescending(x => x.OccurredAt).Take(1000).Select(x => new { x.Id, x.OrderId, x.Kind, x.Amount, x.Description, x.OccurredAt, x.CreatedAt, x.ReversesEntryId, reversed = db.Ledger.Any(y => y.ReversesEntryId == x.Id), signedAmount = x.ReversesEntryId == null ? x.Amount : -x.Amount }).ToListAsync();
        });
        api.MapPost("/ledger", (LedgerRequest r, AppDbContext db, Commands cmd) => cmd.Run(r, async () =>
        {
            Commands.Text(r.Description, "Concepto"); TariffRules.Require(r.Kind is "Income" or "Cost" or "Refund" && r.Amount > 0 && r.Amount <= 1000000 && decimal.Round(r.Amount, 2) == r.Amount, "Tipo o importe inválido; use centavos USD.");
            TariffRules.Require(r.OccurredAt.Offset == TimeSpan.Zero && r.OccurredAt <= DateTimeOffset.UtcNow && r.OccurredAt > DateTimeOffset.UtcNow.AddYears(-5), "Fecha inválida.");
            if (r.OrderId.HasValue) _ = await db.Orders.FindAsync(r.OrderId.Value) ?? throw new KeyNotFoundException();
            var x = new LedgerEntry { OrderId = r.OrderId, Kind = r.Kind, Amount = r.Amount, Description = r.Description, OccurredAt = r.OccurredAt }; db.Ledger.Add(x);
            return new { x.Id, x.OrderId, x.Kind, x.Amount, x.Description, x.OccurredAt };
        })).RequireAuthorization("Admin");
        api.MapGet("/dashboard", async (AppDbContext db, DateTimeOffset? from, DateTimeOffset? to) =>
        {
            var (start, end) = Range(from, to);
            var orderQuery = db.Orders.AsNoTracking().Where(x => x.CreatedAt >= start && x.CreatedAt < end);
            var orders = await orderQuery.ToListAsync();
            var recentOrders = await orderQuery.Include(x => x.Customer).OrderByDescending(x => x.CreatedAt).Take(8).ToListAsync();
            var ledger = await db.Ledger.AsNoTracking().Where(x => x.OccurredAt >= start && x.OccurredAt < end).ToListAsync();
            var income = ledger.Where(x => x.Kind == "Income").Sum(SignedAmount); var costs = ledger.Where(x => x.Kind == "Cost").Sum(SignedAmount); var refunds = ledger.Where(x => x.Kind == "Refund").Sum(SignedAmount);
            var delivered = orders.Where(x => x.Status == OrderStatus.Delivered && x.DeliveryWindowEnd.HasValue).ToArray();
            var active = await db.Orders.CountAsync(x => x.AcceptedQuoteId != null && x.Status != OrderStatus.Delivered && x.Status != OrderStatus.Returned && x.Status != OrderStatus.Cancelled);
            var incidents = await db.OrderEvents.Where(x => x.CreatedAt >= start && x.CreatedAt < end && x.To == OrderStatus.Incident).Select(x => x.OrderId).Distinct().CountAsync();
            return new
            {
                from = start,
                to = end,
                currency = "USD",
                income,
                costs,
                refunds,
                margin = income - costs - refunds,
                totalOrders = orders.Count,
                activeOrders = active,
                lostRequests = orders.Count(x => x.LostRequest),
                incidents,
                delivered = delivered.Length,
                onTime = delivered.Count(x => x.CompletedAt <= x.DeliveryWindowEnd),
                availableCouriers = await db.Couriers.CountAsync(x => x.Status == CourierStatus.Available || x.Status == CourierStatus.AvailableOnRoute),
                demandByHour = Enumerable.Range(0, 24).Select(h => new { hour = h, count = orders.Count(x => TimeZoneInfo.ConvertTime(x.CreatedAt, Pricing.Zone).Hour == h) }),
                recentOrders = recentOrders.Select(Views.Order)
            };
        });
        api.MapGet("/reports/orders.csv", async (AppDbContext db, DateTimeOffset? from, DateTimeOffset? to) =>
        {
            var (start, end) = Range(from, to); var rows = await db.Orders.AsNoTracking().Where(x => x.CreatedAt >= start && x.CreatedAt < end).OrderBy(x => x.CreatedAt).Take(10001).ToListAsync();
            TariffRules.Require(rows.Count <= 10000, "El reporte supera 10.000 filas; reduzca el intervalo.");
            var csv = new StringBuilder("Referencia,Fecha UTC,Modalidad,Estado,Total aceptado USD,Entrega UTC\r\n");
            foreach (var x in rows) csv.AppendLine(string.Join(',', new[] { x.Reference, x.CreatedAt.ToString("O"), x.Mode.ToString(), x.Status.ToString(), x.AcceptedTotal?.ToString(CultureInfo.InvariantCulture) ?? "", x.CompletedAt?.ToString("O") ?? "" }.Select(Csv)));
            return Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(), "text/csv; charset=utf-8", "pedidos.csv");
        });
    }
    public static string Csv(string value) => "\"" + ((value.Length > 0 && "=+-@\t\r\n".Contains(value[0])) ? "'" + value : value).Replace("\"", "\"\"") + "\"";
    public static decimal SignedAmount(LedgerEntry x) => x.ReversesEntryId.HasValue ? -x.Amount : x.Amount;
    public static (DateTimeOffset, DateTimeOffset) Range(DateTimeOffset? from, DateTimeOffset? to)
    {
        var end = to ?? DateTimeOffset.UtcNow; var start = from ?? end.AddDays(-30);
        TariffRules.Require(start.Offset == TimeSpan.Zero && end.Offset == TimeSpan.Zero && start < end && end - start <= TimeSpan.FromDays(366), "El intervalo debe ser UTC y no superar 366 días.");
        return (start, end);
    }
}
