using System.Globalization;
using System.Security.Claims;
using IdentityHub.Api.Extensions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;

namespace IdentityHub.Api.Authentication;

public static class SessionTokenEvents
{
    private const string InvalidToken = "Bearer error=\"invalid_token\"";
    private const string InvalidSignature = "The signature is invalid";

    public static async Task ValidateAsync(TokenValidatedContext context)
    {
        if (context.Principal is not { } principal || !JwtTokenRules.IsAccessToken(principal))
        {
            context.Fail("This token cannot be used to access the API.");
            return;
        }

        if (!RequiresAuthentication(context.HttpContext))
        {
            context.NoResult();
            return;
        }

        var sessionId = principal.GetSessionId();
        var validator = context.HttpContext.RequestServices.GetRequiredService<ISessionValidator>();
        var result = await validator.ValidateAsync(
            principal.GetUserId(), sessionId, ReadTokenVersion(principal), context.HttpContext.RequestAborted);

        switch (result)
        {
            case SessionValidationResult.Valid:
                return;
            case SessionValidationResult.Unavailable:
                context.Fail(ErrorCodes.SessionValidationUnavailable);
                return;
            case SessionValidationResult.TokenOutdated:
                await RejectAsync(context, principal, sessionId, ErrorCodes.TokenOutdated, LogLevel.Debug);
                return;
            default:
                await RejectAsync(context, principal, sessionId, ErrorCodes.SessionRevoked, LogLevel.Information);
                return;
        }
    }

    public static async Task ChallengeAsync(JwtBearerChallengeContext context)
    {
        var code = context.AuthenticateFailure?.Message;
        var (status, title, detail) = code switch
        {
            ErrorCodes.SessionRevoked => (
                StatusCodes.Status401Unauthorized, "Unauthorized", "The session has ended. Sign in again."),
            ErrorCodes.TokenOutdated => (
                StatusCodes.Status401Unauthorized, "Unauthorized", "The access token is outdated. Renew it and try again."),
            ErrorCodes.SessionValidationUnavailable => (
                StatusCodes.Status503ServiceUnavailable, "Service unavailable", "The session could not be validated. Try again."),
            _ => default
        };

        if (status == 0)
        {
            if (context.AuthenticateFailure is SecurityTokenInvalidSignatureException)
            {
                context.ErrorDescription = InvalidSignature;
            }

            return;
        }

        context.HandleResponse();
        context.Response.StatusCode = status;

        if (status == StatusCodes.Status401Unauthorized)
        {
            context.Response.Headers.WWWAuthenticate = InvalidToken;
        }

        var problemDetails = context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>();

        await problemDetails.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context.HttpContext,
            ProblemDetails = { Status = status, Title = title, Detail = detail, Extensions = { ["code"] = code } }
        });
    }

    private static async Task RejectAsync(
        TokenValidatedContext context, ClaimsPrincipal principal, Guid? sessionId, string reason, LogLevel level)
    {
        context.Fail(reason);

        var services = context.HttpContext.RequestServices;
        var userId = principal.GetUserId();
        var shortId = sessionId?.ToShortId();

        services.GetRequiredService<ILoggerFactory>()
            .CreateLogger(typeof(SessionTokenEvents))
            .Log(level, "ACCESS_TOKEN_REJECTED reason={Reason} user={UserId} session={Session}", reason, userId, shortId);

        if (services.GetRequiredService<TokenRejectionThrottle>().TryEnter(sessionId?.ToString() ?? userId))
        {
            await services.GetRequiredService<IAuditService>().TryRecordAsync(
                new AuditEntry(
                    AuditAction.TokenRejected, userId, null, null, null, context.HttpContext.GetClientIp(),
                    context.Request.Headers.UserAgent.ToString(),
                    shortId is null ? reason : $"{reason}: session {shortId}", false),
                CancellationToken.None);
        }
    }

    private static bool RequiresAuthentication(HttpContext context)
    {
        var metadata = context.GetEndpoint()?.Metadata;

        return metadata?.GetMetadata<IAuthorizeData>() is not null && metadata.GetMetadata<IAllowAnonymous>() is null;
    }

    private static int? ReadTokenVersion(ClaimsPrincipal principal)
    {
        return int.TryParse(
            principal.FindFirst(JwtTokenRules.TokenVersionClaim)?.Value,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var version)
            ? version
            : null;
    }
}
