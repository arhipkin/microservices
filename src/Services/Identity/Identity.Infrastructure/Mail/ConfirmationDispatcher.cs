using Confluent.Kafka;
using Identity.Application.Registration;
using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Mail;

internal sealed class ConfirmationDispatcher(
    IServiceScopeFactory scopes,
    IConfirmationPublisher publisher,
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
            .AsNoTracking()
            .Where(request => request.DeliveredAtUtc == null && request.NextAttemptAtUtc <= now)
            .OrderBy(request => request.NextAttemptAtUtc)
            .ThenBy(request => request.MessageId)
            .Take(32)
            .ToListAsync(ct);

        foreach (ConfirmationRequest request in pending)
        {
            ct.ThrowIfCancellationRequested();
            using IDisposable? logScope = logger.BeginScope(new Dictionary<string, object> { ["correlation.id"] = request.CorrelationId });
            bool confirmed;
            try
            {
                // SQLite materializes DateTime without a Kind; the persisted value is UTC by convention.
                var mail = new ConfirmationMail(request.MessageId, request.RecipientEmail, request.ConfirmationUrl,
                    DateTime.SpecifyKind(request.ExpiresAtUtc, DateTimeKind.Utc));
                var correlation = new RequestCorrelation(request.CorrelationId, request.TraceParent, request.TraceState);
                confirmed = await publisher.PublishAsync(mail, correlation, ct);
                if (!confirmed)
                {
                    logger.LogWarning("Confirmation publication was not acknowledged for {MessageId}; will retry.", request.MessageId);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                confirmed = false;
                logger.LogWarning("Confirmation publication failed for {MessageId} ({ErrorType}, Kafka error: {KafkaErrorCode}); will retry.",
                    request.MessageId, exception.GetType().FullName, (exception as KafkaException)?.Error.Code);
            }

            // Persist each result independently. Another replica may already have acknowledged the same row.
            IQueryable<ConfirmationRequest> unpublished = database.ConfirmationOutbox
                .Where(row => row.MessageId == request.MessageId && row.DeliveredAtUtc == null);
            DateTime completed = clock.GetUtcNow().UtcDateTime;
            if (confirmed)
            {
                await unpublished.ExecuteUpdateAsync(setters => setters.SetProperty(row => row.DeliveredAtUtc, completed), ct);
            }
            else
            {
                DateTime retryAt = completed.AddSeconds(5);
                await unpublished.Where(row => row.NextAttemptAtUtc < retryAt)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.NextAttemptAtUtc, retryAt), ct);
            }
        }
    }
}
