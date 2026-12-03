using Customo.Data;

namespace Customo.Logic;

public record BillBreakdown(
    decimal Subtotal, DiscountType DiscountType, int DiscountPersons, int Guests,
    decimal DiscountableShare, decimal VatExempt, decimal Discount,
    decimal VatableSales, decimal Vat, decimal Total);

// Philippine Senior Citizen (RA 9994) and PWD (RA 10754) discount on a shared bill.
// Menu prices include 12% VAT. For a party where only some guests qualify, the discount applies to
// their equal share of the bill: that share is made VAT-exempt (price / 1.12), then 20% off.
// A restaurant that is not VAT-registered gives a plain 20% off the share.
public static class Billing
{
    public const decimal VatRate = 0.12m;
    public const decimal DiscountRate = 0.20m;

    public static BillBreakdown Compute(decimal subtotal, DiscountType type, int persons, int guests, bool vatRegistered = true)
    {
        if (subtotal < 0) throw new ArgumentOutOfRangeException(nameof(subtotal));
        if (type == DiscountType.None) { persons = 0; guests = Math.Max(guests, 1); }
        if (guests < 1) throw new ArgumentException("There must be at least one guest.");
        if (persons < 0 || persons > guests) throw new ArgumentException("Discounted guests must be between 0 and the number of guests.");

        var share = R(subtotal * persons / guests);
        var regular = subtotal - share;

        decimal vatExempt, discount, vatable, vat;
        if (vatRegistered)
        {
            var shareNet = R(share / (1 + VatRate));
            vatExempt = share - shareNet;              // the VAT removed from the discounted share
            discount = R(shareNet * DiscountRate);
            vatable = R(regular / (1 + VatRate));
            vat = regular - vatable;
        }
        else
        {
            vatExempt = 0;
            discount = R(share * DiscountRate);
            vatable = 0;
            vat = 0;
        }

        var total = subtotal - vatExempt - discount;
        return new(subtotal, persons == 0 ? DiscountType.None : type, persons, guests, share, vatExempt, discount, vatable, vat, total);
    }

    private static decimal R(decimal d) => Math.Round(d, 2, MidpointRounding.AwayFromZero);
}

// Philippine time (UTC+8, no daylight saving) for report days and receipts
public static class Ph
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(8);
    public static DateTime Today => (DateTime.UtcNow + Offset).Date;
    public static DateTime ToUtc(DateTime phLocal) => phLocal - Offset;
    public static DateTime FromUtc(DateTime utc) => utc + Offset;
}

public static class Allergy
{
    // Every allergen in these ingredients, each named once, in a stable order
    public static List<string> Names(IEnumerable<Ingredient> ings) =>
        ings.SelectMany(i => i.Allergens).OrderBy(a => a.Id).Select(a => a.Name).Distinct().ToList();
}

public static class Stock
{
    // Enough of this ingredient for one serving? (not marked sold out, and untracked or still in stock)
    public static bool Has(Ingredient i, decimal perServing) => i.IsAvailable && (i.Stock is null || i.Stock >= perServing);
}

public static class Time
{
    public static long Ms(DateTime utc) => new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
}
