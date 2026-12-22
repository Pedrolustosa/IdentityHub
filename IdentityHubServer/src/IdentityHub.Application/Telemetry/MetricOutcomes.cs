namespace IdentityHub.Application.Telemetry;

public enum LoginOutcome
{
    Success,
    InvalidCredentials,
    Inactive,
    Locked,
    TwoFactorRequired,
    EmailNotConfirmed
}

public enum RefreshOutcome
{
    Success,
    Expired,
    Invalid,
    Reused,
    Unavailable,
    CsrfRejected
}

public enum PasswordChangeSource
{
    Change,
    Reset
}

public enum PrivilegeOperation
{
    GrantPermissions,
    ModifyAdminAccount,
    ApproveAccessRequest,
    SetUserStatus,
    RemoveUserRole,
    RemoveRolePermissions,
    MakeRoleRequestable,
    DeleteRole,
    ChangePublicRole,
    ResetTwoFactor
}

public enum AccessRequestEvent
{
    Created,
    Approved,
    Denied,
    Cancelled,
    Revoked,
    Expired
}

public enum CleanupKind
{
    RefreshTokens,
    Oidc
}
