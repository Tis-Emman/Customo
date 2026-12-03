using Microsoft.EntityFrameworkCore;

namespace Customo.Data;

// ---------- Enums ----------
// Remove is used only on order items, to record an ingredient the customer left out
public enum OptionType { Size, Extra, Swap, Remove }
public enum OrderType { DineIn, TakeOut }
// New -> Preparing -> Ready -> Served. Cancelled can happen before Served.
public enum OrderStatus { New, Preparing, Ready, Served, Cancelled }
// Why stock changed: an order used it, a delivery came in, it was thrown away, staff counted it,
// or a cancelled order gave it back
public enum StockReason { Sale, Restock, Waste, Count, Return }
public enum DiscountType { None, Senior, Pwd }
public enum PaymentMethod { Cash, Card, GCash }
// What a dine-in party asked for from the table tablet
public enum TableCall { Waiter, Bill }

// ---------- Menu side (preloaded with seed data) ----------
public class Category
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public List<MenuItem> MenuItems { get; set; } = new();
}

public class MenuItem
{
    public int Id { get; set; }
    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;
    public string Name { get; set; } = null!;
    public decimal Price { get; set; }
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;    // false = hidden from the menu (kept for old orders)

    // A dish's allergens come from its ingredients
    public List<MenuItemIngredient> Ingredients { get; set; } = new();
    public List<MenuItemOption> Options { get; set; } = new();
}

public class Allergen
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public List<Order> Orders { get; set; } = new();
}

public class Ingredient
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    // An ingredient can carry several allergens (soy sauce = soy + wheat); empty when it has none
    public List<Allergen> Allergens { get; set; } = new();

    // ----- Inventory -----
    public string Unit { get; set; } = "portions";
    public decimal? Stock { get; set; }           // null = not tracked (never runs out on its own)
    public decimal? LowAt { get; set; }           // warn the staff at or below this amount
    public bool IsAvailable { get; set; } = true; // false = staff marked it sold out
}

// Every stock change is recorded, so the current count can always be explained
public class StockMovement
{
    public int Id { get; set; }
    public int IngredientId { get; set; }
    public Ingredient Ingredient { get; set; } = null!;
    public decimal Change { get; set; }           // + came in, - went out
    public StockReason Reason { get; set; }
    public int? OrderId { get; set; }             // set when an order used it
    public Order? Order { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// Which ingredients a dish contains, and whether the customer may leave one out
public class MenuItemIngredient
{
    public int MenuItemId { get; set; }
    public MenuItem MenuItem { get; set; } = null!;
    public int IngredientId { get; set; }
    public Ingredient Ingredient { get; set; } = null!;
    public bool IsRemovable { get; set; }
    public decimal Quantity { get; set; } = 1;    // how much of the ingredient one serving uses (in its unit)
}

public class MenuItemOption
{
    public int Id { get; set; }
    public int MenuItemId { get; set; }
    public MenuItem MenuItem { get; set; } = null!;
    public OptionType Type { get; set; }          // Size, Extra, or Swap
    public string Name { get; set; } = null!;
    public decimal PriceDelta { get; set; }       // 0 for the default ("Regular", "Steamed rice")

    // What the option adds to the plate: its allergens are checked and its stock is used, like the dish's own
    public List<MenuItemOptionIngredient> Ingredients { get; set; } = new();
}

// Link: an ingredient (and how much of it) that picking an option adds to the dish
public class MenuItemOptionIngredient
{
    public int OptionId { get; set; }
    public MenuItemOption Option { get; set; } = null!;
    public int IngredientId { get; set; }
    public Ingredient Ingredient { get; set; } = null!;
    public decimal Quantity { get; set; } = 1;
}

// Link: which allergens an ingredient contains
public class IngredientAllergen
{
    public int IngredientId { get; set; }
    public int AllergenId { get; set; }
}

// ---------- Order side (created when the customer submits) ----------
public class Order
{
    public int Id { get; set; }
    public OrderType Type { get; set; }           // DineIn or TakeOut
    public int? TableNumber { get; set; }         // null for take-out
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public decimal TotalAmount { get; set; }      // recomputed on the server
    public DateTime? CompletedAt { get; set; }    // null = still active on the kitchen screen (served or cancelled sets it)
    public OrderStatus Status { get; set; } = OrderStatus.New;
    public DateTime? ReadyAt { get; set; }
    public string? CancelReason { get; set; }
    // Secret the ordering device keeps, so only it can follow or cancel its order
    public string? Key { get; set; }
    public int? PaymentId { get; set; }           // set once the bill with this order is paid
    public Payment? Payment { get; set; }

    public List<Allergen> Allergies { get; set; } = new();   // customer's declared allergies
    public string? AllergyNote { get; set; }      // free text: allergies not on the list, dietary needs
    // Set when the kitchen tapped "acknowledge" on the allergy banner; required before the order can be done
    public DateTime? AllergyAckAt { get; set; }
    public bool NeedsAllergyAck => Allergies.Count > 0 || !string.IsNullOrWhiteSpace(AllergyNote);
    public List<OrderItem> Items { get; set; } = new();
}

public class OrderItem
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;
    public int MenuItemId { get; set; }
    public MenuItem MenuItem { get; set; } = null!;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }        // snapshot of the price at order time
    public bool HasAllergyConflict { get; set; }  // true if an allergen is still in the dish after removals

    public List<OrderItemOption> Options { get; set; } = new();
}

public class OrderItemOption
{
    public int Id { get; set; }
    public int OrderItemId { get; set; }
    public OrderItem OrderItem { get; set; } = null!;
    public OptionType Type { get; set; }              // Remove = an ingredient left out
    public string OptionName { get; set; } = null!;   // snapshot, so menu edits don't change old orders
    public decimal PriceDelta { get; set; }
}

// ---------- Tables ----------
public class DiningTable
{
    public int Number { get; set; }             // the table number is the key
    public string? ClaimToken { get; set; }     // secret kept in the customer's browser
    public DateTime? OccupiedAt { get; set; }   // last activity; an unused hold expires after 3 hours
    public bool HasOrdered { get; set; }        // true once this party ordered: stays occupied until staff free it
    public TableCall? Call { get; set; }        // the party asked for a waiter or the bill
    public DateTime? CallAt { get; set; }
}

// ---------- Billing ----------
// One paid bill: a table's orders or one take-out order. Amounts are a snapshot at payment time.
public class Payment
{
    public int Id { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int? TableNumber { get; set; }
    public decimal Subtotal { get; set; }
    public DiscountType DiscountType { get; set; }
    public int DiscountPersons { get; set; }      // seniors / PWDs in the party
    public int Guests { get; set; }               // everyone sharing the bill
    public decimal VatExempt { get; set; }        // VAT taken off the discounted share
    public decimal Discount { get; set; }         // the 20%
    public decimal VatableSales { get; set; }
    public decimal Vat { get; set; }
    public decimal Total { get; set; }
    public PaymentMethod Method { get; set; }
    public decimal Tendered { get; set; }
    public decimal Change { get; set; }
    public string? Reference { get; set; }        // card slip / GCash reference
    public List<Order> Orders { get; set; } = new();
}

// ---------- DbContext ----------
public class CustomoDbContext : DbContext
{
    public CustomoDbContext(DbContextOptions<CustomoDbContext> options) : base(options) { }

    public DbSet<Category> Categories => Set<Category>();
    public DbSet<MenuItem> MenuItems => Set<MenuItem>();
    public DbSet<Allergen> Allergens => Set<Allergen>();
    public DbSet<Ingredient> Ingredients => Set<Ingredient>();
    public DbSet<MenuItemIngredient> MenuItemIngredients => Set<MenuItemIngredient>();
    public DbSet<MenuItemOption> MenuItemOptions => Set<MenuItemOption>();
    public DbSet<DiningTable> Tables => Set<DiningTable>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<OrderItemOption> OrderItemOptions => Set<OrderItemOption>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<MenuItemOptionIngredient> MenuItemOptionIngredients => Set<MenuItemOptionIngredient>();
    public DbSet<Payment> Payments => Set<Payment>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        // Inventory amounts (allow halves, e.g. 0.5 kg)
        b.Entity<Ingredient>().Property(x => x.Stock).HasPrecision(10, 2);
        b.Entity<Ingredient>().Property(x => x.LowAt).HasPrecision(10, 2);
        b.Entity<Ingredient>().Property(x => x.Unit).HasMaxLength(20);
        b.Entity<MenuItemIngredient>().Property(x => x.Quantity).HasPrecision(10, 2);
        b.Entity<StockMovement>().Property(x => x.Change).HasPrecision(10, 2);
        b.Entity<StockMovement>().Property(x => x.Reason).HasConversion<string>().HasMaxLength(20);
        b.Entity<StockMovement>().HasIndex(x => x.CreatedAt);

        // Existing orders become dine-in
        b.Entity<Order>().Property(x => x.Type).HasConversion<string>().HasMaxLength(10).HasDefaultValue(OrderType.DineIn);

        // Money columns
        b.Entity<MenuItem>().Property(x => x.Price).HasPrecision(10, 2);
        b.Entity<MenuItemOption>().Property(x => x.PriceDelta).HasPrecision(10, 2);
        b.Entity<Order>().Property(x => x.TotalAmount).HasPrecision(10, 2);
        b.Entity<OrderItem>().Property(x => x.UnitPrice).HasPrecision(10, 2);
        b.Entity<OrderItemOption>().Property(x => x.PriceDelta).HasPrecision(10, 2);

        // Store the enums as text so the tables are readable
        b.Entity<MenuItemOption>().Property(x => x.Type).HasConversion<string>();
        b.Entity<OrderItemOption>().Property(x => x.Type).HasConversion<string>();

        // Dish <-> Ingredient link table (composite key)
        b.Entity<MenuItemIngredient>().HasKey(x => new { x.MenuItemId, x.IngredientId });

        // Option <-> Ingredient link table
        b.Entity<MenuItemOptionIngredient>().HasKey(x => new { x.OptionId, x.IngredientId });
        b.Entity<MenuItemOptionIngredient>().Property(x => x.Quantity).HasPrecision(10, 2);
        b.Entity<MenuItemOptionIngredient>().HasOne(x => x.Option).WithMany(o => o.Ingredients).HasForeignKey(x => x.OptionId);

        // Ingredient <-> Allergen join table
        b.Entity<Ingredient>().HasMany(i => i.Allergens).WithMany()
            .UsingEntity<IngredientAllergen>(
                r => r.HasOne<Allergen>().WithMany().HasForeignKey(x => x.AllergenId),
                l => l.HasOne<Ingredient>().WithMany().HasForeignKey(x => x.IngredientId),
                j => { j.HasKey(x => new { x.IngredientId, x.AllergenId }); j.ToTable("IngredientAllergens"); j.HasData(IngredientAllergens); });

        b.Entity<Order>().Property(x => x.AllergyNote).HasMaxLength(200);
        b.Entity<Order>().Ignore(x => x.NeedsAllergyAck);
        b.Entity<Order>().Property(x => x.Status).HasConversion<string>().HasMaxLength(12).HasDefaultValue(OrderStatus.New);
        b.Entity<Order>().Property(x => x.CancelReason).HasMaxLength(200);
        b.Entity<Order>().Property(x => x.Key).HasMaxLength(32);
        b.Entity<Order>().HasIndex(x => x.CreatedAt);
        b.Entity<Order>().HasOne(o => o.Payment).WithMany(p => p.Orders).HasForeignKey(o => o.PaymentId);

        b.Entity<MenuItem>().Property(x => x.Name).HasMaxLength(60);
        b.Entity<MenuItem>().Property(x => x.Description).HasMaxLength(300);
        b.Entity<MenuItem>().Property(x => x.IsActive).HasDefaultValue(true);
        b.Entity<MenuItemOption>().Property(x => x.Name).HasMaxLength(40);
        b.Entity<Ingredient>().Property(x => x.Name).HasMaxLength(60);
        b.Entity<DiningTable>().Property(x => x.Call).HasConversion<string>().HasMaxLength(10);

        b.Entity<Payment>(p =>
        {
            foreach (var m in new[] { "Subtotal", "VatExempt", "Discount", "VatableSales", "Vat", "Total", "Tendered", "Change" })
                p.Property<decimal>(m).HasPrecision(10, 2);
            p.Property(x => x.DiscountType).HasConversion<string>().HasMaxLength(10);
            p.Property(x => x.Method).HasConversion<string>().HasMaxLength(10);
            p.Property(x => x.Reference).HasMaxLength(60);
            p.HasIndex(x => x.CreatedAt);
        });

        // Order <-> Allergen join table
        b.Entity<Order>()
            .HasMany(o => o.Allergies).WithMany(a => a.Orders)
            .UsingEntity(j => j.ToTable("OrderAllergies"));

        // Seed data: allergens (matches the allergy picker screen)
        b.Entity<Allergen>().HasData(
            new Allergen { Id = 1, Name = "Peanuts" },
            new Allergen { Id = 2, Name = "Tree nuts" },
            new Allergen { Id = 3, Name = "Milk" },
            new Allergen { Id = 4, Name = "Egg" },
            new Allergen { Id = 5, Name = "Wheat" },
            new Allergen { Id = 6, Name = "Soy" },
            new Allergen { Id = 7, Name = "Fish" },
            new Allergen { Id = 8, Name = "Shrimp" },
            new Allergen { Id = 9, Name = "Shellfish" },
            new Allergen { Id = 10, Name = "Sesame" }
        );

        // Tables 1 to 12, all free at the start
        b.Entity<DiningTable>().HasKey(t => t.Number);
        b.Entity<DiningTable>().Property(t => t.Number).ValueGeneratedNever();
        b.Entity<DiningTable>().HasData(Enumerable.Range(1, 12).Select(n => new DiningTable { Number = n }));

        SeedMenu(b);
    }

    // ---------- Seed menu (12 sample dishes) ----------
    // Allergen ids: 1 Peanuts, 2 Tree nuts, 3 Milk, 4 Egg, 5 Wheat, 6 Soy, 7 Fish, 8 Shrimp, 9 Shellfish, 10 Sesame
    // (Id, Name, Allergen ids)
    private static readonly (int Id, string Name, int[] Allergens)[] SeedIngredients =
    {
        (1, "Chicken", []), (2, "Soy sauce", [6, 5]), (3, "Vinegar", []), (4, "Garlic", []), (5, "Bay leaf", []),
        (6, "Black pepper", []), (7, "Canton noodles", [5]), (8, "Shrimp", [8]), (9, "Egg", [4]),
        (10, "Cabbage", []), (11, "Carrots", []), (12, "Beef", []), (13, "Peanut sauce", [1]),
        (14, "Shrimp paste", [8]), (15, "Eggplant", []), (16, "String beans", []), (17, "Bok choy", []),
        (18, "Pork", []), (19, "Onions", []), (20, "Chili", []), (21, "Calamansi", []),
        (22, "Tamarind broth", []), (23, "Fish sauce", [7]), (24, "Radish", []), (25, "Kangkong", []),
        (26, "Tomato", []), (27, "Lumpia wrapper", [5]), (28, "Rice", []), (29, "Shaved ice", []),
        (30, "Milk", [3]), (31, "Sweet beans", []), (32, "Banana", []), (33, "Peanut topping", [1]),
        (34, "Condensed milk", [3]), (35, "Egg yolks", [4]), (36, "Caramel", []), (37, "Tea", []),
        (38, "Sugar syrup", []), (39, "Ice", []), (40, "Lemon", []), (41, "Mango", []), (42, "Sugar", []),
        (43, "Pork leg", []), (44, "Ice cream", [3]), (45, "Sweet chili sauce", []),
    };

    private static readonly IngredientAllergen[] IngredientAllergens = SeedIngredients
        .SelectMany(i => i.Allergens.Select(a => new IngredientAllergen { IngredientId = i.Id, AllergenId = a })).ToArray();

    // (Option, Ingredient): what each option adds to the plate. Sizes add nothing new.
    private static readonly (int Opt, int Ing)[] OptionIngredients =
    {
        (1, 28), (2, 9), (3, 28), (4, 28), (4, 4),   // Adobo: extra rice, egg, steamed rice, garlic rice
        (5, 10), (5, 11),                            // Pancit: extra veggies
        (6, 14),                                     // Kare-Kare: extra bagoong (shrimp)
        (7, 28), (8, 9),                             // Sisig: extra rice, egg
        (9, 28),                                     // Sinigang: extra rice
        (10, 2), (10, 3),                            // Crispy Pata: extra soy-vinegar dip
        (11, 45),                                    // Lumpia: sweet chili
        (12, 44),                                    // Halo-Halo: ice cream
        (13, 35), (13, 34),                          // Halo-Halo: leche flan
    };

    // (Dish, Ingredient, Removable): false = the customer cannot leave it out
    private static readonly (int Item, int Ing, bool Removable)[] DishIngredients =
    {
        (1, 1, false), (1, 2, false), (1, 3, false), (1, 4, true), (1, 5, true), (1, 6, true),            // Chicken Adobo
        (2, 7, false), (2, 1, true), (2, 8, true), (2, 9, true), (2, 10, true), (2, 11, true), (2, 4, true), // Pancit Canton
        (3, 12, false), (3, 13, false), (3, 14, true), (3, 15, true), (3, 16, true), (3, 17, true),      // Kare-Kare
        (4, 18, false), (4, 2, false), (4, 9, true), (4, 19, true), (4, 20, true), (4, 21, true),         // Pork Sisig
        (5, 18, false), (5, 22, false), (5, 23, true), (5, 24, true), (5, 25, true), (5, 26, true),       // Sinigang na Baboy
        (6, 43, false), (6, 2, true), (6, 4, true),                                                      // Crispy Pata
        (7, 18, false), (7, 27, false), (7, 9, false), (7, 11, true), (7, 19, true),                      // Lumpiang Shanghai
        (8, 28, false),                                                                                   // Plain Rice
        (9, 29, false), (9, 30, true), (9, 31, true), (9, 32, true), (9, 33, true),                       // Halo-Halo
        (10, 35, false), (10, 34, false), (10, 36, false),                                                // Leche Flan
        (11, 37, false), (11, 38, true), (11, 39, true), (11, 40, true),                                  // Iced Tea
        (12, 41, false), (12, 30, true), (12, 39, true), (12, 42, true),                                  // Mango Shake
    };

    private static void SeedMenu(ModelBuilder b)
    {
        b.Entity<Category>().HasData(
            new Category { Id = 1, Name = "Mains" },
            new Category { Id = 2, Name = "Sides" },
            new Category { Id = 3, Name = "Desserts" },
            new Category { Id = 4, Name = "Drinks" });

        b.Entity<MenuItem>().HasData(
            Dish(1, 1, "Chicken Adobo", 150, "Chicken braised in soy sauce, vinegar and garlic."),
            Dish(2, 1, "Pancit Canton", 120, "Stir-fried egg noodles with shrimp, vegetables and egg."),
            Dish(3, 1, "Kare-Kare", 250, "Beef and vegetables in peanut sauce, with shrimp paste on the side."),
            Dish(4, 1, "Pork Sisig", 180, "Sizzling chopped pork with onions, chili and calamansi."),
            Dish(5, 1, "Sinigang na Baboy", 200, "Pork in sour tamarind broth with vegetables."),
            Dish(6, 1, "Crispy Pata", 450, "Deep-fried pork leg with a soy-vinegar dip."),
            Dish(7, 2, "Lumpiang Shanghai", 100, "Crispy pork spring rolls."),
            Dish(8, 2, "Plain Rice", 30, "One cup of steamed rice."),
            Dish(9, 3, "Halo-Halo", 110, "Shaved ice with milk, sweet beans, banana and toppings."),
            Dish(10, 3, "Leche Flan", 80, "Rich caramel custard."),
            Dish(11, 4, "Iced Tea", 60, "House-brewed and lightly sweetened."),
            Dish(12, 4, "Mango Shake", 90, "Ripe mango blended with milk and ice."));

        b.Entity<Ingredient>().HasData(SeedIngredients.Select(i => new Ingredient { Id = i.Id, Name = i.Name }));
        b.Entity<MenuItemOptionIngredient>().HasData(
            OptionIngredients.Select(l => new MenuItemOptionIngredient { OptionId = l.Opt, IngredientId = l.Ing }));

        b.Entity<MenuItemIngredient>().HasData(
            DishIngredients.Select(l => new MenuItemIngredient { MenuItemId = l.Item, IngredientId = l.Ing, IsRemovable = l.Removable }));

        b.Entity<MenuItemOption>().HasData(
            Opt(1, 1, OptionType.Extra, "Extra rice", 20),
            Opt(2, 1, OptionType.Extra, "Egg", 15),
            Opt(3, 1, OptionType.Swap, "Steamed rice", 0),
            Opt(4, 1, OptionType.Swap, "Garlic rice", 10),
            Opt(5, 2, OptionType.Extra, "Extra veggies", 20),
            Opt(6, 3, OptionType.Extra, "Extra bagoong", 10),
            Opt(7, 4, OptionType.Extra, "Extra rice", 20),
            Opt(8, 4, OptionType.Extra, "Egg", 15),
            Opt(9, 5, OptionType.Extra, "Extra rice", 20),
            Opt(10, 6, OptionType.Extra, "Extra sauce", 15),
            Opt(11, 7, OptionType.Extra, "Sweet chili", 10),
            Opt(12, 9, OptionType.Extra, "Ice cream", 30),
            Opt(13, 9, OptionType.Extra, "Leche flan", 25),
            Opt(14, 11, OptionType.Size, "Regular", 0),
            Opt(15, 11, OptionType.Size, "Medium", 10),
            Opt(16, 11, OptionType.Size, "Large", 20),
            Opt(17, 12, OptionType.Size, "Regular", 0),
            Opt(18, 12, OptionType.Size, "Medium", 10),
            Opt(19, 12, OptionType.Size, "Large", 20));
    }

    private static MenuItem Dish(int id, int categoryId, string name, decimal price, string description) =>
        new() { Id = id, CategoryId = categoryId, Name = name, Price = price, Description = description };

    private static MenuItemOption Opt(int id, int menuItemId, OptionType type, string name, decimal delta) =>
        new() { Id = id, MenuItemId = menuItemId, Type = type, Name = name, PriceDelta = delta };
}
