namespace Identity.Application.Confirmation;

public enum EmailConfirmationResult
{
    Confirmed,
    InvalidOrExpired,
    DependencyUnavailable,
}
