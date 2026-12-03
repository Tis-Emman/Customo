using Customo.Data;
using Customo.Logic;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Customo.Endpoints;

public static class InventoryEndpoints
{
    public static void Map(WebApplication app)
    {
        var inv = app.MapGroup("/api/inventory").AddEndpointFilter<StaffOnly>();

        // GET /api/inventory: every ingredient with its stock and which dishes (and extras) use it
        inv.MapGet("", async (CustomoDbContext db) =>
        {
            var ings = await db.Ingredients.AsNoTracking().Include(i => i.Allergens).OrderBy(i => i.Name).ToListAsync();
            var uses = await db.MenuItemIngredients.AsNoTracking().Where(x => x.MenuItem.IsActive)
                .Select(x => new { x.IngredientId, x.MenuItem.Name }).ToListAsync();
            var optionUses = await db.MenuItemOptionIngredients.AsNoTracking().Where(x => x.Option.MenuItem.IsActive)
                .Select(x => new { x.IngredientId, Name = x.Option.MenuItem.Name + " (" + x.Option.Name + ")" }).ToListAsync();
            var byIng = uses.Concat(optionUses).GroupBy(u => u.IngredientId)
                .ToDictionary(g => g.Key, g => g.Select(u => u.Name).Distinct().OrderBy(n => n).ToList());

            return ings.Select(i => new InventoryDto(i.Id, i.Name, i.Unit, i.Stock, i.LowAt, i.IsAvailable, Allergy.Names([i]),
                byIng.GetValueOrDefault(i.Id) ?? new()));
        });

        // PUT /api/inventory/{id}: settings (unit, low-stock alert, available / sold out)
        inv.MapPut("/{id:int}", async (int id, InventorySettings req, CustomoDbContext db, IHubContext<OrdersHub> hub) =>
        {
            var unit = req.Unit?.Trim();
            if (string.IsNullOrEmpty(unit) || unit.Length > 20) return Results.BadRequest("Enter a unit (up to 20 letters).");
            if (req.LowAt is < 0) return Results.BadRequest("The low-stock alert can't be negative.");

            var rows = await db.Ingredients.Where(i => i.Id == id).ExecuteUpdateAsync(s => s
                .SetProperty(i => i.Unit, unit).SetProperty(i => i.LowAt, req.LowAt).SetProperty(i => i.IsAvailable, req.IsAvailable));
            if (rows == 0) return Results.NotFound();
            await hub.Clients.All.SendAsync("MenuChanged");
            return Results.NoContent();
        });

        // POST /api/inventory/{id}/stock: a delivery came in (restock), something was thrown away (waste),
        // staff counted what is left (count), or the item should no longer be counted (untrack)
        inv.MapPost("/{id:int}/stock", async (int id, StockRequest req, CustomoDbContext db, IHubContext<OrdersHub> hub) =>
        {
            var ing = await db.Ingredients.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id);
            if (ing is null) return Results.NotFound();
            var amount = req.Amount;
            var kind = req.Kind?.ToLowerInvariant();
            if (kind != "untrack" && (amount < 0 || amount > 100000)) return Results.BadRequest("Enter an amount from 0 to 100000.");
            if (req.Note is { Length: > 200 }) return Results.BadRequest("Keep the note under 200 characters.");

            StockMovement? move = null;
            switch (kind)
            {
                case "restock":
                    if (amount == 0) return Results.BadRequest("Enter how much came in.");
                    await db.Ingredients.Where(i => i.Id == id)
                        .ExecuteUpdateAsync(s => s.SetProperty(i => i.Stock, i => (i.Stock ?? 0) + amount));
                    move = new() { IngredientId = id, Change = amount, Reason = StockReason.Restock, Note = req.Note };
                    break;
                case "waste":
                    if (amount == 0) return Results.BadRequest("Enter how much was thrown away.");
                    if (ing.Stock is null) return Results.BadRequest("Count this item first, then record waste.");
                    await db.Ingredients.Where(i => i.Id == id && i.Stock != null)
                        .ExecuteUpdateAsync(s => s.SetProperty(i => i.Stock, i => i.Stock < amount ? 0 : i.Stock - amount));
                    move = new() { IngredientId = id, Change = -Math.Min(amount, ing.Stock.Value), Reason = StockReason.Waste, Note = req.Note };
                    break;
                case "count":
                    await db.Ingredients.Where(i => i.Id == id).ExecuteUpdateAsync(s => s.SetProperty(i => i.Stock, (decimal?)amount));
                    move = new() { IngredientId = id, Change = amount - (ing.Stock ?? 0), Reason = StockReason.Count, Note = req.Note };
                    break;
                case "untrack":
                    await db.Ingredients.Where(i => i.Id == id).ExecuteUpdateAsync(s => s.SetProperty(i => i.Stock, (decimal?)null));
                    break;
                default:
                    return Results.BadRequest("Unknown stock action.");
            }
            if (move is not null) { db.StockMovements.Add(move); await db.SaveChangesAsync(); }
            await hub.Clients.All.SendAsync("MenuChanged");
            return Results.NoContent();
        });

        // GET /api/inventory/movements: the latest stock changes, newest first
        inv.MapGet("/movements", async (CustomoDbContext db, int? take) =>
        {
            var n = Math.Clamp(take ?? 40, 1, 200);
            var rows = await db.StockMovements.AsNoTracking().OrderByDescending(m => m.Id).Take(n)
                .Select(m => new { m.Id, m.Ingredient.Name, m.Ingredient.Unit, m.Change, m.Reason, m.OrderId, m.Note, m.CreatedAt })
                .ToListAsync();
            return rows.Select(m => new MovementDto(m.Id, m.Name, m.Unit, m.Change, m.Reason.ToString(), m.OrderId, m.Note, Time.Ms(m.CreatedAt)));
        });
    }
}
