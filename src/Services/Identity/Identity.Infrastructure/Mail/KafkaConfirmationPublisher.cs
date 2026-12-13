using System.Text;
using System.Text.Json;
using Confluent.Kafka;
using Identity.Application.Registration;

namespace Identity.Infrastructure.Mail;

internal sealed class KafkaConfirmationPublisher(
    string topic,
    Func<string, Message<string, string>, CancellationToken, Task<DeliveryResult<string, string>>> produceAsync)
    : IConfirmationPublisher
{
    public async Task<bool> PublishAsync(ConfirmationMail mail, RequestCorrelation correlation, CancellationToken ct)
    {
        var headers = new Headers();
        if (correlation.Id != Guid.Empty)
        {
            headers.Add("correlation-id", Encoding.UTF8.GetBytes(correlation.Id.ToString("D")));
        }

        if (correlation.TraceParent is { Length: > 0 } traceParent)
        {
            headers.Add("traceparent", Encoding.UTF8.GetBytes(traceParent));
            if (correlation.TraceState is { Length: > 0 } traceState)
            {
                headers.Add("tracestate", Encoding.UTF8.GetBytes(traceState));
            }
        }

        DeliveryResult<string, string> result = await produceAsync(topic, new Message<string, string>
        {
            Key = mail.MessageId.ToString("D"),
            Value = JsonSerializer.Serialize(mail, JsonSerializerOptions.Web),
            Headers = headers,
        }, ct);

        return result.Status == PersistenceStatus.Persisted;
    }
}
