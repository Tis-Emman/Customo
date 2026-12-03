using Customo.Data;
using Customo.Logic;

namespace Customo.Api.Tests;

// Menu prices include 12% VAT. ₱1,120 = ₱1,000 + ₱120 VAT keeps the numbers easy to check by hand.
public class BillingTests
{
    [Fact]
    public void No_discount_splits_out_the_vat()
    {
        var b = Billing.Compute(1120m, DiscountType.None, 0, 1);
        Assert.Equal(1120m, b.Total);
        Assert.Equal(1000m, b.VatableSales);
        Assert.Equal(120m, b.Vat);
        Assert.Equal(0m, b.Discount);
    }

    [Fact]
    public void Solo_senior_gets_vat_removed_then_20_percent_off()
    {
        var b = Billing.Compute(1120m, DiscountType.Senior, 1, 1);
        Assert.Equal(120m, b.VatExempt);   // 1120 -> 1000 without VAT
        Assert.Equal(200m, b.Discount);    // 20% of 1000
        Assert.Equal(800m, b.Total);
        Assert.Equal(0m, b.Vat);
    }

    [Fact]
    public void Shared_bill_discounts_only_the_qualified_guests_share()
    {
        // 1 PWD out of 4 guests: their share is 280 -> 250 without VAT -> 50 off
        var b = Billing.Compute(1120m, DiscountType.Pwd, 1, 4);
        Assert.Equal(280m, b.DiscountableShare);
        Assert.Equal(30m, b.VatExempt);
        Assert.Equal(50m, b.Discount);
        Assert.Equal(1040m, b.Total);
        Assert.Equal(750m, b.VatableSales); // the other 840
        Assert.Equal(90m, b.Vat);
    }

    [Fact]
    public void Not_vat_registered_is_a_plain_20_percent()
    {
        var b = Billing.Compute(1000m, DiscountType.Senior, 1, 2, vatRegistered: false);
        Assert.Equal(100m, b.Discount);    // 20% of the 500 share
        Assert.Equal(900m, b.Total);
        Assert.Equal(0m, b.Vat);
    }

    [Fact]
    public void Odd_amounts_round_to_centavos()
    {
        var b = Billing.Compute(333m, DiscountType.Senior, 1, 3);
        Assert.Equal(111m, b.DiscountableShare);
        Assert.Equal(11.89m, b.VatExempt);  // 111 - 99.11
        Assert.Equal(19.82m, b.Discount);   // 20% of 99.11
        Assert.Equal(301.29m, b.Total);
    }

    [Theory]
    [InlineData(2, 1)]
    [InlineData(-1, 3)]
    [InlineData(1, 0)]
    public void Rejects_impossible_guest_counts(int persons, int guests) =>
        Assert.Throws<ArgumentException>(() => Billing.Compute(500m, DiscountType.Senior, persons, guests));

    [Fact]
    public void Discount_type_with_no_qualified_guests_is_no_discount()
    {
        var b = Billing.Compute(500m, DiscountType.Senior, 0, 3);
        Assert.Equal(DiscountType.None, b.DiscountType);
        Assert.Equal(500m, b.Total);
    }
}
