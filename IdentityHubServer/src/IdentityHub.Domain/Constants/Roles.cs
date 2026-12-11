using IdentityHub.Domain.Enums;

namespace IdentityHub.Domain.Constants;

public static class Roles
{
    public const string Admin = nameof(UserRole.Admin);
    public const string User = nameof(UserRole.User);

    public static readonly IReadOnlyList<string> All = [Admin, User];
}
