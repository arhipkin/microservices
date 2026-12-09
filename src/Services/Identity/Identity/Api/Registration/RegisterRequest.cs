using System.ComponentModel.DataAnnotations;

namespace Identity.Api.Registration;

/// <summary>Credentials supplied for a new account.</summary>
public sealed record RegisterRequest(
    [Required, StringLength(254), EmailAddress] string Email,
    [Required, StringLength(1024)] string Password);
