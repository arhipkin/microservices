namespace Identity.Application.Persistence;

/// <summary>Classifies exceptions that mean a mandatory database is temporarily unreachable.</summary>
public interface IDatabaseAvailability
{
    bool IsUnavailable(Exception exception);
}
