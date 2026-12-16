using IdentityHub.Api.Extensions;
using IdentityHub.Application.Common;

namespace IdentityHub.Api.Observability;

public class UserLogScopeMiddleware(RequestDelegate next, ILogger<UserLogScopeMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            await next(context);
            return;
        }

        using (logger.BeginScope(
            "UserId={UserId} SessionId={SessionId}",
            context.User.GetUserId(),
            context.User.GetSessionId()?.ToShortId()))
        {
            await next(context);
        }
    }
}
