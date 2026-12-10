using System.Text.Json;
using Identity.Infrastructure.Mail;

namespace Identity.IntegrationTests;

internal static class TestMailbox
{
    public static async Task<ConfirmationMail> ReadAsync(string directory, Guid messageId, CancellationToken ct)
    {
        string file = Path.Combine(directory, $"{messageId:D}.json");
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(50));
        while (!File.Exists(file))
        {
            await timer.WaitForNextTickAsync(ct);
        }

        return await DeserializeAsync(file, ct);
    }

    public static async Task<ConfirmationMail> WaitForMessageAsync(string directory, CancellationToken ct)
    {
        IReadOnlyList<ConfirmationMail> messages = await WaitForMessagesAsync(directory, 1, ct);
        return messages[0];
    }

    public static async Task<IReadOnlyList<ConfirmationMail>> WaitForMessagesAsync(
        string directory, int count, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(50));
        while (true)
        {
            List<string> files = Directory.Exists(directory)
                ? Directory.EnumerateFiles(directory, "*.json").ToList()
                : [];
            if (files.Count >= count)
            {
                try
                {
                    var messages = new List<ConfirmationMail>(files.Count);
                    foreach (string file in files)
                    {
                        messages.Add(await DeserializeAsync(file, ct));
                    }

                    return messages.OrderBy(message => message.ExpiresAtUtc).ThenBy(message => message.MessageId).ToList();
                }
                catch (IOException)
                {
                    // The dispatcher is still publishing a file.
                }
            }

            await timer.WaitForNextTickAsync(ct);
        }
    }

    public static int Count(string directory)
    {
        return Directory.Exists(directory) ? Directory.EnumerateFiles(directory, "*.json").Count() : 0;
    }

    private static async Task<ConfirmationMail> DeserializeAsync(string file, CancellationToken ct)
    {
        await using FileStream stream = File.OpenRead(file);
        ConfirmationMail? mail = await JsonSerializer.DeserializeAsync<ConfirmationMail>(stream, JsonSerializerOptions.Web, ct);
        return mail ?? throw new InvalidOperationException($"Mailbox file '{file}' is empty.");
    }
}
