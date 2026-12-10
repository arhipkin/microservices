using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Mail;

internal sealed class ConfirmationDispatcher(
    IServiceScopeFactory scopes,
    IConfirmationMailbox mailbox,
    TimeProvider clock,
    ILogger<ConfirmationDispatcher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await DispatchBatchAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                // A hosted service must not stop the host because one dispatch cycle failed.
                logger.LogError("Confirmation Outbox dispatch cycle failed with {ErrorType}; will retry.", exception.GetType().FullName);
            }
        }
    }

    private async Task DispatchBatchAsync(CancellationToken ct)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        DateTime now = clock.GetUtcNow().UtcDateTime;
        List<ConfirmationRequest> pending = await database.ConfirmationOutbox
            .Where(request => request.DeliveredAtUtc == null && request.NextAttemptAtUtc <= now)
            .OrderBy(request => request.NextAttemptAtUtc)
            .ThenBy(request => request.MessageId)
            .Take(32)
            .ToListAsync(ct);

        foreach (ConfirmationRequest request in pending)
        {
            using IDisposable? logScope = logger.BeginScope(new Dictionary<string, object> { ["correlation.id"] = request.CorrelationId });
            try
            {
                // SQLite materializes DateTime without a Kind; the persisted value is UTC by convention.
                var mail = new ConfirmationMail(request.MessageId, request.RecipientEmail, request.ConfirmationUrl,
                    DateTime.SpecifyKind(request.ExpiresAtUtc, DateTimeKind.Utc));
                await mailbox.DeliverAsync(mail, ct);
                request.DeliveredAtUtc = clock.GetUtcNow().UtcDateTime;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                request.NextAttemptAtUtc = clock.GetUtcNow().UtcDateTime.AddSeconds(5);
                logger.LogWarning("Test mailbox could not accept confirmation message {MessageId} ({ErrorType}); will retry.",
                    request.MessageId, exception.GetType().FullName);
            }
        }

        await database.SaveChangesAsync(ct);
    }
}
