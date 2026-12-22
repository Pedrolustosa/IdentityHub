namespace IdentityHub.Application.Abstractions;

public interface IClientOrigin
{
    string PartitionKey { get; }
}
