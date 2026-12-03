using Customo.Data;
using Customo.Logic;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Customo.Endpoints;

// Menu management for staff: dishes, prices, options and ingredients (with their allergens).
// Dishes are never deleted, only hidden, because past orders point to them.
public static class AdminEndpoints
{
    public static void Map(WebApplication app)
    {
        var admin = app.MapGroup("/api/admin").AddEndpointFilter<StaffOnly>();

        admin.MapGet("/menu", async (CustomoDbContext db) =>
        {
            var cats = await db.Categories.AsNoTracking().OrderBy(c => c.Id).Select(c => new NamedId(c.Id, c.Name)).ToListAsync();
            var allergens = await db.Allergens.AsNoTracking().OrderBy(a => a.Id).Select(a => new NamedId(a.Id, a.Name)).ToListAsync();
            var ings = await db.Ingredients.AsNoTracking().Include(i => i.Allergens).OrderBy(i => i.Name).ToListAsync();
            var dishes = await db.MenuItems.AsNoTracking().AsSplitQuery()
                .Include(m => m.Ingredients).Include(m => m.Options).ThenInclude(o => o.Ingredients)
                .OrderBy(m => m.CategoryId).ThenBy(m => m.Id).ToListAsync();
            return new AdminMenuDto(cats, allergens,
                ings.Select(i => new AdminIngredient(i.Id, i.Name, i.Unit, i.Allergens.Select(a => a.Id).OrderBy(x => x).ToList())).ToList(),
                dishes.Select(ToAdmin).ToList());
        });

        admin.MapPost("/dishes", async (DishInput input, CustomoDbContext db, IHubContext<OrdersHub> hub) =>
        {
            var dish = new MenuItem();
            var error = await Apply(dish, input, db);
            if (error is not null) return Results.BadRequest(error);
            db.MenuItems.Add(dish);
            await db.SaveChangesAsync();
            await hub.Clients.All.SendAsync("MenuChanged");
            return Results.Ok(ToAdmin(dish));
        });

        admin.MapPut("/dishes/{id:int}", async (int id, DishInput input, CustomoDbContext db, IHubContext<OrdersHub> hub) =>
        {
            var dish = await db.MenuItems.AsSplitQuery()
                .Include(m => m.Ingredients).Include(m => m.Options).ThenInclude(o => o.Ingredients)
                .FirstOrDefaultAsync(m => m.Id == id);
            if (dish is null) return Results.NotFound();
            var error = await Apply(dish, input, db);
            if (error is not null) return Results.BadRequest(error);
            await db.SaveChangesAsync();
            await hub.Clients.All.SendAsync("MenuChanged");
            return Results.Ok(ToAdmin(dish));
        });

        admin.MapPost("/ingredients", async (IngredientInput input, CustomoDbContext db, IHubContext<OrdersHub> hub) =>
        {
            var ing = new Ingredient();
            var error = await ApplyIngredient(ing, input, db, isNew: true);
            if (error is not null) return Results.BadRequest(error);
            db.Ingredients.Add(ing);
            await db.SaveChangesAsync();
            await hub.Clients.All.SendAsync("MenuChanged");
            return Results.Ok(new AdminIngredient(ing.Id, ing.Name, ing.Unit, ing.Allergens.Select(a => a.Id).OrderBy(x => x).ToList()));
        });

        admin.MapPut("/ingredients/{id:int}", async (int id, IngredientInput input, CustomoDbContext db, IHubContext<OrdersHub> hub) =>
        {
            var ing = await db.Ingredients.Include(i => i.Allergens).FirstOrDefaultAsync(i => i.Id == id);
            if (ing is null) return Results.NotFound();
            var error = await ApplyIngredient(ing, input, db, isNew: false);
            if (error is not null) return Results.BadRequest(error);
            await db.SaveChangesAsync();
            await hub.Clients.All.SendAsync("MenuChanged");
            return Results.Ok(new AdminIngredient(ing.Id, ing.Name, ing.Unit, ing.Allergens.Select(a => a.Id).OrderBy(x => x).ToList()));
        });
    }

    private static AdminDish ToAdmin(MenuItem m) => new(
        m.Id, m.Name, m.CategoryId, m.Price, m.Description, m.IsActive,
        m.Ingredients.OrderBy(x => x.IsRemovable).ThenBy(x => x.IngredientId)
            .Select(x => new AdminIngredientLink(x.IngredientId, x.IsRemovable, x.Quantity)).ToList(),
        m.Options.OrderBy(o => o.Id).Select(o => new AdminOption(o.Id, o.Type.ToString(), o.Name, o.PriceDelta,
            o.Ingredients.Select(x => new AdminOptionLink(x.IngredientId, x.Quantity)).ToList())).ToList());

    // Validates the input and copies it onto the (tracked) dish. Links are updated in place, not deleted and re-added.
    private static async Task<string?> Apply(MenuItem dish, DishInput input, CustomoDbContext db)
    {
        var name = input.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 60) return "Enter a dish name (up to 60 characters).";
        if (input.Price is < 0 or > 100000) return "Enter a price from 0 to 100000.";
        var description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim();
        if (description is { Length: > 300 }) return "Keep the description under 300 characters.";
        if (!await db.Categories.AnyAsync(c => c.Id == input.CategoryId)) return "Pick a category.";
        if (await db.MenuItems.AnyAsync(m => m.Id != dish.Id && m.Name == name)) return $"There is already a dish called {name}.";

        var links = input.Ingredients ?? new();
        var options = input.Options ?? new();
        var ingIds = links.Select(l => l.IngredientId).Concat(options.SelectMany(o => o.Ingredients ?? new()).Select(l => l.IngredientId)).Distinct().ToList();
        var known = await db.Ingredients.Where(i => ingIds.Contains(i.Id)).Select(i => i.Id).ToListAsync();
        if (known.Count != ingIds.Count) return "One of the ingredients no longer exists. Reload the page.";
        if (links.GroupBy(l => l.IngredientId).Any(g => g.Count() > 1)) return "Each ingredient can be listed once per dish.";
        if (links.Any(l => l.Quantity is <= 0 or > 1000)) return "Ingredient amounts must be more than 0 and at most 1000.";
        if (options.Count > 30) return "A dish can have at most 30 options.";

        foreach (var o in options)
        {
            if (!Enum.TryParse<OptionType>(o.Type, true, out var t) || t == OptionType.Remove) return "Option type must be Size, Extra or Swap.";
            var oname = o.Name?.Trim();
            if (string.IsNullOrEmpty(oname) || oname.Length > 40) return "Every option needs a name (up to 40 characters).";
            if (o.Delta is < -100000 or > 100000) return $"The price change for {oname} is out of range.";
            if (o.Id is not null && dish.Options.All(x => x.Id != o.Id)) return "An option belongs to another dish. Reload the page.";
            var ol = o.Ingredients ?? new();
            if (ol.GroupBy(l => l.IngredientId).Any(g => g.Count() > 1) || ol.Any(l => l.Quantity is <= 0 or > 1000))
                return $"Check the ingredients of {oname}.";
        }

        dish.Name = name;
        dish.Price = input.Price;
        dish.Description = description;
        dish.CategoryId = input.CategoryId;
        dish.IsActive = input.IsActive;

        // Dish ingredients
        foreach (var gone in dish.Ingredients.Where(x => links.All(l => l.IngredientId != x.IngredientId)).ToList()) dish.Ingredients.Remove(gone);
        foreach (var l in links)
        {
            var cur = dish.Ingredients.FirstOrDefault(x => x.IngredientId == l.IngredientId);
            if (cur is null) dish.Ingredients.Add(cur = new MenuItemIngredient { IngredientId = l.IngredientId });
            cur.IsRemovable = l.Removable;
            cur.Quantity = l.Quantity;
        }

        // Options
        foreach (var gone in dish.Options.Where(x => options.All(o => o.Id != x.Id)).ToList()) { db.MenuItemOptions.Remove(gone); dish.Options.Remove(gone); }
        foreach (var o in options)
        {
            var cur = o.Id is null ? null : dish.Options.First(x => x.Id == o.Id);
            if (cur is null) dish.Options.Add(cur = new MenuItemOption());
            cur.Type = Enum.Parse<OptionType>(o.Type!, true);
            cur.Name = o.Name!.Trim();
            cur.PriceDelta = o.Delta;
            var ol = o.Ingredients ?? new();
            foreach (var gone in cur.Ingredients.Where(x => ol.All(l => l.IngredientId != x.IngredientId)).ToList()) cur.Ingredients.Remove(gone);
            foreach (var l in ol)
            {
                var link = cur.Ingredients.FirstOrDefault(x => x.IngredientId == l.IngredientId);
                if (link is null) cur.Ingredients.Add(link = new MenuItemOptionIngredient { IngredientId = l.IngredientId });
                link.Quantity = l.Quantity;
            }
        }
        return null;
    }

    private static async Task<string?> ApplyIngredient(Ingredient ing, IngredientInput input, CustomoDbContext db, bool isNew)
    {
        var name = input.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 60) return "Enter an ingredient name (up to 60 characters).";
        if (await db.Ingredients.AnyAsync(i => i.Id != ing.Id && i.Name == name)) return $"There is already an ingredient called {name}.";
        var unit = string.IsNullOrWhiteSpace(input.Unit) ? (isNew ? "portions" : ing.Unit) : input.Unit.Trim();
        if (unit.Length > 20) return "Keep the unit under 20 characters.";
        var wanted = (input.AllergenIds ?? new()).Distinct().ToList();
        var allergens = await db.Allergens.Where(a => wanted.Contains(a.Id)).ToListAsync();
        if (allergens.Count != wanted.Count) return "Unknown allergen.";

        ing.Name = name;
        ing.Unit = unit;
        foreach (var gone in ing.Allergens.Where(a => !wanted.Contains(a.Id)).ToList()) ing.Allergens.Remove(gone);
        foreach (var a in allergens.Where(a => ing.Allergens.All(x => x.Id != a.Id))) ing.Allergens.Add(a);
        return null;
    }
}
