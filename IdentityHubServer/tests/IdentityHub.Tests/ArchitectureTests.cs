using System.Reflection;
using IdentityHub.Application.Abstractions;
using IdentityHub.Domain.Constants;
using IdentityHub.Infrastructure.Persistence;

namespace IdentityHub.Tests;

public class ArchitectureTests
{
    private const int MaxMembers = 12;
    private const string AbstractionsNamespace = "IdentityHub.Application.Abstractions";

    private static readonly IReadOnlyDictionary<Type, string> Exceptions = new Dictionary<Type, string>();

    private static readonly Assembly Domain = typeof(Roles).Assembly;
    private static readonly Assembly Application = typeof(IAccountService).Assembly;
    private static readonly Assembly Infrastructure = typeof(AppDbContext).Assembly;

    private static readonly IReadOnlyDictionary<(Assembly Layer, string Reference), string> ReferenceExceptions =
        new Dictionary<(Assembly, string), string>();

    public static TheoryData<string, string[]> ForbiddenReferences => new()
    {
        {
            "IdentityHub.Domain",
            ["IdentityHub.Application", "IdentityHub.Infrastructure", "IdentityHub.Api", "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore"]
        },
        {
            "IdentityHub.Application",
            ["IdentityHub.Infrastructure", "IdentityHub.Api", "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore"]
        },
        { "IdentityHub.Infrastructure", ["IdentityHub.Api"] }
    };

    private static Assembly Layer(string name) =>
        new[] { Domain, Application, Infrastructure }.Single(assembly => assembly.GetName().Name == name);

    private static IEnumerable<string> References(Assembly layer) =>
        layer.GetReferencedAssemblies().Select(reference => reference.Name!);

    private static bool Matches(string reference, string forbidden) =>
        reference == forbidden || reference.StartsWith($"{forbidden}.", StringComparison.Ordinal);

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

    [Theory]
    [MemberData(nameof(ForbiddenReferences))]
    public void Layers_DoNotReferenceOuterLayersOrFrameworks(string name, string[] forbidden)
    {
        var layer = Layer(name);

        var broken = References(layer)
            .Where(reference => forbidden.Any(item => Matches(reference, item)))
            .Where(reference => !ReferenceExceptions.ContainsKey((layer, reference)))
            .ToList();

        Assert.Empty(broken);
    }

    [Fact]
    public void Layers_ReferenceTheInnerLayerTheyDependOn()
    {
        Assert.Contains("IdentityHub.Domain", References(Application));
        Assert.Contains("IdentityHub.Application", References(Infrastructure));
    }

    [Fact]
    public void Layers_ExceptionsAreStillNeeded()
    {
        Assert.All(ReferenceExceptions.Keys, item => Assert.Contains(item.Reference, References(item.Layer)));
    }
}
