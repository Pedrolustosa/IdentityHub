using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Oidc.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Oidc.Handler;

public class DenyConsentCommandHandler(IOidcClientService clients) : ICommandHandler<DenyConsentCommand, DenyConsentResponse>
{
    public async Task<Result<DenyConsentResponse>> HandleAsync(DenyConsentCommand command, CancellationToken cancellationToken)
    {
        var validation = await OidcRules.ValidateRedirectAsync(clients, command.Request, cancellationToken);

        if (!validation.IsSuccess)
        {
            return Result<DenyConsentResponse>.Failure(validation.Kind!.Value, validation.Error!, validation.Code);
        }

        var redirectUri = command.Request.RedirectUri!;
        var separator = redirectUri.Contains('?') ? '&' : '?';
        var url = $"{redirectUri}{separator}error=access_denied";

        if (!string.IsNullOrEmpty(command.Request.State))
        {
            url += $"&state={Uri.EscapeDataString(command.Request.State)}";
        }

        return Result<DenyConsentResponse>.Success(new DenyConsentResponse(url));
    }
}
