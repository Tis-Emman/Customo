using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Customo.Api.Tests;

// Seed ids used below: dishes 1 Chicken Adobo, 2 Pancit Canton, 3 Kare-Kare, 11 Iced Tea, 12 Mango Shake;
// option 2 = Adobo "Egg" extra; ingredient 41 = Mango.
[Collection("api")]
public class ApiTests(ApiFactory api)
{
    private static object Line(int dish, int qty = 1, int[]? opts = null, int[]? removed = null) =>
        new { menuItemId = dish, quantity = qty, optionIds = opts ?? [], removedIngredientIds = removed ?? [] };

    private async Task<JsonElement> TakeOut(object[] items, string[]? allergies = null, string? note = null)
    {
        var r = await api.CreateClient().PostAsJsonAsync("/api/orders",
            new { type = "TakeOut", allergies = allergies ?? [], allergyNote = note, items });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return await r.Body();
    }

    private async Task<string> Claim(int table)
    {
        var r = await api.CreateClient().PostAsJsonAsync($"/api/tables/{table}/claim", new { token = (string?)null });
        r.EnsureSuccessStatusCode();
        return (await r.Body()).GetProperty("token").GetString()!;
    }

    [Theory]
    [InlineData("GET", "/api/orders")]
    [InlineData("GET", "/api/inventory")]
    [InlineData("GET", "/api/admin/menu")]
    [InlineData("GET", "/api/reports")]
    [InlineData("GET", "/api/billing/open")]
    [InlineData("POST", "/api/tables/1/release")]
    [InlineData("POST", "/api/orders/1/ack")]
    public async Task Staff_endpoints_need_the_pin(string method, string url)
    {
        var r = await api.CreateClient().SendAsync(new HttpRequestMessage(new HttpMethod(method), url));
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        var staff = await api.Staff();
        var ok = await staff.SendAsync(new HttpRequestMessage(new HttpMethod(method), url));
        Assert.NotEqual(HttpStatusCode.Unauthorized, ok.StatusCode);
    }

    [Fact]
    public async Task Wrong_pin_and_forged_token_are_refused()
    {
        var c = api.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/staff/login", new { pin = "0000" })).StatusCode);
        c.DefaultRequestHeaders.Authorization = new("Bearer", "9999999999.forged");
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/orders")).StatusCode);
    }

    [Fact]
    public async Task An_extra_with_the_customers_allergen_flags_the_dish()
    {
        var o = await TakeOut([Line(1, opts: [2])], ["Egg"]);
        Assert.True(o.GetProperty("items")[0].GetProperty("conflict").GetBoolean());
        var plain = await TakeOut([Line(1)], ["Egg"]);
        Assert.False(plain.GetProperty("items")[0].GetProperty("conflict").GetBoolean());
        var wheat = await TakeOut([Line(1)], ["Wheat"]);   // soy sauce counts as wheat too
        Assert.True(wheat.GetProperty("items")[0].GetProperty("conflict").GetBoolean());
    }

    [Fact]
    public async Task Allergy_order_cannot_move_until_acknowledged_then_flows_to_served()
    {
        var o = await TakeOut([Line(3)], ["Peanuts"], "also no MSG please");
        var id = o.GetProperty("id").GetInt32();
        Assert.True(o.GetProperty("needsAck").GetBoolean());
        Assert.Equal("New", o.GetProperty("status").GetString());
        var staff = await api.Staff();

        Assert.Equal(HttpStatusCode.Conflict, (await staff.PostAsJsonAsync($"/api/orders/{id}/status", new { status = "Preparing" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await staff.PostAsync($"/api/orders/{id}/complete", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await staff.PostAsync($"/api/orders/{id}/ack", null)).StatusCode);
        foreach (var s in new[] { "Preparing", "Ready", "Served" })
            Assert.Equal(HttpStatusCode.NoContent, (await staff.PostAsJsonAsync($"/api/orders/{id}/status", new { status = s })).StatusCode);

        var active = await (await staff.GetAsync("/api/orders")).Body();
        Assert.DoesNotContain(active.EnumerateArray(), x => x.GetProperty("id").GetInt32() == id);
        Assert.Equal(HttpStatusCode.Conflict, (await staff.PostAsJsonAsync($"/api/orders/{id}/status", new { status = "Ready" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await staff.PostAsJsonAsync($"/api/orders/{id}/status", new { status = "Cancelled" })).StatusCode);
    }

    [Fact]
    public async Task Customer_can_cancel_a_new_order_and_the_stock_comes_back()
    {
        var staff = await api.Staff();
        (await staff.PostAsJsonAsync("/api/inventory/41/stock", new { kind = "count", amount = 5 })).EnsureSuccessStatusCode();
        var o = await TakeOut([Line(12, 2)]);
        var id = o.GetProperty("id").GetInt32();
        var key = o.GetProperty("key").GetString();
        await using (var db = api.Db()) Assert.Equal(3m, (await db.Ingredients.FindAsync(41))!.Stock);

        var anon = api.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await anon.PostAsJsonAsync($"/api/orders/{id}/cancel", new { key = "wrong" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync($"/api/orders/{id}/track?key=wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await anon.PostAsJsonAsync($"/api/orders/{id}/cancel", new { key })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await anon.PostAsJsonAsync($"/api/orders/{id}/cancel", new { key })).StatusCode); // twice is harmless

        await using (var db = api.Db()) Assert.Equal(5m, (await db.Ingredients.FindAsync(41))!.Stock);
        var track = await (await anon.GetAsync($"/api/orders/{id}/track?key={key}")).Body();
        Assert.Equal("Cancelled", track.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Customer_cannot_cancel_once_the_kitchen_started_but_staff_can()
    {
        var o = await TakeOut([Line(11)]);
        var id = o.GetProperty("id").GetInt32();
        var staff = await api.Staff();
        (await staff.PostAsJsonAsync($"/api/orders/{id}/status", new { status = "Preparing" })).EnsureSuccessStatusCode();
        var r = await api.CreateClient().PostAsJsonAsync($"/api/orders/{id}/cancel", new { key = o.GetProperty("key").GetString() });
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await staff.PostAsJsonAsync($"/api/orders/{id}/cancel", new { reason = "Customer left" })).StatusCode);
    }

    [Fact]
    public async Task Pickup_board_shows_ready_take_out_numbers()
    {
        var id = (await TakeOut([Line(11)])).GetProperty("id").GetInt32();
        var board = await (await api.CreateClient().GetAsync("/api/board")).Body();
        Assert.Contains(id, board.GetProperty("preparing").EnumerateArray().Select(x => x.GetInt32()));
        var staff = await api.Staff();
        (await staff.PostAsJsonAsync($"/api/orders/{id}/status", new { status = "Ready" })).EnsureSuccessStatusCode();
        board = await (await api.CreateClient().GetAsync("/api/board")).Body();
        Assert.Contains(id, board.GetProperty("ready").EnumerateArray().Select(x => x.GetInt32()));
    }

    [Fact]
    public async Task Table_bill_with_senior_discount_is_paid_once_and_then_the_table_can_be_freed()
    {
        const int table = 5;
        var token = await Claim(table);
        var anon = api.CreateClient();
        async Task<int> Order(object line)
        {
            var r = await anon.PostAsJsonAsync("/api/orders", new { type = "DineIn", table, tableToken = token, allergies = Array.Empty<string>(), items = new[] { line } });
            r.EnsureSuccessStatusCode();
            return (await r.Body()).GetProperty("id").GetInt32();
        }
        var a = await Order(Line(3, 4));   // Kare-Kare 4 x 250 = 1000
        var b = await Order(Line(2));      // Pancit Canton 120

        // The party asks for the bill
        Assert.Equal(HttpStatusCode.NoContent, (await anon.PostAsJsonAsync($"/api/tables/{table}/call", new { token, kind = "Bill" })).StatusCode);
        var tables = await (await anon.GetAsync("/api/tables")).Body();
        Assert.Equal("Bill", tables.EnumerateArray().First(t => t.GetProperty("number").GetInt32() == table).GetProperty("call").GetString());

        var staff = await api.Staff();
        var open = await (await staff.GetAsync("/api/billing/open")).Body();
        var bill = open.Find("id", $"T{table}")!.Value;
        Assert.Equal(1120m, bill.GetProperty("subtotal").GetDecimal());
        Assert.Equal("Bill", bill.GetProperty("call").GetString());

        var quote = await (await staff.PostAsJsonAsync("/api/billing/quote", new { orderIds = new[] { a, b }, discountType = "Senior", discountPersons = 1, guests = 4 })).Body();
        Assert.Equal(1040m, quote.GetProperty("total").GetDecimal());

        var release = await staff.PostAsync($"/api/tables/{table}/release", null);
        Assert.Equal(HttpStatusCode.Conflict, release.StatusCode);

        var shortPay = await staff.PostAsJsonAsync("/api/billing/pay", new { orderIds = new[] { a, b }, discountType = "Senior", discountPersons = 1, guests = 4, method = "Cash", tendered = 1000 });
        Assert.Equal(HttpStatusCode.BadRequest, shortPay.StatusCode);

        var paid = await staff.PostAsJsonAsync("/api/billing/pay", new { orderIds = new[] { a, b }, discountType = "Senior", discountPersons = 1, guests = 4, method = "Cash", tendered = 1100 });
        Assert.Equal(HttpStatusCode.OK, paid.StatusCode);
        var receipt = await paid.Body();
        Assert.Equal(60m, receipt.GetProperty("change").GetDecimal());
        Assert.Equal(1040m, receipt.GetProperty("bill").GetProperty("total").GetDecimal());
        Assert.Equal("Senior", receipt.GetProperty("bill").GetProperty("discountType").GetString());
        Assert.Equal(2, receipt.GetProperty("lines").GetArrayLength());

        var again = await staff.PostAsJsonAsync("/api/billing/pay", new { orderIds = new[] { a, b }, method = "Card", guests = 1 });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        tables = await (await anon.GetAsync("/api/tables")).Body();
        Assert.Equal(JsonValueKind.Null, tables.EnumerateArray().First(t => t.GetProperty("number").GetInt32() == table).GetProperty("call").ValueKind);
        Assert.Equal(HttpStatusCode.NoContent, (await staff.PostAsync($"/api/tables/{table}/release", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await staff.PostAsJsonAsync($"/api/orders/{a}/cancel", new { })).StatusCode); // paid
    }

    [Fact]
    public async Task Bill_rejects_orders_from_different_tables()
    {
        var o1 = (await TakeOut([Line(11)])).GetProperty("id").GetInt32();
        var o2 = (await TakeOut([Line(11)])).GetProperty("id").GetInt32();
        var staff = await api.Staff();
        var r = await staff.PostAsJsonAsync("/api/billing/quote", new { orderIds = new[] { o1, o2 }, guests = 1 });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Admin_can_add_an_ingredient_and_dish_that_customers_then_see_with_allergens()
    {
        var staff = await api.Staff();
        var ing = await (await staff.PostAsJsonAsync("/api/admin/ingredients", new { name = "Cashew", unit = "portions", allergenIds = new[] { 2 } })).Body();
        var cashew = ing.GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.BadRequest, (await staff.PostAsJsonAsync("/api/admin/ingredients", new { name = "Cashew" })).StatusCode);

        var input = new
        {
            name = "Cashew Chicken", categoryId = 1, price = 199m, description = "Stir-fried chicken with cashews.", isActive = true,
            ingredients = new[] { new { ingredientId = 1, removable = false, quantity = 1m }, new { ingredientId = cashew, removable = true, quantity = 1m } },
            options = new[] { new { id = (int?)null, type = "Extra", name = "Extra cashews", delta = 30m, ingredients = new[] { new { ingredientId = cashew, quantity = 1m } } } },
        };
        var created = await staff.PostAsJsonAsync("/api/admin/dishes", input);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var dishId = (await created.Body()).GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.BadRequest, (await staff.PostAsJsonAsync("/api/admin/dishes", input)).StatusCode); // duplicate name

        var menu = await (await api.CreateClient().GetAsync("/api/menu")).Body();
        var dish = menu.Find("name", "Cashew Chicken")!.Value;
        Assert.Contains("Tree nuts", dish.GetProperty("allergens").Strings());
        Assert.Contains("Tree nuts", dish.GetProperty("options")[0].GetProperty("allergens").Strings());

        // Remove the cashews and the dish is safe; add the extra and it isn't
        var opt = dish.GetProperty("options")[0].GetProperty("id").GetInt32();
        Assert.False((await TakeOut([Line(dishId, removed: [cashew])], ["Tree nuts"])).GetProperty("items")[0].GetProperty("conflict").GetBoolean());
        Assert.True((await TakeOut([Line(dishId, opts: [opt], removed: [cashew])], ["Tree nuts"])).GetProperty("items")[0].GetProperty("conflict").GetBoolean());

        // Hide it: gone from the menu and can't be ordered
        var hidden = await staff.PutAsJsonAsync($"/api/admin/dishes/{dishId}", input with { isActive = false });
        Assert.Equal(HttpStatusCode.OK, hidden.StatusCode);
        menu = await (await api.CreateClient().GetAsync("/api/menu")).Body();
        Assert.Null(menu.Find("name", "Cashew Chicken"));
        var r = await api.CreateClient().PostAsJsonAsync("/api/orders", new { type = "TakeOut", items = new[] { Line(dishId) } });
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
    }

    [Fact]
    public async Task Admin_edits_keep_options_and_update_prices()
    {
        var staff = await api.Staff();
        var all = await (await staff.GetAsync("/api/admin/menu")).Body();
        var tea = all.GetProperty("dishes").Find("name", "Iced Tea")!.Value;
        var doc = JsonSerializer.Deserialize<Dictionary<string, object>>(tea.GetRawText())!;
        doc["price"] = 65m;
        var r = await staff.PutAsJsonAsync($"/api/admin/dishes/{tea.GetProperty("id").GetInt32()}", doc);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var after = await r.Body();
        Assert.Equal(65m, after.GetProperty("price").GetDecimal());
        Assert.Equal(tea.GetProperty("options").GetArrayLength(), after.GetProperty("options").GetArrayLength());
        Assert.Equal(tea.GetProperty("options")[0].GetProperty("id").GetInt32(), after.GetProperty("options")[0].GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task Reports_count_todays_paid_sales()
    {
        var o = await TakeOut([Line(12)]);
        var staff = await api.Staff();
        (await staff.PostAsJsonAsync("/api/billing/pay", new { orderIds = new[] { o.GetProperty("id").GetInt32() }, method = "GCash", guests = 1, reference = "GC-123" }))
            .EnsureSuccessStatusCode();
        var rep = await (await staff.GetAsync("/api/reports?days=7")).Body();
        Assert.True(rep.GetProperty("sales").GetDecimal() >= 90m);
        Assert.Contains(rep.GetProperty("byMethod").EnumerateArray(), m => m.GetProperty("method").GetString() == "GCash");
        Assert.Equal(7, rep.GetProperty("byDay").GetArrayLength());
        Assert.Contains(rep.GetProperty("topDishes").EnumerateArray(), d => d.GetProperty("name").GetString() == "Mango Shake");
    }
}

// Its own API instance, so the PIN lockout doesn't affect the other tests
public class PinRateLimitTests : IAsyncLifetime
{
    private readonly ApiFactory _api = new();
    public Task InitializeAsync() => Task.CompletedTask;
    public async Task DisposeAsync()
    {
        await ((IAsyncLifetime)_api).DisposeAsync();
        await _api.DisposeAsync();
    }

    [Fact]
    public async Task Sixth_wrong_pin_in_a_minute_is_locked_out()
    {
        var c = _api.CreateClient();
        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/staff/login", new { pin = "0000" })).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await c.PostAsJsonAsync("/api/staff/login", new { pin = ApiFactory.Pin })).StatusCode);
    }
}
