using IdentityHub.Api.Extensions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Options;

namespace IdentityHub.Api.Security;

public sealed class HttpClientOrigin(IHttpContextAccessor accessor, IOptions<RateLimitingSettings> settings) : IClientOrigin
{
    public string PartitionKey =>
        ClientPartitionKey.From(accessor.HttpContext?.Connection.RemoteIpAddress, settings.Value.Ipv6PrefixLength);
}
