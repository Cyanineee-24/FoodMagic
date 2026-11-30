using System.Text;
using FoodMagic.Services;

namespace FoodMagic.Tests;

public class SessionTests
{
    private static readonly Guid UserId = Guid.Parse("5b1f0c2e-7a43-4d0e-9b8e-2f6a1c3d9e47");

    /// <summary>Builds an unsigned JWT with the given payload (only the payload is read).</summary>
    private static string FakeJwt(string payloadJson)
    {
        static string B64(string s) => Convert.ToBase64String(Encoding.UTF8.GetBytes(s)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return $"{B64("{\"alg\":\"HS256\"}")}.{B64(payloadJson)}.sig";
    }

    [Fact]
    public void Session_survives_a_round_trip_through_cookie_claims()
    {
        var expires = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var session = new UserSession(UserId, "ana@example.com", "access", "refresh", expires);

        var back = UserSession.FromPrincipal(session.ToPrincipal("Cookies"));

        Assert.Equal(session, back);
    }

    [Fact]
    public void Missing_tokens_mean_no_session()
    {
        var principal = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
            [new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, UserId.ToString())], "Cookies"));

        Assert.Null(UserSession.FromPrincipal(principal));
        Assert.Null(UserSession.FromPrincipal(new System.Security.Claims.ClaimsPrincipal()));
    }

    [Theory]
    [InlineData(10, false)]   // 10 minutes left: fine
    [InlineData(5, true)]     // exactly the window: refresh
    [InlineData(1, true)]
    [InlineData(-3, true)]    // already expired
    public void ExpiresWithin_checks_the_time_left(int minutesLeft, bool expected)
    {
        var now = DateTimeOffset.UtcNow;
        var session = new UserSession(UserId, "", "a", "r", now.AddMinutes(minutesLeft));

        Assert.Equal(expected, session.ExpiresWithin(TimeSpan.FromMinutes(5), now));
    }

    [Fact]
    public void Jwt_reads_expiry_and_subject()
    {
        var token = FakeJwt($"{{\"sub\":\"{UserId}\",\"exp\":1800000000,\"role\":\"authenticated\"}}");

        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1_800_000_000), Jwt.ReadExpiry(token));
        Assert.Equal(UserId, Jwt.ReadSubject(token));
    }

    [Theory]
    [InlineData("not-a-jwt")]
    [InlineData("a.%%%.c")]
    [InlineData("")]
    public void Jwt_returns_null_for_garbage(string token)
    {
        Assert.Null(Jwt.ReadExpiry(token));
        Assert.Null(Jwt.ReadSubject(token));
    }

    [Fact]
    public void FromSupabase_uses_the_token_expiry()
    {
        var token = FakeJwt($"{{\"sub\":\"{UserId}\",\"exp\":1800000000}}");
        var supabase = new Supabase.Gotrue.Session
        {
            AccessToken = token,
            RefreshToken = "refresh",
            ExpiresIn = 3600,
            User = new Supabase.Gotrue.User { Id = UserId.ToString(), Email = "ana@example.com" },
        };

        var session = UserSession.FromSupabase(supabase);

        Assert.Equal(UserId, session.UserId);
        Assert.Equal("ana@example.com", session.Email);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1_800_000_000), session.ExpiresAt);
    }

    [Theory]
    [InlineData("/fridge", "/fridge")]
    [InlineData("/grocery/tickets?x=1", "/grocery/tickets?x=1")]
    [InlineData(null, "/")]
    [InlineData("", "/")]
    [InlineData("https://evil.example", "/")]
    [InlineData("//evil.example", "/")]
    [InlineData("/\\evil.example", "/")]
    [InlineData("fridge", "/")]
    public void SafeRedirect_only_allows_local_paths(string? input, string expected)
    {
        Assert.Equal(expected, SafeRedirect.LocalOrHome(input));
    }
}
