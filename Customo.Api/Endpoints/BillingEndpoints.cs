using Customo.Data;
using Customo.Logic;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Customo.Endpoints;

public static class BillingEndpoints
{
    private static IQueryable<Order> Full(this IQueryable<Order> q) => q.AsSplitQuery()
        .Include(o => o.Allergies)
        .Include(o => o.Items).ThenInclude(i => i.MenuItem)
        .Include(o => o.Items).ThenInclude(i => i.Options);

    public static void Map(WebApplication app)
    {
        var billing = app.MapGroup("/api/billing").AddEndpointFilter<StaffOnly>();
        bool VatRegistered(IConfiguration c) => c.GetValue("Billing:VatRegistered", true);

        // GET /api/billing/open: unpaid orders from the last 24 hours, one bill per table and one per take-out order
        billing.MapGet("/open", async (CustomoDbContext db) =>
        {
            var since = DateTime.UtcNow.AddHours(-24);
            var orders = await db.Orders.AsNoTracking().Full()
                .Where(o => o.PaymentId == null && o.Status != OrderStatus.Cancelled && o.CreatedAt >= since)
                .OrderBy(o => o.CreatedAt).ToListAsync();
            var calls = await db.Tables.AsNoTracking().Where(t => t.Call != null).ToDictionaryAsync(t => t.Number, t => t.Call!.Value.ToString());

            var dineIn = orders.Where(o => o.Type == OrderType.DineIn).GroupBy(o => o.TableNumber!.Value).OrderBy(g => g.Key)
                .Select(g => new OpenBillDto($"T{g.Key}", $"Table {g.Key}", g.Key, g.Select(o => OrderMapper.ToDto(o)).ToList(),
                    g.Sum(o => o.TotalAmount), calls.GetValueOrDefault(g.Key), g.All(o => o.Status == OrderStatus.Served)));
            var takeOut = orders.Where(o => o.Type == OrderType.TakeOut)
                .Select(o => new OpenBillDto($"O{o.Id}", $"Take-out #{o.Id}", null, [OrderMapper.ToDto(o)], o.TotalAmount, null,
                    o.Status == OrderStatus.Served));
            return dineIn.Concat(takeOut);
        });

        // POST /api/billing/quote: what the bill comes to with a discount, without saving anything
        billing.MapPost("/quote", async (QuoteRequest req, CustomoDbContext db, IConfiguration config) =>
        {
            var (orders, error) = await LoadBill(db, req.OrderIds);
            if (error is not null) return error;
            if (!TryDiscount(req.DiscountType, out var type)) return Results.BadRequest("Discount must be None, Senior or Pwd.");
            try { return Results.Ok(Billing.Compute(orders!.Sum(o => o.TotalAmount), type, req.DiscountPersons, req.Guests, VatRegistered(config))); }
            catch (ArgumentException e) { return Results.BadRequest(e.Message); }
        });

        // POST /api/billing/pay: record the payment and mark the orders paid, in one transaction
        billing.MapPost("/pay", async (PayRequest req, CustomoDbContext db, IConfiguration config, IHubContext<OrdersHub> hub) =>
        {
            var (orders, error) = await LoadBill(db, req.OrderIds);
            if (error is not null) return error;
            if (!TryDiscount(req.DiscountType, out var type)) return Results.BadRequest("Discount must be None, Senior or Pwd.");
            if (!Enum.TryParse<PaymentMethod>(req.Method, true, out var method)) return Results.BadRequest("Method must be Cash, Card or GCash.");
            var reference = req.Reference?.Trim();
            if (reference is { Length: > 60 }) return Results.BadRequest("Keep the reference under 60 characters.");

            BillBreakdown bill;
            try { bill = Billing.Compute(orders!.Sum(o => o.TotalAmount), type, req.DiscountPersons, req.Guests, VatRegistered(config)); }
            catch (ArgumentException e) { return Results.BadRequest(e.Message); }

            var tendered = method == PaymentMethod.Cash ? req.Tendered : bill.Total;
            if (method == PaymentMethod.Cash && tendered < bill.Total) return Results.BadRequest($"Cash received is less than the total (₱{bill.Total:0.00}).");
            if (tendered > 1_000_000) return Results.BadRequest("That amount is too large.");

            var table = orders!.First().TableNumber;
            var payment = new Payment
            {
                TableNumber = table, Subtotal = bill.Subtotal, DiscountType = bill.DiscountType, DiscountPersons = bill.DiscountPersons,
                Guests = bill.Guests, VatExempt = bill.VatExempt, Discount = bill.Discount, VatableSales = bill.VatableSales, Vat = bill.Vat,
                Total = bill.Total, Method = method, Tendered = tendered, Change = tendered - bill.Total, Reference = reference,
            };
            var ids = orders!.Select(o => o.Id).ToList();

            var strategy = db.Database.CreateExecutionStrategy();
            var ok = await strategy.ExecuteAsync(async () =>
            {
                await using var tx = await db.Database.BeginTransactionAsync();
                db.Payments.Add(payment);
                await db.SaveChangesAsync();
                // Only orders still unpaid get this payment, so a second cashier can't charge them again
                var rows = await db.Orders.Where(o => ids.Contains(o.Id) && o.PaymentId == null && o.Status != OrderStatus.Cancelled)
                    .ExecuteUpdateAsync(s => s.SetProperty(o => o.PaymentId, payment.Id));
                if (rows != ids.Count) { await tx.RollbackAsync(); db.ChangeTracker.Clear(); return false; }
                if (table is not null)
                    await db.Tables.Where(t => t.Number == table && t.Call == TableCall.Bill)
                        .ExecuteUpdateAsync(s => s.SetProperty(t => t.Call, (TableCall?)null).SetProperty(t => t.CallAt, (DateTime?)null));
                await tx.CommitAsync();
                return true;
            });
            if (!ok) return Results.Conflict("Some of these orders were just paid or cancelled. Refresh and try again.");

            await hub.StaffScreens().SendAsync("PaymentMade", payment.Id);
            await hub.Clients.All.SendAsync("TablesChanged");
            foreach (var id in ids) await hub.Clients.All.SendAsync("OrderStatus", id, orders!.First(o => o.Id == id).Status.ToString());
            return Results.Ok(await Receipt(db, payment.Id));
        });

        // GET /api/billing/receipts/{id}: reprint a receipt
        billing.MapGet("/receipts/{id:int}", async (int id, CustomoDbContext db) =>
            await Receipt(db, id) is { } r ? Results.Ok(r) : Results.NotFound());

        // GET /api/billing/payments: today's payments (Philippine time), newest first
        billing.MapGet("/payments", async (CustomoDbContext db) =>
        {
            var from = Ph.ToUtc(Ph.Today);
            var rows = await db.Payments.AsNoTracking().Where(p => p.CreatedAt >= from).OrderByDescending(p => p.Id)
                .Select(p => new { p.Id, p.CreatedAt, p.TableNumber, p.Total, p.Method, p.DiscountType, Orders = p.Orders.Select(o => o.Id).ToList() })
                .ToListAsync();
            return rows.Select(p => new { p.Id, at = Time.Ms(p.CreatedAt), table = p.TableNumber, p.Total, method = p.Method.ToString(),
                discount = p.DiscountType.ToString(), orders = p.Orders });
        });
    }

    private static bool TryDiscount(string? s, out DiscountType type)
    {
        type = DiscountType.None;
        return string.IsNullOrEmpty(s) || Enum.TryParse(s, true, out type);
    }

    // The orders on one bill: they must exist, be unpaid and not cancelled, and belong to one table or one take-out order
    private static async Task<(List<Order>? Orders, IResult? Error)> LoadBill(CustomoDbContext db, List<int>? ids)
    {
        if (ids is null || ids.Count == 0) return (null, Results.BadRequest("Pick at least one order."));
        ids = ids.Distinct().ToList();
        var orders = await db.Orders.AsNoTracking().Where(o => ids.Contains(o.Id)).ToListAsync();
        if (orders.Count != ids.Count) return (null, Results.NotFound());
        if (orders.Any(o => o.Status == OrderStatus.Cancelled)) return (null, Results.Conflict("A cancelled order can't be billed."));
        if (orders.Any(o => o.PaymentId is not null)) return (null, Results.Conflict("Some of these orders are already paid."));
        var takeOuts = orders.Count(o => o.Type == OrderType.TakeOut);
        if (takeOuts > 0 && orders.Count > 1) return (null, Results.BadRequest("Bill take-out orders one at a time."));
        if (orders.Select(o => o.TableNumber).Distinct().Count() > 1) return (null, Results.BadRequest("All orders on a bill must be from the same table."));
        return (orders, null);
    }

    private static async Task<ReceiptDto?> Receipt(CustomoDbContext db, int id)
    {
        var p = await db.Payments.AsNoTracking().AsSplitQuery()
            .Include(p => p.Orders).ThenInclude(o => o.Items).ThenInclude(i => i.MenuItem)
            .Include(p => p.Orders).ThenInclude(o => o.Items).ThenInclude(i => i.Options)
            .FirstOrDefaultAsync(p => p.Id == id);
        if (p is null) return null;
        var lines = p.Orders.OrderBy(o => o.Id).SelectMany(o => o.Items).Select(i => new ReceiptLine(
            i.MenuItem.Name, i.Quantity, i.UnitPrice, i.UnitPrice * i.Quantity,
            i.Options.Select(x => x.Type == OptionType.Remove ? $"no {x.OptionName.ToLower()}" : x.OptionName).ToList())).ToList();
        var share = p.Guests > 0 ? Math.Round(p.Subtotal * p.DiscountPersons / p.Guests, 2, MidpointRounding.AwayFromZero) : 0;
        var bill = new BillBreakdown(p.Subtotal, p.DiscountType, p.DiscountPersons, p.Guests, share, p.VatExempt, p.Discount, p.VatableSales, p.Vat, p.Total);
        return new ReceiptDto(p.Id, Time.Ms(p.CreatedAt), p.TableNumber, p.Orders.Select(o => o.Id).OrderBy(x => x).ToList(), lines, bill,
            p.Method.ToString(), p.Tendered, p.Change, p.Reference);
    }
}
