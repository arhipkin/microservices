using Identity.Application.Administration;
using Mediator;

namespace Identity.Api.Administration;

internal static class AssignAdministratorCli
{
    internal const string Name = "assign-administrator";

    internal static async Task<int> RunAsync(string[] args, IServiceProvider services, TextWriter output, CancellationToken ct)
    {
        if (args.Length != 2 || string.IsNullOrWhiteSpace(args[1]) || args[1].Length > 450)
        {
            await output.WriteLineAsync($"Использование: {Name} <accountId>");
            return 2;
        }

        Guid correlationId = Guid.NewGuid();
        AssignAdministratorResult result;
        try
        {
            await using AsyncServiceScope scope = services.CreateAsyncScope();
            var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
            result = await mediator.Send(new AssignAdministratorCommand(args[1], correlationId), ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(AssignAdministratorCli));
            logger.LogError("Administrator assignment failed. CorrelationId: {CorrelationId}; error type: {ErrorType}",
                correlationId, exception.GetType().Name);
            result = AssignAdministratorResult.Failed;
        }

        string message = result switch
        {
            AssignAdministratorResult.Assigned => "Роль администратора назначена.",
            AssignAdministratorResult.AlreadyAssigned => "Роль администратора уже назначена.",
            AssignAdministratorResult.AccountNotFound => "Учётная запись не найдена.",
            AssignAdministratorResult.EmailNotConfirmed => "Email учётной записи не подтверждён.",
            _ => "Не удалось подтвердить назначение роли администратора.",
        };
        await output.WriteLineAsync($"{message} Correlation ID: {correlationId:D}");
        return result is AssignAdministratorResult.Assigned or AssignAdministratorResult.AlreadyAssigned ? 0 : 1;
    }
}
