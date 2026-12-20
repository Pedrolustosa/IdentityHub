namespace IdentityHub.Application.Abstractions;

public interface IRegistrationPolicy
{
    IReadOnlyList<string> SelfAssignableRoles { get; }

    bool RequireEmailConfirmation { get; }
}
