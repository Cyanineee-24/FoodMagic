using Microsoft.Extensions.Options;
using Supabase;

namespace FoodMagic.Services;

/// <summary>
/// Creates Supabase clients. One client per request or circuit; never shared between users.
/// Token refresh is owned by the auth cookie (see <see cref="SessionRefresher"/>), so clients never refresh by themselves.
/// </summary>
public sealed class SupabaseFactory(IOptions<SupabaseSettings> options)
{
    private readonly SupabaseSettings settings = options.Value;

    public bool IsConfigured =>
        Uri.TryCreate(settings.Url, UriKind.Absolute, out _) && !string.IsNullOrWhiteSpace(settings.Key)
        && !settings.Url.Contains("YOUR-", StringComparison.Ordinal);

    /// <summary>A client with no user signed in (used for log in, sign up and password reset).</summary>
    public Client CreateAnonymous()
    {
        if (!IsConfigured)
        {
            throw new InvalidOperationException(
                "Supabase is not configured. Set Supabase:Url and Supabase:Key in appsettings.Development.json.");
        }

        return new Client(settings.Url, settings.Key, new SupabaseOptions
        {
            AutoRefreshToken = false,
            AutoConnectRealtime = false,
        });
    }

    /// <summary>A client acting as the signed-in user. The access token must not be expired.</summary>
    public async Task<Client> CreateForSessionAsync(UserSession session)
    {
        var client = CreateAnonymous();
        await client.Auth.SetSession(session.AccessToken, session.RefreshToken, forceAccessTokenRefresh: false);
        return client;
    }

    /// <summary>Uses the refresh token to get a new session from Supabase.</summary>
    public async Task<UserSession> RefreshAsync(UserSession session)
    {
        var client = CreateAnonymous();
        var fresh = await client.Auth.SetSession(session.AccessToken, session.RefreshToken, forceAccessTokenRefresh: true);
        return UserSession.FromSupabase(fresh);
    }
}
