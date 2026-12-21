using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.Access;
using IdentityHub.Application.Features.ApiKey;
using IdentityHub.Application.Features.Assistant.Tools;
using IdentityHub.Application.Features.Auth;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace IdentityHub.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var handlerInterfaces = new[] { typeof(ICommandHandler<,>), typeof(IQueryHandler<,>) };

        var implementations = typeof(DependencyInjection).Assembly
            .GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false });

        foreach (var implementation in implementations)
        {
            var interfaces = implementation.GetInterfaces()
                .Where(i => i.IsGenericType && handlerInterfaces.Contains(i.GetGenericTypeDefinition()));

            foreach (var serviceType in interfaces)
            {
                services.AddScoped(serviceType, implementation);
            }
        }

        services.AddMemoryCache();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IAuditFailureRecorder, AuditFailureRecorder>();
        services.AddScoped<IPrivilegePolicy, PrivilegePolicy>();
        services.AddScoped<IApiKeyRevoker, ApiKeyRevoker>();
        services.AddScoped<AuthTokenIssuer>();
        services.AddScoped<RefreshTokenReuseProtector>();
        services.AddScoped<AccessInspector>();
        services.AddScoped<IAssistantTool, CountUsersTool>();
        services.AddScoped<IAssistantTool, SearchUsersTool>();
        services.AddScoped<IAssistantTool, GetUserTool>();
        services.AddScoped<IAssistantTool, ListAuditEventsTool>();
        services.AddScoped<IAssistantTool, CountAuditEventsTool>();
        services.AddScoped<ToolRegistry>();

        return services;
    }
}
