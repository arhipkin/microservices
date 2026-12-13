using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Confluent.Kafka;
using Identity.Infrastructure.Mail;
using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Identity.IntegrationTests;

public sealed class KafkaConfirmationPublicationTests
{
    [Fact]
    public async Task Register_ConfiguredKafkaUnavailable_KeepsOutboxPendingAndReadinessHealthy()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        CancellationToken ct = deadline.Token;
        TimeSpan confirmationLifetime = TimeSpan.FromHours(1);
        await using var fixture = await IdentityFixture.CreateAsync(ct, confirmationLifetime: confirmationLifetime,
            extraConfiguration: new Dictionary<string, string?>
        {
            ["ConfirmationKafka:Enabled"] = "true",
            ["ConfirmationKafka:BootstrapServers"] = "127.0.0.1:1",
            ["ConfirmationKafka:Topic"] = "test-confirmation-requests",
            ["ConfirmationKafka:MessageTimeoutMs"] = "1000",
        });

        using HttpResponseMessage response = await fixture.Client.PostAsJsonAsync("/identity/register",
            new { email = "reader@example.org", password = "Original1!" }, ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(50));
        ConfirmationRequest pending;
        do
        {
            await timer.WaitForNextTickAsync(ct);
            pending = await ReadOutboxAsync(database, ct);
            Assert.Null(pending.DeliveredAtUtc);
        }
        while (pending.NextAttemptAtUtc <= pending.ExpiresAtUtc - confirmationLifetime);

        Assert.False(Directory.Exists(fixture.MailboxDirectory));
        using HttpResponseMessage ready = await fixture.Client.GetAsync("/health/ready", ct);
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
    }

    [Fact]
    public async Task Register_RetriesUnconfirmedKafkaPublication_AndMarksItOnlyAfterAcknowledgment()
    {
        const string topic = "test-confirmation-requests";
        const string email = "reader@example.org";
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        CancellationToken ct = deadline.Token;
        var broker = new ControlledProducer();
        await using var fixture = await IdentityFixture.CreateAsync(ct, configureLoopback: builder =>
            builder.Services.AddSingleton<IConfirmationPublisher>(new KafkaConfirmationPublisher(topic, broker.ProduceAsync)));

        Guid correlationId = Guid.NewGuid();
        string traceId = ActivityTraceId.CreateRandom().ToHexString();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/identity/register")
        {
            Content = JsonContent.Create(new { email, password = "Original1!" }),
        };
        request.Headers.Add("X-Correlation-ID", correlationId.ToString("D"));
        request.Headers.Add("traceparent", $"00-{traceId}-0123456789abcdef-01");
        request.Headers.Add("tracestate", "vendor=value");
        using HttpResponseMessage response = await fixture.Client.SendAsync(request, ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        Attempt first = await broker.Attempts.Reader.ReadAsync(ct);
        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        ConfirmationRequest original = await ReadOutboxAsync(database, ct);
        Assert.Null(original.DeliveredAtUtc);
        Assert.Equal(topic, first.Topic);
        Assert.Equal(original.MessageId.ToString("D"), first.Message.Key);

        using JsonDocument json = JsonDocument.Parse(first.Message.Value);
        JsonElement payload = json.RootElement;
        Assert.Equal(4, payload.EnumerateObject().Count());
        Assert.Equal(original.MessageId, payload.GetProperty("messageId").GetGuid());
        Assert.Equal(email, payload.GetProperty("recipientEmail").GetString());
        Assert.Equal(original.ConfirmationUrl, payload.GetProperty("confirmationUrl").GetString());
        DateTime expiry = payload.GetProperty("expiresAtUtc").GetDateTime();
        Assert.Equal(DateTimeKind.Utc, expiry.Kind);
        Assert.Equal(original.ExpiresAtUtc, expiry);
        Assert.Equal(correlationId.ToString("D"), ReadHeader(first.Message, "correlation-id"));
        Assert.True(ActivityContext.TryParse(ReadHeader(first.Message, "traceparent"), ReadHeader(first.Message, "tracestate"), out ActivityContext trace));
        Assert.Equal(traceId, trace.TraceId.ToHexString());
        Assert.Equal("vendor=value", trace.TraceState);

        first.Complete(PersistenceStatus.PossiblyPersisted);
        Attempt retry = await broker.Attempts.Reader.ReadAsync(ct);
        ConfirmationRequest pending = await ReadOutboxAsync(database, ct);
        Assert.Null(pending.DeliveredAtUtc);
        Assert.True(pending.NextAttemptAtUtc > original.NextAttemptAtUtc);
        Assert.Equal(first.Topic, retry.Topic);
        Assert.Equal(first.Message.Key, retry.Message.Key);
        Assert.Equal(first.Message.Value, retry.Message.Value);
        Assert.Equal(ReadHeader(first.Message, "correlation-id"), ReadHeader(retry.Message, "correlation-id"));
        using HttpResponseMessage ready = await fixture.Client.GetAsync("/health/ready", ct);
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);

        retry.Complete(PersistenceStatus.Persisted);
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(50));
        while ((await ReadOutboxAsync(database, ct)).DeliveredAtUtc is null)
        {
            await timer.WaitForNextTickAsync(ct);
        }
    }

    private static Task<ConfirmationRequest> ReadOutboxAsync(IdentityDatabase database, CancellationToken ct) =>
        database.ConfirmationOutbox.AsNoTracking().SingleAsync(ct);

    private static string ReadHeader(Message<string, string> message, string key) =>
        Encoding.UTF8.GetString(message.Headers.GetLastBytes(key));

    private sealed class ControlledProducer
    {
        public Channel<Attempt> Attempts { get; } = Channel.CreateUnbounded<Attempt>();

        public async Task<DeliveryResult<string, string>> ProduceAsync(string topic, Message<string, string> message, CancellationToken ct)
        {
            var attempt = new Attempt(topic, message);
            await Attempts.Writer.WriteAsync(attempt, ct);
            return new DeliveryResult<string, string> { Status = await attempt.Outcome.Task.WaitAsync(ct) };
        }
    }

    private sealed record Attempt(string Topic, Message<string, string> Message)
    {
        public TaskCompletionSource<PersistenceStatus> Outcome { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Complete(PersistenceStatus status) => Outcome.SetResult(status);
    }
}
