using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Session.Query;

namespace IdentityHub.Application.Features.Session.Handler;

public class ListSessionsQueryHandler(IRefreshTokenRepository refreshTokens, IUserAgentParser userAgentParser)
    : IQueryHandler<ListSessionsQuery, IReadOnlyList<SessionDto>>
{
    public async Task<Result<IReadOnlyList<SessionDto>>> HandleAsync(
        ListSessionsQuery query, CancellationToken cancellationToken)
    {
        var tokens = await refreshTokens.GetActiveByUserAsync(query.UserId, cancellationToken);

        var sessions = tokens
            .GroupBy(token => token.SessionId)
            .Select(group => group.OrderByDescending(token => token.LastUsedAt).First())
            .Select(token => new SessionDto(
                token.SessionId,
                userAgentParser.GetDeviceName(token.UserAgent),
                token.IpAddress,
                DateTime.SpecifyKind(token.CreatedAt, DateTimeKind.Utc),
                DateTime.SpecifyKind(token.LastUsedAt, DateTimeKind.Utc),
                token.SessionId == query.CurrentSessionId))
            .OrderByDescending(session => session.IsCurrent)
            .ThenByDescending(session => session.LastUsedAt)
            .ToList();

        return Result<IReadOnlyList<SessionDto>>.Success(sessions);
    }
}
