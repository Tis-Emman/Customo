using Customo.Data;
using Customo.Logic;
using Microsoft.EntityFrameworkCore;

namespace Customo.Endpoints;

public static class ReportEndpoints
{
    public static void Map(WebApplication app)
    {
        // GET /api/reports?days=1|7|30: sales and kitchen numbers for today or the last N days (Philippine time)
        app.MapGet("/api/reports", async (int? days, CustomoDbContext db) =>
        {
            var n = Math.Clamp(days ?? 1, 1, 90);
            var fromLocal = Ph.Today.AddDays(1 - n);
            var from = Ph.ToUtc(fromLocal);

            var orders = await db.Orders.AsNoTracking().Where(o => o.CreatedAt >= from)
                .Select(o => new { o.Id, o.CreatedAt, o.Status, o.TotalAmount, o.PaymentId, o.Type, HasAllergy = o.Allergies.Any() || o.AllergyNote != null })
                .ToListAsync();
            var payments = await db.Payments.AsNoTracking().Where(p => p.CreatedAt >= from)
                .Select(p => new { p.CreatedAt, p.Total, p.Discount, p.VatExempt, p.Method, p.DiscountType }).ToListAsync();
            var items = await db.OrderItems.AsNoTracking()
                .Where(i => i.Order.CreatedAt >= from && i.Order.Status != OrderStatus.Cancelled)
                .GroupBy(i => i.MenuItem.Name)
                .Select(g => new { Name = g.Key, Qty = g.Sum(i => i.Quantity), Revenue = g.Sum(i => i.UnitPrice * i.Quantity) })
                .OrderByDescending(g => g.Qty).Take(10).ToListAsync();
            var waste = await db.StockMovements.AsNoTracking().Where(m => m.CreatedAt >= from && m.Reason == StockReason.Waste)
                .GroupBy(m => new { m.Ingredient.Name, m.Ingredient.Unit })
                .Select(g => new { g.Key.Name, g.Key.Unit, Amount = -g.Sum(m => m.Change) })
                .OrderByDescending(g => g.Amount).ToListAsync();

            var live = orders.Where(o => o.Status != OrderStatus.Cancelled).ToList();
            var byDay = Enumerable.Range(0, n).Select(d => fromLocal.AddDays(d)).Select(day => new
            {
                date = day.ToString("yyyy-MM-dd"),
                orders = live.Count(o => Ph.FromUtc(o.CreatedAt).Date == day),
                sales = payments.Where(p => Ph.FromUtc(p.CreatedAt).Date == day).Sum(p => p.Total),
            });

            return new
            {
                from = fromLocal.ToString("yyyy-MM-dd"),
                to = Ph.Today.ToString("yyyy-MM-dd"),
                orders = live.Count,
                takeOut = live.Count(o => o.Type == OrderType.TakeOut),
                cancelled = orders.Count - live.Count,
                allergyOrders = live.Count(o => o.HasAllergy),
                ordered = live.Sum(o => o.TotalAmount),
                averageOrder = live.Count == 0 ? 0 : Math.Round(live.Average(o => o.TotalAmount), 2),
                unpaid = live.Where(o => o.PaymentId == null).Sum(o => o.TotalAmount),
                sales = payments.Sum(p => p.Total),
                bills = payments.Count,
                discounts = payments.Sum(p => p.Discount + p.VatExempt),
                discountedBills = payments.Count(p => p.DiscountType != DiscountType.None),
                byMethod = payments.GroupBy(p => p.Method.ToString()).Select(g => new { method = g.Key, total = g.Sum(p => p.Total), count = g.Count() }),
                byDay,
                topDishes = items.Select(i => new { name = i.Name, qty = i.Qty, revenue = i.Revenue }),
                waste = waste.Select(w => new { ingredient = w.Name, unit = w.Unit, amount = w.Amount }),
            };
        }).AddEndpointFilter<StaffOnly>();
    }
}
