namespace IdentityHub.Api.Authorization;

[AttributeUsage(AttributeTargets.Method)]
public sealed class AllowPasswordChangePendingAttribute : Attribute;
