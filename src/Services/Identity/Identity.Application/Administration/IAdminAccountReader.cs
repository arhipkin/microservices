namespace Identity.Application.Administration;

public interface IAdminAccountReader
{
    Task<bool> IsAdministratorAsync(string accountId, CancellationToken ct);
    Task<AccountSearchResult?> FindByEmailAsync(string email, CancellationToken ct);
}
