namespace IdentityHub.Application.Common;

public static class ErrorCodes
{
    public const string SelfDeactivation = "self_deactivation";
    public const string SelfRoleRemoval = "self_role_removal";
    public const string LastAdmin = "last_admin";
    public const string AccountDeactivated = "account_deactivated";
    public const string InvalidResetToken = "invalid_reset_token";
    public const string AiDisabled = "ai_disabled";
    public const string InvalidTwoFactorCode = "invalid_two_factor_code";
    public const string InvalidChallenge = "invalid_challenge";
    public const string TwoFactorAlreadyEnabled = "two_factor_already_enabled";
    public const string InvalidPassword = "invalid_password";
    public const string TwoFactorLockedOut = "two_factor_locked_out";
    public const string AiUnavailable = "ai_unavailable";
    public const string ApiKeyLimitReached = "api_key_limit_reached";
    public const string ApiKeyNameInUse = "api_key_name_in_use";
    public const string ApiKeyReadOnly = "api_key_read_only";
    public const string RoleNameInUse = "role_name_in_use";
    public const string SystemRoleProtected = "system_role_protected";
    public const string UnknownPermission = "unknown_permission";
    public const string AdminRoleLocked = "admin_role_locked";
    public const string WouldLockOut = "would_lock_out";
    public const string RoleInUse = "role_in_use";
    public const string AdminRoleRestricted = "admin_role_restricted";
    public const string AvatarTooLarge = "avatar_too_large";
    public const string AvatarInvalidType = "avatar_invalid_type";
    public const string AvatarEmpty = "avatar_empty";
    public const string OidcInvalidRequest = "oidc_invalid_request";
    public const string ClientIdInUse = "client_id_in_use";
    public const string InvalidRedirectUri = "invalid_redirect_uri";
    public const string InvalidScope = "invalid_scope";
    public const string OidcClientNotFound = "oidc_client_not_found";
    public const string RoleNotFound = "role_not_found";
    public const string UserNotFound = "user_not_found";
    public const string SimulationTooBroad = "simulation_too_broad";
    public const string RoleAlreadyAssigned = "role_already_assigned";
    public const string RequestAlreadyOpen = "request_already_open";
    public const string TooManyPending = "too_many_pending";
    public const string RequestNotPending = "request_not_pending";
    public const string SelfReview = "self_review";
    public const string InsufficientPrivileges = "insufficient_privileges";
    public const string RoleNotRequestable = "role_not_requestable";
    public const string PasswordChangeRequired = "password_change_required";
    public const string PasswordUnchanged = "password_unchanged";
    public const string RoleNotAllowed = "role_not_allowed";
    public const string RateLimited = "rate_limited";
}
