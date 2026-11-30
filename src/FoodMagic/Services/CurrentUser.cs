using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace FoodMagic.Services;

/// <summary>Thrown when the access token ran out during a long-lived page. The page reloads to get a fresh one.</summary>
public sealed class SessionExpiredException() : Exception("Your session expired. Reloading.");

/// <summary>Thrown when a service needs a signed-in user and there is none.</summary>
public sealed class NotSignedInException() : Exception("You need to log in.");

/// <summary>
/// The signed-in user for this request or circuit, and a Supabase client that acts as them.
/// Scoped: one per HTTP request (static pages) or per circuit (interactive pages).
/// </summary>
public sealed class CurrentUser(AuthenticationStateProvider authState, SupabaseFactory factory, NavigationManager nav)
{
    private Supabase.Client? client;
    private string? clientToken;

    public async Task<UserSession> GetSessionAsync()
    {
        var state = await authState.GetAuthenticationStateAsync();
        return UserSession.FromPrincipal(state.User) ?? throw new NotSignedInException();
    }

    public async Task<Guid> GetUserIdAsync() => (await GetSessionAsync()).UserId;

    public async Task<Supabase.Client> GetClientAsync()
    {
        var session = await GetSessionAsync();

        // A circuit keeps the tokens it started with. If the page was open long enough for them to run out,
        // reload: the request goes through the cookie, which refreshes the tokens.
        if (session.ExpiresWithin(TimeSpan.FromSeconds(30), DateTimeOffset.UtcNow))
        {
            nav.Refresh(forceReload: true);
            throw new SessionExpiredException();
        }

        if (client is null || clientToken != session.AccessToken)
        {
            client = await factory.CreateForSessionAsync(session);
            clientToken = session.AccessToken;
        }

        return client;
    }
}
