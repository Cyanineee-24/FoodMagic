using System.Collections.Concurrent;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Supabase.Gotrue.Exceptions;

namespace FoodMagic.Services;

/// <summary>
/// Runs on every request that carries the auth cookie. When the Supabase access token is close to expiring
/// it swaps in a fresh one and rewrites the cookie. This is the only place tokens are refreshed: Supabase
/// refresh tokens are single use, so letting circuits refresh too would log people out.
/// </summary>
public static class SessionRefresher
{
    /// <summary>Refresh when less than this is left on the access token.</summary>
    public static readonly TimeSpan RefreshWindow = TimeSpan.FromMinutes(5);

    // Several requests can arrive together (page, negotiate, websocket). They share one refresh call.
    private static readonly ConcurrentDictionary<string, Lazy<Task<UserSession>>> InFlight = new();

    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var session = UserSession.FromPrincipal(context.Principal);
        if (session is null)
        {
            await RejectAsync(context);
            return;
        }

        if (!session.ExpiresWithin(RefreshWindow, DateTimeOffset.UtcNow)) return;

        var services = context.HttpContext.RequestServices;
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(SessionRefresher));
        try
        {
            var fresh = await RefreshOnceAsync(services.GetRequiredService<SupabaseFactory>(), session);
            context.ReplacePrincipal(fresh.ToPrincipal(CookieAuthenticationDefaults.AuthenticationScheme));
            context.ShouldRenew = true;
        }
        catch (GotrueException e) when (e.StatusCode is >= 400 and < 500)
        {
            // Refresh token revoked, reused or expired: the user has to log in again.
            logger.LogInformation("Supabase session ended ({Status}); signing out.", e.StatusCode);
            await RejectAsync(context);
        }
        catch (Exception e)
        {
            // Network trouble: keep the cookie and try again on the next request.
            logger.LogWarning(e, "Could not refresh the Supabase session.");
        }
    }

    private static async Task<UserSession> RefreshOnceAsync(SupabaseFactory factory, UserSession session)
    {
        var lazy = InFlight.GetOrAdd(session.RefreshToken, _ => new Lazy<Task<UserSession>>(() => factory.RefreshAsync(session)));
        try
        {
            return await lazy.Value;
        }
        finally
        {
            // Keep the result briefly so requests that were already in flight reuse it, then forget it.
            _ = Task.Delay(TimeSpan.FromSeconds(30)).ContinueWith(_ => InFlight.TryRemove(session.RefreshToken, out Lazy<Task<UserSession>>? _));
        }
    }

    private static async Task RejectAsync(CookieValidatePrincipalContext context)
    {
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }
}
