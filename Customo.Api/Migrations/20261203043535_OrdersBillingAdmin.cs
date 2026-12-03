using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Customo.Api.Migrations
{
    /// <inheritdoc />
    public partial class OrdersBillingAdmin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Call",
                table: "Tables",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CallAt",
                table: "Tables",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancelReason",
                table: "Orders",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Key",
                table: "Orders",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PaymentId",
                table: "Orders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReadyAt",
                table: "Orders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Status",
                table: "Orders",
                type: "nvarchar(12)",
                maxLength: 12,
                nullable: false,
                defaultValue: "New");

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "MenuItems",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "MenuItems",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "MenuItems",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "MenuItemOptions",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "Ingredients",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.CreateTable(
                name: "Payments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TableNumber = table.Column<int>(type: "int", nullable: true),
                    Subtotal = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    DiscountType = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    DiscountPersons = table.Column<int>(type: "int", nullable: false),
                    Guests = table.Column<int>(type: "int", nullable: false),
                    VatExempt = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    Discount = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    VatableSales = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    Vat = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    Total = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    Method = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Tendered = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    Change = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    Reference = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Payments", x => x.Id);
                });

            migrationBuilder.UpdateData(
                table: "MenuItems",
                keyColumn: "Id",
                keyValue: 1,
                columns: new[] { "Description", "IsActive" },
                values: new object[] { "Chicken braised in soy sauce, vinegar and garlic.", true });

            migrationBuilder.UpdateData(
                table: "MenuItems",
                keyColumn: "Id",
                keyValue: 2,
                columns: new[] { "Description", "IsActive" },
                values: new object[] { "Stir-fried egg noodles with shrimp, vegetables and egg.", true });

            migrationBuilder.UpdateData(
                table: "MenuItems",
                keyColumn: "Id",
                keyValue: 3,
                columns: new[] { "Description", "IsActive" },
                values: new object[] { "Beef and vegetables in peanut sauce, with shrimp paste on the side.", true });

            migrationBuilder.UpdateData(
                table: "MenuItems",
                keyColumn: "Id",
                keyValue: 4,
                columns: new[] { "Description", "IsActive" },
                values: new object[] { "Sizzling chopped pork with onions, chili and calamansi.", true });

            migrationBuilder.UpdateData(
                table: "MenuItems",
                keyColumn: "Id",
                keyValue: 5,
                columns: new[] { "Description", "IsActive" },
                values: new object[] { "Pork in sour tamarind broth with vegetables.", true });

            migrationBuilder.UpdateData(
                table: "MenuItems",
                keyColumn: "Id",
                keyValue: 6,
                columns: new[] { "Description", "IsActive" },
                values: new object[] { "Deep-fried pork leg with a soy-vinegar dip.", true });

            migrationBuilder.UpdateData(
                table: "MenuItems",
                keyColumn: "Id",
                keyValue: 7,
                columns: new[] { "Description", "IsActive" },
                values: new object[] { "Crispy pork spring rolls.", true });

            migrationBuilder.UpdateData(
                table: "MenuItems",
                keyColumn: "Id",
                keyValue: 8,
                columns: new[] { "Description", "IsActive" },
                values: new object[] { "One cup of steamed rice.", true });

            migrationBuilder.UpdateData(
                table: "MenuItems",
                keyColumn: "Id",
                keyValue: 9,
                columns: new[] { "Description", "IsActive" },
                values: new object[] { "Shaved ice with milk, sweet beans, banana and toppings.", true });

            migrationBuilder.UpdateData(
                table: "MenuItems",
                keyColumn: "Id",
                keyValue: 10,
                columns: new[] { "Description", "IsActive" },
                values: new object[] { "Rich caramel custard.", true });

            migrationBuilder.UpdateData(
                table: "MenuItems",
                keyColumn: "Id",
                keyValue: 11,
                columns: new[] { "Description", "IsActive" },
                values: new object[] { "House-brewed and lightly sweetened.", true });

            migrationBuilder.UpdateData(
                table: "MenuItems",
                keyColumn: "Id",
                keyValue: 12,
                columns: new[] { "Description", "IsActive" },
                values: new object[] { "Ripe mango blended with milk and ice.", true });

            migrationBuilder.UpdateData(
                table: "Tables",
                keyColumn: "Number",
                keyValue: 1,
                columns: new[] { "Call", "CallAt" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "Tables",
                keyColumn: "Number",
                keyValue: 2,
                columns: new[] { "Call", "CallAt" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "Tables",
                keyColumn: "Number",
                keyValue: 3,
                columns: new[] { "Call", "CallAt" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "Tables",
                keyColumn: "Number",
                keyValue: 4,
                columns: new[] { "Call", "CallAt" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "Tables",
                keyColumn: "Number",
                keyValue: 5,
                columns: new[] { "Call", "CallAt" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "Tables",
                keyColumn: "Number",
                keyValue: 6,
                columns: new[] { "Call", "CallAt" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "Tables",
                keyColumn: "Number",
                keyValue: 7,
                columns: new[] { "Call", "CallAt" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "Tables",
                keyColumn: "Number",
                keyValue: 8,
                columns: new[] { "Call", "CallAt" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "Tables",
                keyColumn: "Number",
                keyValue: 9,
                columns: new[] { "Call", "CallAt" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "Tables",
                keyColumn: "Number",
                keyValue: 10,
                columns: new[] { "Call", "CallAt" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "Tables",
                keyColumn: "Number",
                keyValue: 11,
                columns: new[] { "Call", "CallAt" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "Tables",
                keyColumn: "Number",
                keyValue: 12,
                columns: new[] { "Call", "CallAt" },
                values: new object[] { null, null });

            migrationBuilder.CreateIndex(
                name: "IX_Orders_CreatedAt",
                table: "Orders",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_Orders_PaymentId",
                table: "Orders",
                column: "PaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_Payments_CreatedAt",
                table: "Payments",
                column: "CreatedAt");

            migrationBuilder.AddForeignKey(
                name: "FK_Orders_Payments_PaymentId",
                table: "Orders",
                column: "PaymentId",
                principalTable: "Payments",
                principalColumn: "Id");

            // Orders the kitchen already finished before statuses existed were served
            migrationBuilder.Sql("UPDATE Orders SET Status = 'Served' WHERE CompletedAt IS NOT NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Orders_Payments_PaymentId",
                table: "Orders");

            migrationBuilder.DropTable(
                name: "Payments");

            migrationBuilder.DropIndex(
                name: "IX_Orders_CreatedAt",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_Orders_PaymentId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "Call",
                table: "Tables");

            migrationBuilder.DropColumn(
                name: "CallAt",
                table: "Tables");

            migrationBuilder.DropColumn(
                name: "CancelReason",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "Key",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PaymentId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ReadyAt",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "Description",
                table: "MenuItems");

            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "MenuItems");

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "MenuItems",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(60)",
                oldMaxLength: 60);

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "MenuItemOptions",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(40)",
                oldMaxLength: 40);

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "Ingredients",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(60)",
                oldMaxLength: 60);
        }
    }
}
