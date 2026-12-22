using IdentityHub.Application.Abstractions;

namespace IdentityHub.Tests;

public class ArchitectureTests
{
    private const int MaxMembers = 12;
    private const string AbstractionsNamespace = "IdentityHub.Application.Abstractions";

    private static readonly IReadOnlyDictionary<Type, string> Exceptions = new Dictionary<Type, string>();

    private static IEnumerable<Type> Abstractions() =>
        typeof(IAccountService).Assembly.GetTypes()
            .Where(type => type is { IsInterface: true, IsPublic: true, Namespace: AbstractionsNamespace });

    private static int MemberCount(Type type) =>
        type.GetMethods().Count(method => !method.IsSpecialName) + type.GetProperties().Length + type.GetEvents().Length;

    [Fact]
    public void ApplicationAbstractions_HaveAtMostTwelveMembers()
    {
        var oversized = Abstractions()
            .Where(type => !Exceptions.ContainsKey(type))
            .Where(type => MemberCount(type) > MaxMembers)
            .Select(type => $"{type.Name} ({MemberCount(type)})")
            .ToList();

        Assert.Empty(oversized);
    }

    [Fact]
    public void ApplicationAbstractions_ExceptionsAreStillNeeded()
    {
        Assert.All(Exceptions.Keys, type => Assert.True(MemberCount(type) > MaxMembers, type.Name));
    }

    [Fact]
    public void ApplicationAbstractions_IncludeTheIdentityCapabilities()
    {
        var names = Abstractions().Select(type => type.Name).ToHashSet();

        Assert.Superset(
            new HashSet<string> { "IAccountService", "IRoleService", "IProfileService", "ICredentialService", "ITwoFactorService" },
            names);
        Assert.DoesNotContain("IIdentityService", names);
    }
}
