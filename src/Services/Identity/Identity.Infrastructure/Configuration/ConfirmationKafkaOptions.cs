using Confluent.Kafka;

namespace Identity.Infrastructure.Configuration;

internal sealed class ConfirmationKafkaOptions
{
    public const string SectionName = "ConfirmationKafka";

    public bool Enabled { get; set; }
    public string? BootstrapServers { get; set; }
    public string? Topic { get; set; }
    public SecurityProtocol SecurityProtocol { get; set; }
    public string? SslCaLocation { get; set; }
    public SaslMechanism? SaslMechanism { get; set; }
    public string? SaslUsername { get; set; }
    public string? SaslPassword { get; set; }
    public int MessageTimeoutMs { get; set; } = 10_000;
}
