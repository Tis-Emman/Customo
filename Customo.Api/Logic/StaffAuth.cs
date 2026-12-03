using System.Security.Cryptography;
using System.Text;

namespace Customo.Logic;

// Staff screens (kitchen, cashier, inventory, menu admin, reports) need the staff PIN.
// The PIN is set with the Staff:Pin setting (Staff__Pin as an environment variable / Azure app setting).
// Logging in returns a signed token that lasts 12 hours. Changing the PIN signs everyone out.
public class StaffAuth
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(12);
    private readonly byte[]? _key;
    private readonly string? _pin;

    public StaffAuth(IConfiguration config)
    {
        _pin = config["Staff:Pin"];
        if (string.IsNullOrWhiteSpace(_pin)) { _pin = null; return; }
        // Staff:Secret is optional extra entropy so tokens can't be forged by someone who only knows the PIN
        _key = SHA256.HashData(Encoding.UTF8.GetBytes($"customo-staff|{_pin}|{config["Staff:Secret"]}"));
    }

    public bool Configured => _pin is not null;

    public bool PinMatches(string? pin) =>
        _pin is not null && pin is not null &&
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(pin), Encoding.UTF8.GetBytes(_pin));

    public (string Token, DateTimeOffset Expires) Issue()
    {
        var expires = DateTimeOffset.UtcNow.Add(Lifetime);
        var payload = expires.ToUnixTimeSeconds().ToString();
        return ($"{payload}.{Sign(payload)}", expires);
    }

    public bool Valid(string? token)
    {
        if (_key is null || string.IsNullOrEmpty(token)) return false;
        var dot = token.IndexOf('.');
        if (dot <= 0) return false;
        var payload = token[..dot];
        if (!long.TryParse(payload, out var exp) || DateTimeOffset.FromUnixTimeSeconds(exp) < DateTimeOffset.UtcNow) return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Sign(payload)), Encoding.ASCII.GetBytes(token[(dot + 1)..]));
    }

    // Bearer header for HTTP calls; access_token query for SignalR (browsers can't set headers on WebSockets)
    public bool IsStaff(HttpContext http)
    {
        var header = http.Request.Headers.Authorization.ToString();
        if (header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return Valid(header[7..].Trim());
        return Valid(http.Request.Query["access_token"]);
    }

    private string Sign(string payload) =>
        Convert.ToBase64String(HMACSHA256.HashData(_key!, Encoding.ASCII.GetBytes(payload)))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

// Endpoint filter for staff-only routes
public class StaffOnly(StaffAuth auth) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next) =>
        auth.IsStaff(ctx.HttpContext) ? await next(ctx) : Results.Unauthorized();
}
