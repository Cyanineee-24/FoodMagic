namespace FoodMagic.Models;

/// <summary>What preview_household returns: enough to confirm the right family before joining.</summary>
public sealed record HouseholdPreview(string Name, int Members);

/// <summary>A household member as shown on the Household page.</summary>
public sealed record Member(Guid Id, string Name, DateTimeOffset JoinedAt, bool IsYou, bool IsCreator);

/// <summary>The signed-in user's profile and household, loaded once per page by the layout.</summary>
public sealed record Me(Guid UserId, string Email, Profile? Profile, Household? Household)
{
    public bool HasHousehold => Household is not null;
    public string DisplayName => string.IsNullOrWhiteSpace(Profile?.Name) ? Email.Split('@')[0] : Profile!.Name;
    public string FirstName => DisplayName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? DisplayName;
    public string Initial => DisplayName.Length > 0 ? char.ToUpperInvariant(DisplayName[0]).ToString() : "?";
}

public enum HouseholdChoice
{
    Create,
    Join,
}
