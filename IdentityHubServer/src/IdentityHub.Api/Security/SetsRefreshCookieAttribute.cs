namespace IdentityHub.Api.Security;

[AttributeUsage(AttributeTargets.Method)]
public sealed class SetsRefreshCookieAttribute(params int[] statusCodes) : Attribute
{
    public IReadOnlyList<int> StatusCodes { get; } = statusCodes;
}
