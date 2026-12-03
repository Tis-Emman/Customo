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

Then open two browser windows, side by side:

| Window | Address | Used by |
|---|---|---|
| Customer | http://localhost:3000 | Customers (tablet) |
| Kitchen | http://localhost:3000/kitchen | Kitchen staff |

The kitchen page shows a green **Live** badge when it is connected to the API.

## Quick demo script

1. On the customer window, choose a table and tap **Start ordering**.
2. Select allergies (for example Peanuts and Shrimp) and continue.
3. Tap **Kare-Kare**. A warning appears because it contains peanuts and shrimp.
4. Choose **Add anyway**, or pick another dish and customize it (size, extras, swaps).
5. Tap **Review order**, check the total, and tap **Confirm order**.
6. Watch the kitchen window. The ticket appears instantly with a chime, the allergy banner, and a "matches allergy" tag on the flagged dish.
7. The **Done** button stays locked until a cook taps **I read the allergy - acknowledge** on the banner.

## Allergy safety

- An ingredient can carry several allergens (soy sauce counts as Soy and Wheat).
- Extras, sizes and swaps are linked to the ingredients they add, so an "Egg" extra warns an egg-allergic customer and flags the kitchen ticket, and extras use up stock like the dish itself.
- Customers can type allergies that are not on the list (up to 200 characters). The note is shown on the kitchen ticket.
- Any order with an allergy or a note must be acknowledged on the kitchen screen before it can be marked done. The API enforces this too.
- The kitchen screen plays a chime for new orders (three notes for allergy orders). Browsers allow sound only after the screen has been tapped once.

## Clearing test orders before a presentation

In SSMS (connect to `localhost\SQLEXPRESS`), open a new query on the `Customo` database and run:

```sql
DELETE FROM OrderItemOptions;
DELETE FROM OrderItems;
DELETE FROM OrderAllergies;
DELETE FROM Orders;
DBCC CHECKIDENT ('Orders', RESEED, 0);
```

This removes all orders and makes the next order number #1. The menu is not affected.

## Troubleshooting

| Problem | Fix |
|---|---|
| `dotnet run` fails with "file is locked by Customo.Api" | An old API is still running. Press Ctrl+C in its window (or end the `Customo.Api` process in Task Manager), then run again. |
| The menu page says it can't reach the menu | The API isn't running, or it isn't on port 5080. Start it with the command above. |
| Kitchen badge says **Offline** | Same cause. The kitchen reconnects by itself a few seconds after the API starts. |
| Browser console shows a CORS error | The website must be at exactly `http://localhost:3000`. The API only allows that address. |
| `dotnet ef` is not recognized | Run `dotnet tool install --global dotnet-ef`, then close and reopen PowerShell. |
| "Cannot open server" or "server was not found" | Start SQL Server Express (see step 1). If the error continues, run `Start-Service SQLBrowser` in an administrator PowerShell. |
| Port 3000 or 5080 is already in use | Close the other program using it, or restart the computer. |
| Fonts look different the first time | The website downloads its fonts from Google Fonts. Connect to the internet for the first `npm run dev`. |

## Notes

- The menu is preloaded in `Customo.Api/Data/CustomoData.cs`. There is no admin page in this version.
- Prices are always calculated by the API, never trusted from the browser.
- Inventory, take-out orders, and table holds are included. Payments, multi-branch syncing, and staff login are not part of this version.
