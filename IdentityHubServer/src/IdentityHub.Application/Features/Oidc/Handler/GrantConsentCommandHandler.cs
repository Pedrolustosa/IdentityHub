using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Oidc.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Oidc.Handler;

public class GrantConsentCommandHandler(IOidcClientService clients, IOidcConsentService consents, IAuditService audit)
    : ICommandHandler<GrantConsentCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(GrantConsentCommand command, CancellationToken cancellationToken)
    {
        var scopes = OidcScopeCatalog.Normalize(command.Scopes, includeOpenId: false);
        var result = await ExecuteAsync(command, scopes, cancellationToken);
        var details = $"{command.ClientId}: {string.Join(' ', scopes)}";

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.OidcConsentGranted,
                command.UserId,
                null,
                command.UserId,
                null,
                command.IpAddress,
                command.UserAgent,
                result.IsSuccess ? details : result.FailureDetails(command.ClientId),
                result.IsSuccess),
            cancellationToken);

        return result;
    }

    private async Task<Result<Unit>> ExecuteAsync(
        GrantConsentCommand command, IReadOnlyList<string> scopes, CancellationToken cancellationToken)
    {
        var client = await clients.FindByClientIdAsync(command.ClientId, cancellationToken);

        if (client is null)
        {
            return OidcRules.ClientNotFound<Unit>();
        }

        var requested = command.Scopes.Distinct(StringComparer.Ordinal).ToList();

        if (requested.Count == 0 || requested.Any(scope => !client.AllowedScopes.Contains(scope, StringComparer.Ordinal)))
        {
            return Result<Unit>.Failure(
                ErrorKind.Validation, "One or more scopes are not allowed for this application.", ErrorCodes.InvalidScope);
        }

        await consents.GrantAsync(command.UserId, client.ClientId, scopes, cancellationToken);

        return Result<Unit>.Success(Unit.Value);
    }
}
