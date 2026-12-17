using Microsoft.EntityFrameworkCore;
using PriorityDelivery.Api.Domain;
using PriorityDelivery.Api.Persistence;

namespace PriorityDelivery.Api.Modules;

public static class OrderEndpoints
{
    public static void MapOrders(this RouteGroupBuilder api)
    {
        api.MapGet("/orders", async (AppDbContext db, string? q, OrderStatus? status, Guid? customerId, int page = 1) =>
        {
            TariffRules.Require(page > 0, "Página inválida.");
            var query = db.Orders.AsNoTracking().Include(x => x.Customer).Include(x => x.Courier).Where(x => (status == null || x.Status == status) && (customerId == null || x.CustomerId == customerId));
            if (!string.IsNullOrWhiteSpace(q)) query = query.Where(x => x.Reference.Contains(q) || x.RecipientName.Contains(q) || x.Customer.Name.Contains(q));
            var total = await query.CountAsync(); var items = await query.OrderByDescending(x => x.CreatedAt).Skip((page - 1) * 50).Take(50).ToListAsync();
            return new { total, page, pageSize = 50, items = items.Select(Views.Order) };
        });
        api.MapGet("/orders/{id:guid}", async (Guid id, AppDbContext db) =>
        {
            var x = await db.Orders.AsNoTracking().Include(x => x.Customer).Include(x => x.Courier).SingleOrDefaultAsync(x => x.Id == id) ?? throw new KeyNotFoundException();
            var quotes = await db.Quotes.AsNoTracking().Include(q => q.TariffVersion).Where(q => q.OrderId == id).OrderByDescending(q => q.CreatedAt).ToListAsync();
            var history = await db.OrderEvents.AsNoTracking().Where(e => e.OrderId == id).OrderBy(e => e.CreatedAt).Select(e => new { e.Id, e.From, e.To, e.Actor, e.Note, e.CreatedAt }).ToListAsync();
            return new { order = Views.Order(x), quotes = quotes.Select(Views.Quote), history };
        });
        api.MapPost("/orders", (OrderRequest r, AppDbContext db, Commands cmd, HttpContext ctx) => cmd.Run(r, async () =>
        {
            var x = new DeliveryOrder { Reference = "PD-" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant() };
            await SetOrder(x, r, db); db.Orders.Add(x); Event(db, x, x.Status, "Solicitud recibida; no implica disponibilidad.", ctx);
            return Commands.View(() => Views.Order(x));
        })).RequireAuthorization("Operate");
        api.MapPut("/orders/{id:guid}", (Guid id, OrderRequest r, AppDbContext db, Commands cmd) => cmd.Run(r, async () =>
        {
            var x = await db.Orders.FindAsync(id) ?? throw new KeyNotFoundException(); Commands.Version(x, r.Version);
            TariffRules.Require(x.Status == OrderStatus.Requested, "Solo se puede editar una solicitud sin cotizar. Cancele y cree otra para cambiar condiciones.");
            await SetOrder(x, r, db); return Commands.View(() => Views.Order(x));
        })).RequireAuthorization("Operate");
        api.MapPost("/orders/{id:guid}/quotes", (Guid id, QuoteRequest r, AppDbContext db, Commands cmd, HttpContext ctx) => cmd.Run(r, async () =>
        {
            var x = await db.Orders.FindAsync(id) ?? throw new KeyNotFoundException(); Commands.Version(x, r.Version);
            TariffRules.Require(x.AcceptedQuoteId == null && x.Status is OrderStatus.Requested or OrderStatus.Quoted or OrderStatus.PendingConfirmation or OrderStatus.Scheduled, "Este pedido no admite nuevas cotizaciones.");
            var tariff = await db.TariffVersions.FindAsync(r.TariffVersionId) ?? throw new KeyNotFoundException();
            var now = DateTimeOffset.UtcNow;
            var publication = await CatalogEndpoints.ActivePublication(db, now) ?? throw new RuleViolation("No hay una tarifa publicada y vigente. Publique una versión antes de cotizar.");
            TariffRules.Require(tariff.Id == publication.TariffVersionId, "Use la versión de tarifa publicada y vigente para nuevas cotizaciones.");
            TariffRules.Require(r.Inputs.ServiceAt.Offset == TimeSpan.Zero && r.Inputs.ServiceAt >= now && r.Inputs.ServiceAt < now.AddDays(90), "Programe el servicio en UTC, entre ahora y 90 días.");
            var zones = await Coverage(db, x, r.Inputs.ServiceAt);
            var rules = Json.Read<TariffRules>(tariff.RulesJson); var cargo = Json.Read<Cargo>(x.CargoJson); var price = Pricing.Calculate(rules, x.Mode, cargo, r.Inputs);
            var quote = new Quote
            {
                OrderId = x.Id,
                TariffVersionId = tariff.Id,
                TariffVersion = tariff,
                CreatedAt = now,
                InputsJson = Json.Write(r.Inputs),
                PriceJson = Json.Write(price),
                Total = price.Total,
                ExpiresAt = now.AddMinutes(rules.QuoteValidityMinutes),
                ManualCoverageRequired = zones.Any(z => z.Level != CoverageLevel.A),
                ConditionsJson = Json.Write(new
                {
                    legalStatus = "DRAFT",
                    notice = "Borrador operativo pendiente de validación jurídica y tributaria. No habilita lanzamiento comercial.",
                    mode = x.Mode,
                    tariff = new
                    {
                        tariff.Id,
                        tariff.Name,
                        tariff.CreatedAt,
                        tariff.CreatedBy,
                        tariff.Reason,
                        Publication = new
                        {
                            publication.PublishedBy,
                            publication.EffectiveFrom,
                            publication.Reason,
                            publication.ReviewReference,
                            publication.ApprovalReference
                        }
                    },
                    rules,
                    cargo,
                    pickupAddress = x.PickupAddress,
                    deliveryAddress = x.DeliveryAddress,
                    zones = zones.Select(Views.Zone),
                    navigationSource = "manual-operator",
                    navigationNotice = "Distancias, tiempos y navegación ingresados y verificados por el operador; no hay proveedor de navegación conectado.",
                    priceCurrency = price.Currency
                })
            };
            db.Quotes.Add(quote); var old = x.Status; x.Status = OrderStatus.Quoted; x.CurrentQuoteId = quote.Id; x.ServiceAt = r.Inputs.ServiceAt;
            Event(db, x, old, "Cotización emitida; distancia y navegación registradas por el operador.", ctx);
            return Commands.View(() => new { order = Views.Order(x), quote = Views.Quote(quote) });
        })).RequireAuthorization("Operate");
        api.MapPost("/orders/{id:guid}/transition", (Guid id, TransitionRequest r, AppDbContext db, Commands cmd, HttpContext ctx) => cmd.Run(r, async () =>
        {
            var x = await db.Orders.FindAsync(id) ?? throw new KeyNotFoundException(); Commands.Version(x, r.Version); Commands.Text(r.Note, "Motivo o constancia");
            TariffRules.Require(r.Status is not OrderStatus.Confirmed and not OrderStatus.Quoted, "Use el flujo de cotización o confirmación.");
            Workflow.Check(x.Status, r.Status);
            CustodyStage? stage = r.Status switch { OrderStatus.Collected => CustodyStage.Pickup, OrderStatus.Delivered => CustodyStage.Delivery, OrderStatus.Returned => CustodyStage.Return, _ => null };
            if (stage.HasValue && x.Status != OrderStatus.Incident)
                TariffRules.Require(await db.CustodyReceipts.AnyAsync(receipt => receipt.OrderId == id && receipt.Stage == stage.Value), "Registre primero la constancia de custodia y verifique su código.");
            if (x.Status == OrderStatus.Incident)
            {
                var hasCustody = x.BeforeIncident is OrderStatus.Collected or OrderStatus.InTransit or OrderStatus.AtDelivery or OrderStatus.Returning;
                TariffRules.Require(r.Status == x.BeforeIncident || r.Status == OrderStatus.Returning && hasCustody || r.Status == OrderStatus.Cancelled && !hasCustody, "Resuelva la incidencia retomando el estado anterior o realizando una devolución si existe custodia.");
            }
            if (r.Status == OrderStatus.Scheduled) TariffRules.Require(x.ServiceAt > DateTimeOffset.UtcNow, "Indique una fecha futura en la cotización.");
            if (r.Status == OrderStatus.Incident) x.BeforeIncident = x.Status;
            if (r.Status == OrderStatus.Cancelled) { x.CancellationReason = r.Note; x.LostRequest = r.LostRequest; }
            var old = x.Status; x.Status = r.Status; if (Workflow.IsTerminal(x.Status)) x.CompletedAt = DateTimeOffset.UtcNow;
            Event(db, x, old, r.Note, ctx); return Commands.View(() => Views.Order(x));
        })).RequireAuthorization("Operate");
        api.MapPost("/orders/{id:guid}/confirm", (Guid id, ConfirmRequest r, AppDbContext db, Commands cmd, HttpContext ctx) => cmd.Run(r, async () =>
        {
            var x = await db.Orders.FindAsync(id) ?? throw new KeyNotFoundException(); Commands.Version(x, r.Version); Workflow.Check(x.Status, OrderStatus.Confirmed);
            Commands.Text(r.AcceptedBy, "Nombre de quien acepta", 160);
            var quote = await db.Quotes.Include(q => q.TariffVersion).SingleOrDefaultAsync(q => q.Id == r.QuoteId && q.OrderId == id) ?? throw new KeyNotFoundException();
            var now = DateTimeOffset.UtcNow; var input = Json.Read<PriceInput>(quote.InputsJson); var rules = Json.Read<TariffRules>(quote.TariffVersion.RulesJson);
            TariffRules.Require(x.CurrentQuoteId == quote.Id && quote.ExpiresAt > now, "La cotización expiró o fue reemplazada.");
            TariffRules.Require(input.ServiceAt >= now.AddMinutes(-5), "La hora prevista pasó. Genere una nueva cotización.");
            var zones = await Coverage(db, x, input.ServiceAt);
            TariffRules.Require(!(quote.ManualCoverageRequired || zones.Any(z => z.Level != CoverageLevel.A)) || r.CoverageConfirmed, "La cobertura condicionada requiere confirmación manual.");
            TariffRules.Require(x.Mode != ServiceMode.Emergency || r.AvailabilityConfirmed, "Emergencia requiere disponibilidad confirmada explícitamente.");
            TariffRules.Require(r.RouteCompatible, "Confirme seguridad, ubicación, restricciones y compatibilidad de la ruta.");
            var courier = await db.Couriers.FindAsync(r.CourierId) ?? throw new KeyNotFoundException();
            TariffRules.Require(courier.Status is CourierStatus.Available or CourierStatus.AvailableOnRoute, "El repartidor no está disponible.");
            var start = input.ServiceAt > now ? input.ServiceAt : now;
            TariffRules.Require(r.ReservationEnd.Offset == TimeSpan.Zero && r.ReservationEnd > start && r.ReservationEnd <= start.AddDays(1), "Reserva inválida; use UTC y un máximo de 24 horas.");
            var slots = await db.CapacitySlots.Where(s => s.Active && s.CourierId == courier.Id && s.Start < r.ReservationEnd && s.End > start).ToListAsync();
            TariffRules.Require(slots.Any(s => !s.Blocked && s.Start <= start && s.End >= r.ReservationEnd) && !slots.Any(s => s.Blocked), "No hay un horario disponible que cubra la reserva completa.");
            var commitments = await db.Orders.Where(o => o.CourierId == courier.Id && o.AcceptedQuoteId != null && o.Status != OrderStatus.Delivered && o.Status != OrderStatus.Returned && o.Status != OrderStatus.Cancelled).ToListAsync();
            TariffRules.Require(!commitments.Any(o => o.ReservationEnd < now), "Hay un servicio vencido sin cerrar. Revise la capacidad real.");
            var overlapping = commitments.Where(o => Workflow.Overlaps(start, r.ReservationEnd, o.ServiceAt!.Value, o.ReservationEnd!.Value)).ToList();
            TariffRules.Require(overlapping.Count < courier.MaxConcurrentOrders && (overlapping.Count == 0 || !Workflow.Exclusive(x.Mode) && overlapping.All(o => !Workflow.Exclusive(o.Mode))), "La reserva supera la capacidad o invade un servicio exclusivo.");
            var cargo = Json.Read<Cargo>(x.CargoJson); var cargos = overlapping.Select(o => Json.Read<Cargo>(o.CargoJson)).Append(cargo).ToArray();
            var vehicle = await VehicleEndpoints.CheckVehicle(db, courier, cargo, r.ReservationEnd);
            TariffRules.Require(vehicle.MaintenanceDueKm == null || vehicle.OdometerKm + input.PickupKm + input.DeliveryKm + input.ReturnKm < vehicle.MaintenanceDueKm, "La distancia prevista alcanzaría el kilometraje de mantenimiento.");
            TariffRules.Require(cargos.Sum(c => c.WeightKg) <= vehicle.CapacityKg, "La carga acumulada supera la capacidad física del vehículo.");
            x.VehicleId = vehicle.Id;
            var existingQuotes = await db.Quotes.Include(q => q.TariffVersion).Where(q => overlapping.Select(o => o.AcceptedQuoteId).Contains(q.Id)).ToListAsync();
            var maxValue = existingQuotes.Select(q => Json.Read<TariffRules>(q.TariffVersion.RulesJson).MaxAccumulatedValue).Append(rules.MaxAccumulatedValue).Min();
            TariffRules.Require(cargos.Sum(c => c.WeightKg) <= courier.CapacityKg && cargos.Sum(c => c.DeclaredValue) <= maxValue, "La carga acumulada excede peso o valor permitido.");
            var margin = Pricing.IsNight(start) ? rules.NightEtaMarginMinutes : rules.DayEtaMarginMinutes;
            var eta = start.AddMinutes(input.NavigationMinutes + margin);
            (x.PickupWindowStart, x.PickupWindowEnd, x.DeliveryWindowStart, x.DeliveryWindowEnd) = x.Mode switch
            {
                ServiceMode.Standard => (now.AddHours(1), now.AddHours(3), now.AddHours(3), now.AddHours(6)),
                ServiceMode.Express => (now.AddMinutes(30), now.AddHours(1), now.AddHours(1), now.AddHours(2)),
                _ => (start, start.AddMinutes(input.NavigationMinutes), start, eta)
            };
            if (eta < x.DeliveryWindowStart) eta = x.DeliveryWindowStart.Value;
            TariffRules.Require(eta <= x.DeliveryWindowEnd && start <= x.PickupWindowEnd && r.ReservationEnd >= eta, "La navegación o reserva es incompatible con la ventana contractual. Reprograme o cambie la modalidad.");
            x.OriginalEta = eta; x.UpdatedEta = eta; x.ServiceAt = start; x.ReservationEnd = r.ReservationEnd; x.CourierId = courier.Id;
            x.AssignedAt = now;
            x.AcceptedQuoteId = quote.Id; x.AcceptedTotal = quote.Total; x.ConditionsSnapshot = quote.ConditionsJson; x.AcceptedBy = r.AcceptedBy.Trim(); x.AcceptanceActor = ctx.User.Identity!.Name; x.ConfirmedAt = now;
            var old = x.Status; x.Status = OrderStatus.Confirmed; Event(db, x, old, "Confirmación interna con precio aceptado y reserva de capacidad. Aceptación registrada por operador.", ctx);
            return Commands.View(() => Views.Order(x));
        })).RequireAuthorization("Operate");
        api.MapPost("/orders/{id:guid}/eta", (Guid id, EtaRequest r, AppDbContext db, Commands cmd, HttpContext ctx) => cmd.Run(r, async () =>
        {
            var x = await db.Orders.FindAsync(id) ?? throw new KeyNotFoundException(); Commands.Version(x, r.Version); Commands.Text(r.Reason, "Motivo");
            TariffRules.Require(x.AcceptedQuoteId != null && !Workflow.IsTerminal(x.Status) && r.Eta.Offset == TimeSpan.Zero && r.Eta > DateTimeOffset.UtcNow, "ETA inválido o pedido sin servicio activo.");
            TariffRules.Require(r.Eta <= x.ReservationEnd, "El ETA excede la reserva. Registre incidencia y resuelva los compromisos antes de ampliar capacidad.");
            x.UpdatedEta = r.Eta; Event(db, x, x.Status, $"ETA actualizado: {r.Eta:O}. {r.Reason}", ctx); return Commands.View(() => Views.Order(x));
        })).RequireAuthorization("Operate");
    }
    private static async Task SetOrder(DeliveryOrder x, OrderRequest r, AppDbContext db)
    {
        var customer = await db.Customers.FindAsync(r.CustomerId) ?? throw new KeyNotFoundException(); TariffRules.Require(customer.Active, "El cliente está inactivo.");
        Commands.Text(r.RecipientName, "Destinatario", 160); Commands.Text(r.RecipientPhone, "Teléfono", 40); Commands.Text(r.PickupAddress, "Recolección"); Commands.Text(r.DeliveryAddress, "Entrega");
        TariffRules.Require(Enum.IsDefined(r.Mode), "Modalidad inválida.");
        var tariff = await CatalogEndpoints.ActiveTariff(db, DateTimeOffset.UtcNow); Pricing.ValidateCargo(r.Cargo, Json.Read<TariffRules>(tariff.RulesJson));
        x.CustomerId = customer.Id; x.RecipientName = r.RecipientName; x.RecipientPhone = r.RecipientPhone; x.PickupAddress = r.PickupAddress; x.DeliveryAddress = r.DeliveryAddress;
        x.Pickup = CatalogEndpoints.Point(r.PickupLat, r.PickupLng); x.Destination = CatalogEndpoints.Point(r.DeliveryLat, r.DeliveryLng); x.Mode = r.Mode; x.CargoJson = Json.Write(r.Cargo);
    }
    private static async Task<List<CoverageZone>> Coverage(AppDbContext db, DeliveryOrder x, DateTimeOffset at)
    {
        var hour = TimeZoneInfo.ConvertTime(at, Pricing.Zone).Hour;
        var candidates = await db.CoverageZones.Where(z => z.Active && (z.Boundary.Covers(x.Pickup) || z.Boundary.Covers(x.Destination))).OrderBy(z => z.Level).ThenBy(z => z.Name).ToListAsync();
        bool Eligible(CoverageZone z) => Json.Read<ServiceMode[]>(z.ModesJson).Contains(x.Mode) && (z.StartHour < z.EndHour ? hour >= z.StartHour && hour < z.EndHour : hour >= z.StartHour || hour < z.EndHour);
        var pickup = candidates.FirstOrDefault(z => z.Boundary.Covers(x.Pickup) && Eligible(z));
        var delivery = candidates.FirstOrDefault(z => z.Boundary.Covers(x.Destination) && Eligible(z));
        TariffRules.Require(pickup != null && delivery != null, "Recolección o entrega fuera de cobertura, horario o modalidad habilitada.");
        return new[] { pickup!, delivery! }.DistinctBy(z => z.Id).ToList();
    }
    private static void Event(AppDbContext db, DeliveryOrder x, OrderStatus from, string note, HttpContext ctx) => db.OrderEvents.Add(new OrderEvent { OrderId = x.Id, From = from, To = x.Status, Actor = ctx.User.Identity!.Name!, Note = note });
}
