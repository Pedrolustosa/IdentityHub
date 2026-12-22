using IdentityHub.Domain.Enums;

namespace IdentityHub.Domain.Constants;

public static class AuditActionCatalog
{
    public static readonly IReadOnlyDictionary<AuditAction, AuditCriticality> Criticality =
        new Dictionary<AuditAction, AuditCriticality>
        {
            [AuditAction.PasswordChanged] = AuditCriticality.Critical,
            [AuditAction.PasswordReset] = AuditCriticality.Critical,
            [AuditAction.ProfileUpdated] = AuditCriticality.Critical,
            [AuditAction.AdminBootstrapCreated] = AuditCriticality.Critical,
            [AuditAction.TwoFactorEnabled] = AuditCriticality.Critical,
            [AuditAction.TwoFactorDisabled] = AuditCriticality.Critical,
            [AuditAction.TwoFactorRecoveryCodesRegenerated] = AuditCriticality.Critical,
            [AuditAction.UserActivated] = AuditCriticality.Critical,
            [AuditAction.UserDeactivated] = AuditCriticality.Critical,
            [AuditAction.RoleAssigned] = AuditCriticality.Critical,
            [AuditAction.RoleRemoved] = AuditCriticality.Critical,
            [AuditAction.RoleCreated] = AuditCriticality.Critical,
            [AuditAction.RoleUpdated] = AuditCriticality.Critical,
            [AuditAction.RoleDeleted] = AuditCriticality.Critical,
            [AuditAction.RolePermissionsChanged] = AuditCriticality.Critical,
            [AuditAction.ApiKeyCreated] = AuditCriticality.Critical,
            [AuditAction.ApiKeyRevoked] = AuditCriticality.Critical,
            [AuditAction.SessionRevoked] = AuditCriticality.Critical,
            [AuditAction.OtherSessionsRevoked] = AuditCriticality.Critical,
            [AuditAction.AccessApproved] = AuditCriticality.Critical,
            [AuditAction.AccessDenied] = AuditCriticality.Critical,
            [AuditAction.AccessRevoked] = AuditCriticality.Critical,
            [AuditAction.OidcClientCreated] = AuditCriticality.Critical,
            [AuditAction.OidcClientUpdated] = AuditCriticality.Critical,
            [AuditAction.OidcClientDeleted] = AuditCriticality.Critical,
            [AuditAction.OidcClientSecretRotated] = AuditCriticality.Critical,
            [AuditAction.OidcConsentGranted] = AuditCriticality.Critical,
            [AuditAction.OidcConsentRevoked] = AuditCriticality.Critical,
            [AuditAction.OidcKeysRotated] = AuditCriticality.Critical,
            [AuditAction.AllSessionsRevoked] = AuditCriticality.Critical,
            [AuditAction.Register] = AuditCriticality.BestEffort,
            [AuditAction.LoginSuccess] = AuditCriticality.BestEffort,
            [AuditAction.LoginFailed] = AuditCriticality.BestEffort,
            [AuditAction.TwoFactorLoginFailed] = AuditCriticality.BestEffort,
            [AuditAction.TokenRefreshed] = AuditCriticality.BestEffort,
            [AuditAction.Logout] = AuditCriticality.BestEffort,
            [AuditAction.PasswordResetRequested] = AuditCriticality.BestEffort,
            [AuditAction.TwoFactorSetupStarted] = AuditCriticality.BestEffort,
            [AuditAction.AvatarUpdated] = AuditCriticality.BestEffort,
            [AuditAction.AvatarRemoved] = AuditCriticality.BestEffort,
            [AuditAction.AssistantQuery] = AuditCriticality.BestEffort,
            [AuditAction.AccessRequested] = AuditCriticality.BestEffort,
            [AuditAction.AccessCancelled] = AuditCriticality.BestEffort,
            [AuditAction.AccessExpired] = AuditCriticality.BestEffort,
            [AuditAction.OidcConsentDenied] = AuditCriticality.BestEffort,
            [AuditAction.AuditVerified] = AuditCriticality.BestEffort,
            [AuditAction.TokenRejected] = AuditCriticality.BestEffort,
            [AuditAction.BackupStarted] = AuditCriticality.BestEffort,
            [AuditAction.PrivilegeEscalationBlocked] = AuditCriticality.BestEffort,
            [AuditAction.AdminAccountProtected] = AuditCriticality.BestEffort,
            [AuditAction.PasswordVerificationFailed] = AuditCriticality.BestEffort,
            [AuditAction.TwoFactorVerificationFailed] = AuditCriticality.BestEffort,
            [AuditAction.AccountLocked] = AuditCriticality.BestEffort,
            [AuditAction.RefreshTokenReuseDetected] = AuditCriticality.Critical,
            [AuditAction.EmailConfirmed] = AuditCriticality.BestEffort,
            [AuditAction.RegistrationAttemptExistingEmail] = AuditCriticality.BestEffort,
            [AuditAction.ApiKeysRevoked] = AuditCriticality.Critical,
            [AuditAction.PublicRoleProtected] = AuditCriticality.BestEffort,
            [AuditAction.AssistantToolDenied] = AuditCriticality.BestEffort,
            [AuditAction.LoginBlocked] = AuditCriticality.BestEffort,
            [AuditAction.TotpKeyUnreadable] = AuditCriticality.BestEffort
        };

    public static AuditCriticality GetCriticality(this AuditAction action) => Criticality[action];
}
