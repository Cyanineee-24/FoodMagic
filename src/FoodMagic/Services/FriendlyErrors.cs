using Supabase.Gotrue.Exceptions;
using Supabase.Postgrest.Exceptions;
using AuthHint = Supabase.Gotrue.Exceptions.FailureHint;

namespace FoodMagic.Services;

/// <summary>Turns Supabase errors into short sentences people can act on.</summary>
public static class FriendlyErrors
{
    public const string WrongLogin = "Email or password is wrong.";
    public const string NotConfirmed = "Confirm your email first. Open the link we sent when you signed up.";
    public const string AlreadyRegistered = "There's already an account with this email. Log in instead.";
    public const string WeakPassword = "Pick a stronger password: at least 8 characters, not a common word.";
    public const string TooManyTries = "Too many tries. Wait a minute, then try again.";
    public const string Offline = "Can't reach Food Magic's server. Check your connection and try again.";
    public const string NotConfigured = "Supabase isn't set up yet. Add the URL and key to appsettings.Development.json.";
    public const string ResetLinkExpired = "This reset link has expired or was already used. Ask for a new one.";
    public const string Generic = "Something went wrong. Please try again.";
    // Supabase's built-in mailer only sends to the project's team until custom SMTP is set up.
    public const string EmailNotAllowed = "We can't send email to this address yet. Ask the app's owner to set up email sending.";

    /// <summary>The GoTrue error_code, also parsed from the response body in case the library leaves it empty.</summary>
    public static string? AuthCode(GotrueException e)
    {
        if (!string.IsNullOrEmpty(e.ErrorCode)) return e.ErrorCode;
        var body = e.Content ?? e.Message;
        foreach (var code in KnownAuthCodes)
        {
            if (body.Contains(code, StringComparison.OrdinalIgnoreCase)) return code;
        }
        return null;
    }

    private static readonly string[] KnownAuthCodes =
    [
        "invalid_credentials", "email_not_confirmed", "user_already_exists", "email_exists", "weak_password",
        "over_request_rate_limit", "over_email_send_rate_limit", "flow_state_expired", "flow_state_not_found",
        "bad_code_verifier", "otp_expired", "same_password", "email_address_invalid", "email_address_not_authorized",
    ];

    public static string For(Exception e) => e switch
    {
        GotrueException g => ForAuth(g),
        PostgrestException p when IsInvalidInviteCode(p) => InviteCode.NotFoundError,
        PostgrestException p when Has(p, "INGREDIENT_EXISTS") => "There's already an ingredient with that name. Search for it instead.",
        PostgrestException p when Has(p, "INGREDIENT_NAME_LENGTH") => "Use a name between 2 and 60 characters.",
        PostgrestException p when Has(p, "INGREDIENT_BAD_PRICE") => "Enter a price in pesos, like 85, or leave it empty.",
        PostgrestException p when p.StatusCode == 429 => TooManyTries,
        HttpRequestException or TaskCanceledException => Offline,
        InvalidOperationException i when i.Message.Contains("not configured") => NotConfigured,
        _ => Generic,
    };

    private static string ForAuth(GotrueException e)
    {
        switch (AuthCode(e))
        {
            case "invalid_credentials": return WrongLogin;
            case "email_not_confirmed": return NotConfirmed;
            case "user_already_exists" or "email_exists": return AlreadyRegistered;
            case "weak_password": return WeakPassword;
            case "over_request_rate_limit" or "over_email_send_rate_limit": return TooManyTries;
            case "flow_state_expired" or "flow_state_not_found" or "bad_code_verifier" or "otp_expired": return ResetLinkExpired;
            case "same_password": return "That's your current password. Choose a new one.";
            case "email_address_invalid": return "Enter a valid email, like ana@example.com.";
            case "email_address_not_authorized": return EmailNotAllowed;
        }

        if (e.StatusCode == 429) return TooManyTries;
        if (e.StatusCode == 0 || e.Reason is AuthHint.Reason.Offline or AuthHint.Reason.NetworkError) return Offline;
        if (e.Reason is AuthHint.Reason.UserBadLogin or AuthHint.Reason.UserBadPassword) return WrongLogin;
        if (e.Reason == AuthHint.Reason.UserEmailNotConfirmed) return NotConfirmed;
        if (e.Reason == AuthHint.Reason.UserAlreadyRegistered) return AlreadyRegistered;
        return Generic;
    }

    private static bool Has(PostgrestException e, string code) =>
        (e.Message + " " + e.Content).Contains(code, StringComparison.Ordinal);

    public static bool IsInvalidInviteCode(Exception e) =>
        e is PostgrestException && (e.Message + " " + (e as PostgrestException)?.Content).Contains("INVALID_INVITE_CODE", StringComparison.Ordinal);
}
