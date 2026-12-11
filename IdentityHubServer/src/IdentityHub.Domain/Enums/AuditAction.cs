namespace IdentityHub.Domain.Enums;

public enum AuditAction
{
    Register,
    LoginSuccess,
    LoginFailed,
    Logout,
    ProfileUpdated,
    RoleAssigned,
    RoleRemoved,
    UserActivated,
    UserDeactivated,
    PasswordResetRequested,
    PasswordReset,
    SessionRevoked,
    OtherSessionsRevoked,
    AssistantQuery,
    TwoFactorEnabled,
    TwoFactorDisabled,
    TwoFactorRecoveryCodesRegenerated,
    TwoFactorLoginFailed,
    ApiKeyCreated,
    ApiKeyRevoked,
    RoleCreated,
    RoleUpdated,
    RoleDeleted,
    RolePermissionsChanged,
    AvatarUpdated,
    AvatarRemoved
}
