using System.Security.Claims;
using System.Text;
using System.Text.Json;

namespace FoodMagic.Services;

/// <summary>
/// A signed-in Supabase session. It lives inside the encrypted auth cookie as claims,
/// so every request and every Blazor circuit can build a Supabase client that acts as the user
/// (which is what makes Row Level Security apply).
/// </summary>
public sealed record UserSession(Guid UserId, string Email, string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt)
{
    public const string AccessTokenClaim = "sb_access_token";
    public const string RefreshTokenClaim = "sb_refresh_token";
    public const string ExpiresAtClaim = "sb_expires_at";

    public bool ExpiresWithin(TimeSpan window, DateTimeOffset now) => ExpiresAt - now <= window;

    public ClaimsPrincipal ToPrincipal(string authenticationType)
    {
        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, UserId.ToString()),
            new Claim(ClaimTypes.Email, Email),
            new Claim(ClaimTypes.Name, Email),
            new Claim(AccessTokenClaim, AccessToken),
            new Claim(RefreshTokenClaim, RefreshToken),
            new Claim(ExpiresAtClaim, ExpiresAt.ToUnixTimeSeconds().ToString()),
        ], authenticationType);
        return new ClaimsPrincipal(identity);
    }

    /// <summary>Reads the session back from a cookie principal. Null when anything is missing.</summary>
    public static UserSession? FromPrincipal(ClaimsPrincipal? principal)
    {
        if (principal?.Identity?.IsAuthenticated != true) return null;

        var id = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        var access = principal.FindFirstValue(AccessTokenClaim);
        var refresh = principal.FindFirstValue(RefreshTokenClaim);
        var exp = principal.FindFirstValue(ExpiresAtClaim);

        if (!Guid.TryParse(id, out var userId) || string.IsNullOrEmpty(access) || string.IsNullOrEmpty(refresh)
            || !long.TryParse(exp, out var expSeconds))
        {
            return null;
        }

        return new UserSession(userId, principal.FindFirstValue(ClaimTypes.Email) ?? "", access, refresh,
            DateTimeOffset.FromUnixTimeSeconds(expSeconds));
    }

    /// <summary>Builds a session from a Supabase auth response.</summary>
    public static UserSession FromSupabase(Supabase.Gotrue.Session session)
    {
        if (string.IsNullOrEmpty(session.AccessToken) || string.IsNullOrEmpty(session.RefreshToken))
        {
            throw new InvalidOperationException("Supabase returned a session without tokens.");
        }

        var expires = Jwt.ReadExpiry(session.AccessToken)
            ?? DateTimeOffset.UtcNow.AddSeconds(session.ExpiresIn > 0 ? session.ExpiresIn : 3600);
        var userId = Guid.TryParse(session.User?.Id, out var id) ? id : Jwt.ReadSubject(session.AccessToken)
            ?? throw new InvalidOperationException("Supabase returned a session without a user id.");

        return new UserSession(userId, session.User?.Email ?? "", session.AccessToken, session.RefreshToken, expires);
    }
}

/// <summary>Reads claims from a JWT payload without validating it (Supabase validates tokens on every call).</summary>
public static class Jwt
{
    public static DateTimeOffset? ReadExpiry(string token) =>
        ReadPayload(token) is { } p && p.TryGetProperty("exp", out var exp) && exp.TryGetInt64(out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;

    public static Guid? ReadSubject(string token) =>
        ReadPayload(token) is { } p && p.TryGetProperty("sub", out var sub) && Guid.TryParse(sub.GetString(), out var id)
            ? id
            : null;

    private static JsonElement? ReadPayload(string token)
    {
        var parts = token.Split('.');
        if (parts.Length < 2) return null;
        try
        {
            var b64 = parts[1].Replace('-', '+').Replace('_', '/');
            b64 = b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '=');
            using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(b64)));
            return doc.RootElement.Clone();
        }
        catch (Exception e) when (e is FormatException or JsonException)
        {
            return null;
        }
    }
}
