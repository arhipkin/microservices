using System.ComponentModel.DataAnnotations;

namespace Identity.Api.Administration;

/// <summary>Email address of the account to find.</summary>
public sealed record SearchAccountRequest([Required, StringLength(254), EmailAddress] string Email);
