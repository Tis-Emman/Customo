using System.Threading.RateLimiting;
using Customo;
using Customo.Data;
using Customo.Endpoints;
using Customo.Logic;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<CustomoDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("Default"),
        sql => sql.EnableRetryOnFailure()));

// Enums go out as names ("Senior", not 1), the same as the rest of the API
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
builder.Services.AddSignalR();
builder.Services.AddSingleton<StaffAuth>();

// At most 5 PIN attempts per minute from one device, so the PIN can't be guessed by trying them all
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("pin", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

// Let the Next.js app call this API and connect to the SignalR hub.
// Locally it is localhost:3000; in the cloud it comes from the Cors__Origins__0 setting.
var origins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? new[] { "http://localhost:3000" };
builder.Services.AddCors(o => o.AddPolicy("web", p =>
    p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

var app = builder.Build();

// Bring the database up to date on startup (adds new tables/columns from the Migrations folder).
// Uses the app's own connection string, so cloud deploys need no manual "dotnet ef database update".
// Does nothing when the database is already current; the retry policy covers a paused Azure database waking up.
using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<CustomoDbContext>().Database.Migrate();

if (!app.Services.GetRequiredService<StaffAuth>().Configured)
    app.Logger.LogWarning("Staff:Pin is not set. Staff screens (kitchen, cashier, inventory, admin, reports) can't sign in until it is.");

app.UseCors("web");
app.UseRateLimiter();
app.MapHub<OrdersHub>("/hubs/orders");

StaffEndpoints.Map(app);
MenuEndpoints.Map(app);
OrderEndpoints.Map(app);
TableEndpoints.Map(app);
InventoryEndpoints.Map(app);
BillingEndpoints.Map(app);
AdminEndpoints.Map(app);
ReportEndpoints.Map(app);

app.Run();

// Lets the test project start the API in memory
public partial class Program { }
