using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;

namespace FoodMagic.Services;

/// <summary>Writes and clears the auth cookie, and the short-lived cookie used by the password reset link.</summary>
public static class AuthCookie
{
    public const string ResetCookie = "fm_reset";
    private const string ResetPurpose = "FoodMagic.PasswordReset.v1";

    public static Task SignInAsync(HttpContext http, UserSession session) =>
        http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            session.ToPrincipal(CookieAuthenticationDefaults.AuthenticationScheme),
            new AuthenticationProperties { IsPersistent = true });

    public static Task SignOutAsync(HttpContext http) =>
        http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

    /// <summary>
    /// Supabase's reset link uses PKCE: the browser that asked for the link must prove it with a verifier.
    /// We keep the verifier encrypted in a cookie for an hour (the link's lifetime).
    /// </summary>
    public static void StoreResetVerifier(HttpContext http, string verifier)
    {
        var protector = http.RequestServices.GetRequiredService<IDataProtectionProvider>().CreateProtector(ResetPurpose);
        http.Response.Cookies.Append(ResetCookie, protector.Protect(verifier), new CookieOptions
        {
            HttpOnly = true,
            Secure = http.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            MaxAge = TimeSpan.FromHours(1),
            IsEssential = true,
        });
    }

    public static string? ReadResetVerifier(HttpContext http)
    {
        if (!http.Request.Cookies.TryGetValue(ResetCookie, out var value) || string.IsNullOrEmpty(value)) return null;
        try
        {
            return http.RequestServices.GetRequiredService<IDataProtectionProvider>().CreateProtector(ResetPurpose).Unprotect(value);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return null;
        }
    }

    public static void ClearResetVerifier(HttpContext http) => http.Response.Cookies.Delete(ResetCookie);
}

/// <summary>Keeps redirects inside the app so a crafted ReturnUrl can't send people to another site.</summary>
public static class SafeRedirect
{
    public static string LocalOrHome(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return "/";
        url = url.Trim();
        var isLocal = url.StartsWith('/') && !url.StartsWith("//") && !url.StartsWith("/\\")
            && !url.Contains("://") && !url.Any(char.IsControl);
        return isLocal ? url : "/";
    }
}
