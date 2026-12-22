using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Entities;
using IdentityHub.Domain.Enums;
using IdentityHub.Application.Options;
using IdentityHub.Domain.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdentityHub.Application.Features.Auth.Handler;

public class RefreshTokenCommandHandler(
    IAccountService accountService,
    AuthTokenIssuer tokenIssuer,
    IRefreshTokenRepository refreshTokens,
    IAuditService audit,
    RefreshTokenReuseProtector reuse,
    IOptions<AuthOptions> authOptions,
    TimeProvider timeProvider,
    IAuthMetrics metrics,
    ILogger<RefreshTokenCommandHandler> logger)
    : ICommandHandler<RefreshTokenCommand, AuthTokens>
{
    public async Task<Result<AuthTokens>> HandleAsync(RefreshTokenCommand command, CancellationToken cancellationToken)
    {
        using var activity = IdentityHubTelemetry.StartActivity(SpanNames.AuthRefresh);

        try
        {
            var (result, outcome) = await RenewAsync(command, cancellationToken);

            metrics.RefreshCompleted(outcome ?? Classify(result));
            activity.SetResult(result);

            return result;
        }
        catch (Exception exception) when (activity.RecordFailure(exception))
        {
            throw;
        }
    }

    private async Task<(Result<AuthTokens> Result, RefreshOutcome? Outcome)> RenewAsync(
        RefreshTokenCommand command, CancellationToken cancellationToken)
    {
        var hash = RefreshTokenHasher.Hash(command.RefreshToken);
        var stored = await refreshTokens.GetByHashAsync(hash, cancellationToken);

        if (stored is null)
        {
            logger.LogDebug("Refresh token was not found.");
            return (Invalid(), RefreshOutcome.Invalid);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;

        if (stored.ExpiresAt <= now)
        {
            logger.LogDebug("Refresh token has expired.");
            return (Invalid(), RefreshOutcome.Expired);
        }

        if (stored.WasRotated)
        {
            return (await HandlePresentedRotatedAsync(stored, command, now, cancellationToken), null);
        }

        if (stored.RevokedAt is not null)
        {
            logger.LogDebug("Refresh token was revoked.");
            return (Invalid(), RefreshOutcome.Invalid);
        }

        return (await RotateAsync(stored, command, hash, cancellationToken), null);
    }

    private static RefreshOutcome Classify(Result<AuthTokens> result) => result switch
    {
        { IsSuccess: true } => RefreshOutcome.Success,
        { Code: ErrorCodes.RefreshTokenReused } => RefreshOutcome.Reused,
        { Kind: ErrorKind.Unavailable } => RefreshOutcome.Unavailable,
        _ => RefreshOutcome.Invalid
    };

    private async Task<Result<AuthTokens>> HandlePresentedRotatedAsync(
        RefreshToken stored,
        RefreshTokenCommand command,
        DateTime now,
        CancellationToken cancellationToken,
        int depth = 0)
    {
        var replacedAt = stored.ReplacedAt ?? stored.RevokedAt ?? now;
        var grace = TimeSpan.FromSeconds(Math.Clamp(authOptions.Value.RefreshTokenReuseGraceSeconds, 0, 60));

        if (grace > TimeSpan.Zero && now - replacedAt <= grace)
        {
            logger.LogDebug("Refresh token reuse within grace window; rotating from session tip.");
            return await RotateFromSessionTipAsync(stored, command, cancellationToken, depth);
        }

        return await ConfirmReuseAsync(stored, command, now - replacedAt, cancellationToken);
    }

    private async Task<Result<AuthTokens>> RotateAsync(
        RefreshToken stored,
        RefreshTokenCommand command,
        string presentedHash,
        CancellationToken cancellationToken,
        int depth = 0)
    {
        var user = await accountService.FindByIdAsync(stored.UserId);
        var replacedAt = timeProvider.GetUtcNow().UtcDateTime;

        if (user is null || !stored.IsActive(replacedAt) || !await accountService.IsActiveAsync(user.Id))
        {
            return Invalid();
        }

        var issued = await tokenIssuer.IssueAsync(
            user,
            stored.SessionId,
            stored.CreatedAt,
            string.IsNullOrWhiteSpace(command.UserAgent) ? stored.UserAgent : command.UserAgent,
            string.IsNullOrWhiteSpace(command.IpAddress) ? stored.IpAddress : command.IpAddress,
            cancellationToken);

        if (!stored.MarkReplaced(issued.RefreshToken.Id, replacedAt))
        {
            return Invalid();
        }

        if (!await refreshTokens.TrySaveChangesAsync(cancellationToken))
        {
            if (depth >= 3)
            {
                return Invalid();
            }

            var reloaded = await refreshTokens.GetByHashAsync(presentedHash, cancellationToken);

            if (reloaded is null || !reloaded.WasRotated)
            {
                return Invalid();
            }

            return await HandlePresentedRotatedAsync(
                reloaded, command, timeProvider.GetUtcNow().UtcDateTime, cancellationToken, depth + 1);
        }

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.TokenRefreshed, user.Id, user.Email, null, null,
                command.IpAddress, command.UserAgent, null, true),
            cancellationToken);

        return Result<AuthTokens>.Success(issued.Tokens);
    }

    private async Task<Result<AuthTokens>> RotateFromSessionTipAsync(
        RefreshToken presented,
        RefreshTokenCommand command,
        CancellationToken cancellationToken,
        int depth)
    {
        var tip = await refreshTokens.GetSessionTipAsync(presented.SessionId, cancellationToken);

        if (tip is null)
        {
            logger.LogDebug("Session tip was not found for grace reuse.");
            return Invalid();
        }

        return await RotateAsync(tip, command, tip.TokenHash, cancellationToken, depth);
    }

    private async Task<Result<AuthTokens>> ConfirmReuseAsync(
        RefreshToken stored,
        RefreshTokenCommand command,
        TimeSpan age,
        CancellationToken cancellationToken)
    {
        var result = await reuse.ConfirmAsync(stored, command, age, cancellationToken);

        if (!result.IsSuccess)
        {
            return Result<AuthTokens>.Failure(result.Kind!.Value, result.Error!, result.Code!);
        }

        return Result<AuthTokens>.Failure(
            ErrorKind.Unauthorized,
            "This refresh token was already used.",
            ErrorCodes.RefreshTokenReused);
    }

    private static Result<AuthTokens> Invalid() =>
        Result<AuthTokens>.Failure(ErrorKind.Unauthorized, "Invalid refresh token.", ErrorCodes.InvalidRefreshToken);
}
