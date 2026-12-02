using System.Text.Json;

namespace Identity.Infrastructure;

internal sealed record ConfirmationMail(Guid MessageId, string RecipientEmail, string ConfirmationUrl, DateTime ExpiresAtUtc);

internal interface IConfirmationMailbox
{
    Task DeliverAsync(ConfirmationMail mail, CancellationToken ct);
}

internal sealed class DevelopmentMailbox(string directory) : IConfirmationMailbox
{
    public async Task DeliverAsync(ConfirmationMail mail, CancellationToken ct)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(directory);
        }
        else
        {
            Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        string destination = Path.Combine(directory, $"{mail.MessageId:D}.json");
        string temporary = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Options = FileOptions.Asynchronous };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        try
        {
            await using (var stream = new FileStream(temporary, options))
            {
                await JsonSerializer.SerializeAsync(stream, mail, JsonSerializerOptions.Web, ct);
            }

            // Publish a whole file; retrying after a crash replaces the same message rather than appending a duplicate.
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
