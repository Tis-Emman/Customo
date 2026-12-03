# Customo

A customizable ordering system for restaurants. Customers pick their table, declare food allergies, customize dishes, and confirm the order on a tablet. The order appears on the kitchen screen immediately, with allergy flags highlighted.

## How it works

```
Browser (Next.js, port 3000)  <-- HTTP + SignalR -->  C# API (port 5080)  <-->  SQL Server Express
```

| Part | Folder | Tech |
|---|---|---|
| Frontend (customer screens and kitchen screen) | `customo-web` | Next.js, React, TypeScript, Tailwind CSS |
| Backend (API and live updates) | `Customo.Api` | ASP.NET Core Web API (C#), SignalR, Entity Framework Core |
| Database | local instance `SQLEXPRESS` | Microsoft SQL Server Express |

## What to install first (Windows)

1. **.NET SDK 10** from https://dotnet.microsoft.com/download. Check with `dotnet --version` (it should start with `10`).
2. **Node.js 20 or newer (LTS)** from https://nodejs.org. Check with `node -v`.
3. **SQL Server Express** from https://www.microsoft.com/sql-server/sql-server-downloads (choose Express, then the **Basic** install). The instance name must be `SQLEXPRESS`.
4. **dotnet-ef** (the migration tool). Run once:
   ```
   dotnet tool install --global dotnet-ef
   ```
5. Optional: **SQL Server Management Studio (SSMS)** to look inside the database.

Keep both project folders side by side:

```
Customo/
  Customo.Api/
  customo-web/
```

## Setup (first time only)

### 1. Check that SQL Server Express is running

Open PowerShell and run:

```
Get-Service *sql*
```

`MSSQL$SQLEXPRESS` should say `Running`. If it says `Stopped`, start it:

```
Start-Service 'MSSQL$SQLEXPRESS'
```

### 2. Set up the database

```
cd Customo.Api
dotnet restore
dotnet ef database update
```

This creates the `Customo` database and fills it with the sample menu (12 dishes). The connection string is in `Customo.Api/appsettings.json`:

```
Server=localhost\\SQLEXPRESS;Database=Customo;Trusted_Connection=True;TrustServerCertificate=True
```

If the project has no `Migrations` folder, run `dotnet ef migrations add InitialCreate` before `dotnet ef database update`.

### 3. Install the frontend packages

```
cd ../customo-web
npm install
```

## Running the system

You need two terminals open at the same time.

**Terminal 1: the API** (start this first)

```
cd Customo.Api
dotnet run --urls http://localhost:5080
```

Check it by opening http://localhost:5080/api/menu. You should see JSON for 12 dishes.

**Terminal 2: the website**

```
cd customo-web
npm run dev
```

Then open the screens you need:

| Screen | Address | Used by |
|---|---|---|
| Customer | http://localhost:3000 | Customers (tablet or their phone) |
| Kitchen | http://localhost:3000/kitchen | Kitchen staff (PIN) |
| Cashier | http://localhost:3000/cashier | Cashier (PIN) |
| Inventory | http://localhost:3000/inventory | Staff (PIN) |
| Menu admin | http://localhost:3000/admin | Manager (PIN): dishes, prices, ingredients, table QR codes |
| Reports | http://localhost:3000/reports | Manager (PIN): sales, best sellers, discounts, waste |
| Pickup board | http://localhost:3000/pickup | TV facing take-out customers (no PIN) |

The kitchen page shows a green **Live** badge when it is connected to the API.

### Staff PIN

Staff screens ask for a PIN: **1234** (set in `Customo.Api/appsettings.json`). A sign-in lasts 12 hours on that device; **Lock** signs out. After 5 wrong tries the API waits a minute.

To change it on Azure, add `Staff__Pin` under the App Service's **Settings > Environment variables** and restart. Optionally add `Staff__Secret` (any long random text); changing either one signs every device out.

If the website is newer than the API (the API has no staff login yet), the website checks the PIN itself (`NEXT_PUBLIC_STAFF_PIN`, default 1234), and the kitchen keeps Cooking/Ready on that screen only; **Served** still clears the order on the API.

### Table QR codes

**Menu > Table QR codes** prints one code per table. Scanning it opens `/?table=N`, which picks that table and goes straight to the allergy question. Set `NEXT_PUBLIC_SITE_URL` if the codes must point somewhere other than the address the admin page is opened from.

### Customer features

- **English / Filipino** switch on every customer screen (the choice stays on the device).
- **Call a waiter** and **Ask for the bill** buttons for dine-in. Calls show on the kitchen and cashier screens with a chime.
- After ordering, customers follow each order live: Received, Cooking, Ready, Served (or Picked up). They can cancel an order until the kitchen starts it; its stock goes back.

### Orders and payment

- Kitchen status: **New → Preparing → Ready → Served**, or **Cancelled** (with a reason). Allergy orders must be acknowledged before they can move.
- The cashier takes Cash, Card or GCash and prints an **acknowledgment receipt**. It is not a BIR official receipt; issue an OR from your registered POS or booklet.
- **Senior Citizen / PWD discount**: the cashier enters how many guests share the bill and how many have an ID. Their share is VAT-exempt, then 20% off. If the restaurant is not VAT-registered, set `Billing__VatRegistered` to `false` (the discount is then a plain 20% of their share).
- A table that still owes money warns before it can be freed.

## Quick demo script

1. On the customer window, choose a table and tap **Start ordering**.
2. Select allergies (for example Peanuts and Shrimp) and continue.
3. Tap **Kare-Kare**. A warning appears because it contains peanuts and shrimp.
4. Choose **Add anyway**, or pick another dish and customize it (size, extras, swaps).
5. Tap **Review order**, check the total, and tap **Confirm order**.
6. Watch the kitchen window. The ticket appears instantly with a chime, the allergy banner, and a "matches allergy" tag on the flagged dish.
7. The status buttons stay locked until a cook taps **I read the allergy - acknowledge** on the banner. Then tap **Start cooking** and **Ready to serve**; the customer screen updates by itself.
8. On the customer screen tap **Ask for the bill**. Open **Cashier**, pick the table, choose **Senior Citizen**, and tap **Mark paid** to print the receipt.
9. Open **Reports** to see the sale and the discount given.

## Allergy safety

- An ingredient can carry several allergens (soy sauce counts as Soy and Wheat).
- Extras, sizes and swaps are linked to the ingredients they add, so an "Egg" extra warns an egg-allergic customer and flags the kitchen ticket, and extras use up stock like the dish itself.
- Customers can type allergies that are not on the list (up to 200 characters). The note is shown on the kitchen ticket.
- Any order with an allergy or a note must be acknowledged on the kitchen screen before it can be marked done. The API enforces this too.
- The kitchen screen plays a chime for new orders (three notes for allergy orders). Browsers allow sound only after the screen has been tapped once.

## Clearing test orders before a presentation

In SSMS (connect to `localhost\SQLEXPRESS`), open a new query on the `Customo` database and run:

```sql
DELETE FROM StockMovements WHERE OrderId IS NOT NULL;
DELETE FROM OrderItemOptions;
DELETE FROM OrderItems;
DELETE FROM OrderAllergies;
DELETE FROM Orders;
DELETE FROM Payments;
UPDATE Tables SET ClaimToken = NULL, OccupiedAt = NULL, HasOrdered = 0, [Call] = NULL, CallAt = NULL;
DBCC CHECKIDENT ('Orders', RESEED, 0);
DBCC CHECKIDENT ('Payments', RESEED, 0);
```

This removes all orders and payments, frees every table, and makes the next order and receipt number #1. The menu and stock counts are not affected (stock used by those orders is not put back).

## Tests

```
cd Customo.Api.Tests
dotnet test
```

The tests start the API in memory against a throwaway database (`Customo_Tests_<random>` on `localhost\SQLEXPRESS`, deleted afterwards). Your `Customo` database is never touched. To use another SQL Server, set `CUSTOMO_TEST_SQL` to its connection string (without a database name).

## Troubleshooting

| Problem | Fix |
|---|---|
| `dotnet run` fails with "file is locked by Customo.Api" | An old API is still running. Press Ctrl+C in its window (or end the `Customo.Api` process in Task Manager), then run again. |
| The menu page says it can't reach the menu | The API isn't running, or it isn't on port 5080. Start it with the command above. |
| Kitchen badge says **Offline** | Same cause. The kitchen reconnects by itself a few seconds after the API starts. |
| Staff PIN screen says sign-in isn't set up | The API has no `Staff:Pin`. Locally, run with the Development settings (the default for `dotnet run`); on Azure, add `Staff__Pin` (see Staff PIN). |
| "Too many tries" on the PIN screen | Wait one minute. |
| Browser console shows a CORS error | The website must be at exactly `http://localhost:3000`. The API only allows that address. |
| `dotnet ef` is not recognized | Run `dotnet tool install --global dotnet-ef`, then close and reopen PowerShell. |
| "Cannot open server" or "server was not found" | Start SQL Server Express (see step 1). If the error continues, run `Start-Service SQLBrowser` in an administrator PowerShell. |
| Port 3000 or 5080 is already in use | Close the other program using it, or restart the computer. |
| Fonts look different the first time | The website downloads its fonts from Google Fonts. Connect to the internet for the first `npm run dev`. |

## Notes

- The sample menu is preloaded in `Customo.Api/Data/CustomoData.cs`; change it from the **Menu** admin screen. Dishes are hidden instead of deleted, so old orders and reports keep their names.
- Prices are always calculated by the API, never trusted from the browser.
- The API updates the database by itself when it starts (new tables and columns). **Back up the Azure database before deploying a new version.**
- Not included: cross-contamination warnings (shared fryers and so on), BIR official receipts, multi-branch syncing, and separate accounts per staff member (everyone shares one PIN).
