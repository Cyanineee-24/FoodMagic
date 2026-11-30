using System.ComponentModel.DataAnnotations;
using FoodMagic.Models;
using FoodMagic.Services;

namespace FoodMagic.Tests;

public class HouseholdTests
{
    [Theory]
    [InlineData("FM-7K2Q9P", "FM-7K2Q9P")]
    [InlineData("fm-7k2q9p", "FM-7K2Q9P")]
    [InlineData("  FM 7K2Q9P ", "FM-7K2Q9P")]
    [InlineData("fm7k2q9p", "FM-7K2Q9P")]
    [InlineData("7k2q9p", "FM-7K2Q9P")]
    [InlineData("FMXY2Q", "FM-FMXY2Q")]       // a bare code that happens to start with FM
    [InlineData("FM-7K2Q", null)]             // old 4-character codes are no longer valid
    [InlineData("FM-7K2Q9", null)]
    [InlineData("FM-7K2Q9PX", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void InviteCode_is_normalized(string? input, string? expected)
    {
        Assert.Equal(expected, InviteCode.Normalize(input));
    }

    [Fact]
    public void Preview_parses_the_function_result()
    {
        var preview = RpcJson.ParsePreview("""[{"name":"Santos household","members":3}]""");

        Assert.Equal(new HouseholdPreview("Santos household", 3), preview);
        Assert.Null(RpcJson.ParsePreview("[]"));
        Assert.Null(RpcJson.ParsePreview(""));
    }

    [Fact]
    public void Household_parses_the_function_result()
    {
        var id = Guid.NewGuid();
        var h = RpcJson.ParseHousehold($$"""{"id":"{{id}}","name":"Santos household","invite_code":"FM-7K2Q9P","created_at":"2026-11-12T03:04:05.123456+00:00"}""");

        Assert.Equal(id, h.Id);
        Assert.Equal("Santos household", h.Name);
        Assert.Equal("FM-7K2Q9P", h.InviteCode);
        Assert.Equal(new DateTimeOffset(2026, 11, 12, 3, 4, 5, TimeSpan.Zero), h.CreatedAt.AddTicks(-(h.CreatedAt.Ticks % TimeSpan.TicksPerSecond)));
    }

    [Fact]
    public void Members_are_ordered_and_the_creator_is_marked()
    {
        var created = new DateTimeOffset(2026, 11, 1, 2, 0, 0, TimeSpan.Zero);
        var ana = new Profile { Id = Guid.NewGuid(), Name = "Ana Santos", CreatedAt = created.AddSeconds(1) };
        var ben = new Profile { Id = Guid.NewGuid(), Name = "Ben Santos", CreatedAt = created.AddDays(11) };
        var carmen = new Profile { Id = Guid.NewGuid(), Name = "Carmen Santos", CreatedAt = created.AddDays(13) };

        var members = Members.Describe([carmen, ana, ben], ben.Id, created);

        Assert.Equal(["Ana Santos", "Ben Santos", "Carmen Santos"], members.Select(m => m.Name));
        Assert.True(members[0].IsCreator);
        Assert.False(members[1].IsCreator);
        Assert.True(members[1].IsYou);
        Assert.False(members[0].IsYou);
    }

    [Fact]
    public void No_creator_when_they_have_left()
    {
        var created = new DateTimeOffset(2026, 11, 1, 2, 0, 0, TimeSpan.Zero);
        var ben = new Profile { Id = Guid.NewGuid(), Name = "Ben", CreatedAt = created.AddDays(11) };

        var members = Members.Describe([ben], ben.Id, created);

        Assert.False(members.Single().IsCreator);
    }

    [Theory]
    [InlineData("okra", "okra")]
    [InlineData("  bitter   gourd ", "bitter gourd")]
    [InlineData("o'brien-style", "o'brien-style")]
    [InlineData("pork%,(belly)*", "porkbelly")]
    [InlineData("   ", "")]
    public void SearchTerm_keeps_only_safe_characters(string input, string expected)
    {
        Assert.Equal(expected, SearchTerm.Clean(input));
    }

    [Fact]
    public void Me_derives_name_parts()
    {
        var me = new Me(Guid.NewGuid(), "ana@example.com", new Profile { Name = "ana Santos" }, null);
        Assert.Equal("ana", me.FirstName);
        Assert.Equal("A", me.Initial);
        Assert.False(me.HasHousehold);

        var noProfile = new Me(Guid.NewGuid(), "ben.cruz@example.com", null, null);
        Assert.Equal("ben.cruz", noProfile.DisplayName);
    }

    [Theory]
    [InlineData("2026-11-12T03:00:00Z", "Nov 12")]
    [InlineData("2026-11-12T17:00:00Z", "Nov 13")]      // 1 am next day in Manila
    [InlineData("2025-03-02T03:00:00Z", "Mar 2, 2025")]
    public void Dates_are_shown_in_manila_time(string utc, string expected)
    {
        var now = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);
        Assert.Equal(expected, PhTime.ShortDate(DateTimeOffset.Parse(utc), now));
    }
}

public class FormValidationTests
{
    private static List<ValidationResult> Validate(object model)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);
        return results;
    }

    private static RegisterForm ValidRegister() => new()
    {
        Name = "Ana Santos",
        Email = "ana@example.com",
        Password = "password12",
        Choice = HouseholdChoice.Create,
        HouseholdName = "Santos household",
    };

    [Fact]
    public void A_complete_registration_is_valid()
    {
        Assert.Empty(Validate(ValidRegister()));
    }

    [Fact]
    public void Creating_needs_a_household_name()
    {
        var form = ValidRegister();
        form.HouseholdName = " ";

        var error = Assert.Single(Validate(form));
        Assert.Contains(nameof(RegisterForm.HouseholdName), error.MemberNames);
    }

    [Fact]
    public void Joining_needs_a_well_formed_code_but_not_a_household_name()
    {
        var form = ValidRegister();
        form.Choice = HouseholdChoice.Join;
        form.HouseholdName = null;
        form.InviteCode = "FM-7K";

        var error = Assert.Single(Validate(form));
        Assert.Contains(nameof(RegisterForm.InviteCode), error.MemberNames);

        form.InviteCode = "fm-7k2q9p";
        Assert.Empty(Validate(form));
    }

    [Fact]
    public void Household_errors_show_together_with_other_field_errors()
    {
        var form = ValidRegister();
        form.Email = "not-an-email";
        form.HouseholdName = "";

        var fields = Validate(form).SelectMany(r => r.MemberNames).ToList();

        Assert.Contains(nameof(RegisterForm.Email), fields);
        Assert.Contains(nameof(RegisterForm.HouseholdName), fields);
    }

    [Fact]
    public void Passwords_need_eight_characters()
    {
        var form = ValidRegister();
        form.Password = "short1";

        var error = Assert.Single(Validate(form));
        Assert.Equal(PasswordRules.TooShort, error.ErrorMessage);
    }

    [Fact]
    public void Reset_passwords_must_match()
    {
        var form = new ResetPasswordForm { Password = "password12", ConfirmPassword = "password13", Code = "x" };

        var error = Assert.Single(Validate(form));
        Assert.Equal("The passwords don't match.", error.ErrorMessage);
    }
}

public class FriendlyErrorTests
{
    [Theory]
    [InlineData("""{"code":400,"error_code":"invalid_credentials","msg":"Invalid login credentials"}""", FriendlyErrors.WrongLogin)]
    [InlineData("""{"error_code":"email_not_confirmed"}""", FriendlyErrors.NotConfirmed)]
    [InlineData("""{"error_code":"user_already_exists"}""", FriendlyErrors.AlreadyRegistered)]
    [InlineData("""{"error_code":"weak_password"}""", FriendlyErrors.WeakPassword)]
    [InlineData("""{"error_code":"over_email_send_rate_limit"}""", FriendlyErrors.TooManyTries)]
    [InlineData("""{"error_code":"flow_state_expired"}""", FriendlyErrors.ResetLinkExpired)]
    public void Auth_errors_become_plain_sentences(string body, string expected)
    {
        Assert.Equal(expected, FriendlyErrors.For(new Supabase.Gotrue.Exceptions.GotrueException(body)));
    }

    [Fact]
    public void Wrong_invite_code_from_the_database()
    {
        var e = new Supabase.Postgrest.Exceptions.PostgrestException("""{"code":"P0001","message":"INVALID_INVITE_CODE"}""");

        Assert.True(FriendlyErrors.IsInvalidInviteCode(e));
        Assert.Equal(InviteCode.NotFoundError, FriendlyErrors.For(e));
    }

    [Fact]
    public void Network_errors_say_so()
    {
        Assert.Equal(FriendlyErrors.Offline, FriendlyErrors.For(new HttpRequestException("No such host")));
    }
}
