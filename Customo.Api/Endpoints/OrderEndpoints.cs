using System.Security.Cryptography;
using Customo.Data;
using Customo.Logic;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Customo.Endpoints;

public static class OrderEndpoints
{
    // A table someone picked but never ordered from is given back after this long.
    // Once the party has ordered, the table stays occupied until staff free it.
    public static readonly TimeSpan TableHold = TimeSpan.FromHours(3);

    private static IQueryable<Order> Full(this IQueryable<Order> q) => q.AsSplitQuery()
        .Include(o => o.Allergies)
        .Include(o => o.Items).ThenInclude(i => i.MenuItem)
        .Include(o => o.Items).ThenInclude(i => i.Options);

    public static void Map(WebApplication app)
    {
        // POST /api/orders: validate, recompute prices, check stock, flag allergy conflicts, save
        app.MapPost("/api/orders", PlaceOrder);

        // GET /api/orders: active orders (not served or cancelled) from the last 12 hours, oldest first (kitchen screen)
        app.MapGet("/api/orders", async (CustomoDbContext db) =>
        {
            var since = DateTime.UtcNow.AddHours(-12);
            var orders = await db.Orders.AsNoTracking().Full()
                .Where(o => o.CompletedAt == null && o.CreatedAt >= since)
                .OrderBy(o => o.CreatedAt).ToListAsync();
            return orders.Select(o => OrderMapper.ToDto(o));
        }).AddEndpointFilter<StaffOnly>();

        // POST /api/orders/{id}/status: the kitchen moves an order along (Preparing, Ready, Served)
        app.MapPost("/api/orders/{id:int}/status", async (int id, StatusRequest req, CustomoDbContext db, IHubContext<OrdersHub> hub) =>
        {
            if (!Enum.TryParse<OrderStatus>(req.Status, true, out var to) || to is OrderStatus.New or OrderStatus.Cancelled)
                return Results.BadRequest("Status must be Preparing, Ready or Served.");
            return await SetStatus(id, to, db, hub);
        }).AddEndpointFilter<StaffOnly>();

        // POST /api/orders/{id}/complete: kept for older kitchen screens; same as Served
        app.MapPost("/api/orders/{id:int}/complete", (int id, CustomoDbContext db, IHubContext<OrdersHub> hub) =>
            SetStatus(id, OrderStatus.Served, db, hub)).AddEndpointFilter<StaffOnly>();

        // POST /api/orders/{id}/ack: a cook confirms they read the allergy banner
        app.MapPost("/api/orders/{id:int}/ack", async (int id, CustomoDbContext db, IHubContext<OrdersHub> hub) =>
        {
            var rows = await db.Orders.Where(o => o.Id == id && o.AllergyAckAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.AllergyAckAt, DateTime.UtcNow));
            if (rows == 0 && !await db.Orders.AnyAsync(o => o.Id == id)) return Results.NotFound();
            await hub.StaffScreens().SendAsync("OrderAcknowledged", id);
            return Results.NoContent();
        }).AddEndpointFilter<StaffOnly>();

        // POST /api/orders/{id}/cancel: staff can cancel any unpaid order that isn't served yet;
        // the customer (with the order's key) only while the kitchen hasn't started it. Stock goes back.
        app.MapPost("/api/orders/{id:int}/cancel", async (int id, CancelRequest req, HttpContext http, StaffAuth auth,
            CustomoDbContext db, IHubContext<OrdersHub> hub) =>
        {
            var staff = auth.IsStaff(http);
            var order = await db.Orders.FirstOrDefaultAsync(o => o.Id == id);
            if (order is null) return Results.NotFound();
            if (!staff && (req.Key is null || order.Key is null ||
                !CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(req.Key), System.Text.Encoding.UTF8.GetBytes(order.Key))))
                return Results.NotFound();
            if (order.Status == OrderStatus.Cancelled) return Results.NoContent();
            if (order.Status == OrderStatus.Served) return Results.Conflict("This order was already served.");
            if (order.PaymentId is not null) return Results.Conflict("This order is already paid. Refund it at the counter.");
            if (!staff && order.Status != OrderStatus.New) return Results.Conflict("The kitchen already started this order. Please ask a staff member.");
            var reason = req.Reason?.Trim();
            if (reason is { Length: > 200 }) return Results.BadRequest("Keep the reason under 200 characters.");

            var strategy = db.Database.CreateExecutionStrategy();
            await strategy.ExecuteAsync(async () =>
            {
                await using var tx = await db.Database.BeginTransactionAsync();
                // Only one request can move it to Cancelled, so stock is never returned twice
                var rows = await db.Orders.Where(o => o.Id == id && o.Status != OrderStatus.Cancelled && o.Status != OrderStatus.Served && o.PaymentId == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Cancelled)
                        .SetProperty(o => o.CompletedAt, DateTime.UtcNow)
                        .SetProperty(o => o.CancelReason, string.IsNullOrEmpty(reason) ? (staff ? "Cancelled by staff" : "Cancelled by customer") : reason));
                if (rows == 0) { await tx.RollbackAsync(); return; }

                var used = await db.StockMovements.Where(m => m.OrderId == id && m.Reason == StockReason.Sale)
                    .GroupBy(m => m.IngredientId).Select(g => new { IngredientId = g.Key, Amount = -g.Sum(m => m.Change) }).ToListAsync();
                foreach (var u in used.Where(u => u.Amount > 0))
                {
                    var back = await db.Ingredients.Where(i => i.Id == u.IngredientId && i.Stock != null)
                        .ExecuteUpdateAsync(s => s.SetProperty(i => i.Stock, i => i.Stock + u.Amount));
                    if (back > 0) db.StockMovements.Add(new StockMovement { IngredientId = u.IngredientId, Change = u.Amount, Reason = StockReason.Return, OrderId = id });
                }
                await db.SaveChangesAsync();
                await tx.CommitAsync();
            });

            await hub.StaffScreens().SendAsync("OrderCompleted", id);
            await hub.Clients.All.SendAsync("OrderStatus", id, nameof(OrderStatus.Cancelled));
            await hub.Clients.All.SendAsync("MenuChanged");
            return Results.NoContent();
        });

        // GET /api/orders/{id}/track?key=: the ordering device follows its order
        app.MapGet("/api/orders/{id:int}/track", async (int id, string? key, CustomoDbContext db) =>
        {
            var o = await db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id);
            return o is null || key is null || o.Key != key ? Results.NotFound() : Results.Ok(OrderMapper.ToTrack(o));
        });

        // GET /api/board: take-out numbers being prepared and ready for pickup (public pickup screen)
        app.MapGet("/api/board", async (CustomoDbContext db) =>
        {
            var since = DateTime.UtcNow.AddHours(-12);
            var rows = await db.Orders.AsNoTracking()
                .Where(o => o.Type == OrderType.TakeOut && o.CompletedAt == null && o.CreatedAt >= since)
                .OrderBy(o => o.Id).Select(o => new { o.Id, o.Status }).ToListAsync();
            return new
            {
                preparing = rows.Where(r => r.Status is OrderStatus.New or OrderStatus.Preparing).Select(r => r.Id),
                ready = rows.Where(r => r.Status == OrderStatus.Ready).Select(r => r.Id),
            };
        });
    }

    private static async Task<IResult> SetStatus(int id, OrderStatus to, CustomoDbContext db, IHubContext<OrdersHub> hub)
    {
        var order = await db.Orders.Full().FirstOrDefaultAsync(o => o.Id == id);
        if (order is null) return Results.NotFound();
        if (order.Status == to) return Results.NoContent();
        if (order.Status is OrderStatus.Served or OrderStatus.Cancelled)
            return Results.Conflict($"This order is already {order.Status.ToString().ToLower()}.");
        // An allergy order can't move on until a cook confirmed they read the allergy banner
        if (order.NeedsAllergyAck && order.AllergyAckAt is null)
            return Results.Conflict("Acknowledge the allergy on this order first.");

        order.Status = to;
        if (to == OrderStatus.Ready) order.ReadyAt ??= DateTime.UtcNow;
        if (to == OrderStatus.Served) order.CompletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        if (to == OrderStatus.Served) await hub.StaffScreens().SendAsync("OrderCompleted", id);
        else await hub.StaffScreens().SendAsync("OrderUpdated", OrderMapper.ToDto(order));
        await hub.Clients.All.SendAsync("OrderStatus", id, to.ToString());
        return Results.NoContent();
    }

    private static async Task<IResult> PlaceOrder(NewOrderRequest req, CustomoDbContext db, IHubContext<OrdersHub> hub)
    {
        var takeOut = string.Equals(req.Type, "TakeOut", StringComparison.OrdinalIgnoreCase);
        if (req.Items is null || req.Items.Count == 0) return Results.BadRequest("The order has no items.");
        if (req.Items.Count > 50) return Results.BadRequest("Too many lines in one order.");

        // Dine-in: only the customer who holds the table may order for it
        if (!takeOut)
        {
            if (req.Table is not (>= 1 and <= 99)) return Results.BadRequest("Invalid table number.");
            var cutoff = DateTime.UtcNow - TableHold;
            var held = await db.Tables.AnyAsync(t => t.Number == req.Table && req.TableToken != null &&
                t.ClaimToken == req.TableToken && (t.HasOrdered || t.OccupiedAt >= cutoff));
            if (!held) return Results.Conflict("Your table is no longer reserved. Please pick it again.");
        }

        var note = string.IsNullOrWhiteSpace(req.AllergyNote) ? null : req.AllergyNote.Trim();
        if (note is { Length: > 200 }) return Results.BadRequest("Keep the allergy note under 200 characters.");

        var names = req.Allergies ?? new();
        var allergies = await db.Allergens.Where(a => names.Contains(a.Name)).ToListAsync();
        var allergyNames = allergies.Select(a => a.Name).ToHashSet();

        var ids = req.Items.Select(i => i.MenuItemId).Distinct().ToList();
        var menu = await db.MenuItems.AsSplitQuery()
            .Include(m => m.Options).ThenInclude(o => o.Ingredients).ThenInclude(x => x.Ingredient).ThenInclude(i => i.Allergens)
            .Include(m => m.Ingredients).ThenInclude(x => x.Ingredient).ThenInclude(i => i.Allergens)
            .Where(m => ids.Contains(m.Id)).ToDictionaryAsync(m => m.Id);

        var order = new Order
        {
            Type = takeOut ? OrderType.TakeOut : OrderType.DineIn,
            TableNumber = takeOut ? null : req.Table,
            Allergies = allergies,
            AllergyNote = note,
            Key = Guid.NewGuid().ToString("N"),
        };
        var needed = new Dictionary<int, (Ingredient Ing, decimal Amount, HashSet<string> Dishes)>();

        foreach (var line in req.Items)
        {
            if (line.Quantity < 1 || line.Quantity > 20) return Results.BadRequest("Invalid quantity.");
            if (!menu.TryGetValue(line.MenuItemId, out var dish))
                return Results.BadRequest($"Menu item {line.MenuItemId} was not found.");
            if (!dish.IsActive) return Results.Conflict($"Sorry, {dish.Name} is no longer on the menu. Please remove it from your order.");

            // Options (size, extras, swaps)
            var picked = new List<MenuItemOption>();
            foreach (var optionId in line.OptionIds ?? new())
            {
                var opt = dish.Options.FirstOrDefault(o => o.Id == optionId);
                if (opt is null) return Results.Conflict($"The options for {dish.Name} changed. Please remove it and add it again.");
                if (!picked.Contains(opt)) picked.Add(opt);
            }
            // Size and Swap are single-choice; Extras can be many
            if (picked.Where(o => o.Type != OptionType.Extra).GroupBy(o => o.Type).Any(g => g.Count() > 1))
                return Results.BadRequest($"Pick only one size or swap for {dish.Name}.");

            // Ingredients the customer left out: must belong to the dish and be removable
            var removed = new List<MenuItemIngredient>();
            foreach (var ingredientId in line.RemovedIngredientIds ?? new())
            {
                var link = dish.Ingredients.FirstOrDefault(x => x.IngredientId == ingredientId);
                if (link is null) return Results.BadRequest($"Ingredient {ingredientId} is not part of {dish.Name}.");
                if (!link.IsRemovable) return Results.BadRequest($"{link.Ingredient.Name} cannot be removed from {dish.Name}.");
                if (!removed.Contains(link)) removed.Add(link);
            }
            var used = dish.Ingredients.Where(x => !removed.Contains(x)).ToList();

            // Sold out: the kitchen marked it, or tracked stock has run out
            foreach (var x in used.Where(x => !Stock.Has(x.Ingredient, x.Quantity)))
                return Results.Conflict(x.IsRemovable
                    ? $"{x.Ingredient.Name} for {dish.Name} is sold out. Please remove it from the dish."
                    : $"Sorry, {dish.Name} is sold out. Please remove it from your order.");
            foreach (var o in picked.Where(o => !o.Ingredients.All(x => Stock.Has(x.Ingredient, x.Quantity))))
                return Results.Conflict($"{o.Name} for {dish.Name} is sold out. Please pick something else.");

            // Everything on the plate: the dish's ingredients that stay, plus what the options add
            var plate = used.Select(x => (x.Ingredient, x.Quantity))
                .Concat(picked.SelectMany(o => o.Ingredients).Select(x => (x.Ingredient, x.Quantity))).ToList();

            // Add up how much of each tracked ingredient the whole order uses
            foreach (var (ing, qty) in plate.Where(x => x.Ingredient.Stock is not null))
            {
                var cur = needed.TryGetValue(ing.Id, out var n) ? n : (ing, 0m, new HashSet<string>());
                cur.Item3.Add(dish.Name);
                needed[ing.Id] = (cur.Item1, cur.Item2 + qty * line.Quantity, cur.Item3);
            }

            // Conflict = an allergen the customer declared is still on the plate after removals, extras included
            var conflict = Allergy.Names(plate.Select(x => x.Ingredient)).Any(allergyNames.Contains);

            // Skip the default size/swap (first of its type, no extra cost): the kitchen only needs the changes
            var defaults = dish.Options.Where(o => o.Type != OptionType.Extra).GroupBy(o => o.Type)
                .Select(g => g.OrderBy(o => o.Id).First().Id).ToHashSet();
            var shown = picked.Where(o => !(defaults.Contains(o.Id) && o.PriceDelta == 0));

            var saved = shown.Select(o => new OrderItemOption { Type = o.Type, OptionName = o.Name, PriceDelta = o.PriceDelta }).ToList();
            saved.AddRange(removed.Select(r => new OrderItemOption { Type = OptionType.Remove, OptionName = r.Ingredient.Name, PriceDelta = 0 }));

            order.Items.Add(new OrderItem
            {
                MenuItem = dish,
                Quantity = line.Quantity,
                UnitPrice = dish.Price + picked.Sum(o => o.PriceDelta),
                HasAllergyConflict = conflict,
                Options = saved
            });
        }

        // Quick check before touching the database, so the message can name the dishes
        foreach (var (ing, amount, dishes) in needed.Values.Where(n => n.Ing.Stock < n.Amount))
            return Results.Conflict($"Not enough {ing.Name.ToLower()} left for this order ({ing.Stock:0.##} {ing.Unit}). Please order fewer {string.Join(", ", dishes)}.");

        order.TotalAmount = order.Items.Sum(i => i.UnitPrice * i.Quantity);

        // Save in one transaction: take the stock (atomic UPDATEs, so two tablets can't sell the last portion twice),
        // mark the table as ordered, and save the order. If anything fails, nothing is changed.
        var strategy = db.Database.CreateExecutionStrategy();
        var problem = await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            foreach (var (id, (ing, amount, _)) in needed)
            {
                var ok = await db.Ingredients
                    .Where(i => i.Id == id && i.IsAvailable && i.Stock != null && i.Stock >= amount)
                    .ExecuteUpdateAsync(s => s.SetProperty(i => i.Stock, i => i.Stock - amount));
                if (ok == 0) { await tx.RollbackAsync(); return $"Sorry, we just ran out of {ing.Name.ToLower()}. Please update your order."; }
            }
            if (!takeOut)
            {
                var ok = await db.Tables
                    .Where(t => t.Number == req.Table && t.ClaimToken == req.TableToken)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.HasOrdered, true).SetProperty(t => t.OccupiedAt, DateTime.UtcNow));
                if (ok == 0) { await tx.RollbackAsync(); return "Your table is no longer reserved. Please pick it again."; }
            }
            if (!db.Orders.Local.Contains(order)) db.Orders.Add(order);
            foreach (var (id, (_, amount, _)) in needed)
                if (!db.StockMovements.Local.Any(m => m.IngredientId == id && m.Order == order))
                    db.StockMovements.Add(new StockMovement { IngredientId = id, Change = -amount, Reason = StockReason.Sale, Order = order });
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return null;
        });
        if (problem is not null) return Results.Conflict(problem);

        // Tell every kitchen screen about the new order
        await hub.StaffScreens().SendAsync("OrderSubmitted", OrderMapper.ToDto(order));
        if (!takeOut) await hub.Clients.All.SendAsync("TablesChanged");
        else await hub.Clients.All.SendAsync("OrderStatus", order.Id, nameof(OrderStatus.New));
        if (needed.Count > 0) await hub.Clients.All.SendAsync("MenuChanged");   // stock went down
        return Results.Ok(OrderMapper.ToDto(order, withKey: true));
    }
}
