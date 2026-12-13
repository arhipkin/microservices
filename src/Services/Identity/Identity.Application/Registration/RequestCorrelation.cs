namespace Identity.Application.Registration;

public sealed record RequestCorrelation(Guid Id, string? TraceParent, string? TraceState);
