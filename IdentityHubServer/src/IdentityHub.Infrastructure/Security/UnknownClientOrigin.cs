using IdentityHub.Application.Abstractions;

namespace IdentityHub.Infrastructure.Security;

public sealed class UnknownClientOrigin : IClientOrigin
{
    public const string Value = "unknown";

    public string PartitionKey => Value;
}
