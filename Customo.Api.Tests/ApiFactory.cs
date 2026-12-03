using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Customo.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Customo.Api.Tests;

// Runs the real API in memory against a throwaway SQL Server database (migrated on startup like production).
// Set CUSTOMO_TEST_SQL to point at another server; the default is the local SQLEXPRESS instance from the README.
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string Pin = "4321";
    public string ConnectionString { get; } =
        $"Server={Environment.GetEnvironmentVariable("CUSTOMO_TEST_SQL") ?? @"localhost\SQLEXPRESS"};" +
        $"Database=Customo_Tests_{Guid.NewGuid():N};Trusted_Connection=True;TrustServerCertificate=True";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", ConnectionString);
        builder.UseSetting("Staff:Pin", Pin);
        builder.UseSetting("Billing:VatRegistered", "true");
    }

    public CustomoDbContext Db() => Services.CreateScope().ServiceProvider.GetRequiredService<CustomoDbContext>();

    private string? _token;
    public async Task<HttpClient> Staff()
    {
        var c = CreateClient();
        if (_token is null)
        {
            var r = await c.PostAsJsonAsync("/api/staff/login", new { pin = Pin });
            r.EnsureSuccessStatusCode();
            _token = (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();
        }
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        return c;
    }

    Task IAsyncLifetime.InitializeAsync() => Task.CompletedTask;

    // Drop the throwaway database when the tests are done
    async Task IAsyncLifetime.DisposeAsync()
    {
        try { await using var db = Db(); await db.Database.EnsureDeletedAsync(); } catch { /* best effort */ }
    }
}

[CollectionDefinition("api")]
public class ApiCollection : ICollectionFixture<ApiFactory>;

public static class Json
{
    public static async Task<JsonElement> Body(this HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();
    public static JsonElement? Find(this JsonElement arr, string prop, string value) =>
        arr.EnumerateArray().Cast<JsonElement?>().FirstOrDefault(e => e!.Value.GetProperty(prop).GetString() == value);
    public static List<string> Strings(this JsonElement e) => e.EnumerateArray().Select(x => x.GetString()!).ToList();
}
