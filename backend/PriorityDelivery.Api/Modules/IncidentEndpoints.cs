using Microsoft.EntityFrameworkCore;
using PriorityDelivery.Api.Domain;
using PriorityDelivery.Api.Persistence;

namespace PriorityDelivery.Api.Modules;

public record CaseRequest(Guid OrderId, long OrderVersion, IncidentKind Kind, string Description, bool SuspendService);
public record CaseUpdateRequest(long Version, CaseStatus Status, string Cause, string Responsible, string Resolution, string Note);
public record CaseEvidenceRequest(long Version, Guid EvidenceId);
public record CompensationRequest(long Version, decimal Amount, string Reason);

public static class IncidentEndpoints
{
    public static void MapIncidents(this RouteGroupBuilder api)
    {
        api.MapGet("/cases", async (AppDbContext db, Guid? orderId, CaseStatus? status, int? page) =>
        {
            var number = page ?? 1; TariffRules.Require(number is > 0 and <= 100000, "Página inválida.");
            var query = db.Cases.AsNoTracking().Where(x => (!orderId.HasValue || x.OrderId == orderId) && (!status.HasValue || x.Status == status));
            var total = await query.CountAsync();
            var rows = await query.Include(x => x.Order).OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).Skip((number - 1) * 50).Take(50).ToListAsync();
            return new { total, page = number, items = rows.Select(View) };
        });
        api.MapGet("/cases/{id:guid}", async (Guid id, AppDbContext db) =>
        {
            var x = await db.Cases.AsNoTracking().Include(x => x.Order).SingleOrDefaultAsync(x => x.Id == id) ?? throw new KeyNotFoundException();
            var history = await db.CaseEvents.AsNoTracking().Where(e => e.CaseId == id).OrderBy(e => e.CreatedAt).ToListAsync();
            var evidence = await db.CaseEvidence.AsNoTracking().Where(e => e.CaseId == id).Select(e => new { e.EvidenceId, e.Evidence.FileName, e.Evidence.Description, e.CreatedAt }).ToListAsync();
            return new { dossier = View(x), history = history.Select(e => new { e.Id, e.Action, e.Note, e.Actor, e.CreatedAt }), evidence };
        });
        api.MapPost("/cases", (CaseRequest r, AppDbContext db, Commands cmd, HttpContext ctx) => cmd.Run(r, async () =>
        {
            Commands.Text(r.Description, "Descripción"); TariffRules.Require(Enum.IsDefined(r.Kind), "Tipo de incidencia inválido.");
            var order = await db.Orders.FindAsync(r.OrderId) ?? throw new KeyNotFoundException(); Commands.Version(order, r.OrderVersion);
            var x = new IncidentCase { OrderId = order.Id, Order = order, Kind = r.Kind, Description = r.Description };
            if (r.SuspendService)
            {
                TariffRules.Require(order.AcceptedQuoteId.HasValue && order.Status is not (OrderStatus.Delivered or OrderStatus.Returned or OrderStatus.Cancelled), "Solo se puede suspender un servicio confirmado activo.");
                if (order.Status != OrderStatus.Incident)
                {
                    var previous = order.Status; order.BeforeIncident = previous; order.Status = OrderStatus.Incident;
                    db.OrderEvents.Add(new OrderEvent { OrderId = order.Id, From = previous, To = order.Status, Actor = ctx.User.Identity!.Name!, Note = $"Expediente {x.Id}: {r.Description}" });
                }
            }
            db.Cases.Add(x); Event(db, ctx, x.Id, "Opened", r.Description);
            return Commands.View(() => View(x));
        })).RequireAuthorization("Operate");
        api.MapPut("/cases/{id:guid}", (Guid id, CaseUpdateRequest r, AppDbContext db, Commands cmd, HttpContext ctx) => cmd.Run(r, async () =>
        {
            var x = await Get(db, id, r.Version);
            TariffRules.Require(x.Status != CaseStatus.Resolved, "El expediente está cerrado; abra uno nuevo para una reclamación adicional.");
            TariffRules.Require(Enum.IsDefined(r.Status) && !(x.Status == CaseStatus.Investigating && r.Status == CaseStatus.Open), "Transición de expediente inválida.");
            Commands.Text(r.Note, "Nota de seguimiento"); Limit(r.Cause); Limit(r.Responsible); Limit(r.Resolution);
            if (r.Status == CaseStatus.Resolved) { Commands.Text(r.Cause, "Causa o resultado de investigación"); Commands.Text(r.Responsible, "Responsable de resolución"); Commands.Text(r.Resolution, "Resolución"); x.ResolvedAt = DateTimeOffset.UtcNow; }
            x.Status = r.Status; x.Cause = r.Cause; x.Responsible = r.Responsible; x.Resolution = r.Resolution;
            // Una nota también cambia la versión aunque los demás datos no varíen.
            db.Entry(x).Property(e => e.Status).IsModified = true;
            Event(db, ctx, id, r.Status.ToString(), r.Note); return Commands.View(() => View(x));
        })).RequireAuthorization("Operate");
        api.MapPost("/cases/{id:guid}/evidence", (Guid id, CaseEvidenceRequest r, AppDbContext db, Commands cmd, HttpContext ctx) => cmd.Run(r, async () =>
        {
            var x = await Get(db, id, r.Version); TariffRules.Require(x.Status != CaseStatus.Resolved, "El expediente está cerrado.");
            var evidence = await db.Evidence.FindAsync(r.EvidenceId) ?? throw new KeyNotFoundException();
            TariffRules.Require(evidence.OrderId == x.OrderId, "La evidencia debe pertenecer al mismo pedido.");
            TariffRules.Require(!await db.CaseEvidence.AnyAsync(e => e.CaseId == id && e.EvidenceId == r.EvidenceId), "La evidencia ya está vinculada.");
            db.CaseEvidence.Add(new CaseEvidence { CaseId = id, EvidenceId = evidence.Id }); db.Entry(x).Property(e => e.Status).IsModified = true;
            Event(db, ctx, id, "EvidenceLinked", $"Evidencia {evidence.Id}: {evidence.Description}"); return Commands.View(() => View(x));
        })).RequireAuthorization("Operate");
        api.MapPost("/cases/{id:guid}/compensation", (Guid id, CompensationRequest r, AppDbContext db, Commands cmd, HttpContext ctx) => cmd.Run(r, async () =>
        {
            var x = await Get(db, id, r.Version);
            TariffRules.Require(x.Status == CaseStatus.Resolved && x.CompensationId is null, "Resuelva el expediente y compruebe que no tiene una compensación previa.");
            Commands.Text(r.Reason, "Motivo"); Money(r.Amount);
            var entry = new LedgerEntry { OrderId = x.OrderId, Kind = "Refund", Amount = r.Amount, Description = $"Compensación {id}: {r.Reason}", OccurredAt = DateTimeOffset.UtcNow };
            db.Ledger.Add(entry); x.CompensationId = entry.Id; Event(db, ctx, id, "Compensated", $"USD {r.Amount:0.00}: {r.Reason}");
            return Commands.View(() => View(x));
        })).RequireAuthorization("Admin");
    }
    private static async Task<IncidentCase> Get(AppDbContext db, Guid id, long version)
    { var x = await db.Cases.Include(x => x.Order).SingleOrDefaultAsync(x => x.Id == id) ?? throw new KeyNotFoundException(); Commands.Version(x, version); return x; }
    private static void Event(AppDbContext db, HttpContext ctx, Guid id, string action, string note) => db.CaseEvents.Add(new CaseEvent { CaseId = id, Action = action, Note = note, Actor = ctx.User.Identity!.Name! });
    private static void Limit(string text) => TariffRules.Require(text.Length <= 1000, "Máximo 1000 caracteres por campo.");
    public static void Money(decimal amount) => TariffRules.Require(amount is > 0 and <= 1000000 && decimal.Round(amount, 2) == amount, "Importe inválido; use centavos USD.");
    private static object View(IncidentCase x) => new { x.Id, x.OrderId, reference = x.Order.Reference, x.Kind, x.Status, x.Description, x.Cause, x.Responsible, x.Resolution, x.ResolvedAt, x.CompensationId, x.CreatedAt, x.Version };
}
