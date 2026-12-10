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
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(50));
        while (true)
        {
            string? file = Directory.Exists(directory)
                ? Directory.EnumerateFiles(directory, "*.json").FirstOrDefault()
                : null;
            if (file is not null)
            {
                try
                {
                    return await DeserializeAsync(file, ct);
                }
                catch (IOException)
                {
                    // The dispatcher is still publishing the file.
                }
            }

            await timer.WaitForNextTickAsync(ct);
        }
    }

    private static async Task<ConfirmationMail> DeserializeAsync(string file, CancellationToken ct)
    {
        await using FileStream stream = File.OpenRead(file);
        ConfirmationMail? mail = await JsonSerializer.DeserializeAsync<ConfirmationMail>(stream, JsonSerializerOptions.Web, ct);
        return mail ?? throw new InvalidOperationException($"Mailbox file '{file}' is empty.");
    }
}
