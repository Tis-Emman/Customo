using Customo.Data;
using Customo.Logic;
using Microsoft.EntityFrameworkCore;

namespace Customo.Endpoints;

public static class MenuEndpoints
{
    public static void Map(WebApplication app)
    {
        // GET /api/menu: dishes on the menu with their ingredients, allergens, options, and what is sold out
        app.MapGet("/api/menu", async (CustomoDbContext db) =>
        {
            var items = await db.MenuItems.AsNoTracking().AsSplitQuery()
                .Where(m => m.IsActive)
                .Include(m => m.Category)
                .Include(m => m.Options).ThenInclude(o => o.Ingredients).ThenInclude(x => x.Ingredient).ThenInclude(i => i.Allergens)
                .Include(m => m.Ingredients).ThenInclude(x => x.Ingredient).ThenInclude(i => i.Allergens)
                .OrderBy(m => m.CategoryId).ThenBy(m => m.Id).ToListAsync();

            return items.Select(m => new MenuItemDto(
                m.Id, m.Name, m.Category.Name, m.Price, m.Description,
                Allergy.Names(m.Ingredients.Select(x => x.Ingredient)),
                m.Ingredients.OrderBy(x => x.IsRemovable).ThenBy(x => x.IngredientId)
                    .Select(x => new IngredientDto(x.IngredientId, x.Ingredient.Name, Allergy.Names([x.Ingredient]), x.IsRemovable,
                        Stock.Has(x.Ingredient, x.Quantity))).ToList(),
                m.Options.OrderBy(o => o.Id)
                    .Select(o => new OptionDto(o.Id, o.Type.ToString(), o.Name, o.PriceDelta,
                        Allergy.Names(o.Ingredients.Select(x => x.Ingredient)),
                        o.Ingredients.All(x => Stock.Has(x.Ingredient, x.Quantity)))).ToList(),
                // A dish is sold out when an ingredient it cannot be made without has run out
                m.Ingredients.Where(x => !x.IsRemovable).All(x => Stock.Has(x.Ingredient, x.Quantity))));
        });

        // GET /api/categories and /api/allergens: the lists the customer screens show
        app.MapGet("/api/categories", async (CustomoDbContext db) =>
            await db.Categories.AsNoTracking().OrderBy(c => c.Id).Select(c => c.Name).ToListAsync());
        app.MapGet("/api/allergens", async (CustomoDbContext db) =>
            await db.Allergens.AsNoTracking().OrderBy(a => a.Id).Select(a => a.Name).ToListAsync());
    }
}

public static class StaffEndpoints
{
    public static void Map(WebApplication app)
    {
        // POST /api/staff/login: the staff PIN in, a 12-hour token out. Rate-limited per device (see Program.cs).
        app.MapPost("/api/staff/login", (LoginRequest req, StaffAuth auth) =>
        {
            if (!auth.Configured)
                return Results.Problem("The staff PIN isn't set on the server. Add the Staff__Pin setting and restart the API.", statusCode: 503);
            if (!auth.PinMatches(req.Pin?.Trim())) return Results.Unauthorized();
            var (token, expires) = auth.Issue();
            return Results.Ok(new { token, expiresAt = expires.ToUnixTimeMilliseconds() });
        }).RequireRateLimiting("pin");

        // GET /api/staff/check: 204 while the token is still good
        app.MapGet("/api/staff/check", () => Results.NoContent()).AddEndpointFilter<StaffOnly>();
    }
}
