using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Abstractions;

public interface IApiKeyGenerator
{
    GeneratedApiKey Generate();
    string ComputeHash(string key);
}
