using FoodMagic.Models;
using Supabase.Gotrue;

namespace FoodMagic.Services;

/// <summary>Result of logging in or signing up.</summary>
/// <param name="Session">Null when Supabase wants the email confirmed first.</param>
/// <param name="HasHousehold">False sends the user to the Join page.</param>
/// <param name="HouseholdError">Why the household from sign-up could not be set up, if it failed.</param>
public sealed record AuthResult(UserSession? Session, bool HasHousehold, string? HouseholdError = null)
{
    public bool NeedsEmailConfirmation => Session is null;
}

/// <summary>Email + password accounts with Supabase Auth, and the household step that follows sign-up.</summary>
public sealed class AuthService(SupabaseFactory factory, ILogger<AuthService> logger)
{
    // Stored in Supabase user metadata at sign-up, so the household is set up on first log in
    // when Supabase asks people to confirm their email before they get a session.
    private const string NameKey = "name";
    private const string PendingKey = "pending_household";
    private const string PendingValueKey = "pending_value";
    private const string PendingDone = "done";

    public async Task<AuthResult> LogInAsync(string email, string password)
    {
        var client = factory.CreateAnonymous();
        var session = await client.Auth.SignIn(email.Trim(), password)
            ?? throw new InvalidOperationException("Supabase returned no session.");
        return await FinishAsync(session);
    }

    /// <summary>Creates the account. With email confirmation on, returns no session and the household waits for first log in.</summary>
    public async Task<AuthResult> SignUpAsync(RegisterForm form, string confirmRedirectUrl)
    {
        var pendingValue = form.Choice == HouseholdChoice.Create
            ? form.HouseholdName!.Trim()
            : InviteCode.Normalize(form.InviteCode)!;

        var client = factory.CreateAnonymous();
        var state = await client.Auth.SignUpAsync(Constants.SignUpType.Email, form.Email.Trim(), form.Password, new SignUpOptions
        {
            RedirectTo = confirmRedirectUrl,
            Data = new Dictionary<string, object>
            {
                [NameKey] = form.Name.Trim(),
                [PendingKey] = form.Choice == HouseholdChoice.Create ? "create" : "join",
                [PendingValueKey] = pendingValue,
            },
        });

        var session = state?.Session;
        if (session is null || string.IsNullOrEmpty(session.AccessToken))
        {
            return new AuthResult(null, false);
        }

        return await FinishAsync(session);
    }

    /// <summary>Emails a reset link. Returns the PKCE verifier the link must be redeemed with.</summary>
    public async Task<string?> SendResetLinkAsync(string email, string redirectTo)
    {
        var client = factory.CreateAnonymous();
        var state = await client.Auth.ResetPasswordForEmail(new ResetPasswordForEmailOptions(email.Trim())
        {
            FlowType = Constants.OAuthFlowType.PKCE,
            RedirectTo = redirectTo,
        });
        return state?.PKCEVerifier;
    }

    /// <summary>Redeems the reset link's code, sets the new password and returns a signed-in session.</summary>
    public async Task<AuthResult> ResetPasswordAsync(string code, string verifier, string newPassword)
    {
        var client = factory.CreateAnonymous();
        var session = await client.Auth.ExchangeCodeForSession(verifier, code)
            ?? throw new InvalidOperationException("Supabase returned no session for the reset code.");
        await client.Auth.Update(new UserAttributes { Password = newPassword });
        return await FinishAsync(client.Auth.CurrentSession ?? session);
    }

    /// <summary>Ends the Supabase session so its refresh token can't be used again. Best effort.</summary>
    public async Task LogOutAsync(UserSession session)
    {
        try
        {
            if (session.ExpiresWithin(TimeSpan.FromSeconds(30), DateTimeOffset.UtcNow)) return;
            var client = await factory.CreateForSessionAsync(session);
            await client.Auth.SignOut();
        }
        catch (Exception e)
        {
            logger.LogInformation(e, "Supabase sign-out failed; the cookie is cleared anyway.");
        }
    }

    /// <summary>After any successful auth: make sure the user has a profile and a household if sign-up asked for one.</summary>
    private async Task<AuthResult> FinishAsync(Session session)
    {
        var userSession = UserSession.FromSupabase(session);
        var client = await factory.CreateForSessionAsync(userSession);

        var profile = await ProfileQueries.GetProfileAsync(client, userSession.UserId);
        if (profile?.HouseholdId is not null) return new AuthResult(userSession, true);

        var metadata = session.User?.UserMetadata ?? [];
        var pending = Read(metadata, PendingKey);
        var value = Read(metadata, PendingValueKey);
        var name = profile?.Name ?? Read(metadata, NameKey) ?? userSession.Email.Split('@')[0];

        if (pending is not ("create" or "join") || string.IsNullOrEmpty(value))
        {
            return new AuthResult(userSession, false);
        }

        string? error = null;
        try
        {
            if (pending == "create") await ProfileQueries.CreateHouseholdAsync(client, value, name);
            else await ProfileQueries.JoinHouseholdAsync(client, value, name);
        }
        catch (Exception e) when (FriendlyErrors.IsInvalidInviteCode(e))
        {
            error = $"The invite code {value} didn't match a household. Enter the right one, or start your own household.";
        }

        // Only try once. After this the Join page handles it.
        try
        {
            await client.Auth.Update(new UserAttributes { Data = new Dictionary<string, object> { [PendingKey] = PendingDone } });
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Could not clear the pending household flag.");
        }

        return new AuthResult(userSession, error is null, error);
    }

    private static string? Read(Dictionary<string, object> metadata, string key) =>
        metadata.TryGetValue(key, out var v) && v?.ToString() is { Length: > 0 } s ? s : null;
}
