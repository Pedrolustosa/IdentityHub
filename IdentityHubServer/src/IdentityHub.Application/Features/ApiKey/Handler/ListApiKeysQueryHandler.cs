using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.ApiKey.Query;

namespace IdentityHub.Application.Features.ApiKey.Handler;

public class ListApiKeysQueryHandler(IApiKeyRepository apiKeys)
    : IQueryHandler<ListApiKeysQuery, IReadOnlyList<ApiKeyDto>>
{
    public async Task<Result<IReadOnlyList<ApiKeyDto>>> HandleAsync(ListApiKeysQuery query, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var keys = await apiKeys.ListByUserAsync(query.UserId, cancellationToken);

        IReadOnlyList<ApiKeyDto> items = keys
            .OrderByDescending(key => key.CreatedAt)
            .Select(key => key.ToDto(now))
            .ToList();

        return Result<IReadOnlyList<ApiKeyDto>>.Success(items);
    }
}
