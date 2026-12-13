namespace Identity.Application.Administration;

public enum AssignAdministratorResult
{
    Assigned,
    AlreadyAssigned,
    AccountNotFound,
    EmailNotConfirmed,
    Failed,
}
