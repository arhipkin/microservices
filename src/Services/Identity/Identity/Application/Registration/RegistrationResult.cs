namespace Identity.Application.Registration;

public enum RegistrationResult
{
    Created,
    InvalidInput,
    Disabled,
    EmailAlreadyRegistered,
    DependencyUnavailable,
}
