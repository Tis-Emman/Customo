using Customo.Data;
using Customo.Logic;
using Microsoft.AspNetCore.SignalR;

namespace Customo;

// ---------- SignalR ----------
// Everyone may connect. Staff (a valid token in access_token) also join the "staff" group.
// Public events: MenuChanged, TablesChanged, OrderStatus(id, status) — no customer details.
// Staff-only events: OrderSubmitted, OrderUpdated, OrderCompleted, OrderAcknowledged, PaymentMade, TableCalled.
public class OrdersHub(StaffAuth auth) : Hub
{
    public const string Staff = "staff";
    public override async Task OnConnectedAsync()
    {
        var http = Context.GetHttpContext();
        if (http is not null && auth.IsStaff(http)) await Groups.AddToGroupAsync(Context.ConnectionId, Staff);
        await base.OnConnectedAsync();
    }
}

public static class HubExtensions
{
    public static IClientProxy StaffScreens(this IHubContext<OrdersHub> hub) => hub.Clients.Group(OrdersHub.Staff);
}

// ---------- Menu ----------
public record OptionDto(int Id, string Type, string Name, decimal Delta, List<string> Allergens, bool Available);
public record IngredientDto(int Id, string Name, List<string> Allergens, bool Removable, bool Available);
public record MenuItemDto(int Id, string Name, string Cat, decimal Price, string? Description, List<string> Allergens,
    List<IngredientDto> Ingredients, List<OptionDto> Options, bool Available);

// ---------- Orders ----------
public record NewOrderLine(int MenuItemId, int Quantity, List<int>? OptionIds, List<int>? RemovedIngredientIds);
public record NewOrderRequest(string? Type, int? Table, string? TableToken, List<string>? Allergies, List<NewOrderLine>? Items, string? AllergyNote = null);
public record OrderItemDto(string Name, int Qty, List<string> Opts, List<string> Removed, bool Conflict, decimal UnitPrice);
// NeedsAck: the order has allergies or an allergy note; Acked: a cook confirmed reading them.
// Key is only filled in for the device that placed the order.
public record OrderDto(int Id, string Type, int? Table, List<string> Allergies, string? AllergyNote, bool NeedsAck, bool Acked,
    List<OrderItemDto> Items, decimal Total, long CreatedAt, string Status, bool Paid, string? CancelReason, string? Key = null);
public record StatusRequest(string? Status);
public record CancelRequest(string? Key, string? Reason);
public record TrackDto(int Id, string Type, int? Table, string Status, string? CancelReason, bool Paid, long CreatedAt);

// ---------- Tables ----------
public record TableDto(int Number, bool Taken, bool Mine, bool Ordered, string? Call, long? CallAt);
public record ClaimRequest(string? Token);
public record CallRequest(string? Token, string? Kind);

// ---------- Inventory ----------
public record InventoryDto(int Id, string Name, string Unit, decimal? Stock, decimal? LowAt, bool Available, List<string> Allergens, List<string> UsedIn);
public record InventorySettings(string? Unit, decimal? LowAt, bool IsAvailable);
public record StockRequest(string? Kind, decimal Amount, string? Note);
public record MovementDto(int Id, string Ingredient, string Unit, decimal Change, string Reason, int? OrderId, string? Note, long At);

// ---------- Staff ----------
public record LoginRequest(string? Pin);

// ---------- Billing ----------
public record OpenBillDto(string Id, string Label, int? Table, List<OrderDto> Orders, decimal Subtotal, string? Call, bool AllServed);
public record QuoteRequest(List<int>? OrderIds, string? DiscountType, int DiscountPersons, int Guests);
public record PayRequest(List<int>? OrderIds, string? DiscountType, int DiscountPersons, int Guests, string? Method, decimal Tendered, string? Reference);
public record ReceiptLine(string Name, int Qty, decimal UnitPrice, decimal Amount, List<string> Notes);
public record ReceiptDto(int Id, long At, int? Table, List<int> OrderIds, List<ReceiptLine> Lines, BillBreakdown Bill,
    string Method, decimal Tendered, decimal Change, string? Reference);

// ---------- Admin ----------
public record AdminIngredientLink(int IngredientId, bool Removable, decimal Quantity);
public record AdminOptionLink(int IngredientId, decimal Quantity);
public record AdminOption(int? Id, string? Type, string? Name, decimal Delta, List<AdminOptionLink>? Ingredients);
public record AdminDish(int Id, string Name, int CategoryId, decimal Price, string? Description, bool IsActive,
    List<AdminIngredientLink> Ingredients, List<AdminOption> Options);
public record DishInput(string? Name, int CategoryId, decimal Price, string? Description, bool IsActive,
    List<AdminIngredientLink>? Ingredients, List<AdminOption>? Options);
public record AdminIngredient(int Id, string Name, string Unit, List<int> AllergenIds);
public record IngredientInput(string? Name, string? Unit, List<int>? AllergenIds);
public record NamedId(int Id, string Name);
public record AdminMenuDto(List<NamedId> Categories, List<NamedId> Allergens, List<AdminIngredient> Ingredients, List<AdminDish> Dishes);

public static class OrderMapper
{
    // Opts = size, extras, and swaps that differ from the default. Removed = ingredients left out.
    public static OrderDto ToDto(Order o, bool withKey = false) => new(
        o.Id, o.Type.ToString(), o.TableNumber,
        o.Allergies.Select(a => a.Name).ToList(),
        o.AllergyNote, o.NeedsAllergyAck, o.AllergyAckAt is not null,
        o.Items.Select(i => new OrderItemDto(
            i.MenuItem.Name, i.Quantity,
            i.Options.Where(x => x.Type != OptionType.Remove).Select(x => x.OptionName).ToList(),
            i.Options.Where(x => x.Type == OptionType.Remove).Select(x => x.OptionName).ToList(),
            i.HasAllergyConflict, i.UnitPrice)).ToList(),
        o.TotalAmount, Time.Ms(o.CreatedAt), o.Status.ToString(), o.PaymentId is not null, o.CancelReason,
        withKey ? o.Key : null);

    public static TrackDto ToTrack(Order o) =>
        new(o.Id, o.Type.ToString(), o.TableNumber, o.Status.ToString(), o.CancelReason, o.PaymentId is not null, Time.Ms(o.CreatedAt));
}
