using Confluent.Kafka;
using Identity.Infrastructure.Configuration;
using Identity.Infrastructure.Mail;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Identity.Infrastructure.Hosting;

internal static class ConfirmationPublishingServiceCollectionExtensions
{
    public static IServiceCollection AddConfirmationPublishing(this IServiceCollection services, bool development)
    {
        services.AddOptions<ConfirmationKafkaOptions>()
            .Configure(options =>
            {
                options.Enabled = !development;
                options.SecurityProtocol = development ? SecurityProtocol.Plaintext : SecurityProtocol.Ssl;
            })
            .BindConfiguration(ConfirmationKafkaOptions.SectionName, binder => binder.ErrorOnUnknownConfiguration = true)
            .Validate(options => development || options.Enabled, "ConfirmationKafka cannot be disabled outside Development.")
            .Validate(options => !options.Enabled || !string.IsNullOrWhiteSpace(options.BootstrapServers),
                "ConfirmationKafka:BootstrapServers is required for Kafka publication.")
            .Validate(options => !options.Enabled || IsValidTopic(options.Topic),
                "ConfirmationKafka:Topic must be a valid Kafka topic name.")
            .Validate(options => !options.Enabled || options.MessageTimeoutMs > 0,
                "ConfirmationKafka:MessageTimeoutMs must be positive.")
            .Validate(options => development || options.SecurityProtocol is SecurityProtocol.Ssl or SecurityProtocol.SaslSsl,
                "ConfirmationKafka:SecurityProtocol must use TLS outside Development.")
            .Validate(options => !options.Enabled || options.SecurityProtocol is not (SecurityProtocol.SaslSsl or SecurityProtocol.SaslPlaintext)
                || (options.SaslMechanism is SaslMechanism.Plain or SaslMechanism.ScramSha256 or SaslMechanism.ScramSha512
                    && !string.IsNullOrWhiteSpace(options.SaslUsername) && !string.IsNullOrEmpty(options.SaslPassword)),
                "ConfirmationKafka SASL requires a PLAIN or SCRAM mechanism, username and password.")
            .ValidateOnStart();

        if (development)
        {
            services.AddOptions<DevelopmentMailboxOptions>()
                .BindConfiguration(DevelopmentMailboxOptions.SectionName);
            services.TryAddSingleton<IConfirmationMailbox>(sp =>
            {
                string? configured = sp.GetRequiredService<IOptions<DevelopmentMailboxOptions>>().Value.Directory;
                string directory = string.IsNullOrWhiteSpace(configured)
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "microservices", "identity-mailbox")
                    : configured;
                return new DevelopmentMailbox(Path.GetFullPath(directory));
            });
        }

        services.AddSingleton(sp => BuildProducer(sp.GetRequiredService<IOptions<ConfirmationKafkaOptions>>().Value,
            sp.GetRequiredService<ILogger<KafkaConfirmationPublisher>>()));
        services.TryAddSingleton<IConfirmationPublisher>(sp =>
        {
            ConfirmationKafkaOptions options = sp.GetRequiredService<IOptions<ConfirmationKafkaOptions>>().Value;
            return options.Enabled
                ? new KafkaConfirmationPublisher(options.Topic!, sp.GetRequiredService<IProducer<string, string>>().ProduceAsync)
                : new MailboxConfirmationPublisher(sp.GetRequiredService<IConfirmationMailbox>());
        });
        services.AddHostedService<ConfirmationDispatcher>();
        return services;
    }

    private static bool IsValidTopic(string? topic) => topic is { Length: > 0 and <= 249 } and not ("." or "..")
        && topic.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');

    private static IProducer<string, string> BuildProducer(ConfirmationKafkaOptions options, ILogger logger)
    {
        return new ProducerBuilder<string, string>(new ProducerConfig
        {
            BootstrapServers = options.BootstrapServers,
            SecurityProtocol = options.SecurityProtocol,
            SslCaLocation = options.SslCaLocation,
            SaslMechanism = options.SaslMechanism,
            SaslUsername = options.SaslUsername,
            SaslPassword = options.SaslPassword,
            ClientId = "identity-confirmation-outbox",
            MessageTimeoutMs = options.MessageTimeoutMs,
            Acks = Acks.All,
            EnableIdempotence = true,
            AllowAutoCreateTopics = false,
        })
            // Native message text may contain broker addresses or configuration details.
            .SetLogHandler((_, _) => { })
            .SetErrorHandler((_, error) => logger.LogDebug("Confirmation Kafka client event: {KafkaErrorCode}.", error.Code))
            .Build();
    }
}
