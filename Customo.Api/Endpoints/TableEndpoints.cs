using Customo.Data;
using Customo.Logic;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Customo.Endpoints;

public static class TableEndpoints
{
    public static void Map(WebApplication app)
    {
        var hold = OrderEndpoints.TableHold;

        // GET /api/tables?token=...: which tables are taken ("mine" = held by the caller's browser), and open calls
        app.MapGet("/api/tables", async (CustomoDbContext db, string? token) =>
        {
            var cutoff = DateTime.UtcNow - hold;
            var rows = await db.Tables.AsNoTracking().OrderBy(t => t.Number).ToListAsync();
            return rows.Select(t =>
            {
                var live = t.ClaimToken != null && (t.HasOrdered || t.OccupiedAt >= cutoff);
                var mine = live && token != null && t.ClaimToken == token;
                return new TableDto(t.Number, live && !mine, mine, live && t.HasOrdered,
                    live ? t.Call?.ToString() : null, live && t.CallAt is not null ? Time.Ms(t.CallAt.Value) : null);
            });
        });

        // POST /api/tables/{n}/claim: one atomic UPDATE, so two tablets can never win the same table
        app.MapPost("/api/tables/{number:int}/claim", async (int number, ClaimRequest req, CustomoDbContext db, IHubContext<OrdersHub> hub) =>
        {
            if (!await db.Tables.AnyAsync(t => t.Number == number)) return Results.NotFound();

            var cutoff = DateTime.UtcNow - hold;
            var token = Guid.NewGuid().ToString("N");
            var mine = req.Token;
            var rows = await db.Tables
                .Where(t => t.Number == number &&
                            (t.ClaimToken == null || (!t.HasOrdered && t.OccupiedAt < cutoff) || (mine != null && t.ClaimToken == mine)))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(t => t.HasOrdered, t => mine != null && t.ClaimToken == mine && t.HasOrdered)   // same party keeps its status
                    .SetProperty(t => t.Call, t => mine != null && t.ClaimToken == mine ? t.Call : null)
                    .SetProperty(t => t.CallAt, t => mine != null && t.ClaimToken == mine ? t.CallAt : null)
                    .SetProperty(t => t.ClaimToken, token)
                    .SetProperty(t => t.OccupiedAt, DateTime.UtcNow));

            if (rows == 0) return Results.Conflict("That table is taken.");
            await hub.Clients.All.SendAsync("TablesChanged");
            return Results.Ok(new { token });
        });

        // POST /api/tables/{n}/leave: a customer gives back a table they picked by mistake.
        // Only works with their own token, and never after they ordered, so a shared tablet can't free a seated party.
        app.MapPost("/api/tables/{number:int}/leave", async (int number, ClaimRequest req, CustomoDbContext db, IHubContext<OrdersHub> hub) =>
        {
            if (req.Token is null) return Results.BadRequest();
            var rows = await db.Tables.Where(t => t.Number == number && t.ClaimToken == req.Token && !t.HasOrdered)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.ClaimToken, (string?)null).SetProperty(t => t.OccupiedAt, (DateTime?)null)
                    .SetProperty(t => t.Call, (TableCall?)null).SetProperty(t => t.CallAt, (DateTime?)null));
            if (rows > 0) await hub.Clients.All.SendAsync("TablesChanged");
            return Results.NoContent();
        });

        // POST /api/tables/{n}/call: the seated party asks for a waiter or the bill (needs their table token)
        app.MapPost("/api/tables/{number:int}/call", async (int number, CallRequest req, CustomoDbContext db, IHubContext<OrdersHub> hub) =>
        {
            if (!Enum.TryParse<TableCall>(req.Kind, true, out var kind)) return Results.BadRequest("Kind must be Waiter or Bill.");
            if (req.Token is null) return Results.BadRequest();
            var rows = await db.Tables.Where(t => t.Number == number && t.ClaimToken == req.Token)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.Call, kind).SetProperty(t => t.CallAt, DateTime.UtcNow));
            if (rows == 0) return Results.Conflict("Your table is no longer reserved. Please pick it again.");
            await hub.Clients.All.SendAsync("TablesChanged");
            await hub.StaffScreens().SendAsync("TableCalled", number, kind.ToString());
            return Results.NoContent();
        });

        // POST /api/tables/{n}/call/clear: staff answered the call
        app.MapPost("/api/tables/{number:int}/call/clear", async (int number, CustomoDbContext db, IHubContext<OrdersHub> hub) =>
        {
            await db.Tables.Where(t => t.Number == number)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.Call, (TableCall?)null).SetProperty(t => t.CallAt, (DateTime?)null));
            await hub.Clients.All.SendAsync("TablesChanged");
            return Results.NoContent();
        }).AddEndpointFilter<StaffOnly>();

        // POST /api/tables/{n}/release?force=true: staff free a table.
        // Refused with 409 while the table has unpaid orders, unless force=true.
        app.MapPost("/api/tables/{number:int}/release", async (int number, bool? force, CustomoDbContext db, IHubContext<OrdersHub> hub) =>
        {
            if (force != true)
            {
                var since = DateTime.UtcNow.AddHours(-12);
                var unpaid = await db.Orders.Where(o => o.TableNumber == number && o.Type == OrderType.DineIn && o.CreatedAt >= since &&
                    o.Status != OrderStatus.Cancelled && o.PaymentId == null).SumAsync(o => (decimal?)o.TotalAmount) ?? 0;
                if (unpaid > 0) return Results.Conflict(new { unpaid });
            }
            await db.Tables.Where(t => t.Number == number)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.ClaimToken, (string?)null)
                    .SetProperty(t => t.OccupiedAt, (DateTime?)null).SetProperty(t => t.HasOrdered, false)
                    .SetProperty(t => t.Call, (TableCall?)null).SetProperty(t => t.CallAt, (DateTime?)null));
            await hub.Clients.All.SendAsync("TablesChanged");
            return Results.NoContent();
        }).AddEndpointFilter<StaffOnly>();
    }
}
