using System.ComponentModel.DataAnnotations;

namespace Identity.Api.Registration;

/// <summary>Address that should receive a new confirmation message.</summary>
public sealed record ResendConfirmationRequest(
    [Required, StringLength(254), EmailAddress] string Email);
