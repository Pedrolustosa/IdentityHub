using System.Reflection;
using IdentityHub.Api.Controllers;
using IdentityHub.Api.Extensions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.RateLimiting;

namespace IdentityHub.Tests;

public class SecretRouteRateLimitPolicyTests
{
    private static readonly (Type Controller, string Action, string? Policy)[] Table =
    [
        (typeof(AuthController), nameof(AuthController.ChangePassword), ServiceCollectionExtensions.ChangePasswordPolicy),
        (typeof(AuthController), nameof(AuthController.LoginTwoFactor), ServiceCollectionExtensions.TwoFactorPolicy),
        (typeof(TwoFactorController), nameof(TwoFactorController.Enable), ServiceCollectionExtensions.TwoFactorPolicy),
        (typeof(TwoFactorController), nameof(TwoFactorController.Disable), ServiceCollectionExtensions.ChangePasswordPolicy),
        (typeof(TwoFactorController), nameof(TwoFactorController.RegenerateRecoveryCodes), ServiceCollectionExtensions.TwoFactorPolicy),
        (typeof(UsersController), nameof(UsersController.UpdateMe), null)
    ];

    private static IEnumerable<string> SecretActions() =>
        Table.Select(item => $"{item.Controller.Name}.{item.Action}").Order(StringComparer.Ordinal);

    [Fact]
    public void EverySecretVerificationRoute_HasTheExpectedRateLimitPolicy()
    {
        var discovered = typeof(AuthController).Assembly.GetTypes()
            .Where(type => typeof(ControllerBase).IsAssignableFrom(type) && !type.IsAbstract)
            .SelectMany(type => type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .Where(method => method.GetCustomAttributes<HttpMethodAttribute>()
                .SelectMany(attribute => attribute.HttpMethods)
                .Any(methodName => methodName is "POST" or "PUT"))
            .Where(method => Table.Any(item => item.Controller == method.DeclaringType && item.Action == method.Name))
            .Select(method => $"{method.DeclaringType!.Name}.{method.Name}")
            .Order(StringComparer.Ordinal);

        Assert.Equal(SecretActions(), discovered);

        foreach (var (controller, action, policy) in Table)
        {
            var method = controller.GetMethod(action, BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)!;
            var attribute = method.GetCustomAttribute<EnableRateLimitingAttribute>();

            if (policy is null)
            {
                Assert.Null(attribute);
            }
            else
            {
                Assert.Equal(policy, attribute!.PolicyName);
            }
        }
    }
}
