namespace IdentityHub.Application.Abstractions;

public record UserSecurityState(bool IsActive, int TokenVersion);

public interface IUserSecurityStateReader
{
    Task<UserSecurityState> ReadAsync(string userId, CancellationToken cancellationToken);
}
