namespace Identity.Api.Administration;

/// <summary>Account identifier and current email confirmation status.</summary>
public sealed record SearchAccountResponse(string AccountId, bool EmailConfirmed);
